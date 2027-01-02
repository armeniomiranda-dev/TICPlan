using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Horário de uma circulação do plano, com o que é preciso para os indicadores.</summary>
public record HorarioPlano(int Id, TimeOnly? Chegada, TimeOnly? Partida, HoraCalculada Calculada, int? MinutosEmbarque, int? DestinoId);

/// <summary>Média de viagens por dia entre o primeiro e o último dia com operação. Feriados: só os nacionais.</summary>
public record MediasDia(double Uteis, double Sabados, double DomingosFeriados);

/// <summary>Quarto de hora com mais veículos do plano no terminal. VeiculosTerminal: de todos os operadores (só nos planos em vigor).</summary>
public record PicoPlano(DateOnly Dia, string Hora, int Veiculos, int? VeiculosTerminal);

/// <summary>Tempo no terminal por viagem, em minutos. ComEstimativa: viagens em que uma das horas não é real (iniciam ou terminam no TIC).</summary>
public record PermanenciaPlano(double Mediana, int Longas, int ComEstimativa, int Total);

/// <summary>Viagens do ano no terminal, por grupo; o operador só aparece quando não tem grupo.</summary>
public record QuotaTitular(int Id, string Nome, bool Grupo, int Viagens, bool DoPlano);

/// <summary>
/// Dados em falta ou fora de prazo, num total de circulações, horários ou operadores.
/// Problema: filtro da lista de circulações (null = sem ligação).
/// </summary>
public record VerificacaoPlano(string Nome, int Quantos, int Total, bool Grave, string Ajuda, string? Problema);

/// <summary>Indicadores calculados a partir dos dias em que as circulações se realizam (viagem = circulação × dia).</summary>
public record OperacaoPlano(int Viagens, int DiasComOperacao, DateOnly? PrimeiroDia, DateOnly? UltimoDia, int DiasSemOperacao,
    MediasDia Medias, DateOnly? DiaPico, int ViagensDiaPico, PicoPlano? Pico, PermanenciaPlano? Permanencia,
    int Origem, int Destino, int Passagem, int SemHoras, int[] Meses, double[][] SemanaHora);

/// <summary>Valores de um dos anos da comparação, só no período comum. Meses fora desse período a null.</summary>
public record AnoComparado(int Ano, int Viagens, MediasDia Medias, int ViagensDiaPico, int? VeiculosPico, double? PermanenciaMediana, int?[] Meses);

/// <summary>
/// Plano face ao do ano anterior, entre as mesmas datas nos dois anos (De e Ate, no ano do plano): um ano carregado só a
/// partir de fevereiro não faz parecer que a operação cresceu. Novas e Retiradas: circulações pelo ID de viagem.
/// No plano geral não há PlanoId nem Codigo; SoAtual e SoAnterior são os titulares que ficaram de fora.
/// </summary>
public record ComparacaoPlano(int? PlanoId, string? Codigo, DateOnly De, DateOnly Ate, AnoComparado Anterior, AnoComparado Atual, int Novas, int Retiradas,
    List<string> SoAtual, List<string> SoAnterior);

public record IndicadoresPlanoVm(OperacaoPlano Operacao, int CaisOperacionais, int PartemDoTic, List<DestinoFrequente> Destinos,
    List<QuotaTitular> Terminal, List<VerificacaoPlano> Verificacoes, ComparacaoPlano? Comparacao);

/// <summary>Plano geral de um ano na visão geral. Meses a null fora do período com operação.</summary>
public record AnoVisaoGeral(int Ano, int Viagens, int?[] Meses);

/// <summary>Variação face a um ano anterior: só titulares com plano nos dois anos e entre as mesmas datas (De e Ate, no ano do plano).</summary>
public record VariacaoVisaoGeral(int Ano, DateOnly De, DateOnly Ate, AnoComparado Anterior, AnoComparado Atual, List<string> SoAtual, List<string> SoAnterior);

/// <summary>Resumo do plano geral de um ano para a página inicial. Anteriores: os que têm planos em vigor nos dois anos anteriores, do mais recente para o mais antigo.</summary>
public record VisaoGeralPlano(int Ano, List<int> Anos, int Planos, OperacaoPlano Operacao, int CaisOperacionais, List<AnoVisaoGeral> Evolucao,
    List<VariacaoVisaoGeral> Comparacoes);

/// <summary>Indicadores de gestão do terminal para um plano de operação ou para o plano geral de um ano.</summary>
public class IndicadoresPlano(ApplicationDbContext db, OcupacaoTerminal ocupacao, ITerminalConfigProvider terminal)
{
    /// <summary>A partir destes minutos a permanência conta como longa.</summary>
    public const int MinutosLonga = 30;
    /// <summary>Anos anteriores com que a visão geral compara, no máximo.</summary>
    public const int AnosAnteriores = 2;
    private const int SlotsDia = 24 * 60 / OcupacaoTerminal.MinutosIntervalo;

    /// <summary>Indicadores de um plano, também se estiver substituído ou no lixo (sem os filtros globais).</summary>
    public async Task<IndicadoresPlanoVm?> CalcularAsync(int planoId, CancellationToken ct = default)
    {
        var plano = await db.PlanosOperacao.IgnoreQueryFilters().AsNoTracking().Include(p => p.Operador).FirstOrDefaultAsync(p => p.Id == planoId, ct);
        return plano is null ? null : await CalcularAsync(plano.Ano, [plano], geral: false, ct);
    }

    /// <summary>Indicadores do plano geral: todos os planos em vigor do ano. Null se não houver nenhum.</summary>
    public async Task<IndicadoresPlanoVm?> CalcularGeralAsync(int ano, CancellationToken ct = default)
    {
        var planos = await EmVigorAsync(ano, ct);
        return planos.Count == 0 ? null : await CalcularAsync(ano, planos, geral: true, ct);
    }

    /// <summary>
    /// Visão geral do plano de um ano e a comparação com os dois anteriores. Sem ano indicado (ou sem planos nesse ano)
    /// escolhe o atual ou, se não tiver planos em vigor, o mais próximo. Null se não houver planos em vigor.
    /// </summary>
    public async Task<VisaoGeralPlano?> VisaoGeralAsync(int? ano, CancellationToken ct = default)
    {
        var anos = await db.PlanosOperacao.Where(p => p.Estado == EstadoPlano.EmVigor).Select(p => p.Ano).Distinct().OrderByDescending(a => a).ToListAsync(ct);
        if (EscolherAno(anos, ano, DateTime.Today.Year) is not { } a) return null;

        var planos = await EmVigorAsync(a, ct);
        var dados = await DadosAsync(a, planos.Select(p => p.Id).ToList(), ct);
        var operacao = Operacao(a, dados);
        var evolucao = new List<AnoVisaoGeral> { Evolucao(a, operacao) };
        var comparacoes = new List<VariacaoVisaoGeral>();
        foreach (var anterior in anos.Where(x => x < a && x >= a - AnosAnteriores))
        {
            var doAnterior = await EmVigorAsync(anterior, ct);
            var dadosAnterior = await DadosAsync(anterior, doAnterior.Select(p => p.Id).ToList(), ct);
            evolucao.Add(Evolucao(anterior, Operacao(anterior, dadosAnterior)));
            if (await BaseComumAsync(a, planos, dados, anterior, doAnterior, dadosAnterior, ct) is not { } c) continue;
            comparacoes.Add(new VariacaoVisaoGeral(anterior, NoAno(a, c.Periodo.De), NoAno(a, c.Periodo.Ate),
                NoPeriodo(anterior, c.Antes, c.Periodo), NoPeriodo(a, c.Atual, c.Periodo), c.SoAtual, c.SoAnterior));
        }
        return new VisaoGeralPlano(a, anos, planos.Count, operacao, terminal.Atual.Operacionais.Count, evolucao, comparacoes);

        static AnoVisaoGeral Evolucao(int ano, OperacaoPlano o) => new(ano, o.Viagens, MesesComOperacao(o));
    }

    /// <summary>O ano pedido, se existir; senão o atual, o último antes dele ou, só com planos futuros, o primeiro.</summary>
    public static int? EscolherAno(IReadOnlyCollection<int> anos, int? pedido, int atual) =>
        anos.Count == 0 ? null
        : pedido is { } p && anos.Contains(p) ? p
        : anos.Any(a => a <= atual) ? anos.Where(a => a <= atual).Max() : anos.Min();

    /// <summary>Viagens por mês, a null antes do primeiro e depois do último mês com operação (não são zeros).</summary>
    public static int?[] MesesComOperacao(OperacaoPlano o) =>
        o.Meses.Select((n, i) => i + 1 >= o.PrimeiroDia?.Month && i + 1 <= o.UltimoDia?.Month ? n : (int?)null).ToArray();

    private OperacaoPlano Operacao(int ano, DadosPlano d) => Calcular(ano, d.PorId, d.Dias, d.Feriados, ocupacao.PermanenciaPorOmissao);

    private AnoComparado NoPeriodo(int ano, DadosPlano d, (int De, int Ate) periodo) =>
        NoPeriodo(ano, d.PorId, d.Dias, d.Feriados, periodo, ocupacao.PermanenciaPorOmissao);

    private Task<List<PlanoOperacao>> EmVigorAsync(int ano, CancellationToken ct) =>
        db.PlanosOperacao.AsNoTracking().Include(p => p.Operador).Where(p => p.Ano == ano && p.Estado == EstadoPlano.EmVigor).ToListAsync(ct);

    private async Task<IndicadoresPlanoVm> CalcularAsync(int ano, List<PlanoOperacao> planos, bool geral, CancellationToken ct)
    {
        var ids = planos.Select(p => p.Id).ToList();
        var dados = await DadosAsync(ano, ids, ct);
        var horarios = dados.Horarios;

        var operacao = Operacao(ano, dados);
        var emVigor = planos.All(p => p.Estado == EstadoPlano.EmVigor);
        if (emVigor && operacao.Pico is { } pico)
        {
            var noDia = await ocupacao.DoDiaAsync(pico.Dia, ct);
            operacao = operacao with { Pico = pico with { VeiculosTerminal = noDia.Intervalos.First(i => i.Hora == pico.Hora).Veiculos } };
        }

        var (partem, destinos) = await DestinosAsync(dados.PorId, dados.Dias, ct);
        return new IndicadoresPlanoVm(operacao, terminal.Atual.Operacionais.Count, partem, destinos,
            emVigor ? await QuotasAsync(ano, planos, geral, ct) : [],
            await VerificacoesAsync(ids, emVigor, horarios.Count, horarios.Count(h => h.Dados.Chegada is null && h.Dados.Partida is null),
                horarios.Count(h => !h.ComPercurso), ct),
            await CompararAsync(ano, planos, dados, geral, ct));
    }

    private record DadosPlano(List<(HorarioPlano Dados, bool ComPercurso)> Horarios, Dictionary<int, HorarioPlano> PorId,
        List<(DateOnly Data, int HorarioId)> Dias, HashSet<DateOnly> Feriados);

    private async Task<DadosPlano> DadosAsync(int ano, List<int> planoIds, CancellationToken ct)
    {
        var (inicio, fim) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
        var horarios = (await db.Horarios.IgnoreQueryFilters().Where(h => h.Circulacao!.PlanoOperacaoId != null && planoIds.Contains(h.Circulacao.PlanoOperacaoId.Value))
            .Select(h => new { Dados = new HorarioPlano(h.Id, h.Chegada, h.Partida, h.Calculada, h.Circulacao!.TempoEmbarqueMinutos, h.Circulacao.DestinoId), ComPercurso = h.Percurso.Any() })
            .ToListAsync(ct)).Select(h => (h.Dados, h.ComPercurso)).ToList();
        var dias = (await db.CirculacaoDias.IgnoreQueryFilters()
                .Where(d => d.Circulacao!.PlanoOperacaoId != null && planoIds.Contains(d.Circulacao.PlanoOperacaoId.Value) && d.Data >= inicio && d.Data <= fim)
                .Select(d => new { d.Data, d.HorarioId }).ToListAsync(ct))
            .Select(d => (d.Data, d.HorarioId)).ToList();
        var feriados = (await db.Feriados.Where(f => f.Data >= inicio && f.Data <= fim && f.FeriadoTipo!.Tipo == TipoFeriado.Nacional)
            .Select(f => f.Data).ToListAsync(ct)).ToHashSet();
        return new DadosPlano(horarios, horarios.ToDictionary(h => h.Dados.Id, h => h.Dados), dias, feriados);
    }

    /// <summary>
    /// Compara com os planos em vigor dos mesmos titulares no ano anterior; null se não houver ou se não tiverem datas em comum.
    /// No plano geral, os titulares com plano só num dos anos ficam de fora e são indicados à parte.
    /// </summary>
    private async Task<ComparacaoPlano?> CompararAsync(int ano, List<PlanoOperacao> planos, DadosPlano atual, bool geral, CancellationToken ct)
    {
        var doAnoAnterior = await EmVigorAsync(ano - 1, ct);
        if (await BaseComumAsync(ano, planos, atual, ano - 1, doAnoAnterior, null, ct) is not { } c) return null;
        var (idsAtual, idsAntes) = (c.Atuais.Select(p => p.Id).ToList(), c.Anteriores.Select(p => p.Id).ToList());

        // O ID de viagem só é único dentro do titular.
        async Task<HashSet<(int, string)>> Viagens(List<int> ids) =>
            (await db.Circulacoes.IgnoreQueryFilters().Where(c => c.PlanoOperacaoId != null && ids.Contains(c.PlanoOperacaoId.Value))
                .Select(c => new { c.PlanoOperacao!.OperadorId, c.ViagemId }).Distinct().ToListAsync(ct)).Select(c => (c.OperadorId, c.ViagemId)).ToHashSet();
        var (viagensAntes, viagensAtual) = (await Viagens(idsAntes), await Viagens(idsAtual));
        return new ComparacaoPlano(geral ? null : c.Anteriores[0].Id, geral ? null : c.Anteriores[0].Codigo, NoAno(ano, c.Periodo.De), NoAno(ano, c.Periodo.Ate),
            NoPeriodo(ano - 1, c.Antes, c.Periodo), NoPeriodo(ano, c.Atual, c.Periodo),
            viagensAtual.Except(viagensAntes).Count(), viagensAntes.Except(viagensAtual).Count(), geral ? c.SoAtual : [], geral ? c.SoAnterior : []);
    }

    private record BaseComum(List<PlanoOperacao> Atuais, List<PlanoOperacao> Anteriores, DadosPlano Atual, DadosPlano Antes, (int De, int Ate) Periodo,
        List<string> SoAtual, List<string> SoAnterior);

    /// <summary>Só os titulares com plano nos dois anos e o período em comum; null se não houver. dadosAnterior: de todos os planos do ano anterior, se já lidos.</summary>
    private async Task<BaseComum?> BaseComumAsync(int ano, List<PlanoOperacao> planos, DadosPlano atual, int anoAnterior, List<PlanoOperacao> doAnterior,
        DadosPlano? dadosAnterior, CancellationToken ct)
    {
        var (comuns, anteriores, soAtual, soAnterior) = TitularesComuns(planos, doAnterior);
        if (anteriores.Count == 0) return null;
        if (comuns.Count < planos.Count) atual = await DadosAsync(ano, comuns.Select(p => p.Id).ToList(), ct);
        var antes = dadosAnterior is not null && anteriores.Count == doAnterior.Count ? dadosAnterior
            : await DadosAsync(anoAnterior, anteriores.Select(p => p.Id).ToList(), ct);
        return PeriodoComum(antes.Dias.Select(d => d.Data), atual.Dias.Select(d => d.Data)) is { } periodo
            ? new BaseComum(comuns, anteriores, atual, antes, periodo, soAtual, soAnterior) : null;
    }

    private static DateOnly NoAno(int ano, int mesDia) => new(ano, mesDia / 100, Math.Min(mesDia % 100, DateTime.DaysInMonth(ano, mesDia / 100)));

    /// <summary>Planos dos titulares presentes nos dois anos e os nomes dos que só têm plano num deles.</summary>
    public static (List<PlanoOperacao> Atuais, List<PlanoOperacao> Anteriores, List<string> SoAtual, List<string> SoAnterior) TitularesComuns(
        IReadOnlyCollection<PlanoOperacao> atuais, IReadOnlyCollection<PlanoOperacao> anteriores)
    {
        var (a, b) = (atuais.Select(p => p.OperadorId).ToHashSet(), anteriores.Select(p => p.OperadorId).ToHashSet());
        static List<string> Nomes(IEnumerable<PlanoOperacao> planos) =>
            planos.Select(p => p.Operador is { } o ? Nome(o) : $"#{p.OperadorId}").Order().ToList();
        return (atuais.Where(p => b.Contains(p.OperadorId)).ToList(), anteriores.Where(p => a.Contains(p.OperadorId)).ToList(),
            Nomes(atuais.Where(p => !b.Contains(p.OperadorId))), Nomes(anteriores.Where(p => !a.Contains(p.OperadorId))));
    }

    private static string Nome(Operador o) => o.Abreviatura is { Length: > 0 } a ? a : o.Designacao;

    /// <summary>Mês × 100 + dia: compara datas de anos diferentes, também nos bissextos.</summary>
    private static int MesDia(DateOnly d) => d.Month * 100 + d.Day;

    /// <summary>Do início mais tardio ao fim mais cedo dos dois anos, em mês × 100 + dia; null se não se cruzam.</summary>
    public static (int De, int Ate)? PeriodoComum(IEnumerable<DateOnly> antes, IEnumerable<DateOnly> depois)
    {
        var (a, b) = (antes.Select(MesDia).ToList(), depois.Select(MesDia).ToList());
        if (a.Count == 0 || b.Count == 0) return null;
        var (de, ate) = (Math.Max(a.Min(), b.Min()), Math.Min(a.Max(), b.Max()));
        return de <= ate ? (de, ate) : null;
    }

    public static AnoComparado NoPeriodo(int ano, IReadOnlyDictionary<int, HorarioPlano> horarios, IEnumerable<(DateOnly Data, int HorarioId)> dias,
        IReadOnlySet<DateOnly> feriados, (int De, int Ate) periodo, int permanenciaPorOmissao)
    {
        var o = Calcular(ano, horarios, dias.Where(d => MesDia(d.Data) >= periodo.De && MesDia(d.Data) <= periodo.Ate).ToList(), feriados, permanenciaPorOmissao);
        return new AnoComparado(ano, o.Viagens, o.Medias, o.ViagensDiaPico, o.Pico?.Veiculos, o.Permanencia?.Mediana,
            o.Meses.Select((n, i) => i + 1 >= periodo.De / 100 && i + 1 <= periodo.Ate / 100 ? n : (int?)null).ToArray());
    }

    public static OperacaoPlano Calcular(int ano, IReadOnlyDictionary<int, HorarioPlano> horarios,
        IReadOnlyCollection<(DateOnly Data, int HorarioId)> dias, IReadOnlySet<DateOnly> feriados, int permanenciaPorOmissao)
    {
        var inicioAno = PlanoOperacao.InicioAno(ano);
        var porDia = dias.GroupBy(d => d.Data).ToDictionary(g => g.Key, g => g.Count());
        var meses = new int[12];
        var semanaHora = Enumerable.Range(0, 7).Select(_ => new double[24]).ToArray(); // linha 0 = segunda-feira
        var slots = new int[(PlanoOperacao.FimAno(ano).DayNumber - inicioAno.DayNumber + 1) * SlotsDia];
        var minutos = new List<double>();
        int origem = 0, destino = 0, passagem = 0, semHoras = 0, estimadas = 0;

        foreach (var (data, horarioId) in dias)
        {
            meses[data.Month - 1]++;
            var h = horarios[horarioId];
            if (OcupacaoTerminal.Permanencia(data, h.Chegada, h.Partida, h.MinutosEmbarque ?? permanenciaPorOmissao, h.Calculada) is not { } p)
            {
                semHoras++;
                continue;
            }
            if (p.Origem) origem++;
            else if (p.Destino) destino++;
            else passagem++;
            if (!p.Passagem) estimadas++;
            minutos.Add((p.Fim - p.Inicio).TotalMinutes);
            // Conta uma vez, na hora real: a de chegada ou, se inicia no TIC, a de partida.
            semanaHora[Linha(data)][(p.Chega ? p.Inicio : p.Fim).Hour]++;

            // Mesma regra de OcupacaoTerminal.Intervalos: presente em algum momento do quarto de hora.
            var zero = inicioAno.ToDateTime(TimeOnly.MinValue);
            var de = (int)Math.Floor((p.Inicio - zero).TotalMinutes / OcupacaoTerminal.MinutosIntervalo);
            var ate = Math.Max(de, (int)Math.Ceiling((p.Fim - zero).TotalMinutes / OcupacaoTerminal.MinutosIntervalo) - 1);
            for (var s = Math.Max(0, de); s <= ate && s < slots.Length; s++) slots[s]++;
        }

        if (porDia.Count == 0)
            return new OperacaoPlano(0, 0, null, null, 0, new MediasDia(0, 0, 0), null, 0, null, null, 0, 0, 0, 0, meses, semanaHora);

        // As médias contam só o período com operação: um plano carregado a partir de junho não é diluído pelo ano inteiro.
        var (primeiro, ultimo) = (porDia.Keys.Min(), porDia.Keys.Max());
        var diasSemana = new int[7];
        var tipos = new (int Viagens, int Dias)[3];
        for (var d = primeiro; d <= ultimo; d = d.AddDays(1))
        {
            diasSemana[Linha(d)]++;
            var t = d.DayOfWeek == DayOfWeek.Sunday || feriados.Contains(d) ? 2 : d.DayOfWeek == DayOfWeek.Saturday ? 1 : 0;
            tipos[t] = (tipos[t].Viagens + porDia.GetValueOrDefault(d), tipos[t].Dias + 1);
        }
        for (var l = 0; l < 7; l++)
            for (var h = 0; h < 24; h++)
                if (diasSemana[l] > 0) semanaHora[l][h] /= diasSemana[l];
        double Media(int t) => tipos[t].Dias == 0 ? 0 : (double)tipos[t].Viagens / tipos[t].Dias;

        var maior = porDia.OrderByDescending(x => x.Value).ThenBy(x => x.Key).First();
        PicoPlano? pico = null;
        if (slots.Max() is var max and > 0)
        {
            var s = Array.IndexOf(slots, max);
            pico = new PicoPlano(inicioAno.AddDays(s / SlotsDia),
                TimeOnly.MinValue.AddMinutes(s % SlotsDia * OcupacaoTerminal.MinutosIntervalo).ToString("HH:mm"), max, null);
        }
        minutos.Sort();
        var permanencia = minutos.Count == 0 ? null : new PermanenciaPlano(
            (minutos[(minutos.Count - 1) / 2] + minutos[minutos.Count / 2]) / 2, minutos.Count(m => m > MinutosLonga), estimadas, minutos.Count);

        return new OperacaoPlano(dias.Count, porDia.Count, primeiro, ultimo, ultimo.DayNumber - primeiro.DayNumber + 1 - porDia.Count,
            new MediasDia(Media(0), Media(1), Media(2)), maior.Key, maior.Value, pico, permanencia,
            origem, destino, passagem, semHoras, meses, semanaHora);

        static int Linha(DateOnly d) => ((int)d.DayOfWeek + 6) % 7;
    }

    private async Task<(int Partem, List<DestinoFrequente> Destinos)> DestinosAsync(Dictionary<int, HorarioPlano> horarios,
        List<(DateOnly Data, int HorarioId)> dias, CancellationToken ct)
    {
        var partem = dias.Select(d => horarios[d.HorarioId]).Where(h => h.Partida is not null && h.Calculada != HoraCalculada.Partida).ToList();
        var porParagem = partem.Where(h => h.DestinoId is not null).GroupBy(h => h.DestinoId!.Value).ToDictionary(g => g.Key, g => g.Count());
        var ids = porParagem.Keys.ToList();
        var paragens = await db.Paragens.IgnoreQueryFilters().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Nome, p.Latitude, p.Longitude }).ToListAsync(ct);
        return (partem.Count, OcupacaoTerminal.AgruparDestinos(
                paragens.Select(p => new ParagemDestino(p.Nome.Trim(), p.Latitude, p.Longitude, porParagem[p.Id])).ToList(), ocupacao.RaioDestinoMetros)
            .OrderByDescending(d => d.Viagens).ThenBy(d => d.Nome).Take(8).ToList());
    }

    /// <summary>
    /// Viagens por grupo ou operador sem grupo. Num plano: todas as visíveis do ano (planos em vigor e circulações sem
    /// plano), para dar o seu peso no terminal. No plano geral: só as dos planos.
    /// </summary>
    private async Task<List<QuotaTitular>> QuotasAsync(int ano, List<PlanoOperacao> planos, bool geral, CancellationToken ct)
    {
        var (inicio, fim) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
        var dias = db.CirculacaoDias.Where(d => d.Data >= inicio && d.Data <= fim);
        if (geral) dias = dias.Where(d => d.Circulacao!.PlanoOperacao!.Ano == ano);
        var viagens = await dias.GroupBy(d => d.Circulacao!.OperadorId).Select(g => new { g.Key, N = g.Count() }).ToListAsync(ct);
        var operadores = await db.Operadores.AsNoTracking().ToDictionaryAsync(o => o.Id, ct);
        int? titular = geral ? null : planos[0].Operador is { } o ? PlanoOperacao.Titular(o) : planos[0].OperadorId;
        return AgruparPorTitular(viagens.Select(v => (v.Key, v.N)), operadores, titular);
    }

    public static List<QuotaTitular> AgruparPorTitular(IEnumerable<(int OperadorId, int Viagens)> viagens, IReadOnlyDictionary<int, Operador> operadores, int? titularPlano) =>
        viagens.GroupBy(v => PlanoOperacao.Titular(operadores[v.OperadorId]))
            .Select(g => new QuotaTitular(g.Key, Nome(operadores[g.Key]),
                operadores[g.Key].EGrupo, g.Sum(v => v.Viagens), g.Key == titularPlano))
            .OrderByDescending(q => q.Viagens).ThenBy(q => q.Nome).ToList();

    private async Task<List<VerificacaoPlano>> VerificacoesAsync(List<int> planoIds, bool emVigor, int horarios, int semHoras, int semPercurso, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var limite = hoje.AddDays(ProblemasCirculacao.DiasAviso);
        var circ = db.Circulacoes.IgnoreQueryFilters().Where(c => c.PlanoOperacaoId != null && planoIds.Contains(c.PlanoOperacaoId.Value));
        var n = await circ.CountAsync(ct);
        var alvaras = await db.Operadores.IgnoreQueryFilters().Where(o => circ.Any(c => c.OperadorId == o.Id)).Select(o => o.AlvaraValidade).ToListAsync(ct);

        async Task<VerificacaoPlano> Circulacoes(ProblemaCirculacao p, bool grave, string ajuda) =>
            Linha(p, await circ.Where(ProblemasCirculacao.Filtro(p, hoje)).CountAsync(ct), n, grave, ajuda);
        // As circulações de planos substituídos ou no lixo não aparecem na lista de circulações: sem ligação.
        VerificacaoPlano Linha(ProblemaCirculacao p, int quantos, int total, bool grave, string ajuda) =>
            new(p.DisplayName(), quantos, total, grave, ajuda, emVigor ? p.ToString() : null);

        return
        [
            await Circulacoes(ProblemaCirculacao.SemDias, true, "Não entram em nenhum indicador nem na ocupação do terminal."),
            Linha(ProblemaCirculacao.SemHoras, semHoras, horarios, true, "Sem hora não é possível reservar cais."),
            Linha(ProblemaCirculacao.SemPercurso, semPercurso, horarios, false, "Falta a sequência de paragens."),
            await Circulacoes(ProblemaCirculacao.SemIdTic, false, "Falta a numeração do terminal."),
            await Circulacoes(ProblemaCirculacao.SemDcp, false, "Sem DCP associada."),
            await Circulacoes(ProblemaCirculacao.SemAutorizacao, false, "Autorização do serviço por preencher."),
            await Circulacoes(ProblemaCirculacao.AutorizacaoExpirada, true, "Validade anterior a hoje."),
            await Circulacoes(ProblemaCirculacao.AutorizacaoAExpirar, false, "Pedir a renovação ao operador."),
            Linha(ProblemaCirculacao.AlvaraExpirado, alvaras.Count(a => a < hoje), alvaras.Count, true, "Por empresa: o alvará é de cada operador, não do grupo."),
            Linha(ProblemaCirculacao.AlvaraAExpirar, alvaras.Count(a => a >= hoje && a <= limite), alvaras.Count, false, "Por empresa: o alvará é de cada operador, não do grupo.")
        ];
    }
}
