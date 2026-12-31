using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTIC.Web.Services;

public record ExcelImportOperadorPreview(string Nif, string Nome, bool Novo, int Circulacoes, int Novas, int Atualizar, int Conflitos, int Dias);

public record ExcelImportPreview(
    int OperadoresNovos, int ParagensNovas, int ParagensAtualizar, int ParagensIguais,
    IReadOnlyList<ExcelImportOperadorPreview> Operadores, IReadOnlyList<string> Conflitos, IReadOnlyList<string> Avisos,
    DateOnly? Inicio, DateOnly? Fim, int Dias, int Ausentes)
{
    public int Novas => Operadores.Sum(o => o.Novas);
    public int Atualizar => Operadores.Sum(o => o.Atualizar);
    public int EmConflito => Operadores.Sum(o => o.Conflitos);
}

public record ExcelImportResultado(int OperadoresNovos, int ParagensNovas, int ParagensAtualizadas, int CirculacoesNovas,
    int CirculacoesAtualizadas, int Ignoradas, int Removidas, int Dias);

/// <summary>
/// Importa operadores, paragens, circulações (com percurso) e calendário a partir da folha Excel de planeamento.
/// Operador ↔ NIF; Paragem ↔ paragem_id (Código); Circulação ↔ viagem_id (ID de viagem). Voltar a importar atualiza os existentes.
/// </summary>
public class ExcelImportService(ApplicationDbContext db, IOptions<GtfsOptions> options, IActivityLog log, NumeracaoService numeracao,
    PlanoOperacaoService planos)
{
    private const int MaxConflitos = 50;

    /// <summary>O que cada linha da folha "circulações" vai fazer: criar, atualizar ou ficar de fora (conflito).</summary>
    private sealed record Plano(
        Dictionary<string, Operador> Operadores,
        Dictionary<string, Paragem> Paragens,
        List<Linha> Linhas);

    /// <summary>Linha da folha com os anos em que tem dias e a circulação que já existe para cada ano (se existir).</summary>
    private sealed record Linha(ExcelCirculacao Excel, IReadOnlyList<int> Anos, IReadOnlyDictionary<int, Circulacao> Existentes, string? Conflito);

    /// <summary>Anos com dias no calendário da folha (sem nenhum dia, o do início do calendário ou o atual).</summary>
    public static List<int> Anos(ExcelDados dados)
    {
        var anos = dados.Circulacoes.SelectMany(c => c.Dias).Select(d => d.Year).Distinct().Order().ToList();
        return anos.Count > 0 ? anos : [dados.Inicio?.Year ?? DateTime.Today.Year];
    }

    /// <summary>Anos da circulação; sem dias, fica no primeiro ano da folha.</summary>
    public static List<int> AnosDaCirculacao(ExcelCirculacao x, IReadOnlyList<int> anosFolha)
    {
        var anos = x.Dias.Select(d => d.Year).Distinct().Order().ToList();
        return anos.Count > 0 ? anos : [anosFolha[0]];
    }

    /// <summary>Planos a que a folha se destina: operador/grupo já existente e ano com circulações.</summary>
    public async Task<List<(int Titular, int Ano)>> AlvosAsync(string ownerId, ExcelDados dados, CancellationToken ct = default)
    {
        var anos = Anos(dados);
        var nifs = dados.Circulacoes.Select(c => c.Nif).Where(n => n.Length > 0).Distinct().ToList();
        var titulares = (await db.Operadores.Where(o => o.OwnerId == ownerId && nifs.Contains(o.Nif!))
            .Select(o => new { o.Nif, Titular = o.GrupoId ?? o.Id }).ToListAsync(ct)).ToDictionary(o => o.Nif!, o => o.Titular, StringComparer.OrdinalIgnoreCase);
        return dados.Circulacoes.Where(c => titulares.ContainsKey(c.Nif))
            .SelectMany(c => AnosDaCirculacao(c, anos).Select(a => (titulares[c.Nif], a))).Distinct().ToList();
    }

    /// <summary>Dias de calendário da circulação dentro do ano do plano (1 jan – 31 dez).</summary>
    public static SortedSet<DateOnly> DiasNoAno(ExcelCirculacao x, int ano) =>
        x.Dias.GetViewBetween(PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));

    /// <summary>Depois de aplicada, a importação volta sempre aos planos em vigor (não os substitui).</summary>
    public static ModoPlano ModoEfetivo(Importacao importacao, ModoPlano modo) =>
        importacao.AnoPlano is not null ? ModoPlano.ImportarNoSelecionado : modo;

    /// <summary>Operadores/grupos (titulares dos planos) já existentes que constam da folha.</summary>
    public async Task<List<int>> TitularesAsync(string ownerId, ExcelDados dados, CancellationToken ct = default)
    {
        var nifs = dados.Circulacoes.Select(c => c.Nif).Where(n => n.Length > 0).Distinct().ToList();
        return await db.Operadores.Where(o => o.OwnerId == ownerId && nifs.Contains(o.Nif!))
            .Select(o => o.GrupoId ?? o.Id).Distinct().ToListAsync(ct);
    }

    public async Task<ExcelImportPreview> PreverAsync(Importacao importacao, ExcelDados dados, ModoPlano modo, CancellationToken ct = default)
    {
        var anos = Anos(dados);
        var planosAno = await planos.PlanosExistentesAsync(ModoEfetivo(importacao, modo), anos, await TitularesAsync(importacao.OwnerId, dados, ct), ct);
        var plano = await PlanearAsync(importacao.OwnerId, dados, anos, planosAno, seguir: false, ct);

        int paragensNovas = 0, paragensAtualizar = 0, paragensIguais = 0;
        foreach (var p in dados.Paragens.Values)
        {
            if (!plano.Paragens.TryGetValue(p.Codigo, out var e)) paragensNovas++;
            else if (Difere(e, p)) paragensAtualizar++;
            else paragensIguais++;
        }

        var operadores = plano.Linhas.Where(l => l.Excel.Nif.Length > 0).GroupBy(l => l.Excel.Nif, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var nome = plano.Operadores.TryGetValue(g.Key, out var o) ? o.Abreviatura ?? o.Designacao
                : dados.Operadores.TryGetValue(g.Key, out var x) ? x.Abreviatura ?? x.Designacao
                : g.First().Excel.OperadorNome ?? g.Key;
            var validas = g.Where(l => l.Conflito is null).ToList();
            return new ExcelImportOperadorPreview(g.Key, nome, o is null, g.Count(), validas.Sum(l => l.Anos.Count - l.Existentes.Count),
                validas.Sum(l => l.Existentes.Count), g.Count() - validas.Count, validas.Sum(l => l.Excel.Dias.Count));
        }).OrderBy(o => o.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();

        var conflitos = plano.Linhas.Where(l => l.Conflito is not null)
            .Select(l => $"Linha {l.Excel.Linha}, viagem {l.Excel.ViagemId}: {l.Conflito}.").ToList();
        if (conflitos.Count > MaxConflitos)
            conflitos = [.. conflitos.Take(MaxConflitos), $"… e mais {conflitos.Count - MaxConflitos}."];

        var ids = plano.Linhas.Where(l => l.Conflito is null).SelectMany(l => l.Existentes.Values).Select(c => c.Id).ToList();
        // Por aplicar ainda não há circulações desta importação.
        var ausentes = importacao.AnoPlano is null ? 0 : await Ausentes(importacao.Id, anos, ids).CountAsync(ct);

        return new ExcelImportPreview(operadores.Count(o => o.Novo), paragensNovas, paragensAtualizar, paragensIguais,
            operadores, conflitos, dados.Avisos, dados.Inicio, dados.Fim, operadores.Sum(o => o.Dias), ausentes);
    }

    /// <summary>
    /// Circulações desta importação que já não constam do ficheiro, nos anos que ele abrange (as dos planos de outros
    /// anos não são afetadas).
    /// </summary>
    private IQueryable<Circulacao> Ausentes(int importacaoId, List<int> anos, List<int> presentes) =>
        db.Circulacoes.Where(c => c.ImportacaoId == importacaoId && !presentes.Contains(c.Id)
            && (c.PlanoOperacaoId == null || anos.Contains(c.PlanoOperacao!.Ano)));

    private static (DateOnly?, DateOnly?) LimitarAoAno(ExcelDados dados, int ano)
    {
        var (i, f) = PlanoOperacaoService.LimitarAoAno(ano, dados.Inicio, dados.Fim);
        return f < i ? (null, null) : (i, f);
    }

    /// <summary>
    /// Aplica a folha: cria os operadores e paragens em falta, cria ou atualiza as circulações (percurso, horas no TIC e
    /// dias dentro do intervalo do calendário da folha) e marca-as com o Id da importação.
    /// Com <paramref name="removerAusentes"/>, elimina as circulações desta importação que já não constam do ficheiro.
    /// </summary>
    /// <param name="modo">Planos de operação: os dias determinam o ano, e cada operador (ou o seu grupo) tem um plano por ano.
    /// Substituir: planos novos. Importar: os planos em vigor (criados se não existirem). Depois da primeira aplicação,
    /// volta sempre aos planos em vigor.</param>
    /// <remarks>Uma circulação com dias em dois anos dá uma circulação em cada plano. O dia de uma circulação é o da chegada
    /// ao TIC (a partida pode ser no dia seguinte, mesmo que seja já 1 jan do ano seguinte).</remarks>
    public async Task<ExcelImportResultado> AplicarAsync(Importacao importacao, ExcelDados dados, bool removerAusentes,
        ModoPlano modo, CancellationToken ct = default)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var owner = importacao.OwnerId;
        modo = ModoEfetivo(importacao, modo);
        var anos = Anos(dados);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var planosAno = await planos.PlanosExistentesAsync(modo, anos, await TitularesAsync(owner, dados, ct), ct);
        var plano = await PlanearAsync(owner, dados, anos, planosAno, seguir: true, ct);
        var aImportar = plano.Linhas.Where(l => l.Conflito is null).ToList();

        // 1) Operadores em falta (os existentes não são alterados)
        var operadoresNovos = 0;
        foreach (var nif in aImportar.Select(l => l.Excel.Nif).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (plano.Operadores.ContainsKey(nif)) continue;
            var x = dados.Operadores.GetValueOrDefault(nif);
            var o = new Operador
            {
                OwnerId = owner, Nif = nif,
                Designacao = x?.Designacao ?? aImportar.First(l => l.Excel.Nif.Equals(nif, StringComparison.OrdinalIgnoreCase)).Excel.OperadorNome ?? nif,
                Alvara = x?.Alvara, AlvaraValidade = x?.AlvaraValidade, Ambito = x?.Ambito, Abreviatura = x?.Abreviatura, Comentarios = x?.Comentarios
            };
            db.Operadores.Add(o);
            plano.Operadores[nif] = o;
            operadoresNovos++;
        }

        // 2) Paragens da folha "paragens"
        int paragensNovas = 0, paragensAtualizadas = 0;
        foreach (var x in dados.Paragens.Values)
        {
            if (!plano.Paragens.TryGetValue(x.Codigo, out var p))
            {
                plano.Paragens[x.Codigo] = p = new Paragem { OwnerId = owner, Codigo = x.Codigo };
                db.Paragens.Add(p);
                paragensNovas++;
            }
            else if (Difere(p, x)) paragensAtualizadas++;
            else continue;
            p.Nome = x.Nome;
            p.Latitude = x.Latitude;
            p.Longitude = x.Longitude;
            if (x.Comentarios is not null) p.Comentarios = x.Comentarios;
        }
        await db.SaveChangesAsync(ct);

        // Plano de operação de cada operador/grupo em cada ano com dias (os operadores novos já têm Id).
        var planosPorTitular = new Dictionary<(int Titular, int Ano), PlanoOperacao>();
        foreach (var alvo in aImportar.SelectMany(l => l.Anos.Select(a => (Titular: PlanoOperacao.Titular(plano.Operadores[l.Excel.Nif]), Ano: a)))
                     .Distinct().OrderBy(a => a.Ano))
            planosPorTitular[alvo] = await planos.ResolverAsync(new DestinoPlano(modo, alvo.Ano, null), alvo.Titular,
                $"importação Excel #{importacao.Id} \"{importacao.Nome}\"", ct);
        importacao.AnoPlano = anos[0];

        // 3) Circulações existentes: substitui o percurso e os dias dentro do intervalo do calendário da folha
        foreach (var ano in anos)
        {
            var idsAtualizar = aImportar.Where(l => l.Existentes.ContainsKey(ano)).Select(l => l.Existentes[ano].Id).ToList();
            await db.Percursos.Where(p => idsAtualizar.Contains(p.CirculacaoId)).ExecuteDeleteAsync(ct);
            // (e os dias fora do ano do plano: o calendário de um plano fica sempre entre 1 jan e 31 dez)
            var (jan1, dez31) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
            var (inicioAno, fimAno) = LimitarAoAno(dados, ano);
            var (de, ate) = (inicioAno ?? DateOnly.MaxValue, fimAno ?? DateOnly.MinValue);
            await db.CirculacaoDias.Where(d => idsAtualizar.Contains(d.CirculacaoId)
                && ((d.Data >= de && d.Data <= ate) || d.Data < jan1 || d.Data > dez31)).ExecuteDeleteAsync(ct);
        }

        // 4) Circulações, percurso e calendário
        int novas = 0, totalDias = 0;
        var importadas = new List<Circulacao>();
        // Declarações (id_DCP): Ano.Numero.Versao; sem ano no ficheiro, vale o (primeiro) ano do calendário da folha.
        var anoDcp = anos[0];
        var declaracoes = new Dictionary<(int, int), Declaracao>();
        var ticPorOperador = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (linha, ano) in aImportar.SelectMany(l => l.Anos.Select(a => (l, a))))
        {
            var x = linha.Excel;
            var operador = plano.Operadores[x.Nif];
            var existente = linha.Existentes.GetValueOrDefault(ano);
            var c = existente;
            if (c is null)
            {
                c = new Circulacao { OwnerId = owner, ViagemId = x.ViagemId };
                db.Circulacoes.Add(c);
                novas++;
            }
            importadas.Add(c);
            c.Operador = operador;
            c.LinhaId = x.LinhaId;
            c.DesignacaoLinha = x.DesignacaoLinha;
            c.Ambito = x.Ambito ?? c.Ambito ?? operador.Ambito;
            c.Autorizacao = x.Autorizacao;
            c.AutorizacaoValidade = x.AutorizacaoValidade;
            c.DeclaracaoCapacidade = x.DeclaracaoCapacidade;
            if (await numeracao.DeclaracaoDoFicheiroAsync(x.IdDcp, anoDcp, operador,
                    $"Importação Excel #{importacao.Id} ({importacao.NomeFicheiro})", declaracoes, ct) is { } dcp)
                c.Declaracao = dcp;
            else if (x.IdDcp is not null)
            {
                // Texto que não é Ano.Numero.Versao: fica como está, sem declaração.
                c.Declaracao = null;
                c.DeclaracaoId = null;
                c.IdDcp = x.IdDcp;
            }
            c.IdTic = x.IdTic;
            c.Origem = x.OrigemCodigo is null ? null : plano.Paragens[x.OrigemCodigo];
            c.Destino = x.DestinoCodigo is null ? null : plano.Paragens[x.DestinoCodigo];
            c.TempoEmbarqueMinutos = x.TempoEmbarqueMinutos;
            if (x.Comentarios is not null || existente is null) c.Comentarios = x.Comentarios ?? $"Importado do Excel \"{importacao.NomeFicheiro}\".";
            c.Importacao = importacao;
            c.PlanoOperacao = planosPorTitular[(PlanoOperacao.Titular(operador), ano)];

            // Percurso a partir da paragem do TIC (inclusive), como na importação do GTFS.
            if (!ticPorOperador.TryGetValue(x.Nif, out var tic))
                ticPorOperador[x.Nif] = tic = ParagensTic(operador).ToHashSet(StringComparer.Ordinal);
            var noTic = Math.Max(0, x.Percurso.FindIndex(tic.Contains));
            c.Percurso = x.Percurso.Skip(noTic).Select((p, i) => new PercursoParagem { Sequencia = i + 1, Paragem = plano.Paragens[p] }).ToList();

            var dias = DiasNoAno(x, ano);
            totalDias += dias.Count;
            c.Dias = dias.Select(d => new CirculacaoDia { Data = d }).ToList();
            // Horas no TIC para o período dos dias importados; os períodos editados à mão mantêm-se.
            if (dias.Count > 0)
                HorariosTic.Definir(c, dias.Min, dias.Max, x.Chegada, x.Partida, OrigemHorario.Excel, hoje, manterManuais: true);
            else if (c.HorariosTic.Count == 0)
            {
                c.Chegada = x.Chegada;
                c.Partida = x.Partida;
            }
        }

        foreach (var e in db.ChangeTracker.Entries<Circulacao>().Where(e => e.Entity.Declaracao is not null))
            e.Entity.IdDcp = e.Entity.Declaracao!.Codigo;

        importacao.Estado = ImportacaoEstado.Aplicada;
        importacao.AplicadaEm = DateTime.UtcNow;
        importacao.Aplicacoes++;
        importacao.DataInicio = dados.Inicio;
        importacao.DataFim = dados.Fim;
        importacao.NumOperadores = aImportar.Select(l => l.Excel.Nif).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        importacao.NumParagens = dados.Paragens.Count;
        importacao.NumCirculacoes = importadas.Count;
        importacao.NumDias = totalDias;
        await db.SaveChangesAsync(ct);
        // Outras circulações das mesmas declarações (de outros lotes) ficam com a versão atual.
        foreach (var d in declaracoes.Values) await numeracao.SincronizarCodigoAsync(d, ct);

        // 5) Circulações desta importação que já não constam do ficheiro
        var removidas = 0;
        if (removerAusentes)
        {
            removidas = await Ausentes(importacao.Id, anos, importadas.Select(c => c.Id).ToList()).ExecuteDeleteAsync(ct);
        }
        await tx.CommitAsync(ct);

        var r = new ExcelImportResultado(operadoresNovos, paragensNovas, paragensAtualizadas, novas, importadas.Count - novas,
            plano.Linhas.Count - aImportar.Count, removidas, totalDias);
        await log.LogAsync(CategoriaRegisto.Importacao, "Importação Excel",
            $"Importação #{importacao.Id} \"{importacao.Nome}\" ({importacao.NomeFicheiro}) aplicada nos planos {string.Join(", ", planosPorTitular.Values.Select(p => p.Codigo))}: operadores {r.OperadoresNovos} novos; "
            + $"paragens {r.ParagensNovas} novas / {r.ParagensAtualizadas} atualizadas; circulações {r.CirculacoesNovas} novas / "
            + $"{r.CirculacoesAtualizadas} atualizadas / {r.Ignoradas} ignoradas (conflito) / {r.Removidas} removidas; {r.Dias} dias de calendário"
            + (dados.Inicio is { } i ? $" ({i:dd/MM/yyyy}–{dados.Fim:dd/MM/yyyy})." : "."),
            r.Ignoradas > 0 ? NivelRegisto.Aviso : NivelRegisto.Info, ownerId: owner);
        return r;
    }

    /// <param name="planosAno">Planos existentes de destino (Id → ano).</param>
    private async Task<Plano> PlanearAsync(string ownerId, ExcelDados dados, IReadOnlyList<int> anos, Dictionary<int, int> planosAno, bool seguir, CancellationToken ct)
    {
        var nifs = dados.Circulacoes.Select(c => c.Nif).Where(n => n.Length > 0).Distinct().ToList();
        var operadores = (await Seguir(db.Operadores.Where(o => o.OwnerId == ownerId && nifs.Contains(o.Nif!)), seguir).ToListAsync(ct))
            .ToDictionary(o => o.Nif!, StringComparer.OrdinalIgnoreCase);

        var codigos = dados.Paragens.Keys
            .Concat(dados.Circulacoes.SelectMany(c => c.Percurso.Append(c.OrigemCodigo).Append(c.DestinoCodigo)).Where(p => p is not null).Select(p => p!))
            .Distinct().ToList();
        var paragens = await Seguir(db.Paragens.Where(p => p.OwnerId == ownerId && codigos.Contains(p.Codigo)), seguir).ToDictionaryAsync(p => p.Codigo, ct);

        var ids = dados.Circulacoes.Select(c => c.ViagemId).Distinct().ToList();
        var consulta = db.Circulacoes.Where(c => c.OwnerId == ownerId && ids.Contains(c.ViagemId));
        // Só as circulações dos planos de destino (e as antigas sem plano, que passam para o plano do seu operador).
        var planoIds = planosAno.Keys.ToList();
        var candidatas = (await (seguir ? consulta.Include(c => c.HorariosTic) : consulta.AsNoTracking())
            .Where(c => c.PlanoOperacaoId == null || planoIds.Contains(c.PlanoOperacaoId.Value)).ToListAsync(ct)).ToLookup(c => c.ViagemId);

        var linhas = new List<Linha>(dados.Circulacoes.Count);
        foreach (var x in dados.Circulacoes)
        {
            var anosLinha = AnosDaCirculacao(x, anos);
            var existentes = new Dictionary<int, Circulacao>();
            foreach (var c in candidatas[x.ViagemId])
                if (c.PlanoOperacaoId is { } p && anosLinha.Contains(planosAno[p])) existentes[planosAno[p]] = c;
            // A antiga sem plano passa para o primeiro ano que ainda não tem circulação.
            if (candidatas[x.ViagemId].FirstOrDefault(c => c.PlanoOperacaoId is null) is { } semPlano
                && anosLinha.Where(a => !existentes.ContainsKey(a)).Select(a => (int?)a).FirstOrDefault() is { } livre)
                existentes[livre] = semPlano;
            string? conflito = x.Erro;
            if (conflito is null)
            {
                var emFalta = x.Percurso.Append(x.OrigemCodigo).Append(x.DestinoCodigo)
                    .Where(p => p is not null && !dados.Paragens.ContainsKey(p) && !paragens.ContainsKey(p)).Distinct().ToList();
                if (emFalta.Count > 0)
                    conflito = $"paragem(ns) {string.Join(", ", emFalta)} não existe(m) na folha \"paragens\"";
                else if (existentes.Values.Any(e => !operadores.TryGetValue(x.Nif, out var o) || o.Id != e.OperadorId))
                    conflito = "já existe uma circulação com este ID de viagem noutro operador";
            }
            linhas.Add(new Linha(x, anosLinha, conflito is null ? existentes : [], conflito));
        }
        return new Plano(operadores, paragens, linhas);
    }

    private static IQueryable<T> Seguir<T>(IQueryable<T> q, bool seguir) where T : class => seguir ? q : q.AsNoTracking();

    /// <summary>stop_id(s) do TIC para o operador (os do operador ou, se vazio, os da configuração).</summary>
    private IReadOnlyList<string> ParagensTic(Operador operador)
    {
        var proprias = Operador.SplitStopIds(operador.GtfsParagensTic);
        return proprias.Count > 0 ? proprias : options.Value.ParagensTicPorOmissao;
    }

    private static bool Difere(Paragem e, ExcelParagem x) =>
        e.Nome != x.Nome || e.Latitude != x.Latitude || e.Longitude != x.Longitude;
}
