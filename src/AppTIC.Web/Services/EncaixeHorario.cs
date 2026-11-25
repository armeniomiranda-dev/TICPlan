using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using AppTIC.Web.Models.Terminal;
using Google.OrTools.Sat;

namespace AppTIC.Web.Services;

/// <summary>
/// Ocupação já planeada num dia: minutos desde a meia-noite desse dia (podem passar de 0–1440).
/// Categoria: a do esquema de zonamento (preenchida na avaliação).
/// </summary>
public record OcupacaoEncaixe(string Id, string Descricao, ZonaCais Zona, int Inicio, int Fim, bool Chega = true, bool Parte = true,
    string? Categoria = null);

/// <summary>Dia a avaliar e as circulações que já lá estão (sem a que se quer alterar).</summary>
public record DiaEncaixe(DateOnly Data, IReadOnlyList<OcupacaoEncaixe> Ocupacoes);

public enum CriterioEncaixe
{
    /// <summary>O horário mais próximo do pedido.</summary>
    MaisProximo,
    /// <summary>O horário mais cedo dentro da janela.</summary>
    MaisCedo
}

/// <summary>Os três esquemas de zonamento da simulação.</summary>
public enum ModoEncaixe
{
    /// <summary>Sem zonas: qualquer autocarro pode usar qualquer cais livre.</summary>
    [Display(Name = "Livre")] Livre,
    /// <summary>Zonas por região (Lisboa, Internacional, Norte, Comum de reserva).</summary>
    [Display(Name = "Por região")] Regiao,
    /// <summary>Zonas por tempo de permanência: rápidas junto à saída, esperas no fundo.</summary>
    [Display(Name = "Por permanência")] Permanencia
}

/// <summary>
/// Esquema de zonamento (igual aos da simulação, simulacao-planeador.js): categorias de cais, se vale usar, em último
/// recurso, um cais de outra categoria, e a categoria de cada autocarro (pela zona ou pelo tempo de permanência).
/// </summary>
public sealed record EsquemaEncaixe(ModoEncaixe Modo, IReadOnlyList<CategoriaCaisDto> Categorias, bool UltimoRecurso)
{
    /// <summary>Limites da categoria por permanência: até 5 min rápida, até 10 min intermédia, mais é espera.</summary>
    public const int RapidaAteMinutos = 5, IntermediaAteMinutos = 10;

    public string CategoriaDe(ZonaCais zona, int permanenciaMinutos) => Modo switch
    {
        ModoEncaixe.Livre => "Livre",
        ModoEncaixe.Regiao => zona.ToString(),
        _ => permanenciaMinutos <= RapidaAteMinutos ? "Rapida" : permanenciaMinutos <= IntermediaAteMinutos ? "Intermedia" : "Espera"
    };

    public static string Nome(string categoria) => categoria switch
    {
        "Rapida" => "Rápida (largada)",
        "Intermedia" => "Intermédia",
        "Espera" => "Espera (tomada)",
        "Norte" => "Norte de Portugal",
        _ => categoria
    };

    public static EsquemaEncaixe Para(ModoEncaixe modo, ConfigTerminal config)
    {
        switch (modo)
        {
            case ModoEncaixe.Livre:
                return new(modo, [new CategoriaCaisDto("Livre", config.Operacionais)], false);
            case ModoEncaixe.Regiao:
                return new(modo, config.CategoriasRegionais, false);
            default:
                // Cerca de um terço dos cais para cada categoria (6 + 5 + 6 com 17 cais), a partir da saída.
                var ordem = config.OrdemSaida;
                var rapidos = (int)Math.Round(ordem.Count * 6 / 17.0, MidpointRounding.AwayFromZero);
                var intermedios = (int)Math.Round(ordem.Count * 11 / 17.0, MidpointRounding.AwayFromZero);
                return new(modo,
                [
                    new CategoriaCaisDto("Rapida", [.. ordem.Take(rapidos)], Preferencia: PreferenciaCais.Saida),
                    new CategoriaCaisDto("Intermedia", [.. ordem.Skip(rapidos).Take(intermedios - rapidos)], Reserva: true),
                    new CategoriaCaisDto("Espera", [.. ordem.Skip(intermedios)], Preferencia: PreferenciaCais.Fundo)
                ], true);
        }
    }
}

/// <summary>
/// Autocarro a encaixar: horas pedidas (minutos desde a meia-noite; uma delas pode faltar), permanência quando falta uma
/// das horas, zona de cais (só no esquema por região), janela de procura (± minutos) e passo entre horários candidatos.
/// Margem: minutos livres exigidos antes e depois no cais. CapacidadePorta: veículos por minuto na entrada e na saída (0 = sem limite).
/// </summary>
public record NovoAutocarroEncaixe(
    int? ChegadaMinutos,
    int? PartidaMinutos,
    int PermanenciaMinutos,
    ZonaCais Zona,
    int JanelaMinutos = 120,
    int PassoMinutos = 5,
    CriterioEncaixe Criterio = CriterioEncaixe.MaisProximo,
    int MargemMinutos = 0,
    int CapacidadePorta = 3,
    int MaxSugestoes = 5,
    int IntervaloSugestoesMinutos = 10);

public enum VeredictoEncaixe
{
    /// <summary>Cabe à hora pedida, sem mexer em nada.</summary>
    CabeComoPedido,
    /// <summary>Não cabe à hora pedida, mas cabe noutra hora da janela sem mexer em nada.</summary>
    CabeNoutraHora,
    /// <summary>Só cabe se outras circulações mudarem de cais (as horas delas ficam iguais).</summary>
    CabeReorganizandoCais,
    /// <summary>Não há hora que sirva todos os dias; a melhor serve só parte.</summary>
    CabeEmParte,
    NaoCabe,
    /// <summary>Pedido sem horas ou sem dias.</summary>
    SemDados
}

/// <summary>Cais usado num dia (código da planta) e circulações que tiveram de mudar de cais nesse dia.</summary>
public record CaisDoDia(DateOnly Data, string Cais, int Mudancas = 0);

/// <summary>
/// Horário candidato: deslocamento face ao pedido, horas resultantes, dias em que cabe, cais usados
/// e circulações que mudam de cais (só no nível de reorganização).
/// </summary>
public record SugestaoEncaixe(
    int DeslocamentoMinutos, int? ChegadaMinutos, int? PartidaMinutos, int DiasQueCabem, int DiasTotal,
    bool ReorganizaCais, int MudancasCais, IReadOnlyList<string> Cais, IReadOnlyList<DateOnly> DiasSemLugar,
    IReadOnlyList<CaisDoDia> PorDia)
{
    public bool CabeTodos => DiasQueCabem == DiasTotal;
    public string Chegada => Hora(ChegadaMinutos);
    public string Partida => Hora(PartidaMinutos);
    public static string Hora(int? minutos) => minutos is { } m ? $"{(m % 1440 + 1440) % 1440 / 60:00}:{(m % 1440 + 1440) % 1440 % 60:00}" : "–";
}

/// <summary>Porque não cabe à hora pedida: motivo, quantos dias e alguns exemplos.</summary>
public record BloqueioEncaixe(string Motivo, int Dias, IReadOnlyList<DateOnly> Exemplos, string? Exemplo = null);

public record ResultadoEncaixe(
    VeredictoEncaixe Veredicto, string Mensagem, SugestaoEncaixe? Pedido, IReadOnlyList<SugestaoEncaixe> Sugestoes,
    IReadOnlyList<BloqueioEncaixe> Bloqueios, int DiasAvaliados, int Padroes, string? Categoria = null);

/// <summary>
/// Verifica se um autocarro (nova circulação ou alteração de horas) cabe no planeamento otimizado e sugere horários.
/// <list type="number">
/// <item>Os dias com as mesmas circulações às mesmas horas formam um padrão: cada padrão é planeado e avaliado uma só vez.</item>
/// <item>O plano de cada padrão é o planeamento otimizado do dia (<see cref="ICaisService.PlanearDia(PlaneamentoPedido)"/>)
///       no esquema de zonamento escolhido (livre, por região ou por permanência), com os cais congelados.</item>
/// <item>Níveis A e B (plano congelado): varre a janela, de passo em passo; um horário serve se, em todos os dias,
///       houver um cais possível para a categoria livre em [início − margem, fim + margem) e a entrada e a saída tiverem
///       capacidade nesse minuto. A hora é a mesma em todos os dias; o cais pode mudar de dia para dia.</item>
/// <item>Nível C (só se A e B falharem): CP-SAT em que as outras circulações podem mudar de cais, nunca de hora,
///       com o mínimo de mudanças; ninguém que tinha cais fica sem ele.</item>
/// </list>
/// </summary>
public static class EncaixeHorario
{
    /// <summary>Tempo máximo, em segundos, do nível C (reorganização de cais), somado por todos os padrões e horários.</summary>
    public const double OrcamentoReorganizacaoSegundos = 12;

    /// <summary>Tempo máximo, em segundos, para planear os padrões com o otimizador; os restantes ficam com o plano guloso.</summary>
    public const double OrcamentoPlaneamentoSegundos = 20;

    /// <summary>Limite de cada fase do otimizador por padrão: o plano do dia não precisa de ser provado ótimo para o encaixe.</summary>
    public const double MaxSegundosPorFase = 2;

    private const int MaxCandidatosReorganizacao = 6;

    private sealed record Padrao(IReadOnlyList<OcupacaoEncaixe> Ocupacoes, List<DateOnly> Dias)
    {
        /// <summary>Cais de cada ocupação no plano congelado (null = sem cais).</summary>
        public Dictionary<string, int?> Plano { get; } = [];
        /// <summary>Por cais, as ocupações do plano congelado.</summary>
        public Dictionary<int, List<OcupacaoEncaixe>> PorCais { get; } = [];
        public Dictionary<int, int> Entradas { get; } = [];
        public Dictionary<int, int> Saidas { get; } = [];
    }

    private sealed record Avaliacao(int? Cais, string? Motivo, int Mudancas = 0, string? Exemplo = null);

    public static ResultadoEncaixe Avaliar(IReadOnlyList<DiaEncaixe> dias, NovoAutocarroEncaixe novo, ICaisService cais,
        ConfigTerminal config, EsquemaEncaixe? esquema = null, bool detalhes = true)
    {
        esquema ??= EsquemaEncaixe.Para(ModoEncaixe.Regiao, config);
        if (dias.Count == 0 || (novo.ChegadaMinutos is null && novo.PartidaMinutos is null))
            return new(VeredictoEncaixe.SemDados, "Indique a chegada e/ou a partida e os dias em que a circulação se realiza.", null, [], [], 0, 0);
        if (novo.PermanenciaMinutos <= 0 && (novo.ChegadaMinutos is null || novo.PartidaMinutos is null))
            return new(VeredictoEncaixe.SemDados, "Indique o tempo de permanência.", null, [], [], 0, 0);

        var (inicio, fim) = Intervalo(novo);
        var categoria = esquema.CategoriaDe(novo.Zona, fim - inicio);
        var opcoesPorCategoria = CaisService.OpcoesPorCategoria(esquema.Categorias, esquema.UltimoRecurso, null, config);
        var opcoes = opcoesPorCategoria.GetValueOrDefault(categoria) ?? [];
        if (opcoes.Count == 0)
            return new(VeredictoEncaixe.NaoCabe, $"A categoria {EsquemaEncaixe.Nome(categoria)} não tem cais operacionais.", null, [], [], dias.Count, 0, categoria);

        var padroes = Agrupar(dias, esquema);
        // Plano otimizado de cada padrão; esgotado o orçamento (muitos padrões diferentes), o plano guloso por ordem de chegada.
        var planeamento = Stopwatch.StartNew();
        foreach (var p in padroes)
            Congelar(p, planeamento.Elapsed.TotalSeconds < OrcamentoPlaneamentoSegundos ? cais : null, esquema, opcoesPorCategoria, config);

        var passo = Math.Max(1, novo.PassoMinutos);
        var janela = Math.Max(0, novo.JanelaMinutos);
        var deslocamentos = Enumerable.Range(0, 2 * (janela / passo) + 1).Select(i => -(janela / passo) * passo + i * passo).ToList();
        if (!deslocamentos.Contains(0)) deslocamentos.Add(0);
        var ordenados = Ordenar(deslocamentos, novo.Criterio);

        // Níveis A e B: plano congelado, cada horário candidato.
        var avaliados = new Dictionary<int, (SugestaoEncaixe Sugestao, Dictionary<Padrao, Avaliacao> PorPadrao)>();
        foreach (var delta in ordenados)
        {
            var porPadrao = padroes.ToDictionary(p => p, p => Congelado(p, inicio + delta, fim + delta, novo, categoria, opcoes, config, detalhes));
            avaliados[delta] = (Sugestao(delta, novo, padroes, porPadrao, config, reorganiza: false), porPadrao);
        }

        var pedido = avaliados[0].Sugestao;
        var bloqueios = Bloqueios(padroes, avaliados[0].PorPadrao);
        var completos = Escolher(ordenados.Select(d => avaliados[d].Sugestao).Where(s => s.CabeTodos), novo);
        var total = dias.Count;

        if (pedido.CabeTodos)
            return new(VeredictoEncaixe.CabeComoPedido, $"Cabe à hora pedida em todos os {total} dia(s), sem mexer no planeamento.",
                pedido, completos.Where(s => s.DeslocamentoMinutos != 0).Prepend(pedido).Take(novo.MaxSugestoes).ToList(), [], total, padroes.Count, categoria);
        if (completos.Count > 0)
            return new(VeredictoEncaixe.CabeNoutraHora,
                $"Não cabe à hora pedida em {total - pedido.DiasQueCabem} de {total} dia(s). Cabe sem mexer no planeamento, por exemplo às {Horas(completos[0])}.",
                pedido, completos, bloqueios, total, padroes.Count, categoria);

        // Nível C: as outras circulações podem mudar de cais (mantendo as horas), começando pelos horários que servem mais dias.
        var relogio = Stopwatch.StartNew();
        var reorganizados = new List<SugestaoEncaixe>();
        foreach (var delta in ordenados.OrderByDescending(d => avaliados[d].Sugestao.DiasQueCabem).ThenBy(ordenados.IndexOf)
                     .Take(MaxCandidatosReorganizacao))
        {
            if (relogio.Elapsed.TotalSeconds > OrcamentoReorganizacaoSegundos) break;
            var porPadrao = new Dictionary<Padrao, Avaliacao>(avaliados[delta].PorPadrao);
            var falhou = false;
            foreach (var p in padroes.Where(p => porPadrao[p].Cais is null))
            {
                var restante = OrcamentoReorganizacaoSegundos - relogio.Elapsed.TotalSeconds;
                var r = restante <= 0.2 ? null : Reorganizar(p, inicio + delta, fim + delta, novo, opcoes, opcoesPorCategoria, Math.Min(restante, 4));
                if (r is null) { falhou = true; break; }
                porPadrao[p] = r;
            }
            if (falhou) continue;
            reorganizados.Add(Sugestao(delta, novo, padroes, porPadrao, config, reorganiza: true));
            if (reorganizados.Count >= 3) break;
        }
        if (reorganizados.Count > 0)
        {
            var melhor = reorganizados.OrderBy(s => s.MudancasCais).ThenBy(s => ordenados.IndexOf(s.DeslocamentoMinutos)).ToList();
            return new(VeredictoEncaixe.CabeReorganizandoCais,
                $"Sem mexer no planeamento não cabe em todos os dias. Cabe às {Horas(melhor[0])} se {melhor[0].MudancasCais} circulação(ões)-dia mudarem de cais (as horas delas não mudam).",
                pedido, melhor, bloqueios, total, padroes.Count, categoria);
        }

        var parciais = Escolher(ordenados.Select(d => avaliados[d].Sugestao).Where(s => s.DiasQueCabem > 0)
            .OrderByDescending(s => s.DiasQueCabem).ThenBy(s => ordenados.IndexOf(s.DeslocamentoMinutos)), novo);
        if (parciais.Count > 0)
            return new(VeredictoEncaixe.CabeEmParte,
                $"Nenhuma hora da janela serve os {total} dia(s). A melhor, {Horas(parciais[0])}, serve {parciais[0].DiasQueCabem} dia(s).",
                pedido, parciais, bloqueios, total, padroes.Count, categoria);
        return new(VeredictoEncaixe.NaoCabe, $"Não cabe em nenhum dia, a nenhuma hora entre −{janela} e +{janela} minutos.",
            pedido, [], bloqueios, total, padroes.Count, categoria);
    }

    /// <summary>Intervalo pedido no cais: chegada → partida; sem uma delas, a permanência antes da partida ou depois da chegada.</summary>
    public static (int Inicio, int Fim) Intervalo(NovoAutocarroEncaixe novo)
    {
        var inicio = novo.ChegadaMinutos ?? novo.PartidaMinutos!.Value - novo.PermanenciaMinutos;
        var fim = novo.PartidaMinutos ?? novo.ChegadaMinutos!.Value + novo.PermanenciaMinutos;
        if (fim <= inicio) fim += 1440;
        return (inicio, fim);
    }

    private static string Horas(SugestaoEncaixe s) =>
        s.ChegadaMinutos is not null && s.PartidaMinutos is not null ? $"{s.Chegada}–{s.Partida}"
        : s.PartidaMinutos is not null ? $"{s.Partida} (partida)" : $"{s.Chegada} (chegada)";

    private static List<int> Ordenar(List<int> deslocamentos, CriterioEncaixe criterio) => criterio == CriterioEncaixe.MaisCedo
        ? deslocamentos.Order().ToList()
        : deslocamentos.OrderBy(Math.Abs).ThenBy(d => d).ToList();

    /// <summary>Até MaxSugestoes horários, afastados entre si pelo menos IntervaloSugestoesMinutos, pela ordem dada.</summary>
    private static List<SugestaoEncaixe> Escolher(IEnumerable<SugestaoEncaixe> sugestoes, NovoAutocarroEncaixe novo)
    {
        var escolhidas = new List<SugestaoEncaixe>();
        foreach (var s in sugestoes)
        {
            if (escolhidas.Any(e => Math.Abs(e.DeslocamentoMinutos - s.DeslocamentoMinutos) < novo.IntervaloSugestoesMinutos)) continue;
            escolhidas.Add(s);
            if (escolhidas.Count >= novo.MaxSugestoes) break;
        }
        return escolhidas;
    }

    /// <summary>Atribui a categoria do esquema a cada ocupação e junta os dias com as mesmas ocupações.</summary>
    private static List<Padrao> Agrupar(IReadOnlyList<DiaEncaixe> dias, EsquemaEncaixe esquema)
    {
        var porAssinatura = new Dictionary<string, Padrao>(StringComparer.Ordinal);
        foreach (var dia in dias.OrderBy(d => d.Data))
        {
            var ocupacoes = dia.Ocupacoes.Where(o => o.Fim > o.Inicio)
                .Select(o => o with { Categoria = esquema.CategoriaDe(o.Zona, o.Fim - o.Inicio) })
                .OrderBy(o => o.Inicio).ThenBy(o => o.Fim).ThenBy(o => o.Categoria, StringComparer.Ordinal).ThenBy(o => o.Id, StringComparer.Ordinal)
                .ToList();
            var sb = new StringBuilder();
            foreach (var o in ocupacoes) sb.Append(o.Inicio).Append(',').Append(o.Fim).Append(',').Append(o.Categoria)
                .Append(o.Chega ? 'c' : '-').Append(o.Parte ? 'p' : '-').Append(';');
            var chave = sb.ToString();
            if (porAssinatura.TryGetValue(chave, out var p)) p.Dias.Add(dia.Data);
            else porAssinatura[chave] = new Padrao(ocupacoes, [dia.Data]);
        }
        return [.. porAssinatura.Values];
    }

    /// <summary>Plano otimizado do padrão (os cais ficam congelados) e contagem de passagens na entrada e na saída por minuto.</summary>
    private static void Congelar(Padrao p, ICaisService? cais, EsquemaEncaixe esquema,
        Dictionary<string, List<(int Cais, long Custo)>> opcoes, ConfigTerminal config)
    {
        var autocarros = p.Ocupacoes.Select((o, i) => new AutocarroPlanoDto(i.ToString(CultureInfo.InvariantCulture), o.Categoria!, o.Inicio, o.Fim)).ToList();
        PlaneamentoDia? plano = null;
        if (p.Ocupacoes.Count > 0 && cais is not null)
        {
            // Sem solução no limite de tempo (ou cais fixos incompatíveis), fica o plano guloso.
            try { plano = cais.PlanearDia(new PlaneamentoPedido(esquema.Categorias, autocarros, esquema.UltimoRecurso, config.OrdemSaida), MaxSegundosPorFase); }
            catch (InvalidOperationException) { plano = null; }
        }
        if (p.Ocupacoes.Count > 0 && plano is null) plano = Gulosa(autocarros, opcoes, config);
        var alocado = plano?.Alocacoes.ToDictionary(a => a.AutocarroId, a => a.Cais) ?? [];
        for (var i = 0; i < p.Ocupacoes.Count; i++)
        {
            var o = p.Ocupacoes[i];
            int? c = alocado.TryGetValue(autocarros[i].AutocarroId, out var n) ? n : null;
            p.Plano[o.Id] = c;
            if (c is { } k)
            {
                if (!p.PorCais.TryGetValue(k, out var lista)) p.PorCais[k] = lista = [];
                lista.Add(o);
            }
            if (o.Chega) p.Entradas[o.Inicio] = p.Entradas.GetValueOrDefault(o.Inicio) + 1;
            if (o.Parte) p.Saidas[o.Fim] = p.Saidas.GetValueOrDefault(o.Fim) + 1;
        }
    }

    /// <summary>Plano guloso (como o provisório da simulação): por ordem de chegada, o cais livre de menor custo.</summary>
    private static PlaneamentoDia Gulosa(IReadOnlyList<AutocarroPlanoDto> autocarros, Dictionary<string, List<(int Cais, long Custo)>> opcoes,
        ConfigTerminal config)
    {
        var livreA = new Dictionary<int, int>();
        var alocacoes = new List<AlocacaoResposta>();
        var sem = new List<string>();
        foreach (var a in autocarros.OrderBy(a => a.ChegadaMinutos).ThenBy(a => a.PartidaMinutos))
        {
            var cais = (opcoes.GetValueOrDefault(a.Categoria) ?? [])
                .OrderBy(o => o.Custo).ThenBy(o => config.PenalizacaoTempo(o.Cais))
                .Select(o => (int?)o.Cais).FirstOrDefault(c => livreA.GetValueOrDefault(c!.Value, int.MinValue) <= a.ChegadaMinutos);
            if (cais is { } c)
            {
                livreA[c] = a.PartidaMinutos;
                alocacoes.Add(new AlocacaoResposta(a.AutocarroId, c));
            }
            else sem.Add(a.AutocarroId);
        }
        return new PlaneamentoDia(alocacoes, sem, false);
    }

    private static bool Chega(NovoAutocarroEncaixe n) => n.ChegadaMinutos is not null;
    private static bool Parte(NovoAutocarroEncaixe n) => n.PartidaMinutos is not null;

    private static string? Porta(Padrao p, int inicio, int fim, NovoAutocarroEncaixe novo)
    {
        if (novo.CapacidadePorta <= 0) return null;
        if (Chega(novo) && p.Entradas.GetValueOrDefault(inicio) >= novo.CapacidadePorta)
            return $"Entrada sem capacidade às {SugestaoEncaixe.Hora(inicio)} ({novo.CapacidadePorta} veículos por minuto).";
        if (Parte(novo) && p.Saidas.GetValueOrDefault(fim) >= novo.CapacidadePorta)
            return $"Saída sem capacidade às {SugestaoEncaixe.Hora(fim)} ({novo.CapacidadePorta} veículos por minuto).";
        return null;
    }

    /// <summary>Níveis A/B: o primeiro cais livre (o de menor custo) com o plano congelado; senão, o motivo.</summary>
    private static Avaliacao Congelado(Padrao p, int inicio, int fim, NovoAutocarroEncaixe novo, string categoria,
        List<(int Cais, long Custo)> opcoes, ConfigTerminal config, bool detalhes)
    {
        if (Porta(p, inicio, fim, novo) is { } porta) return new(null, porta);
        var (de, ate) = (inicio - novo.MargemMinutos, fim + novo.MargemMinutos);
        OcupacaoEncaixe? primeiroConflito = null;
        foreach (var (c, _) in opcoes.OrderBy(o => o.Custo).ThenBy(o => config.PenalizacaoTempo(o.Cais)).ThenBy(o => o.Cais))
        {
            var conflito = p.PorCais.GetValueOrDefault(c)?.Where(o => o.Inicio < ate && de < o.Fim).MinBy(o => o.Inicio);
            if (conflito is null) return new(c, null);
            primeiroConflito ??= conflito;
        }
        var lista = config.Codigos(opcoes.Select(o => o.Cais));
        var exemplo = primeiroConflito is null ? null
            : $"{(detalhes ? primeiroConflito.Descricao : "outra circulação")}, {SugestaoEncaixe.Hora(primeiroConflito.Inicio)}–{SugestaoEncaixe.Hora(primeiroConflito.Fim)}";
        return new(null, $"Cais possíveis para a categoria {EsquemaEncaixe.Nome(categoria)} ({lista}) todos ocupados entre {SugestaoEncaixe.Hora(inicio)} e {SugestaoEncaixe.Hora(fim)}.",
            Exemplo: exemplo);
    }

    /// <summary>
    /// Nível C (CP-SAT): horas de todos fixas; cada circulação com cais no plano congelado continua com um cais possível
    /// para a sua categoria, o autocarro novo tem de ter um; minimiza as mudanças de cais face ao plano congelado.
    /// </summary>
    private static Avaliacao? Reorganizar(Padrao p, int inicio, int fim, NovoAutocarroEncaixe novo,
        List<(int Cais, long Custo)> opcoesNovo, Dictionary<string, List<(int Cais, long Custo)>> opcoesPorCategoria, double maxSegundos)
    {
        if (Porta(p, inicio, fim, novo) is not null) return null;
        var model = new CpModel();
        var porCais = new Dictionary<int, List<IntervalVar>>();
        void Juntar(int c, IntervalVar i)
        {
            if (!porCais.TryGetValue(c, out var l)) porCais[c] = l = [];
            l.Add(i);
        }

        var mudancas = new List<ILiteral>();
        var (de, ate) = (inicio - novo.MargemMinutos, fim + novo.MargemMinutos);
        foreach (var o in p.Ocupacoes)
        {
            if (p.Plano.GetValueOrDefault(o.Id) is not { } atual) continue; // sem cais no plano: continua sem cais
            var possiveis = opcoesPorCategoria.GetValueOrDefault(o.Categoria!) ?? [];
            if (!possiveis.Any(x => x.Cais == atual)) possiveis = [.. possiveis, (atual, 0L)];
            var xs = new List<BoolVar>();
            foreach (var (c, _) in possiveis)
            {
                var x = model.NewBoolVar("");
                Juntar(c, model.NewOptionalFixedSizeIntervalVar(o.Inicio, o.Fim - o.Inicio, x, ""));
                xs.Add(x);
                if (c == atual) { model.AddHint(x, 1); mudancas.Add(x.Not()); }
                else model.AddHint(x, 0);
            }
            model.AddExactlyOne(xs);
        }

        var novos = new List<(int Cais, BoolVar X)>();
        foreach (var (c, _) in opcoesNovo)
        {
            var x = model.NewBoolVar("");
            Juntar(c, model.NewOptionalFixedSizeIntervalVar(de, ate - de, x, ""));
            novos.Add((c, x));
        }
        model.AddExactlyOne(novos.Select(n => n.X));
        foreach (var l in porCais.Values.Where(l => l.Count > 1)) model.AddNoOverlap(l);
        model.Minimize(LinearExpr.Sum(mudancas));

        var solver = new CpSolver
        {
            StringParameters = $"max_time_in_seconds:{maxSegundos.ToString(CultureInfo.InvariantCulture)} num_workers:8"
        };
        var status = solver.Solve(model);
        if (status is not (CpSolverStatus.Optimal or CpSolverStatus.Feasible)) return null;
        var escolhido = novos.First(n => solver.BooleanValue(n.X)).Cais;
        return new(escolhido, null, (int)Math.Round(solver.ObjectiveValue));
    }

    private static SugestaoEncaixe Sugestao(int delta, NovoAutocarroEncaixe novo, List<Padrao> padroes,
        Dictionary<Padrao, Avaliacao> porPadrao, ConfigTerminal config, bool reorganiza)
    {
        var porDia = padroes.SelectMany(p => p.Dias.Select(d => (Dia: d, A: porPadrao[p]))).OrderBy(x => x.Dia).ToList();
        var comCais = porDia.Where(x => x.A.Cais is not null).ToList();
        return new SugestaoEncaixe(delta,
            novo.ChegadaMinutos is { } c ? c + delta : null,
            novo.PartidaMinutos is { } pt ? pt + delta : null,
            comCais.Count, porDia.Count, reorganiza,
            comCais.Sum(x => x.A.Mudancas),
            comCais.Select(x => x.A.Cais!.Value).Distinct().Order().Select(config.Nome).ToList(),
            porDia.Where(x => x.A.Cais is null).Select(x => x.Dia).ToList(),
            comCais.Select(x => new CaisDoDia(x.Dia, config.Nome(x.A.Cais!.Value), x.A.Mudancas)).ToList());
    }

    private static List<BloqueioEncaixe> Bloqueios(List<Padrao> padroes, Dictionary<Padrao, Avaliacao> porPadrao) =>
        padroes.Where(p => porPadrao[p].Motivo is not null)
            .GroupBy(p => porPadrao[p].Motivo!)
            .Select(g => (Motivo: g.Key, Dias: g.SelectMany(p => p.Dias).Order().ToList(), porPadrao[g.First()].Exemplo))
            .OrderByDescending(g => g.Dias.Count)
            .Select(g => new BloqueioEncaixe(g.Motivo, g.Dias.Count, g.Dias.Take(5).ToList(), g.Exemplo))
            .ToList();
}
