using System.IO.Compression;
using System.Security;
using System.Text;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace AppTIC.Web.Tests;

public class ExcelImportTests : IDisposable
{
    private readonly string _pasta = Directory.CreateTempSubdirectory("apptic-excel-").FullName;

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private sealed class Admin : ICurrentUser
    {
        public string? UserId => "admin";
        public string? UserName => "admin";
        public bool IsAdmin => true;
        public int? OperadorId => null;
        public string? IpAddress => null;
    }

    private sealed class SemRegisto : IActivityLog
    {
        public Task LogAsync(string categoria, string acao, string mensagem, NivelRegisto nivel = NivelRegisto.Info,
            int? gtfsFeedId = null, string? ownerId = null, string? userName = null) => Task.CompletedTask;
    }

    // ---- Folha de teste: 1 operador, 3 paragens, 4 circulações (uma com viagem_id repetido), 3 dias ----

    private static readonly object?[][] Operadores =
    [
        ["operador_nif", "operador_designação", "operador_alvará (licença comunitária)", "alvará_validade", "âmbito", "operador_abreviatura", "comentários"],
        [111, "Operador Um, Lda", 200437, 46441, "nacional", "OP1"],
    ];

    private static readonly object?[][] Paragens =
    [
        ["paragem_id", "paragem_nome", "latitude", "longitude", "comentários"],
        [100, "Porto (Campanhã)", 41.15119, -8.58277],
        [1, "Lisboa (Sete Rios)", 38.741790000000002, -9.1663200000000007],
        [201, "Bragança", 41.809444, -6.760028],
    ];

    private static object?[][] Circulacoes(bool comSegunda = true)
    {
        var linhas = new List<object?[]>
        {
            new object?[] { "nif do operador", "designação do operador" },
            new object?[] { "operador_nif", "operador", "linha_id", "designação_linha", "âmbito", "autorização", "aut_validade", "declaração_capacidade",
                "id_DCP", "viagem_id", "ID_TIC", "origem_id", "origem", "destino_id", "destino", "chegada", "partida",
                "tempo embarque/desembarque (em caso de término)", "comentários" },
            // 008-01: Bragança → TIC (12:00–12:15) → Lisboa
            new object?[] { 111, "OP1", 8, "Bragança/Lisboa", "NACIONAL", "AUT. 1/2026", 46399, "sim", 50, "008-01", 9001, 201, "Bragança", 1, "Lisboa", 0.5, 0.51041666666666663, 9.7222222222221877E-3 },
            // X1 repete-se com ID_TIC diferentes
            new object?[] { 111, "OP1", 9, "Porto/Lisboa", "INTERNACIONAL", null, null, "não", null, "X1", 9003, 100, "Porto", 1, "Lisboa", null, 0.75, 0.0104166666 },
            new object?[] { 111, "OP1", 9, "Porto/Lisboa", "INTERNACIONAL", null, null, "não", null, "X1", 9004, 100, "Porto", 1, "Lisboa", null, 0.875, 0.0104166666 },
        };
        // 008-02: Lisboa → TIC (chegada 06:00, término)
        if (comSegunda)
            linhas.Insert(3, [111, "OP1", 8, "Lisboa/Porto", "NACIONAL", null, null, "sim", 50, "008-02", 9002, 1, "Lisboa", 100, "Porto", 0.25, null, 9.7222222222221877E-3]);
        return [.. linhas];
    }

    private static readonly object?[][] Calendario =
    [
        [null, "viagem_id (folha \"circulações\")", "realiza-se? (sim=1;não=0)"],
        ["id_TIC", "id_viagem/data", 46296, 46297, 46298], // 01, 02 e 03/10/2026
        [9001, "008-01", 1, new Erro(), 1],
        [9002, "008-02", 0, 1, 0],
        [9003, "X1", 1, 1, 1],
        [9004, "X1", 0, 0, 1],
    ];

    private static readonly object?[][] Percursos =
    [
        [null, "viagem_id (folha \"circulações\")"],
        ["ID_TIC", "id_viagem/sequência", 1, 2, 3],
        [9001, "008-01", 201, 100, 1],
        [9002, "008-02", 1, 100],
        [9003, "X1", 100, 1],
        [9004, "X1", 100, 1],
    ];

    /// <summary>Célula com erro de fórmula (#N/A).</summary>
    private sealed record Erro;

    private string Ficheiro(string nome, bool comSegunda = true)
    {
        var path = Path.Combine(_pasta, nome);
        (string Nome, object?[][] Linhas)[] folhas =
        [
            ("info_operador", Operadores), ("paragens", Paragens), ("circulações", Circulacoes(comSegunda)),
            ("calendário", Calendario), ("percursos", Percursos)
        ];
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Escrever(string parte, string xml)
        {
            using var w = new StreamWriter(zip.CreateEntry(parte).Open(), new UTF8Encoding(false));
            w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml);
        }
        const string ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        Escrever("xl/workbook.xml", $"<workbook xmlns=\"{ns}\" xmlns:r=\"{rel}\"><sheets>"
            + string.Concat(folhas.Select((f, i) => $"<sheet name=\"{SecurityElement.Escape(f.Nome)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>"))
            + "</sheets></workbook>");
        Escrever("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + string.Concat(folhas.Select((_, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>"))
            + "</Relationships>");
        for (var f = 0; f < folhas.Length; f++)
        {
            var sb = new StringBuilder($"<worksheet xmlns=\"{ns}\"><sheetData>");
            for (var l = 0; l < folhas[f].Linhas.Length; l++)
            {
                sb.Append($"<row r=\"{l + 1}\">");
                for (var c = 0; c < folhas[f].Linhas[l].Length; c++)
                {
                    var r = $"{(char)('A' + c)}{l + 1}";
                    sb.Append(folhas[f].Linhas[l][c] switch
                    {
                        null => "",
                        Erro => $"<c r=\"{r}\" t=\"e\"><f>VLOOKUP(1,A:A,1,0)</f><v>#N/A</v></c>",
                        string s => $"<c r=\"{r}\" t=\"inlineStr\"><is><t>{SecurityElement.Escape(s)}</t></is></c>",
                        IFormattable n => $"<c r=\"{r}\"><v>{n.ToString(null, System.Globalization.CultureInfo.InvariantCulture)}</v></c>",
                        var o => throw new InvalidOperationException(o.ToString())
                    });
                }
                sb.Append("</row>");
            }
            Escrever($"xl/worksheets/sheet{f + 1}.xml", sb.Append("</sheetData></worksheet>").ToString());
        }
        return path;
    }

    [Fact]
    public void LeAFolhaDePlaneamento()
    {
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano.xlsx"));

        var op = Assert.Single(dados.Operadores.Values);
        Assert.Equal(("111", "Operador Um, Lda", "200437", new DateOnly(2027, 2, 23), Ambito.Nacional, "OP1"),
            (op.Nif, op.Designacao, op.Alvara, op.AlvaraValidade!.Value, op.Ambito!.Value, op.Abreviatura));
        Assert.Equal(3, dados.Paragens.Count);
        Assert.Equal(38.74179m, dados.Paragens["1"].Latitude);
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 3)), (dados.Inicio!.Value, dados.Fim!.Value));

        Assert.Equal(4, dados.Circulacoes.Count);
        var a = dados.Circulacoes.Single(c => c.ViagemId == "008-01");
        Assert.Equal((new TimeOnly(12, 0), new TimeOnly(12, 15), 14, true, "50", "9001", new DateOnly(2027, 1, 12)),
            (a.Chegada!.Value, a.Partida!.Value, a.TempoEmbarqueMinutos!.Value, a.DeclaracaoCapacidade, a.IdDcp, a.IdTic, a.AutorizacaoValidade!.Value));
        Assert.Equal(["201", "100", "1"], a.Percurso);
        // A célula com #N/A conta como "não se realiza".
        Assert.Equal([new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 3)], a.Dias);
        Assert.Null(dados.Circulacoes.Single(c => c.ViagemId == "008-02").Partida);

        // viagem_id repetido: distingue-se pelo ID_TIC, e cada linha fica com o seu calendário.
        Assert.Equal(3, dados.Circulacoes.Single(c => c.ViagemId == "X1/9003").Dias.Count);
        Assert.Equal([new DateOnly(2026, 10, 3)], dados.Circulacoes.Single(c => c.ViagemId == "X1/9004").Dias);
        Assert.All(dados.Circulacoes, c => Assert.Null(c.Erro));
        Assert.Contains(dados.Avisos, x => x.Contains("X1"));
        Assert.Contains(dados.Avisos, x => x.Contains("#N/A"));
    }

    [Fact]
    public void RejeitaFicheiroQueNaoEAFolhaDePlaneamento()
    {
        var path = Path.Combine(_pasta, "outro.xlsx");
        File.WriteAllText(path, "não é um zip");
        Assert.Throws<InvalidDataException>(() => ExcelPlaneamento.Ler(path));
    }

    [Fact]
    public async Task AplicaAtualizaEEliminaOLote()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        // Circulação feita à mão, fora de qualquer lote: nunca é tocada pela eliminação do lote.
        var outro = new Operador { Nif = "999", Designacao = "Outro", OwnerId = "admin" };
        db.Circulacoes.Add(new Circulacao { ViagemId = "MANUAL", OwnerId = "admin", Operador = outro, Partida = new TimeOnly(8, 0) });
        var lote = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "Plano", NomeFicheiro = "plano.xlsx" };
        db.Importacoes.Add(lote);
        await db.SaveChangesAsync();

        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var importacoes = new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto());
        var planos = new PlanoOperacaoService(db, importacoes, new Admin(), new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, new GeracaoPlanoService(db, planos, new SemRegisto()));
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano.xlsx"));

        var previsto = await servico.PreverAsync(lote, dados, ModoPlano.Substituir);
        Assert.Equal((1, 3, 4, 0, 0), (previsto.OperadoresNovos, previsto.ParagensNovas, previsto.Novas, previsto.Atualizar, previsto.EmConflito));

        // Primeira aplicação: o operador da folha ainda não tem plano em 2026 → cria TIC-2026-<operador>-001.
        var r = await servico.AplicarAsync(lote, dados, removerAusentes: true, ModoPlano.Substituir);
        Assert.Equal((1, 3, 4, 0, 0, 7), (r.OperadoresNovos, r.ParagensNovas, r.CirculacoesNovas, r.CirculacoesAtualizadas, r.Ignoradas, r.Dias));
        Assert.Equal((ImportacaoEstado.Aplicada, 1, 4), (lote.Estado, lote.Aplicacoes, lote.NumCirculacoes));
        var plano = await db.PlanosOperacao.SingleAsync();
        var op = await db.Operadores.SingleAsync(o => o.Nif == "111");
        // Plano do operador da folha: TIC-Ano-Operador-Numero; a importaÃ§Ã£o Excel fica sÃ³ com o ano.
        Assert.Equal(($"TIC-2026-{op.Id}-001", op.Id, EstadoPlano.EmVigor, 2026, (int?)null), (plano.Codigo, plano.OperadorId, plano.Estado, lote.AnoPlano, lote.PlanoOperacaoId));
        Assert.Equal(4, await db.Circulacoes.CountAsync(c => c.PlanoOperacaoId == plano.Id));

        db.ChangeTracker.Clear();
        var a = await db.Circulacoes.Include(c => c.Horarios).ThenInclude(h => h.Percurso).ThenInclude(p => p.Paragem)
            .Include(c => c.Dias).Include(c => c.Operador).Include(c => c.Origem)
            .SingleAsync(c => c.ViagemId == "008-01");
        Assert.Equal((lote.Id, "111", "201", new TimeOnly(12, 0), new TimeOnly(12, 15), 14, "AUT. 1/2026"),
            (a.ImportacaoId, a.Operador!.Nif, a.Origem!.Codigo, a.Chegada!.Value, a.Partida!.Value, a.TempoEmbarqueMinutos, a.Autorizacao));
        // O percurso guarda-se a partir da paragem do TIC.
        Assert.Equal(["100", "1"], Assert.Single(a.Horarios).Percurso.OrderBy(p => p.Sequencia).Select(p => p.Paragem!.Codigo));
        Assert.Equal(2, a.Dias.Count);
        Assert.Equal((OrigemHorario.Excel, "H1", new TimeOnly(12, 0)), (a.Horarios[0].Origem, a.Horarios[0].Codigo, a.Horarios[0].Chegada!.Value));

        // Horas mudadas à mão num dia: a importação seguinte mantém-nas.
        db.ChangeTracker.Clear();
        var geracao = new GeracaoPlanoService(db, planos, new SemRegisto());
        Assert.Equal(1, await geracao.DefinirHorarioAsync(await db.Circulacoes.SingleAsync(c => c.ViagemId == "008-01"),
            new(2026, 10, 3), new(2026, 10, 3), new(12, 30), new(12, 45)));

        // Revisão do ficheiro sem a 008-02: as restantes são atualizadas (sem duplicar dias) e a ausente sai do lote.
        db.ChangeTracker.Clear(); // como num pedido novo: sem as entidades lidas nas verificações acima
        lote = await db.Importacoes.SingleAsync();
        var revisao = ExcelPlaneamento.Ler(Ficheiro("plano_rev2.xlsx", comSegunda: false));
        var previsto2 = await servico.PreverAsync(lote, revisao, ModoPlano.Substituir);
        Assert.Equal((0, 0, 0, 3, 1), (previsto2.OperadoresNovos, previsto2.ParagensNovas, previsto2.Novas, previsto2.Atualizar, previsto2.Ausentes));
        // Reaplicação: fica no plano da importação (o destino pedido é ignorado).
        var r2 = await servico.AplicarAsync(lote, revisao, removerAusentes: true, ModoPlano.Substituir);
        Assert.Equal(1, await db.PlanosOperacao.CountAsync());
        Assert.Equal((0, 3, 1, 6), (r2.CirculacoesNovas, r2.CirculacoesAtualizadas, r2.Removidas, r2.Dias));
        db.ChangeTracker.Clear();
        Assert.Equal(3, await db.Circulacoes.CountAsync(c => c.ImportacaoId == lote.Id));
        Assert.Equal(6, await db.CirculacaoDias.CountAsync());
        Assert.False(await db.Circulacoes.AnyAsync(c => c.ViagemId == "008-02"));
        Assert.Equal([(new DateOnly(2026, 10, 1), new TimeOnly(12, 0), 2), (new DateOnly(2026, 10, 3), new TimeOnly(12, 30), 2)],
            (await db.CirculacaoDias.Where(d => d.Circulacao!.ViagemId == "008-01").OrderBy(d => d.Data)
                .Select(d => new { d.Data, d.Horario!.Chegada, N = d.Horario.Percurso.Count }).ToListAsync()).Select(d => (d.Data, d.Chegada!.Value, d.N)));

        // Plano no caixote de lixo: as circulações deixam de estar visíveis (a manual, sem plano, mantém-se); restaurar repõe-nas.
        plano = await db.PlanosOperacao.SingleAsync();
        await planos.MoverParaLixoAsync(plano);
        db.ChangeTracker.Clear();
        Assert.Equal("MANUAL", (await db.Circulacoes.SingleAsync()).ViagemId);
        Assert.Empty(await db.CirculacaoDias.ToListAsync());
        Assert.Equal(3, await planos.ContarCirculacoesAsync(plano.Id));
        plano = await db.PlanosOperacao.SingleAsync();
        Assert.Equal(EstadoPlano.EmVigor, await planos.RestaurarAsync(plano));
        db.ChangeTracker.Clear();
        Assert.Equal(4, await db.Circulacoes.CountAsync());

        // Eliminar o lote apaga só as suas circulações.
        lote = await db.Importacoes.SingleAsync();
        var eliminadas = await importacoes.EliminarAsync(lote);
        Assert.Equal(3, eliminadas);
        db.ChangeTracker.Clear();
        Assert.Equal("MANUAL", (await db.Circulacoes.SingleAsync()).ViagemId);
        Assert.Empty(await db.Importacoes.ToListAsync());
        Assert.Empty(await db.CirculacaoDias.ToListAsync());
        Assert.Equal(3, await db.Paragens.CountAsync());

        // Apagar definitivamente só a partir do lixo; depois o plano desaparece.
        plano = await db.PlanosOperacao.SingleAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => planos.EliminarDefinitivamenteAsync(plano));
        await planos.MoverParaLixoAsync(plano);
        await planos.EliminarDefinitivamenteAsync(plano);
        db.ChangeTracker.Clear();
        Assert.Empty(await db.PlanosOperacao.ToListAsync());
        Assert.Equal("MANUAL", (await db.Circulacoes.SingleAsync()).ViagemId);
    }

    [Theory]
    [InlineData("12:00", null, "12:00", "12:14", HoraCalculada.Partida)]
    [InlineData(null, "18:00", "17:46", "18:00", HoraCalculada.Chegada)]
    [InlineData("12:00", "12:05", "12:00", "12:05", HoraCalculada.Nenhuma)]
    [InlineData("23:55", null, "23:55", "00:09", HoraCalculada.Partida)]
    [InlineData(null, "00:05", "23:51", "00:05", HoraCalculada.Chegada)]
    public void PreencheAHoraEmFaltaSemMudarAOcupacao(string? chegada, string? partida, string c, string p, HoraCalculada calculada)
    {
        static TimeOnly? H(string? h) => h is null ? null : TimeOnly.Parse(h);
        var r = HorarioRegras.Preencher(H(chegada), H(partida), 14);
        Assert.Equal((H(c), H(p), calculada), r);
        // Mesma permanência, no mesmo dia, e continua a iniciar/terminar no TIC como com a hora em falta.
        DateOnly dia = new(2026, 10, 1);
        Assert.Equal(OcupacaoTerminal.Permanencia(dia, H(chegada), H(partida), 14), OcupacaoTerminal.Permanencia(dia, r.Chegada, r.Partida, 99, r.Calculada));
    }

    [Fact]
    public void AoMudarAHoraRealACalculadaAcompanha()
    {
        var termina = new Horario { Chegada = new(12, 0), Partida = new(12, 14), Calculada = HoraCalculada.Partida };
        (TimeOnly?, TimeOnly?, HoraCalculada) T(int h, int m, int h2, int m2, HoraCalculada c) => (new(h, m), new(h2, m2), c);
        Assert.Equal(T(13, 0, 13, 14, HoraCalculada.Partida), HorarioRegras.Ajustar(termina, new(13, 0), new(12, 14)));
        Assert.Equal(T(13, 0, 13, 14, HoraCalculada.Partida), HorarioRegras.Ajustar(termina, new(13, 0), null));
        Assert.Equal(T(12, 0, 12, 20, HoraCalculada.Partida), HorarioRegras.Ajustar(termina, new(12, 0), new(12, 20)));
        Assert.Equal((null, new TimeOnly(15, 0), HoraCalculada.Nenhuma), HorarioRegras.Ajustar(termina, null, new(15, 0)));
        var inicia = new Horario { Chegada = new(23, 51), Partida = new(0, 5), Calculada = HoraCalculada.Chegada };
        Assert.Equal(T(0, 16, 0, 30, HoraCalculada.Chegada), HorarioRegras.Ajustar(inicia, new(23, 51), new(0, 30)));
        var passa = new Horario { Chegada = new(12, 0), Partida = new(12, 14) };
        Assert.Equal((new TimeOnly(13, 0), null, HoraCalculada.Nenhuma), HorarioRegras.Ajustar(passa, new(13, 0), null));
    }

    [Fact]
    public async Task ImportaComAsDuasHorasPreenchidas()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var lote = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v1" };
        db.Importacoes.Add(lote);
        await db.SaveChangesAsync();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, new GeracaoPlanoService(db, planos, new SemRegisto()));
        var dados = ExcelPlaneamento.Ler(Ficheiro("horas.xlsx"));
        async Task<string> Horas()
        {
            db.ChangeTracker.Clear();
            Assert.Equal(0, await db.Circulacoes.CountAsync(c => c.Chegada == null || c.Partida == null));
            return string.Join("|", (await db.Horarios.OrderBy(h => h.Circulacao!.ViagemId).Select(h => new { h.Circulacao!.ViagemId, h.Chegada, h.Partida, h.Calculada, h.Circulacao.TempoEmbarqueMinutos }).ToListAsync())
                .Select(h => $"{h.ViagemId} {h.Chegada:HH:mm}-{h.Partida:HH:mm} {h.Calculada} {h.TempoEmbarqueMinutos}"));
        }

        var previsto = await servico.PreverAsync(lote, dados, ModoPlano.ImportarNoSelecionado);
        Assert.Equal((14, 1, 2), (previsto.TempoEmbarque, previsto.Terminam, previsto.Iniciam));
        await servico.AplicarAsync(lote, dados, false, ModoPlano.ImportarNoSelecionado);
        Assert.Equal("008-01 12:00-12:15 Nenhuma 14|008-02 06:00-06:14 Partida 14|X1/9003 17:46-18:00 Chegada 14|X1/9004 20:46-21:00 Chegada 14", await Horas());

        // As viagens que terminam no TIC não contam como partidas, nem as que iniciam como chegadas.
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var resumo = await new OcupacaoTerminal(db, config).DoPeriodoAsync(new(2026, 1, 1), new(2026, 12, 31));
        var dias = await db.CirculacaoDias.GroupBy(d => d.Horario!.Calculada).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N);
        Assert.Equal((dias.GetValueOrDefault(HoraCalculada.Chegada), dias.GetValueOrDefault(HoraCalculada.Partida), dias.GetValueOrDefault(HoraCalculada.Nenhuma)),
            (resumo.Origem, resumo.Destino, resumo.Passagem));

        // Outro tempo no backoffice: voltar a importar (tudo ou só os horários) corrige as horas, sem duplicar horários.
        foreach (var (minutos, partes, esperado) in new[]
        {
            (20, PartesPlano.Todas, "008-01 12:00-12:15 Nenhuma 14|008-02 06:00-06:20 Partida 20|X1/9003 17:40-18:00 Chegada 20|X1/9004 20:40-21:00 Chegada 20"),
            (10, PartesPlano.Horarios, "008-01 12:00-12:15 Nenhuma 14|008-02 06:00-06:10 Partida 10|X1/9003 17:50-18:00 Chegada 10|X1/9004 20:50-21:00 Chegada 10")
        })
        {
            db.ChangeTracker.Clear();
            var linha = await db.ConfiguracoesTerminal.SingleOrDefaultAsync() ?? db.ConfiguracoesTerminal.Add(new ConfiguracaoTerminal()).Entity;
            linha.TempoEmbarqueMinutos = minutos;
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            await servico.AplicarAsync(await db.Importacoes.SingleAsync(), dados, false, ModoPlano.ImportarNoSelecionado, partes);
            Assert.Equal(esperado, await Horas());
        }
    }

    [Fact]
    public async Task PlanosSaoPorOperadorOuGrupo()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var grupo = new Operador { Nif = "G", Designacao = "Grupo", EGrupo = true, OwnerId = "admin" };
        var membro = new Operador { Nif = "A", Designacao = "Membro", Grupo = grupo, OwnerId = "admin" };
        var sozinho = new Operador { Nif = "B", Designacao = "Sozinho", OwnerId = "admin" };
        db.Operadores.AddRange(grupo, membro, sozinho);
        await db.SaveChangesAsync();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var substituir = new DestinoPlano(ModoPlano.Substituir, 2026, null);

        // O membro do grupo usa o plano do grupo; o operador sem grupo tem o seu.
        var g1 = await planos.ResolverAsync(substituir, PlanoOperacao.Titular(membro), "teste");
        var b1 = await planos.ResolverAsync(substituir, PlanoOperacao.Titular(sozinho), "teste");
        Assert.Equal(($"TIC-2026-{grupo.Id}-001", $"TIC-2026-{sozinho.Id}-001"), (g1.Codigo, b1.Codigo));

        // Substituir o plano do grupo não mexe no plano do outro operador.
        var g2 = await planos.ResolverAsync(substituir, grupo.Id, "teste");
        Assert.Equal(($"TIC-2026-{grupo.Id}-002", EstadoPlano.Substituido, EstadoPlano.EmVigor), (g2.Codigo, g1.Estado, b1.Estado));

        // Importar sem plano escolhido vai para o plano em vigor do titular.
        Assert.Equal(g2.Id, (await planos.ResolverAsync(new DestinoPlano(ModoPlano.ImportarNoSelecionado, 2026, null), grupo.Id, "teste")).Id);
        // Um plano de outro operador não pode ser escolhido.
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            planos.ResolverAsync(new DestinoPlano(ModoPlano.ImportarNoSelecionado, 2026, b1.Id), grupo.Id, "teste"));
        Assert.Equal(2, (await planos.EmVigorAsync(2026)).Count);
    }

    /// <summary>As datas determinam os planos: folha com dias em 2026 e 2027 cria os dois planos.</summary>
    [Fact]
    public async Task ExcelComDiasEmDoisAnosCriaUmPlanoPorAno()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var lote = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v1" };
        db.Importacoes.Add(lote);
        await db.SaveChangesAsync();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, new GeracaoPlanoService(db, planos, new SemRegisto()));
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano.xlsx"));
        dados.Circulacoes.Single(c => c.ViagemId == "008-01").Dias.Add(new DateOnly(2027, 1, 2));
        dados.Fim = new DateOnly(2027, 1, 2);

        Assert.Equal(5, (await servico.PreverAsync(lote, dados, ModoPlano.ImportarNoSelecionado)).Novas);
        var r = await servico.AplicarAsync(lote, dados, true, ModoPlano.ImportarNoSelecionado);
        Assert.Equal((5, 0, 8), (r.CirculacoesNovas, r.CirculacoesAtualizadas, r.Dias));
        Assert.Equal("2026–2027", lote.AnosPlano);
        db.ChangeTracker.Clear();
        Assert.Equal([2026, 2027], await db.PlanosOperacao.Select(p => p.Ano).OrderBy(a => a).ToListAsync());
        var c2027 = await db.Circulacoes.Include(c => c.Dias).SingleAsync(c => c.PlanoOperacao!.Ano == 2027);
        Assert.Equal(("008-01", new DateOnly(2027, 1, 2)), (c2027.ViagemId, Assert.Single(c2027.Dias).Data));
        Assert.False(await db.CirculacaoDias.AnyAsync(d => d.Data.Year != d.Circulacao!.PlanoOperacao!.Ano));

        // Voltar a aplicar atualiza as mesmas; sem o dia de 2027 e só com 2026 na folha, a de 2027 não é tocada.
        db.ChangeTracker.Clear();
        lote = await db.Importacoes.SingleAsync();
        r = await servico.AplicarAsync(lote, dados, true, ModoPlano.ImportarNoSelecionado);
        Assert.Equal((0, 5, 0), (r.CirculacoesNovas, r.CirculacoesAtualizadas, r.Removidas));
        db.ChangeTracker.Clear();
        lote = await db.Importacoes.SingleAsync();
        r = await servico.AplicarAsync(lote, ExcelPlaneamento.Ler(Ficheiro("plano2026.xlsx")), true, ModoPlano.ImportarNoSelecionado);
        Assert.Equal((0, 4, 0), (r.CirculacoesNovas, r.CirculacoesAtualizadas, r.Removidas));
        Assert.Equal(2, await db.PlanosOperacao.CountAsync());
    }

    /// <summary>Marcar dias no calendário associa a circulação ao plano do ano, criado se não existir.</summary>
    [Fact]
    public async Task CalendarioAssociaECriaOPlanoDoAno()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var op = new Operador { Nif = "B", Designacao = "Operador", OwnerId = "admin" };
        var nova = new Circulacao { ViagemId = "V1", OwnerId = "admin", Operador = op, IdTic = "8001", Partida = new TimeOnly(8, 0),
            Horarios = [new() { Codigo = "H1", Partida = new TimeOnly(8, 0) }] };
        // Antiga sem plano, com dias nos dois anos.
        var antiga = new Circulacao { ViagemId = "V2", OwnerId = "admin", Operador = op,
            Horarios = [new() { Codigo = "H1", Partida = new TimeOnly(9, 0) }] };
        antiga.Dias = [new() { Data = new(2026, 12, 30), Horario = antiga.Horarios[0] }, new() { Data = new(2027, 1, 5), Horario = antiga.Horarios[0] }];
        db.Circulacoes.AddRange(nova, antiga);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var geracao = new GeracaoPlanoService(db, planos, new SemRegisto());
        async Task<List<(int? Ano, string Dias)>> Estado(string viagem) =>
            (await db.Circulacoes.AsNoTracking().Include(c => c.Dias).Include(c => c.PlanoOperacao).Where(c => c.ViagemId == viagem).ToListAsync())
            .Select(c => (c.PlanoOperacao?.Ano, string.Join(",", c.Dias.Select(d => d.Data).Order().Select(d => d.ToString("yyyyMMdd"))))).OrderBy(x => x.Ano).ToList();

        // Dias em dois anos: os dois planos são criados e a circulação fica em ambos.
        nova = await db.Circulacoes.Include(c => c.Horarios).ThenInclude(h => h.Percurso).SingleAsync(c => c.ViagemId == "V1");
        await geracao.MarcarDiasAsync(nova, [new(2026, 12, 31), new(2027, 1, 1)], nova.Horarios[0]);
        Assert.Equal([(2026, "20261231"), (2027, "20270101")], await Estado("V1"));
        Assert.All(await db.Circulacoes.Where(c => c.ViagemId == "V1").ToListAsync(), c => Assert.Equal("8001", c.IdTic));
        // Repetir não duplica; desmarcar chega a todos os anos.
        await geracao.MarcarDiasAsync(nova, [new(2027, 1, 1), new(2027, 1, 2)], nova.Horarios[0]);
        Assert.Equal([(2026, "20261231"), (2027, "20270101,20270102")], await Estado("V1"));
        await geracao.DesmarcarDiasAsync(nova, [new(2026, 12, 31), new(2027, 1, 1)]);
        Assert.Equal([(2026, ""), (2027, "20270102")], await Estado("V1"));

        // A antiga: marcar em 2026 leva os dias de 2026 para o plano e deixa os de 2027 como estavam.
        db.ChangeTracker.Clear();
        antiga = await db.Circulacoes.Include(c => c.Horarios).ThenInclude(h => h.Percurso).SingleAsync(c => c.ViagemId == "V2");
        await geracao.MarcarDiasAsync(antiga, [new(2026, 12, 31)], antiga.Horarios[0]);
        Assert.Equal([(null, "20270105"), (2026, "20261230,20261231")], await Estado("V2"));
        Assert.Equal(2, await db.PlanosOperacao.CountAsync());
    }

    [Fact]
    public async Task SubstituirIncrementaONumeroDoPlano()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        await db.SaveChangesAsync();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, new GeracaoPlanoService(db, planos, new SemRegisto()));
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano.xlsx"));

        var lote1 = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v1" };
        var lote2 = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v2" };
        db.Importacoes.AddRange(lote1, lote2);
        await db.SaveChangesAsync();
        await servico.AplicarAsync(lote1, dados, false, ModoPlano.Substituir);
        await servico.AplicarAsync(lote2, dados, false, ModoPlano.Substituir);
        db.ChangeTracker.Clear();

        var lista = await db.PlanosOperacao.OrderBy(p => p.Numero).ToListAsync();
        var op = (await db.Operadores.SingleAsync(o => o.Nif == "111")).Id;
        // O plano substituído vai para o caixote de lixo, de onde pode ser reposto.
        Assert.Equal([($"TIC-2026-{op}-001", EstadoPlano.Lixo), ($"TIC-2026-{op}-002", EstadoPlano.EmVigor)], lista.Select(p => (p.Codigo, p.Estado)));
        Assert.Equal(EstadoPlano.Substituido, lista[0].EstadoAntesLixo);
        Assert.Equal(lista[0].Id, lista[1].AnteriorId);
        // Só as circulações do plano em vigor são visíveis; as do plano substituído continuam guardadas.
        Assert.Equal(4, await db.Circulacoes.CountAsync());
        Assert.All(await db.Circulacoes.ToListAsync(), c => Assert.Equal(lista[1].Id, c.PlanoOperacaoId));
        Assert.Equal(8, await db.Circulacoes.IgnoreQueryFilters().CountAsync());

        // Importar para o plano selecionado (o em vigor) atualiza as mesmas circulações, sem criar plano.
        var lote3 = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v3" };
        db.Importacoes.Add(lote3);
        await db.SaveChangesAsync();
        var r = await servico.AplicarAsync(lote3, dados, false, ModoPlano.ImportarNoSelecionado);
        Assert.Equal((0, 4), (r.CirculacoesNovas, r.CirculacoesAtualizadas));
        Assert.Equal(2, await db.PlanosOperacao.CountAsync());
    }

    /// <summary>
    /// Substituição do plano em vigor por um ficheiro novo: relatório de alterações antes de aplicar (e guardado ao aplicar),
    /// plano substituído no caixote de lixo, declarações e o resto do que é gerido na aplicação mantidos, e reposição.
    /// </summary>
    [Fact]
    public async Task TrocaDeOperadorSoDentroDoMesmoGrupo()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var grupo = new Operador { Nif = "G", Designacao = "Grupo", EGrupo = true, OwnerId = "admin" };
        db.Operadores.AddRange(new Operador { Nif = "111", Designacao = "Um", Grupo = grupo, OwnerId = "admin" },
            new Operador { Nif = "222", Designacao = "Dois", Grupo = grupo, OwnerId = "admin" }, new Operador { Nif = "333", Designacao = "Fora", OwnerId = "admin" });
        db.Declaracoes.Add(new Declaracao { Ano = 2026, Numero = 50, Versao = 3 });
        var (lote1, lote2) = (new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v1" }, new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v2" });
        db.Importacoes.AddRange(lote1, lote2);
        await db.SaveChangesAsync();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, new GeracaoPlanoService(db, planos, new SemRegisto()));
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano.xlsx"));
        var daApp = new OpcoesExcel(CriarOperadores: false, DeclaracoesDaApp: true);
        await servico.AplicarAsync(lote1, dados, false, ModoPlano.Substituir, opcoes: daApp);
        db.ChangeTracker.Clear();
        var antes = await db.Circulacoes.AsNoTracking().SingleAsync(c => c.ViagemId == "008-01");
        lote2 = await db.Importacoes.SingleAsync(i => i.Nome == "v2");

        // A 008-01 vem noutro operador do grupo e a 008-02 num operador de fora do grupo.
        ExcelCirculacao Com(ExcelCirculacao a, string nif)
        {
            var b = new ExcelCirculacao
            {
                Linha = a.Linha, Nif = nif, Codigo = a.Codigo, ViagemId = a.ViagemId, LinhaId = a.LinhaId, DesignacaoLinha = a.DesignacaoLinha, Ambito = a.Ambito,
                Autorizacao = a.Autorizacao, AutorizacaoValidade = a.AutorizacaoValidade, DeclaracaoCapacidade = a.DeclaracaoCapacidade, IdDcp = a.IdDcp, IdTic = a.IdTic,
                OrigemCodigo = a.OrigemCodigo, DestinoCodigo = a.DestinoCodigo, Chegada = a.Chegada, Partida = a.Partida, TempoEmbarqueMinutos = a.TempoEmbarqueMinutos
            };
            b.Percurso.AddRange(a.Percurso);
            foreach (var d in a.Dias) b.Dias.Add(d);
            return b;
        }
        foreach (var (viagem, nif) in new[] { ("008-01", "222"), ("008-02", "333") })
        {
            var i = dados.Circulacoes.FindIndex(c => c.ViagemId == viagem);
            dados.Circulacoes[i] = Com(dados.Circulacoes[i], nif);
        }

        // Sem importar circulações, o operador mantém-se e o relatório avisa.
        var parcial = await servico.RelatorioAsync(lote2, dados, ModoPlano.ImportarNoSelecionado, PartesPlano.Horarios, daApp);
        var semTroca = parcial.Linhas.Single(l => l.LinhaFicheiro != null && l.ViagemId == "008-01");
        Assert.Equal((EstadoAlteracao.Igual, "Um"), (semTroca.Estado, semTroca.Operador));
        Assert.Contains(semTroca.Notas, n => n.Contains("mantém-se Um"));

        var relatorio = await servico.RelatorioAsync(lote2, dados, ModoPlano.ImportarNoSelecionado, opcoes: daApp);
        var troca = relatorio.Linhas.Single(l => l.ViagemId == "008-01");
        Assert.Equal((EstadoAlteracao.Alterada, "operador: Um → Dois"), (troca.Estado, Assert.Single(troca.Dados)));
        Assert.Contains("não é do mesmo grupo", Assert.Single(relatorio.Linhas.Single(l => l.Estado == EstadoAlteracao.Conflito).Notas));

        var r = await servico.AplicarAsync(lote2, dados, false, ModoPlano.ImportarNoSelecionado, opcoes: daApp with { Assinatura = relatorio.Assinatura });
        Assert.Equal((0, 3, 1), (r.CirculacoesNovas, r.CirculacoesAtualizadas, r.Ignoradas));
        db.ChangeTracker.Clear();
        // É a mesma circulação, no mesmo plano e com a mesma declaração; só muda o operador.
        var depois = await db.Circulacoes.Include(c => c.Operador).Include(c => c.Dias).SingleAsync(c => c.ViagemId == "008-01");
        Assert.Equal((antes.Id, antes.PlanoOperacaoId, antes.DeclaracaoId, "222", 2), (depois.Id, depois.PlanoOperacaoId, depois.DeclaracaoId, depois.Operador!.Nif, depois.Dias.Count));
        Assert.Equal("111", await db.Circulacoes.Where(c => c.ViagemId == "008-02").Select(c => c.Operador!.Nif).SingleAsync());
    }

    [Fact]
    public async Task SubstituicaoComRelatorioLixoEReposicao()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        await db.SaveChangesAsync();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, new GeracaoPlanoService(db, planos, new SemRegisto()));
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano.xlsx"));
        var daApp = new OpcoesExcel(CriarOperadores: false, DeclaracoesDaApp: true);

        // A folha só se associa a operadores que já existem: sem o operador, nada é importado.
        var lote1 = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v1", Sha256 = "a" };
        db.Importacoes.Add(lote1);
        await db.SaveChangesAsync();
        Assert.Equal(("111", "OP1"), Assert.Single(await servico.OperadoresDesconhecidosAsync("admin", dados)));
        var semOperador = await servico.PreverAsync(lote1, dados, ModoPlano.Substituir, opcoes: daApp);
        Assert.Equal((0, 0, 4), (semOperador.OperadoresNovos, semOperador.Novas, semOperador.EmConflito));
        // O NIF compara-se sem espaços nem o prefixo do país.
        Assert.Equal("503508225", ExcelImportService.NormalizarNif("PT 503 508 225"));
        db.Operadores.Add(new Operador { OwnerId = "admin", Nif = " 111 ", Designacao = "Operador Um" });
        db.Declaracoes.Add(new Declaracao { Ano = 2026, Numero = 50, Versao = 3 });
        await db.SaveChangesAsync();
        Assert.Empty(await servico.OperadoresDesconhecidosAsync("admin", dados));

        // Plano inicial: tudo novo; a declaração 50 já existe e as circulações ficam associadas, sem lhe mexer na versão.
        var inicial = await servico.RelatorioAsync(lote1, dados, ModoPlano.Substituir, opcoes: daApp);
        Assert.Equal((4, 0, 0), (inicial.Conta(EstadoAlteracao.Nova), inicial.Conta(EstadoAlteracao.Removida), inicial.Conta(EstadoAlteracao.Alterada)));
        var r1 = await servico.AplicarAsync(lote1, dados, false, ModoPlano.Substituir, opcoes: daApp with { Assinatura = inicial.Assinatura });
        Assert.Equal((0, 4, 0), (r1.OperadoresNovos, r1.CirculacoesNovas, r1.Ignoradas));
        db.ChangeTracker.Clear();
        var declaracao = await db.Declaracoes.SingleAsync();
        Assert.Equal((3, 1), (declaracao.Versao, await db.DeclaracaoVersoes.CountAsync() + 1));
        Assert.Equal(["008-01", "008-02"], await db.Circulacoes.Where(c => c.DeclaracaoId == declaracao.Id).Select(c => c.ViagemId).OrderBy(v => v).ToListAsync());
        Assert.All(await db.Circulacoes.Where(c => c.DeclaracaoId != null).ToListAsync(), c => Assert.Equal("2026.50.03", c.IdDcp));

        // O que se gere na aplicação: categoria, um pedido pendente, uma viatura planeada; e um dia a menos na 008-01.
        var antiga = await db.Circulacoes.SingleAsync(c => c.ViagemId == "008-01");
        var x1 = await db.Circulacoes.SingleAsync(c => c.ViagemId == "X1/9003");
        antiga.Categoria = AppTIC.Web.Models.Terminal.ZonaCais.Lisboa;
        db.PedidosAlteracao.Add(new PedidoAlteracao { Tipo = TipoPedido.Alteracao, OperadorId = x1.OperadorId, CirculacaoId = x1.Id, Descricao = "mudar", PedidoPorId = "admin" });
        db.PlanoViaturas.Add(new PlanoViatura { Data = new(2026, 10, 1), CirculacaoId = antiga.Id, Matricula = "AA00AA" });
        await db.SaveChangesAsync();
        await db.CirculacaoDias.Where(d => d.CirculacaoId == antiga.Id && d.Data == new DateOnly(2026, 10, 3)).ExecuteDeleteAsync();
        db.ChangeTracker.Clear();

        // Revisão do ficheiro, sem a 008-02: o relatório mostra o que muda, só dentro do período coincidente.
        var revisao = ExcelPlaneamento.Ler(Ficheiro("plano_rev2.xlsx", comSegunda: false));
        var lote2 = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v2", NomeFicheiro = "plano_rev2.xlsx", Sha256 = "b" };
        db.Importacoes.Add(lote2);
        await db.SaveChangesAsync();
        var relatorio = await servico.RelatorioAsync(lote2, revisao, ModoPlano.Substituir, opcoes: daApp);
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 3)), (relatorio.De!.Value, relatorio.Ate!.Value));
        Assert.Equal((0, 1, 1, 2, 0), (relatorio.Conta(EstadoAlteracao.Nova), relatorio.Conta(EstadoAlteracao.Removida), relatorio.Conta(EstadoAlteracao.Alterada),
            relatorio.Conta(EstadoAlteracao.Igual), relatorio.Conta(EstadoAlteracao.Conflito)));
        var removida = relatorio.Linhas.Single(l => l.Estado == EstadoAlteracao.Removida);
        Assert.Equal(("008-02", "chega 06:00 (termina no TIC)", 1), (removida.ViagemId, removida.HorarioAntes, removida.DiasAntes));
        var alterada = relatorio.Linhas.Single(l => l.Estado == EstadoAlteracao.Alterada);
        Assert.Equal(("008-01", "calendário", "03/10", 1, 2, "2026.50.03"),
            (alterada.ViagemId, alterada.Diferencas, RelatorioAlteracoes.DescreverDias(alterada.DiasNovos), alterada.DiasAntes, alterada.DiasDepois, alterada.Dcp));
        Assert.Equal(("12:00–12:15", "12:00–12:15", "100>1", "100>1"), (alterada.HorarioAntes, alterada.HorarioDepois, alterada.PercursoAntes, alterada.PercursoDepois));
        Assert.Contains(relatorio.Linhas, l => l.ViagemId == "X1/9003" && l.Notas.Any(n => n.Contains("1 pedido(s) pendente(s)")));

        // Só horários: as circulações que não estão no plano não são criadas, por isso não contam como novas.
        await db.Circulacoes.IgnoreQueryFilters().Where(c => c.ViagemId == "X1/9004").ExecuteUpdateAsync(s => s.SetProperty(c => c.ViagemId, "OUTRA"));
        var parcial = await servico.RelatorioAsync(lote2, revisao, ModoPlano.ImportarNoSelecionado, PartesPlano.Horarios, daApp);
        Assert.Equal((0, 1), (parcial.Conta(EstadoAlteracao.Nova), parcial.Conta(EstadoAlteracao.Conflito)));
        await db.Circulacoes.IgnoreQueryFilters().Where(c => c.ViagemId == "OUTRA").ExecuteUpdateAsync(s => s.SetProperty(c => c.ViagemId, "X1/9004"));

        // Se os dados mudarem depois de o relatório ser visto, a aplicação é recusada e nada muda.
        await Assert.ThrowsAsync<InvalidDataException>(() => servico.AplicarAsync(lote2, revisao, false, ModoPlano.Substituir, opcoes: daApp with { Assinatura = "outra" }));
        db.ChangeTracker.Clear();
        Assert.Equal(1, await db.PlanosOperacao.CountAsync());
        lote2 = await db.Importacoes.SingleAsync(i => i.Nome == "v2");

        var r2 = await servico.AplicarAsync(lote2, revisao, false, ModoPlano.Substituir, opcoes: daApp with { Assinatura = relatorio.Assinatura });
        db.ChangeTracker.Clear();
        var lista = await db.PlanosOperacao.OrderBy(p => p.Numero).ToListAsync();
        Assert.Equal([EstadoPlano.Lixo, EstadoPlano.EmVigor], lista.Select(p => p.Estado));
        Assert.Equal([lista[0].Codigo], r2.PlanosNoLixo);
        // O relatório ficou guardado, igual ao que foi visto.
        var guardado = await db.ImportacaoRelatorios.SingleAsync(g => g.Id == r2.RelatorioId);
        Assert.Equal((lote2.Id, "b", lista[0].Codigo, lista[1].Codigo, 0, 1, 1, 2), (guardado.ImportacaoId!.Value, guardado.Sha256, guardado.PlanosAntes, guardado.PlanosDepois,
            guardado.Novas, guardado.Removidas, guardado.Alteradas, guardado.Iguais));
        Assert.Equal(relatorio.Assinatura, RelatorioAlteracoes.Descomprimir(guardado.Conteudo).Assinatura);
        Assert.Equal(2, await db.ImportacaoRelatorios.CountAsync());

        // A circulação nova herda a declaração (sem nova versão), a categoria, o pedido pendente e a viatura planeada.
        var nova = await db.Circulacoes.Include(c => c.Dias).SingleAsync(c => c.ViagemId == "008-01");
        Assert.Equal((lista[1].Id, declaracao.Id, "2026.50.03", AppTIC.Web.Models.Terminal.ZonaCais.Lisboa, 2),
            (nova.PlanoOperacaoId!.Value, nova.DeclaracaoId!.Value, nova.IdDcp, nova.Categoria!.Value, nova.Dias.Count));
        Assert.NotEqual(antiga.Id, nova.Id);
        Assert.Equal(3, (await db.Declaracoes.SingleAsync()).Versao);
        Assert.Equal(nova.Id, (await db.PlanoViaturas.SingleAsync()).CirculacaoId);
        var novoX1 = await db.Circulacoes.SingleAsync(c => c.ViagemId == "X1/9003");
        Assert.Equal(novoX1.Id, (await db.PedidosAlteracao.SingleAsync()).CirculacaoId);
        Assert.Equal(3, await db.Circulacoes.CountAsync());
        Assert.Equal(7, await db.Circulacoes.IgnoreQueryFilters().CountAsync());

        // Repor o plano substituído: troca com o que está em vigor, e o que estava associado volta com ele.
        var (trocado, transferidos) = await planos.ReporEmVigorAsync(await db.PlanosOperacao.SingleAsync(p => p.Id == lista[0].Id));
        db.ChangeTracker.Clear();
        Assert.Equal((lista[1].Id, 1, 1), (trocado!.Id, transferidos.Pedidos, transferidos.Viaturas));
        Assert.Equal([EstadoPlano.EmVigor, EstadoPlano.Lixo], (await db.PlanosOperacao.OrderBy(p => p.Numero).ToListAsync()).Select(p => p.Estado));
        Assert.Equal(["008-01", "008-02", "X1/9003", "X1/9004"], await db.Circulacoes.Select(c => c.ViagemId).OrderBy(v => v).ToListAsync());
        Assert.Equal(antiga.Id, (await db.PlanoViaturas.SingleAsync()).CirculacaoId);
        Assert.Equal(x1.Id, (await db.PedidosAlteracao.SingleAsync()).CirculacaoId);
        // E pode voltar a trocar.
        await planos.ReporEmVigorAsync(await db.PlanosOperacao.SingleAsync(p => p.Id == lista[1].Id));
        db.ChangeTracker.Clear();
        Assert.Equal(3, await db.Circulacoes.CountAsync());
        Assert.Equal(nova.Id, (await db.PlanoViaturas.SingleAsync()).CirculacaoId);
    }

    /// <summary>A declaração vale para vários anos: o plano do ano seguinte herda a do mesmo serviço.</summary>
    [Fact]
    public async Task PlanoDoAnoSeguinteHerdaADeclaracao()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        db.Operadores.Add(new Operador { OwnerId = "admin", Nif = "111", Designacao = "Operador Um" });
        db.Declaracoes.Add(new Declaracao { Ano = 2026, Numero = 50, Versao = 3 });
        var lote = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "2026" };
        var lote2 = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "2027" };
        db.Importacoes.AddRange(lote, lote2);
        await db.SaveChangesAsync();
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, new GeracaoPlanoService(db, planos, new SemRegisto()));
        var daApp = new OpcoesExcel(CriarOperadores: false, DeclaracoesDaApp: true);
        await servico.AplicarAsync(lote, ExcelPlaneamento.Ler(Ficheiro("plano.xlsx")), false, ModoPlano.Substituir, opcoes: daApp);
        db.ChangeTracker.Clear();

        // O mesmo ficheiro um ano depois, sem declarações indicadas.
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano2027.xlsx"));
        for (var i = 0; i < dados.Circulacoes.Count; i++)
        {
            var c = dados.Circulacoes[i];
            var dias = c.Dias.Select(d => d.AddYears(1)).ToList();
            c.Dias.Clear();
            foreach (var d in dias) c.Dias.Add(d);
            typeof(ExcelCirculacao).GetProperty(nameof(ExcelCirculacao.IdDcp))!.SetValue(c, null);
        }
        (dados.Inicio, dados.Fim) = (dados.Inicio?.AddYears(1), dados.Fim?.AddYears(1));
        lote2 = await db.Importacoes.SingleAsync(i => i.Nome == "2027");
        var relatorio = await servico.RelatorioAsync(lote2, dados, ModoPlano.Substituir, opcoes: daApp);
        Assert.Equal("2026.50.03", relatorio.Linhas.Single(l => l.ViagemId == "008-01").Dcp);
        await servico.AplicarAsync(lote2, dados, false, ModoPlano.Substituir, opcoes: daApp with { Assinatura = relatorio.Assinatura });
        db.ChangeTracker.Clear();
        var declaracao = await db.Declaracoes.SingleAsync();
        Assert.Equal(3, declaracao.Versao);
        var de2027 = db.Circulacoes.Where(c => c.PlanoOperacao!.Ano == 2027);
        Assert.Equal(4, await de2027.CountAsync());
        Assert.Equal(["008-01", "008-02"], await de2027.Where(c => c.DeclaracaoId == declaracao.Id && c.IdDcp == "2026.50.03").Select(c => c.ViagemId).OrderBy(v => v).ToListAsync());

        // Um plano já importado sem declarações fica corrigido ao voltar a aplicar o ficheiro.
        var ids2027 = await de2027.Select(c => c.Id).ToListAsync();
        await db.Circulacoes.IgnoreQueryFilters().Where(c => ids2027.Contains(c.Id)).ExecuteUpdateAsync(s => s.SetProperty(c => c.DeclaracaoId, (int?)null).SetProperty(c => c.IdDcp, (string?)null));
        lote2 = await db.Importacoes.SingleAsync(i => i.Nome == "2027");
        await servico.AplicarAsync(lote2, dados, false, ModoPlano.ImportarNoSelecionado, opcoes: daApp);
        db.ChangeTracker.Clear();
        Assert.Equal(2, await de2027.CountAsync(c => c.DeclaracaoId == declaracao.Id));

        // Detalhe da declaração: cada serviço aparece uma vez, com os horários e períodos dos dois anos.
        var controlador = new AppTIC.Web.Controllers.DeclaracoesController(db, new Admin(), new SemRegisto(), new NumeracaoService(db, new Admin()));
        var vista = Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(await controlador.Details(declaracao.Id));
        var servicos = (List<AppTIC.Web.Models.ViewModels.DeclaracaoServico>)vista.ViewData["Circulacoes"]!;
        Assert.Equal(["008-01", "008-02"], servicos.Select(s => s.ViagemId).Order());
        Assert.All(servicos, s => Assert.Equal([2026, 2027], s.Horarios.Select(h => Assert.Single(h.Periodos).De.Year)));
        var indice = Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(await controlador.Index(2026));
        Assert.Equal(2, Assert.Single((List<AppTIC.Web.Models.ViewModels.DeclaracaoRow>)indice.Model!).NumCirculacoes);
    }

    /// <summary>
    /// Correções a um plano: apagar só algumas partes e voltar a importá-las de outro Excel, sem mexer nas circulações.
    /// </summary>
    [Fact]
    public async Task ApagaEImportaSoAlgumasPartes()
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var lote = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v1" };
        var correcao = new Importacao { OwnerId = "admin", Origem = ImportacaoOrigem.Excel, Nome = "v2" };
        db.Importacoes.AddRange(lote, correcao);
        await db.SaveChangesAsync();
        var (loteId, correcaoId) = (lote.Id, correcao.Id);
        var gtfsOpcoes = Options.Create(new GtfsOptions { StoragePath = _pasta, ParagensTicPorOmissao = ["100"] });
        var planos = new PlanoOperacaoService(db, new ImportacaoService(db, gtfsOpcoes, null!, new SemRegisto()), new Admin(), new SemRegisto());
        var geracao = new GeracaoPlanoService(db, planos, new SemRegisto());
        var servico = new ExcelImportService(db, gtfsOpcoes, new SemRegisto(), new NumeracaoService(db, new Admin()), planos, geracao);
        var original = Ficheiro("v1.xlsx");
        await servico.AplicarAsync(lote, ExcelPlaneamento.Ler(original), false, ModoPlano.ImportarNoSelecionado);
        var planoId = (await db.PlanosOperacao.SingleAsync()).Id;
        // Um calendário (regra) ligado a um horário do plano e o trip_id indicado à mão.
        var h0 = await db.Horarios.SingleAsync(h => h.Circulacao!.ViagemId == "008-01");
        h0.TripId = "T1";
        db.Calendarios.Add(new Calendario { OwnerId = "admin", Descricao = "Regra", DataInicio = new(2026, 1, 1), DataFim = new(2026, 12, 31), Horarios = [new() { HorarioId = h0.Id }] });
        await db.SaveChangesAsync();
        await geracao.AtualizarVigenteAsync([h0.CirculacaoId]);

        // Folha corrigida: 008-01 com outra designação, outras horas, percurso direto do TIC a Bragança e só dia 2.
        ExcelDados Corrigida()
        {
            var d = ExcelPlaneamento.Ler(original);
            var i = d.Circulacoes.FindIndex(c => c.ViagemId == "008-01");
            var a = d.Circulacoes[i];
            var nova = new ExcelCirculacao
            {
                Linha = a.Linha, Nif = a.Nif, Codigo = a.Codigo, ViagemId = a.ViagemId, DesignacaoLinha = "OUTRA", OrigemCodigo = a.OrigemCodigo, DestinoCodigo = a.DestinoCodigo,
                Chegada = new(13, 0), Partida = new(13, 10), Percurso = ["1", "100", "201"]
            };
            nova.Dias.Add(new(2026, 10, 2));
            d.Circulacoes[i] = nova;
            return d;
        }
        async Task<ExcelImportResultado> Importar(ExcelDados d, PartesPlano partes)
        {
            db.ChangeTracker.Clear();
            return await servico.AplicarAsync(await db.Importacoes.SingleAsync(i => i.Id == correcaoId), d, true, ModoPlano.Substituir, partes);
        }
        async Task<(string Horas, string Percurso, string Dias)> Estado()
        {
            db.ChangeTracker.Clear();
            var c = await db.Circulacoes.AsSplitQuery().Include(c => c.Dias).Include(c => c.Horarios).ThenInclude(h => h.Percurso).ThenInclude(p => p.Paragem).SingleAsync(c => c.ViagemId == "008-01");
            Assert.Equal((loteId, planoId, "Bragança/Lisboa"), (c.ImportacaoId, c.PlanoOperacaoId, c.DesignacaoLinha));
            Assert.All(c.Dias, d => Assert.Contains(c.Horarios, h => h.Id == d.HorarioId));
            return (string.Join("|", c.Horarios.OrderBy(h => h.Id).Select(h => $"{h.Codigo} {h.Chegada:HH:mm}-{h.Partida:HH:mm} {h.TripId}")),
                string.Join("|", c.Horarios.OrderBy(h => h.Id).Select(h => string.Join(",", h.Percurso.OrderBy(p => p.Sequencia).Select(p => p.Paragem!.Codigo)))),
                string.Join(",", c.Dias.OrderBy(d => d.Data).Select(d => d.Data.Day)));
        }
        async Task<PlanoOperacao> Plano() { db.ChangeTracker.Clear(); return await db.PlanosOperacao.SingleAsync(); }
        Assert.Equal(("H1 12:00-12:15 T1", "100,1", "1,3"), await Estado());

        // Uma parte de cada vez, sem apagar: só essa muda, no mesmo horário.
        var r = await Importar(Corrigida(), PartesPlano.Horarios);
        Assert.Equal((0, 4, 0, 0, 0), (r.CirculacoesNovas, r.CirculacoesAtualizadas, r.Removidas, r.Dias, r.SemCirculacao));
        Assert.Equal(("H1 13:00-13:10 T1", "100,1", "1,3"), await Estado());
        await Importar(Corrigida(), PartesPlano.Percursos);
        Assert.Equal(("H1 13:00-13:10 T1", "100,201", "1,3"), await Estado());
        await Importar(Corrigida(), PartesPlano.Calendarios);
        Assert.Equal(("H1 13:00-13:10 T1", "100,201", "2"), await Estado());

        // Horário usado também fora do período da folha: esses dias ficam como estavam e a regra divide-se.
        var h1 = await db.Horarios.AsNoTracking().SingleAsync(h => h.Circulacao!.ViagemId == "008-01");
        db.CirculacaoDias.Add(new CirculacaoDia { CirculacaoId = h1.CirculacaoId, HorarioId = h1.Id, Data = new(2026, 11, 5) });
        await db.SaveChangesAsync();
        await Importar(ExcelPlaneamento.Ler(original), PartesPlano.Horarios);
        Assert.Equal(("H1 13:00-13:10 T1|H2 12:00-12:15 T1", "100,201|100,201", "2,5"), await Estado());
        Assert.Equal(["H1", "H1", "H2"], await db.CalendarioHorarios.Select(l => l.Horario!.Codigo).OrderBy(x => x).ToListAsync());

        // Apagar só os calendários: os horários e os percursos ficam; importar só os calendários repõe os dias.
        await planos.ApagarPartesAsync(await Plano(), PartesPlano.Calendarios);
        Assert.Equal(("H1 13:00-13:10 T1|H2 12:00-12:15 T1", "100,201|100,201", ""), await Estado());
        Assert.Empty(await db.Calendarios.ToListAsync());
        await planos.ApagarPartesAsync(await Plano(), PartesPlano.Percursos);
        Assert.Empty(await db.Percursos.ToListAsync());

        // Restaurar do caixote de lixo: os dias, a regra (com as ligações) e os percursos voltam como estavam.
        var lixo = new PartesLixoService(db, planos, geracao, new SemRegisto());
        async Task<int> NoLixo(PartesPlano partes) => (await lixo.ListarAsync()).First(x => x.Partes == partes).Id;
        async Task Repor(PartesPlano partes) => Assert.Equal(0, (await lixo.RestaurarAsync(await NoLixo(partes)))!.Ignorados);
        await Repor(PartesPlano.Percursos);
        await Repor(PartesPlano.Calendarios);
        Assert.Equal(("H1 13:00-13:10 T1|H2 12:00-12:15 T1", "100,201|100,201", "2,5"), await Estado());
        Assert.Equal(["H1", "H1", "H2"], await db.CalendarioHorarios.Select(l => l.Horario!.Codigo).OrderBy(x => x).ToListAsync());
        Assert.Empty(await lixo.ListarAsync());

        // Com os horários também no lixo, os percursos só se restauram depois deles; e os horários trazem tudo.
        await planos.ApagarPartesAsync(await Plano(), PartesPlano.Percursos);
        await planos.ApagarPartesAsync(await Plano(), PartesPlano.Horarios);
        var percursosId = await NoLixo(PartesPlano.Percursos);
        await Assert.ThrowsAsync<InvalidDataException>(() => lixo.RestaurarAsync(percursosId));
        await Repor(PartesPlano.Servico);
        await Repor(PartesPlano.Percursos);
        Assert.Equal(("H1 13:00-13:10 T1|H2 12:00-12:15 T1", "100,201|100,201", "2,5"), await Estado());
        Assert.Equal(3, await db.CalendarioHorarios.CountAsync());
        Assert.Empty(await lixo.ListarAsync());

        // Apagar os horários leva os percursos e os calendários; as circulações ficam.
        var (_, apagadas) = await planos.ApagarPartesAsync(await Plano(), PartesPlano.Horarios);
        Assert.Equal(PartesPlano.Servico, apagadas);
        Assert.Equal(("", "", ""), await Estado());
        Assert.Equal((4, 0, 0, 0), await db.Circulacoes.CountAsync() is var n ? (n, await db.Horarios.CountAsync(), await db.CirculacaoDias.CountAsync(), await db.Circulacoes.CountAsync(c => c.Chegada != null || c.Partida != null)) : default);

        // Sem horários não há onde pôr os dias: fica em conflito.
        Assert.Equal(4, (await servico.PreverAsync(correcao, Corrigida(), ModoPlano.Substituir, PartesPlano.Calendarios)).EmConflito);

        // Repor horários, percursos e calendários: mesmo plano, mesmas circulações (e o trip_id que tinham).
        var comNova = Corrigida();
        var extra = new ExcelCirculacao { Linha = 99, Nif = "111", Codigo = "NOVA", ViagemId = "NOVA", Partida = new(9, 0) };
        extra.Dias.Add(new(2026, 10, 1));
        comNova.Circulacoes.Add(extra);
        var p = await servico.PreverAsync(correcao, comNova, ModoPlano.Substituir, PartesPlano.Servico);
        Assert.Equal((0, 4, 0, 1, 0), (p.Novas, p.Atualizar, p.EmConflito, p.SemCirculacao, p.ParagensAtualizar));
        r = await Importar(comNova, PartesPlano.Servico);
        Assert.Equal((0, 4, 0, 6, 1), (r.CirculacoesNovas, r.CirculacoesAtualizadas, r.Removidas, r.Dias, r.SemCirculacao));
        Assert.Equal(("H1 13:00-13:10 T1", "100,201", "2"), await Estado());
        Assert.Equal((1, 4), (await db.PlanosOperacao.CountAsync(), await db.Circulacoes.CountAsync()));

        // Restaurar os antigos por cima dos importados: os importados trocam para o lixo, e vice-versa.
        await Repor(PartesPlano.Servico);
        Assert.Equal(("H1 13:00-13:10 T1|H2 12:00-12:15 T1", "|", "2,5"), await Estado() is var e ? (e.Horas, "|", e.Dias) : default);
        Assert.Single(await lixo.ListarAsync());
        await Repor(PartesPlano.Servico);
        Assert.Equal(("H1 13:00-13:10 T1", "100,201", "2"), await Estado());

        // Apagar definitivamente só a cópia do lixo não mexe no plano.
        Assert.NotNull(await lixo.EliminarAsync(await NoLixo(PartesPlano.Servico)));
        Assert.Empty(await lixo.ListarAsync());
        Assert.Equal(("H1 13:00-13:10 T1", "100,201", "2"), await Estado());

        await Assert.ThrowsAsync<InvalidDataException>(() => Importar(Corrigida(), PartesPlano.Nenhuma));
        var plano = await Plano();
        await Assert.ThrowsAsync<InvalidDataException>(() => planos.ApagarPartesAsync(plano, PartesPlano.Paragens));
    }

    [Fact]
    public void ComparaComOGtfsPeloCodigoDentroDoTripId()
    {
        var dados = ExcelPlaneamento.Ler(Ficheiro("plano.xlsx"));
        var gtfs = new GtfsDadosImportacao();
        gtfs.Rotas["5"] = new GtfsRota("5", "Expresso:008", null);
        // 008-01: mesma chegada, partida 5 min depois, e realiza-se em 01 e 02/10 (no Excel: 01 e 03/10).
        gtfs.Viagens.Add(new GtfsViagem("101750:00801:63:0", "5", "S1", ["201", "100", "1"], new TimeOnly(12, 0), new TimeOnly(12, 20), 0));
        gtfs.Servicos["S1"] = [new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 2)];
        // 008-02: igual.
        gtfs.Viagens.Add(new GtfsViagem("101796:00802:63:0", "5", "S2", ["1", "100"], new TimeOnly(6, 0), null, 0));
        gtfs.Servicos["S2"] = [new DateOnly(2026, 10, 2), new DateOnly(2026, 12, 25)]; // 25/12 fora do período do Excel
        // Viagem que não está no Excel.
        gtfs.Viagens.Add(new GtfsViagem("101999:01100:63:0", "5", "S1", ["100", "1"], null, new TimeOnly(9, 0), 0));

        var c = ExcelGtfsComparacao.Comparar(dados, gtfs);

        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 3)), (c.Inicio!.Value, c.Fim!.Value));
        Assert.Equal((1, 1, 2, 1), (c.Conta(ComparacaoGtfs.Igual), c.Conta(ComparacaoGtfs.Diferente), c.Conta(ComparacaoGtfs.SoExcel), c.Conta(ComparacaoGtfs.SoGtfs)));

        var dif = c.Linhas.Single(l => l.Estado == ComparacaoGtfs.Diferente);
        Assert.Equal(("008-01", "101750:00801:63:0", "12:15", "12:20", 2, 2, 1, 1),
            (dif.ViagemId, dif.TripId, dif.PartidaExcel, dif.PartidaGtfs, dif.DiasExcel, dif.DiasGtfs, dif.DiasSoExcel, dif.DiasSoGtfs));
        Assert.Contains("Partida: Excel 12:15, GTFS 12:20", dif.Diferencas);
        Assert.Contains("03/10", dif.Diferencas);
        Assert.DoesNotContain("Percurso", dif.Diferencas);

        Assert.Equal("008-02", c.Linhas.Single(l => l.Estado == ComparacaoGtfs.Igual).ViagemId);
        Assert.Equal("101999:01100:63:0", c.Linhas.Single(l => l.Estado == ComparacaoGtfs.SoGtfs).TripId);
        Assert.Equal(["101750:00801:63:0", "101796:00802:63:0"], c.TripIdsCorrespondidos.Order());
    }
}
