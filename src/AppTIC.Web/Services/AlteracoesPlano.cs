using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

public enum EstadoAlteracao
{
    /// <summary>Está no ficheiro e não no plano em vigor.</summary>
    Nova = 0,
    /// <summary>Está no plano em vigor e não no ficheiro: na substituição deixa de existir.</summary>
    Removida = 1,
    /// <summary>Está nos dois, com diferenças nos dados, no horário, no percurso ou no calendário.</summary>
    Alterada = 2,
    Igual = 3,
    /// <summary>Linha do ficheiro que não pode ser importada.</summary>
    Conflito = 4
}

/// <summary>Uma circulação do relatório de alterações: o que o plano em vigor tem ("antes") e o que o ficheiro traz ("depois").</summary>
public class AlteracaoCirculacao
{
    public EstadoAlteracao Estado { get; set; }
    public int Ano { get; set; }
    public string? Operador { get; set; }
    public string ViagemId { get; set; } = "";
    /// <summary>ID de viagem que tinha no plano, quando muda (correspondência pelo ID TIC).</summary>
    public string? ViagemIdAntes { get; set; }
    public string? IdTic { get; set; }
    public string? Linha { get; set; }
    /// <summary>Circulação do plano em vigor (null nas novas).</summary>
    public int? CirculacaoId { get; set; }
    /// <summary>Linha na folha "circulações" (null nas que só estão no plano).</summary>
    public int? LinhaFicheiro { get; set; }

    public bool MudaDados { get; set; }
    public bool MudaHorario { get; set; }
    public bool MudaPercurso { get; set; }
    public bool MudaCalendario { get; set; }

    public string? HorarioAntes { get; set; }
    public string? HorarioDepois { get; set; }
    public string? PercursoAntes { get; set; }
    public string? PercursoDepois { get; set; }

    /// <summary>Dias em que se realiza, dentro do período coincidente.</summary>
    public int DiasAntes { get; set; }
    public int DiasDepois { get; set; }
    /// <summary>Dias (DateOnly.DayNumber) do período coincidente que só o ficheiro tem / que só o plano tem.</summary>
    public List<int> DiasNovos { get; set; } = [];
    public List<int> DiasRetirados { get; set; } = [];
    /// <summary>Dias fora do período coincidente (não são comparados).</summary>
    public int DiasForaAntes { get; set; }
    public int DiasForaDepois { get; set; }

    /// <summary>Declaração com que a circulação fica.</summary>
    public string? Dcp { get; set; }
    /// <summary>Diferenças nos dados gerais ("linha: 10 → 11").</summary>
    public List<string> Dados { get; set; } = [];
    public List<string> Notas { get; set; } = [];

    [JsonIgnore]
    public string Diferencas => string.Join("; ", new[]
    {
        MudaHorario ? "horário" : null, MudaCalendario ? "calendário" : null, MudaPercurso ? "percurso" : null, MudaDados ? "dados" : null
    }.OfType<string>());
}

/// <summary>Circulação do plano em vigor, como estava antes da importação.</summary>
public record CirculacaoAntes(int Id, int PlanoId, int Ano, string ViagemId, string? IdTic, int OperadorId, string? Operador, int Titular,
    string? LinhaId, string? DesignacaoLinha, Ambito? Ambito, string? Autorizacao, DateOnly? AutorizacaoValidade, bool DeclaracaoCapacidade,
    string? Origem, string? Destino, int? TempoEmbarqueMinutos, int? DeclaracaoId, string? IdDcp, AppTIC.Web.Models.Terminal.ZonaCais? Categoria, List<string> TripIds,
    int? ImportacaoId);

/// <summary>
/// Relatório de alterações: o ficheiro Excel comparado com os planos em vigor dos mesmos operadores/grupos e anos.
/// Os dias só se comparam no período coincidente (o que o calendário do ficheiro e o do plano têm em comum).
/// </summary>
public class RelatorioAlteracoes
{
    public ModoPlano Modo { get; set; }
    public PartesPlano Partes { get; set; }
    /// <summary>Planos em vigor comparados.</summary>
    public List<string> Planos { get; set; } = [];
    public DateOnly? FicheiroInicio { get; set; }
    public DateOnly? FicheiroFim { get; set; }
    public DateOnly? PlanoInicio { get; set; }
    public DateOnly? PlanoFim { get; set; }
    /// <summary>Período coincidente (null se não houver dias em comum).</summary>
    public DateOnly? De { get; set; }
    public DateOnly? Ate { get; set; }
    public List<AlteracaoCirculacao> Linhas { get; set; } = [];
    public List<string> Avisos { get; set; } = [];
    /// <summary>Resumo do que foi comparado: muda se o ficheiro ou os planos mudarem entre a pré-visualização e a aplicação.</summary>
    public string Assinatura { get; set; } = "";

    /// <summary>Circulação do plano a que corresponde cada linha do ficheiro, em cada ano (não é guardado).</summary>
    [JsonIgnore]
    public Dictionary<(ExcelCirculacao Linha, int Ano), CirculacaoAntes> Anteriores { get; } = [];

    /// <summary>Declaração que cada linha sem declaração herda do mesmo serviço no plano em vigor de outro ano (não é guardado).</summary>
    [JsonIgnore]
    public Dictionary<(ExcelCirculacao Linha, int Ano), (int Id, string Codigo)> Herdadas { get; } = [];

    public int Conta(EstadoAlteracao estado) => Linhas.Count(l => l.Estado == estado);
    public int Conta(Func<AlteracaoCirculacao, bool> filtro) => Linhas.Count(l => l.Estado == EstadoAlteracao.Alterada && filtro(l));
    [JsonIgnore] public int DiasNovos => Linhas.Sum(l => l.DiasNovos.Count);
    [JsonIgnore] public int DiasRetirados => Linhas.Sum(l => l.DiasRetirados.Count);

    public byte[] Comprimir()
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal)) JsonSerializer.Serialize(gz, this);
        return ms.ToArray();
    }

    public static RelatorioAlteracoes Descomprimir(byte[] dados)
    {
        using var gz = new GZipStream(new MemoryStream(dados), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<RelatorioAlteracoes>(gz)!;
    }

    /// <summary>"03/01–31/01, 14/02" (dias seguidos juntam-se); com <paramref name="max"/>, corta e diz quantos dias faltam.</summary>
    public static string DescreverDias(IReadOnlyList<int> dias, int max = int.MaxValue)
    {
        if (dias.Count == 0) return "";
        var partes = new List<string>();
        var escritos = 0;
        for (var i = 0; i < dias.Count && partes.Count < max;)
        {
            var j = i;
            while (j + 1 < dias.Count && dias[j + 1] == dias[j] + 1) j++;
            var (a, b) = (DateOnly.FromDayNumber(dias[i]), DateOnly.FromDayNumber(dias[j]));
            partes.Add(i == j ? $"{a:dd/MM}" : $"{a:dd/MM}–{b:dd/MM}");
            escritos += j - i + 1;
            i = j + 1;
        }
        return string.Join(", ", partes) + (escritos < dias.Count ? $" … (+{dias.Count - escritos} dias)" : "");
    }
}

/// <param name="Planos">Planos em vigor dos operadores/grupos e anos do ficheiro.</param>
/// <param name="Operadores">Operadores já existentes, pelo NIF da folha.</param>
/// <param name="Conflitos">Linhas que não são importadas, com o motivo.</param>
/// <param name="ParagensTic">stop_id(s) do TIC de cada operador: o percurso conta a partir do TIC, como na importação.</param>
/// <param name="DeclaracoesDaApp">As declarações são geridas na aplicação: mantém-se a associação, o ficheiro não cria nem altera declarações.</param>
public record PedidoComparacao(ExcelDados Dados, IReadOnlyList<int> Anos, IReadOnlyList<PlanoOperacao> Planos,
    IReadOnlyDictionary<string, Operador> Operadores, IReadOnlyDictionary<ExcelCirculacao, string> Conflitos,
    Func<Operador, IReadOnlyCollection<string>> ParagensTic, ModoPlano Modo, PartesPlano Partes, int TempoEmbarque, bool DeclaracoesDaApp, string? Sha256);

/// <summary>Compara a folha de planeamento com os planos em vigor, antes de a importação os alterar.</summary>
public class AlteracoesPlanoService(ApplicationDbContext db)
{
    private sealed record HorarioAntes(int Id, int CirculacaoId, TimeOnly? Chegada, TimeOnly? Partida, HoraCalculada Calculada, OrigemHorario Origem)
    {
        /// <summary>Horas reais: a que foi preenchida com o tempo de embarque não conta.</summary>
        public (TimeOnly?, TimeOnly?) Reais => (Calculada == HoraCalculada.Chegada ? null : Chegada, Calculada == HoraCalculada.Partida ? null : Partida);
    }

    /// <summary>
    /// Corresponde dois conjuntos de circulações: pelo ID de viagem e, com <paramref name="porIdTic"/>, as que sobram pelo
    /// ID TIC (quando é único dos dois lados). Devolve índice de <paramref name="de"/> → índice de <paramref name="para"/>.
    /// </summary>
    public static Dictionary<int, int> Corresponder(IReadOnlyList<(string ViagemId, string? IdTic)> de, IReadOnlyList<(string ViagemId, string? IdTic)> para, bool porIdTic)
    {
        var r = new Dictionary<int, int>();
        var usados = new HashSet<int>();
        var porViagem = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var j = 0; j < para.Count; j++) porViagem.TryAdd(para[j].ViagemId, j);
        for (var i = 0; i < de.Count; i++)
            if (porViagem.TryGetValue(de[i].ViagemId, out var j) && usados.Add(j)) r[i] = j;
        if (!porIdTic) return r;

        Dictionary<string, int> Unicos(IReadOnlyList<(string ViagemId, string? IdTic)> l, Func<int, bool> livre) =>
            Enumerable.Range(0, l.Count).Where(i => livre(i) && !string.IsNullOrEmpty(l[i].IdTic)).GroupBy(i => l[i].IdTic!, StringComparer.Ordinal)
                .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var livresPara = Unicos(para, j => !usados.Contains(j));
        foreach (var (tic, i) in Unicos(de, i => !r.ContainsKey(i)))
            if (livresPara.TryGetValue(tic, out var j)) r[i] = j;
        return r;
    }

    public async Task<RelatorioAlteracoes> CompararAsync(PedidoComparacao p, CancellationToken ct = default)
    {
        var substituir = p.Modo == ModoPlano.Substituir;
        var (comDados, comHoras, comPercurso, comDias) = (p.Partes.HasFlag(PartesPlano.Circulacoes), p.Partes.HasFlag(PartesPlano.Horarios),
            p.Partes.HasFlag(PartesPlano.Percursos), p.Partes.HasFlag(PartesPlano.Calendarios));
        var r = new RelatorioAlteracoes
        {
            Modo = p.Modo, Partes = p.Partes, Planos = p.Planos.OrderBy(x => x.Ano).ThenBy(x => x.OperadorId).Select(x => x.Codigo).ToList(),
            FicheiroInicio = p.Dados.Inicio, FicheiroFim = p.Dados.Fim
        };
        var planoIds = p.Planos.Select(x => x.Id).ToList();
        var planoAno = p.Planos.ToDictionary(x => x.Id, x => x.Ano);
        var planoTitular = p.Planos.ToDictionary(x => x.Id, x => x.OperadorId);

        // ---- O que os planos em vigor têm ----
        var antes = (await db.Circulacoes.IgnoreQueryFilters().AsNoTracking().Where(c => c.PlanoOperacaoId != null && planoIds.Contains(c.PlanoOperacaoId.Value))
            .Select(c => new
            {
                c.Id, PlanoId = c.PlanoOperacaoId!.Value, c.ViagemId, c.IdTic, c.OperadorId, Operador = c.Operador!.Abreviatura ?? c.Operador.Designacao,
                c.LinhaId, c.DesignacaoLinha, c.Ambito, c.Autorizacao, c.AutorizacaoValidade, c.DeclaracaoCapacidade,
                Origem = c.Origem != null ? c.Origem.Codigo : null, Destino = c.Destino != null ? c.Destino.Codigo : null,
                c.TempoEmbarqueMinutos, c.DeclaracaoId, c.IdDcp, c.Categoria, c.TripIds, c.ImportacaoId
            }).ToListAsync(ct))
            .Select(c => new CirculacaoAntes(c.Id, c.PlanoId, planoAno[c.PlanoId], c.ViagemId, c.IdTic, c.OperadorId, c.Operador, planoTitular[c.PlanoId],
                c.LinhaId, c.DesignacaoLinha, c.Ambito, c.Autorizacao, c.AutorizacaoValidade, c.DeclaracaoCapacidade, c.Origem, c.Destino,
                c.TempoEmbarqueMinutos, c.DeclaracaoId, c.IdDcp, c.Categoria, c.TripIds ?? [], c.ImportacaoId)).ToList();
        var horarios = (await db.Horarios.IgnoreQueryFilters().AsNoTracking().Where(h => h.Circulacao!.PlanoOperacaoId != null && planoIds.Contains(h.Circulacao.PlanoOperacaoId.Value))
            .Select(h => new HorarioAntes(h.Id, h.CirculacaoId, h.Chegada, h.Partida, h.Calculada, h.Origem)).ToListAsync(ct)).ToLookup(h => h.CirculacaoId);
        var percursos = (await db.Percursos.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.Horario!.Circulacao!.PlanoOperacaoId != null && planoIds.Contains(x.Horario.Circulacao.PlanoOperacaoId.Value))
                .Select(x => new { x.HorarioId, x.Sequencia, x.Paragem!.Codigo }).ToListAsync(ct))
            .GroupBy(x => x.HorarioId).ToDictionary(g => g.Key, g => string.Join(">", g.OrderBy(x => x.Sequencia).Select(x => x.Codigo)));
        var dias = (await db.CirculacaoDias.IgnoreQueryFilters().AsNoTracking()
                .Where(d => d.Circulacao!.PlanoOperacaoId != null && planoIds.Contains(d.Circulacao.PlanoOperacaoId.Value))
                .Select(d => new { d.CirculacaoId, d.Data, d.HorarioId }).ToListAsync(ct)).ToLookup(d => d.CirculacaoId, d => (d.Data, d.HorarioId));
        var regras = await db.CalendarioHorarios.IgnoreQueryFilters().Where(l => l.Horario!.Circulacao!.PlanoOperacaoId != null && planoIds.Contains(l.Horario.Circulacao.PlanoOperacaoId.Value))
            .GroupBy(l => l.Horario!.CirculacaoId).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        var ids = antes.Select(c => c.Id).ToList();
        var pedidos = await db.PedidosAlteracao.IgnoreQueryFilters().Where(x => x.CirculacaoId != null && ids.Contains(x.CirculacaoId.Value) && x.Estado == EstadoPedido.Pendente)
            .GroupBy(x => x.CirculacaoId!.Value).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        var declaracoes = await db.Declaracoes.IgnoreQueryFilters().AsNoTracking().Select(d => new { d.Id, d.Ano, d.Numero, d.Versao }).ToListAsync(ct);
        var declaracaoPorId = declaracoes.ToDictionary(d => d.Id);
        var declaracaoPorNumero = declaracoes.ToDictionary(d => (d.Ano, d.Numero));
        // Uma declaração vale para vários anos: as circulações dos outros planos em vigor, de onde se herda a declaração.
        var titulares = p.Operadores.Values.Where(o => o.Id != 0).Select(PlanoOperacao.Titular).Distinct().ToList();
        var comDeclaracao = !p.DeclaracoesDaApp || !comDados ? [] : await db.Circulacoes.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.DeclaracaoId != null && c.PlanoOperacao!.Estado == EstadoPlano.EmVigor && titulares.Contains(c.PlanoOperacao.OperadorId))
            .Select(c => new { c.PlanoOperacao!.Ano, Titular = c.PlanoOperacao.OperadorId, c.ViagemId, c.IdTic, DeclaracaoId = c.DeclaracaoId!.Value }).ToListAsync(ct);
        // Período que os planos cobrem: os dias que têm e o intervalo das importações que os preencheram.
        var lotes = antes.Select(c => c.ImportacaoId).OfType<int>().Distinct().ToList();
        var intervalos = await db.Importacoes.IgnoreQueryFilters().Where(i => lotes.Contains(i.Id) && i.DataInicio != null && i.DataFim != null)
            .Select(i => new { Inicio = i.DataInicio!.Value, Fim = i.DataFim!.Value }).ToListAsync(ct);

        var anoDcp = p.Anos[0];
        var ticPorOperador = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var horarioMudou = new Dictionary<int, int>();
        var declaracoesQueFicam = new HashSet<int>();

        foreach (var ano in p.Anos)
        {
            var (jan1, dez31) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
            var doAno = antes.Where(c => c.Ano == ano).ToList();
            // ---- Período coincidente do ano ----
            var datas = doAno.SelectMany(c => dias[c.Id]).Select(d => d.Data)
                .Concat(intervalos.SelectMany(i => new[] { i.Inicio, i.Fim })).Where(d => d >= jan1 && d <= dez31).ToList();
            DateOnly? planoDe = datas.Count > 0 ? datas.Min() : null, planoAte = datas.Count > 0 ? datas.Max() : null;
            var (fDe, fAte) = p.Dados.Inicio is null ? (DateOnly.MaxValue, DateOnly.MinValue) : PlanoOperacaoService.LimitarAoAno(ano, p.Dados.Inicio, p.Dados.Fim);
            var (de, ate) = planoDe is null ? (DateOnly.MaxValue, DateOnly.MinValue) : (fDe > planoDe.Value ? fDe : planoDe.Value, fAte < planoAte!.Value ? fAte : planoAte.Value);
            bool NoPeriodo(DateOnly d) => d >= de && d <= ate;
            if (planoDe is not null)
            {
                r.PlanoInicio = r.PlanoInicio is { } a && a < planoDe ? a : planoDe;
                r.PlanoFim = r.PlanoFim is { } b && b > planoAte ? b : planoAte;
            }
            if (de <= ate)
            {
                r.De = r.De is { } a && a < de ? a : de;
                r.Ate = r.Ate is { } b && b > ate ? b : ate;
            }

            // ---- Correspondência, por operador/grupo ----
            var linhas = p.Dados.Circulacoes.Where(x => ExcelImportService.AnosDaCirculacao(x, p.Anos).Contains(ano)).ToList();
            foreach (var x in linhas.Where(p.Conflitos.ContainsKey))
                r.Linhas.Add(new AlteracaoCirculacao
                {
                    Estado = EstadoAlteracao.Conflito, Ano = ano, ViagemId = x.ViagemId, IdTic = x.IdTic, Linha = Juntar(x.LinhaId, x.DesignacaoLinha), LinhaFicheiro = x.Linha,
                    Operador = Nome(x), HorarioDepois = Horas(x.Chegada, x.Partida), Notas = [$"não é importada: {p.Conflitos[x]}"]
                });
            var validas = linhas.Where(x => !p.Conflitos.ContainsKey(x)).ToList();
            var emConflito = linhas.Where(p.Conflitos.ContainsKey).Select(x => x.ViagemId).ToHashSet(StringComparer.Ordinal);
            var semPar = new HashSet<CirculacaoAntes>(doAno);
            foreach (var g in validas.GroupBy(x => p.Operadores.TryGetValue(x.Nif, out var o) ? PlanoOperacao.Titular(o) : 0))
            {
                var lista = g.ToList();
                var doTitular = g.Key == 0 ? [] : doAno.Where(c => c.Titular == g.Key).ToList();
                var pares = Corresponder(lista.Select(x => (x.ViagemId, x.IdTic)).ToList(), doTitular.Select(c => (c.ViagemId, c.IdTic)).ToList(), substituir);
                // Primeiro o ano mais próximo; com a mesma distância, o anterior.
                foreach (var outro in comDeclaracao.Where(c => c.Titular == g.Key && c.Ano != ano).GroupBy(c => c.Ano).OrderBy(o => Math.Abs(o.Key - ano)).ThenBy(o => o.Key))
                {
                    var doOutro = outro.ToList();
                    foreach (var (i, j) in Corresponder(lista.Select(x => (x.ViagemId, x.IdTic)).ToList(), doOutro.Select(c => (c.ViagemId, c.IdTic)).ToList(), porIdTic: true))
                        if (declaracaoPorId.TryGetValue(doOutro[j].DeclaracaoId, out var d))
                            r.Herdadas.TryAdd((lista[i], ano), (d.Id, Models.Domain.Declaracao.Formatar(d.Ano, d.Numero, d.Versao)));
                }
                for (var i = 0; i < lista.Count; i++)
                {
                    var x = lista[i];
                    var e = pares.TryGetValue(i, out var j) ? doTitular[j] : null;
                    if (e is not null)
                    {
                        semPar.Remove(e);
                        r.Anteriores[(x, ano)] = e;
                    }
                    r.Linhas.Add(Comparar(x, e, ano));
                }
            }
            foreach (var e in semPar)
            {
                var l = DoPlano(e);
                l.Estado = EstadoAlteracao.Removida;
                if (emConflito.Contains(e.ViagemId)) l.Notas.Add("consta do ficheiro, mas a linha não é importada (conflito)");
                if (e.ImportacaoId is null) l.Notas.Add("criada na aplicação (não veio de uma importação)");
                r.Linhas.Add(l);
            }

            string? Nome(ExcelCirculacao x) => p.Operadores.TryGetValue(x.Nif, out var o) ? o.Abreviatura ?? o.Designacao
                : p.Dados.Operadores.TryGetValue(x.Nif, out var f) ? f.Abreviatura ?? f.Designacao : x.OperadorNome ?? x.Nif;

            // Horários que a circulação usa no período coincidente (sem dias nesse período, todos os que tem).
            List<(HorarioAntes Horario, int Dias)> Usados(CirculacaoAntes e)
            {
                var usos = dias[e.Id].Where(d => NoPeriodo(d.Data)).GroupBy(d => d.HorarioId).ToDictionary(g => g.Key, g => g.Count());
                var lista = horarios[e.Id].Where(h => usos.Count == 0 || usos.ContainsKey(h.Id)).OrderBy(h => h.Id).ToList();
                return lista.Select(h => (h, usos.GetValueOrDefault(h.Id))).ToList();
            }

            AlteracaoCirculacao DoPlano(CirculacaoAntes e)
            {
                var usados = Usados(e);
                var l = new AlteracaoCirculacao
                {
                    Ano = ano, Operador = e.Operador, ViagemId = e.ViagemId, IdTic = e.IdTic, Linha = Juntar(e.LinhaId, e.DesignacaoLinha), CirculacaoId = e.Id, Dcp = e.IdDcp,
                    HorarioAntes = string.Join("; ", usados.GroupBy(u => u.Horario.Reais).Select(u => Horas(u.Key.Item1, u.Key.Item2) + (usados.Count > 1 ? $" ({u.Sum(v => v.Dias)} d)" : ""))),
                    PercursoAntes = string.Join(" | ", usados.Select(u => percursos.GetValueOrDefault(u.Horario.Id, "")).Distinct()),
                    DiasAntes = dias[e.Id].Count(d => NoPeriodo(d.Data)), DiasForaAntes = dias[e.Id].Count(d => !NoPeriodo(d.Data))
                };
                if (horarios[e.Id].Count(h => h.Origem == OrigemHorario.Manual) is > 0 and var manuais)
                    l.Notas.Add($"tem {manuais} horário(s) editado(s) à mão" + (substituir ? ", que não passam para o plano novo" : ""));
                if (regras.GetValueOrDefault(e.Id) is > 0 and var n)
                    l.Notas.Add($"tem {n} regra(s) de calendário ligada(s)" + (substituir ? ", que não passam para o plano novo" : ""));
                if (pedidos.GetValueOrDefault(e.Id) is > 0 and var pend)
                    l.Notas.Add($"tem {pend} pedido(s) pendente(s)");
                return l;
            }

            AlteracaoCirculacao Comparar(ExcelCirculacao x, CirculacaoAntes? e, int anoLinha)
            {
                var operador = p.Operadores.GetValueOrDefault(x.Nif);
                var l = e is null ? new AlteracaoCirculacao { Ano = anoLinha } : DoPlano(e);
                (l.Operador, l.ViagemId, l.IdTic, l.Linha, l.LinhaFicheiro) = (Nome(x), x.ViagemId, x.IdTic ?? e?.IdTic, Juntar(x.LinhaId, x.DesignacaoLinha), x.Linha);
                var horas = HorarioRegras.Preencher(x.Chegada, x.Partida, p.TempoEmbarque);
                l.HorarioDepois = Horas(x.Chegada, x.Partida);
                // Percurso a partir da paragem do TIC, como fica gravado.
                var noTic = 0;
                if (operador is not null)
                {
                    if (!ticPorOperador.TryGetValue(x.Nif, out var tic)) ticPorOperador[x.Nif] = tic = p.ParagensTic(operador).ToHashSet(StringComparer.Ordinal);
                    noTic = Math.Max(0, x.Percurso.FindIndex(tic.Contains));
                }
                l.PercursoDepois = string.Join(">", x.Percurso.Skip(noTic));
                var doFicheiro = ExcelImportService.DiasNoAno(x, anoLinha);
                l.DiasDepois = doFicheiro.Count(NoPeriodo);
                l.DiasForaDepois = doFicheiro.Count - l.DiasDepois;

                if (e is null && !comDados)
                {
                    // Sem importar circulações, as que não estão no plano ficam de fora.
                    l.Estado = EstadoAlteracao.Conflito;
                    l.Notas.Add("não existe no plano em vigor: para a criar, importe também \"Operadores e circulações\"");
                    return l;
                }
                if (e is null)
                {
                    l.Estado = EstadoAlteracao.Nova;
                    DefinirDcp(l, x, null);
                    return l;
                }
                if (e.ViagemId != x.ViagemId) l.ViagemIdAntes = e.ViagemId;

                if (comDados)
                {
                    void Campo<T>(string nome, T? a, T? b)
                    {
                        if (!EqualityComparer<T>.Default.Equals(a, b)) l.Dados.Add($"{nome}: {Texto(a)} → {Texto(b)}");
                    }
                    Campo("ID de viagem", e.ViagemId, x.ViagemId);
                    Campo("ID TIC", e.IdTic, x.IdTic);
                    if (operador is not null && operador.Id != e.OperadorId) l.Dados.Add($"operador: {e.Operador} → {Nome(x)}");
                    Campo("linha", e.LinhaId, x.LinhaId);
                    Campo("designação da linha", e.DesignacaoLinha, x.DesignacaoLinha);
                    Campo("âmbito", e.Ambito, x.Ambito ?? (substituir ? null : e.Ambito) ?? operador?.Ambito);
                    Campo("autorização", e.Autorizacao, x.Autorizacao);
                    Campo("validade da autorização", e.AutorizacaoValidade, x.AutorizacaoValidade);
                    Campo("declaração de capacidade", e.DeclaracaoCapacidade ? "sim" : "não", x.DeclaracaoCapacidade ? "sim" : "não");
                    Campo("origem", e.Origem, x.OrigemCodigo);
                    Campo("destino", e.Destino, x.DestinoCodigo);
                    Campo("tempo de embarque (min)", e.TempoEmbarqueMinutos, horas.Calculada != HoraCalculada.Nenhuma && (substituir || comHoras) ? p.TempoEmbarque : x.TempoEmbarqueMinutos);
                    l.MudaDados = l.Dados.Count > 0;
                }
                else if (operador is not null && operador.Id != e.OperadorId)
                {
                    l.Operador = e.Operador;
                    l.Notas.Add($"o ficheiro indica o operador {Nome(x)}; mantém-se {e.Operador}: para o mudar, importe também \"Operadores e circulações\"");
                }
                var usados = Usados(e);
                if (comHoras || substituir)
                    l.MudaHorario = usados.Count == 0 || usados.Any(u => u.Horario.Reais != (x.Chegada, x.Partida));
                if ((comPercurso || substituir) && (substituir || x.Percurso.Count > 0))
                    l.MudaPercurso = usados.Count == 0 || usados.Any(u => percursos.GetValueOrDefault(u.Horario.Id, "") != l.PercursoDepois);
                if (comDias || substituir)
                {
                    var tinha = dias[e.Id].Select(d => d.Data).Where(NoPeriodo).ToHashSet();
                    l.DiasNovos = doFicheiro.Where(d => NoPeriodo(d) && !tinha.Contains(d)).Select(d => d.DayNumber).ToList();
                    l.DiasRetirados = tinha.Where(d => !doFicheiro.Contains(d)).Select(d => d.DayNumber).Order().ToList();
                    l.MudaCalendario = l.DiasNovos.Count + l.DiasRetirados.Count > 0;
                    if (substituir && l.DiasForaAntes > 0) l.Notas.Add($"{l.DiasForaAntes} dia(s) do plano fora do período coincidente não passam para o plano novo");
                }
                l.Estado = l.MudaDados || l.MudaHorario || l.MudaPercurso || l.MudaCalendario ? EstadoAlteracao.Alterada : EstadoAlteracao.Igual;
                if (l.MudaHorario && e.DeclaracaoId is { } dcp) horarioMudou[dcp] = horarioMudou.GetValueOrDefault(dcp) + 1;
                DefinirDcp(l, x, e);
                return l;
            }

            // Declaração com que a circulação fica: a que já tem; sem nenhuma, a do ficheiro se existir na aplicação ou a que tem no plano de outro ano.
            void DefinirDcp(AlteracaoCirculacao l, ExcelCirculacao x, CirculacaoAntes? e)
            {
                if (!p.DeclaracoesDaApp || !comDados)
                {
                    l.Dcp = comDados ? x.IdDcp : e?.IdDcp;
                    return;
                }
                var doFicheiro = Models.Domain.Declaracao.Ler(x.IdDcp, anoDcp);
                if (e?.DeclaracaoId is { } id && declaracaoPorId.TryGetValue(id, out var atual))
                {
                    l.Dcp = e.IdDcp;
                    declaracoesQueFicam.Add(id);
                    if (doFicheiro is { } f && (f.Ano, f.Numero) != (atual.Ano, atual.Numero))
                        l.Notas.Add($"o ficheiro indica a DCP {x.IdDcp}; mantém-se a declaração {e.IdDcp} da aplicação");
                }
                else if (doFicheiro is { } f && declaracaoPorNumero.TryGetValue((f.Ano, f.Numero), out var existente))
                {
                    l.Dcp = Models.Domain.Declaracao.Formatar(existente.Ano, existente.Numero, existente.Versao);
                    declaracoesQueFicam.Add(existente.Id);
                    l.Notas.Add(e is null ? $"fica associada à declaração {l.Dcp}, indicada no ficheiro" : $"não tinha declaração na aplicação: fica associada à {l.Dcp}, indicada no ficheiro");
                }
                else if (r.Herdadas.TryGetValue((x, l.Ano), out var herdada))
                {
                    l.Dcp = herdada.Codigo;
                    declaracoesQueFicam.Add(herdada.Id);
                    l.Notas.Add($"fica na declaração {herdada.Codigo}, a que tem no plano de outro ano");
                }
                else
                {
                    l.Dcp = e?.IdDcp;
                    if (x.IdDcp is not null) l.Notas.Add($"a DCP {x.IdDcp} do ficheiro não existe na aplicação: fica sem declaração (crie-a em Declarações)");
                }
            }
        }

        // ---- Avisos gerais ----
        if (r.De is null && antes.Count > 0)
            r.Avisos.Add("O calendário do ficheiro e o dos planos em vigor não têm dias em comum: os dias não são comparados.");
        if (p.DeclaracoesDaApp)
        {
            string Codigos(IEnumerable<int> lista) => string.Join(", ", lista.Where(declaracaoPorId.ContainsKey).Select(i => declaracaoPorId[i])
                .OrderBy(d => d.Ano).ThenBy(d => d.Numero).Select(d => Models.Domain.Declaracao.Formatar(d.Ano, d.Numero, d.Versao)));
            if (horarioMudou.Count > 0)
                r.Avisos.Add($"{horarioMudou.Count} declaração(ões) têm circulações cujo horário muda; a importação mantém a associação e não altera a versão: {Codigos(horarioMudou.Keys)}.");
            var semCirculacoes = antes.Where(c => c.DeclaracaoId is not null).Select(c => c.DeclaracaoId!.Value).Distinct().Where(d => !declaracoesQueFicam.Contains(d)).ToList();
            if (substituir && semCirculacoes.Count > 0)
                r.Avisos.Add($"{semCirculacoes.Count} declaração(ões) ficam sem circulações em vigor: {Codigos(semCirculacoes)}.");
        }

        int Ordem(EstadoAlteracao e) => e switch { EstadoAlteracao.Conflito => 0, EstadoAlteracao.Removida => 1, EstadoAlteracao.Nova => 2, EstadoAlteracao.Alterada => 3, _ => 4 };
        r.Linhas = r.Linhas.OrderBy(l => l.Ano).ThenBy(l => Ordem(l.Estado)).ThenBy(l => l.Operador, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(l => l.ViagemId, StringComparer.Ordinal).ToList();
        r.Assinatura = Assinar(r, p.Sha256, planoIds);
        return r;
    }

    private static string Assinar(RelatorioAlteracoes r, string? sha, List<int> planoIds)
    {
        var sb = new StringBuilder($"{sha}|{r.Modo}|{(int)r.Partes}|{string.Join(",", planoIds.Order())}|{r.De}|{r.Ate}\n");
        foreach (var l in r.Linhas)
            sb.Append($"{(int)l.Estado}|{l.Ano}|{l.ViagemId}|{l.CirculacaoId}|{l.Diferencas}|{l.DiasAntes}|{l.DiasDepois}|{l.DiasNovos.Count}|{l.DiasRetirados.Count}|{l.HorarioAntes}|{l.PercursoAntes}|{l.Dcp}|{string.Join(";", l.Dados)}\n");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..20];
    }

    private static string Horas(TimeOnly? chegada, TimeOnly? partida) => (chegada, partida) switch
    {
        ({ } c, { } pt) => $"{c:HH\\:mm}–{pt:HH\\:mm}",
        ({ } c, null) => $"chega {c:HH\\:mm} (termina no TIC)",
        (null, { } pt) => $"parte {pt:HH\\:mm} (inicia no TIC)",
        _ => "sem horas"
    };

    private static string? Juntar(string? linha, string? designacao) =>
        linha is null ? designacao : designacao is null ? linha : $"{linha} – {designacao}";

    private static string Texto<T>(T? v) => v switch
    {
        null => "–",
        DateOnly d => d.ToString("dd/MM/yyyy"),
        Enum e => Infrastructure.EnumExtensions.DisplayName(e),
        _ => v.ToString() is { Length: > 0 } s ? s : "–"
    };
}

public static class EstadoAlteracaoExtensions
{
    /// <summary>Texto do resultado; o de "Removida" depende de o plano ser substituído ou completado.</summary>
    public static string Descrever(this EstadoAlteracao estado, bool substituir) => estado switch
    {
        EstadoAlteracao.Nova => "Nova",
        EstadoAlteracao.Removida => substituir ? "Deixa de existir" : "Só no plano",
        EstadoAlteracao.Alterada => "Alterada",
        EstadoAlteracao.Igual => "Igual",
        _ => "Não importada"
    };

    public static string Classe(this EstadoAlteracao estado) => estado switch
    {
        EstadoAlteracao.Nova => "cmp-SoGtfs", EstadoAlteracao.Removida => "cmp-Diferente", EstadoAlteracao.Alterada => "cmp-SoExcel",
        EstadoAlteracao.Igual => "cmp-Igual", _ => "text-bg-dark"
    };
}
