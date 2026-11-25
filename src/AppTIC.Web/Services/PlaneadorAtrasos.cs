using AppTIC.Web.Models.Terminal;
using Google.OrTools.Sat;

namespace AppTIC.Web.Services;

/// <summary>
/// Planeamento do terminal com atrasos simulados (OR-Tools CP-SAT). Ao contrário do planeamento do dia
/// (<see cref="CaisService"/>), as horas deixam de ser fixas: cada autocarro chega à porta na sua hora real (ETA),
/// pode ter de esperar para entrar, fica no cais o tempo necessário e não sai antes da hora publicada.
/// <list type="bullet">
/// <item>Uma só entrada e uma só saída, cada uma com capacidade de N veículos por minuto (1 = um de cada vez).</item>
/// <item>Cada cais recebe um autocarro de cada vez, entre a entrada e a saída.</item>
/// <item>Quem vem atrasado pode encurtar a permanência até ao mínimo, para recuperar o atraso; a esse mínimo soma-se
///       o tempo de circulação da matriz de tempos do cais escolhido (entrada → cais + cais → saída, em minutos).</item>
/// <item>Só entram os cais operacionais da configuração do terminal.</item>
/// <item>Objetivo: min 10·atraso à partida + 3·espera à porta + custo do cais (categoria, reserva, posição)
///       + 5 se mudar do cais do plano anterior; a desempatar, os segundos de circulação da matriz de tempos;
///       deixar um autocarro sem cais pesa muito mais do que tudo isto.</item>
/// </list>
/// </summary>
public static class PlaneadorAtrasos
{
    public const long PesoAtrasoPartida = 10;
    public const long PesoEsperaEntrada = 3;
    public const long PesoMudancaCais = 5;
    public const long PesoSemCais = 100_000;

    /// <summary>Quanto tempo, no máximo, um autocarro pode esperar à porta (e prolongar a saída).</summary>
    public const int FolgaMinutos = 240;

    public const int MaxAutocarros = 3000;

    private sealed record Opcao(int Cais, long Custo, BoolVar X);

    private sealed class Variaveis(AutocarroAtrasoDto autocarro, IntVar a, IntVar d, IntVar e, BoolVar presente, List<Opcao> opcoes)
    {
        public AutocarroAtrasoDto Autocarro { get; } = autocarro;
        public IntVar Chegada { get; } = a;
        public IntVar Permanencia { get; } = d;
        public IntVar Partida { get; } = e;
        public BoolVar Presente { get; } = presente;
        public List<Opcao> Opcoes { get; } = opcoes;
    }

    /// <summary>Erro de validação do pedido, ou null se for válido.</summary>
    public static string? Validar(PlaneamentoAtrasosPedido pedido, ConfigTerminal? configuracao = null)
    {
        var config = configuracao ?? ConfigTerminal.Omissao;
        if (pedido.Categorias is null || pedido.Autocarros is null)
            return "Indique as categorias e os autocarros a planear.";
        var categorias = CaisService.Validar(new PlaneamentoPedido(pedido.Categorias, [], pedido.UltimoRecurso, pedido.OrdemSaida), config);
        if (categorias is not null) return categorias;
        if (pedido.CapacidadeEntradaPorMinuto is < 0 or > 20 || pedido.CapacidadeSaidaPorMinuto is < 0 or > 20)
            return "A capacidade da entrada e da saída tem de estar entre 0 (sem limite) e 20 veículos por minuto.";
        if (pedido.Autocarros.Count > MaxAutocarros)
            return $"No máximo {MaxAutocarros} autocarros por planeamento.";

        var ids = pedido.Categorias.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        const int limite = 3 * 1440;
        if (pedido.Autocarros.Any(a => string.IsNullOrWhiteSpace(a.AutocarroId) || a.Categoria is null || !ids.Contains(a.Categoria) ||
                a.ChegadaPrevistaMinutos >= a.PartidaPrevistaMinutos || a.PermanenciaMinimaMinutos < 0 ||
                Math.Abs(a.EtaMinutos) > limite || Math.Abs(a.ChegadaPrevistaMinutos) > limite || Math.Abs(a.PartidaPrevistaMinutos) > limite ||
                (a.CaisFixo is { } fixo && !config.Operacional(fixo)) || a.CaisAnterior is < 1 or > CaisService.TotalCais ||
                (a.ChegadaFixaMinutos is not null && a.CaisFixo is null) ||
                (a.PartidaFixaMinutos is { } partida && (a.ChegadaFixaMinutos is not { } chegada || partida <= chegada))) ||
            pedido.Autocarros.Select(a => a.AutocarroId).Distinct(StringComparer.Ordinal).Count() != pedido.Autocarros.Count)
            return "Existem autocarros inválidos ou repetidos no planeamento com atrasos.";
        return null;
    }

    /// <summary>
    /// Permanência mínima: quem só chega precisa do tempo previsto para largar; quem parte pode encurtá-la até ao mínimo.
    /// Quem já partiu fica com a permanência que teve.
    /// </summary>
    private static int PermanenciaMinima(AutocarroAtrasoDto a)
    {
        if (a.PartidaFixaMinutos is { } partida && a.ChegadaFixaMinutos is { } chegada) return partida - chegada;
        var prevista = a.PartidaPrevistaMinutos - a.ChegadaPrevistaMinutos;
        return a.Parte ? Math.Min(prevista, a.PermanenciaMinimaMinutos) : prevista;
    }

    /// <summary>
    /// Permanência mínima num cais concreto: ao tempo mínimo de embarque soma-se o de circulação desse cais
    /// (entrada → cais + cais → saída), sem passar da permanência prevista no horário.
    /// </summary>
    private static int PermanenciaMinima(AutocarroAtrasoDto a, int cais, ConfigTerminal config)
    {
        if (!a.Parte || a.PartidaFixaMinutos is not null) return PermanenciaMinima(a);
        var prevista = a.PartidaPrevistaMinutos - a.ChegadaPrevistaMinutos;
        return Math.Min(prevista, a.PermanenciaMinimaMinutos + config.CirculacaoMinutos(cais));
    }

    /// <summary>Plano com horários simulados, ou null se os autocarros já atracados forem incompatíveis entre si.</summary>
    public static PlaneamentoAtrasos? Planear(PlaneamentoAtrasosPedido pedido, double maxSegundos = 10, ConfigTerminal? configuracao = null)
    {
        var config = configuracao ?? ConfigTerminal.Omissao;
        const long escala = CaisService.EscalaTempo;
        if (pedido.Autocarros.Count == 0)
            return new PlaneamentoAtrasos([], [], true);

        var opcoesPorCategoria = CaisService.OpcoesPorCategoria(pedido.Categorias, pedido.UltimoRecurso, pedido.OrdemSaida, config);
        var gulosa = Gulosa(pedido, opcoesPorCategoria, config);

        // 1. Criar o modelo
        var model = new CpModel();
        var horizonteMin = pedido.Autocarros.Min(a => Math.Min(a.EtaMinutos, a.ChegadaFixaMinutos ?? a.EtaMinutos));
        var horizonteMax = pedido.Autocarros.Max(a => Math.Max(a.EtaMinutos, a.PartidaPrevistaMinutos)) + 2 * FolgaMinutos;
        var porCais = config.Operacionais.ToDictionary(c => c, _ => new List<IntervalVar>());
        var entradas = new List<IntervalVar>();
        var saidas = new List<IntervalVar>();
        var objetivo = LinearExpr.NewBuilder();
        var variaveis = new List<Variaveis>();

        foreach (var autocarro in pedido.Autocarros)
        {
            var indice = variaveis.Count;
            var minima = PermanenciaMinima(autocarro);

            // 2. Definir as variáveis: entrada a, permanência d e saída e = a + d (minutos).
            // TEMPO PARADO NO CAIS: é a variável d (permanência), com mínimo PermanenciaMinima — o previsto no horário
            // ou, para quem parte, o mínimo de embarque. Por cais, esse mínimo cresce com a circulação (ver minimaNoCais).
            var a = autocarro.ChegadaFixaMinutos is { } fixa
                ? model.NewConstant(fixa)
                : model.NewIntVar(autocarro.EtaMinutos, autocarro.EtaMinutos + FolgaMinutos, $"chegada_{indice}");
            var d = model.NewIntVar(minima, Math.Max(minima, horizonteMax - horizonteMin), $"permanencia_{indice}");
            var e = model.NewIntVar(horizonteMin, horizonteMax + FolgaMinutos, $"partida_{indice}");
            model.Add(e == a + d);
            var presente = model.NewBoolVar($"com_cais_{indice}");

            // Não parte antes da hora publicada; o atraso à partida é o que passar dela.
            if (autocarro.PartidaFixaMinutos is { } partidaFixa)
                model.Add(e == partidaFixa);
            if (autocarro.Parte)
            {
                if (autocarro.PartidaFixaMinutos is null)
                    model.Add(e >= autocarro.PartidaPrevistaMinutos).OnlyEnforceIf(presente);
                var atraso = model.NewIntVar(0, horizonteMax + FolgaMinutos - autocarro.PartidaPrevistaMinutos, $"atraso_{indice}");
                model.Add(atraso >= e - autocarro.PartidaPrevistaMinutos);
                objetivo.AddTerm(atraso, PesoAtrasoPartida * escala);
            }
            // Espera à porta: a − ETA (o ETA é constante, por isso basta pesar a).
            if (autocarro.ChegadaFixaMinutos is null)
                objetivo.AddTerm(a, PesoEsperaEntrada * escala);
            objetivo.AddTerm(presente, -PesoSemCais * escala);

            // Entrada e saída únicas: no máximo N veículos por minuto. Quem já entrou (ou já saiu) não volta a passar lá.
            if (pedido.CapacidadeEntradaPorMinuto > 0 && autocarro.ChegadaFixaMinutos is null)
                entradas.Add(model.NewOptionalFixedSizeIntervalVar(a, 1, presente, $"entrada_{indice}"));
            if (pedido.CapacidadeSaidaPorMinuto > 0 && autocarro.PartidaFixaMinutos is null)
                saidas.Add(model.NewOptionalFixedSizeIntervalVar(e, 1, presente, $"saida_{indice}"));

            var possiveis = opcoesPorCategoria[autocarro.Categoria];
            if (autocarro.CaisFixo is { } caisFixo)
                possiveis = [possiveis.FirstOrDefault(o => o.Cais == caisFixo, (Cais: caisFixo, Custo: 0L))];

            var opcoes = new List<Opcao>();
            foreach (var (cais, custo) in possiveis)
            {
                // x[a,c] = 1 se o autocarro fica no cais c; o intervalo [a, e) no cais só existe quando x = 1.
                var x = model.NewBoolVar($"autocarro_{indice}_cais_{cais}");
                porCais[cais].Add(model.NewOptionalIntervalVar(a, d, e, x, $"cais_{indice}_{cais}"));
                // Matriz de tempos: neste cais a permanência cobre também a circulação (entrada → cais + cais → saída).
                // TEMPO PARADO NO CAIS (por cais): d ≥ mínimo de embarque + CirculacaoMinutos(cais), limitado ao previsto;
                // o intervalo [a, a+d) acima é o que ocupa o cais no AddNoOverlap.
                var minimaNoCais = PermanenciaMinima(autocarro, cais, config);
                if (minimaNoCais > minima) model.Add(d >= minimaNoCais).OnlyEnforceIf(x);
                var custoTotal = Custo(custo, autocarro, cais, config);
                if (custoTotal != 0) objetivo.AddTerm(x, custoTotal);
                opcoes.Add(new Opcao(cais, custo, x));
            }

            // 3. Restrições: um cais por autocarro (Σ x = presente); os já atracados têm de ficar com o seu.
            model.Add(LinearExpr.Sum(opcoes.Select(o => o.X)) == presente);
            if (autocarro.CaisFixo is not null)
                model.Add(presente == 1);
            variaveis.Add(new Variaveis(autocarro, a, d, e, presente, opcoes));
        }

        foreach (var intervalos in porCais.Values.Where(l => l.Count > 1))
            model.AddNoOverlap(intervalos);
        Porta(model, entradas, pedido.CapacidadeEntradaPorMinuto);
        Porta(model, saidas, pedido.CapacidadeSaidaPorMinuto);

        // Solução inicial (hint): a gulosa, por ordem de chegada.
        for (var i = 0; i < variaveis.Count; i++)
        {
            var v = variaveis[i];
            var g = gulosa[i];
            model.AddHint(v.Presente, g.Cais is null ? 0 : 1);
            foreach (var o in v.Opcoes) model.AddHint(o.X, o.Cais == g.Cais ? 1 : 0);
            if (g.Cais is not null)
            {
                if (v.Autocarro.ChegadaFixaMinutos is null) model.AddHint(v.Chegada, g.ChegadaMinutos);
                model.AddHint(v.Permanencia, g.PartidaMinutos - g.ChegadaMinutos);
                model.AddHint(v.Partida, g.PartidaMinutos);
            }
        }

        // 4. Objetivo e 5. resolver
        model.Minimize(objetivo);
        var solver = new CpSolver
        {
            StringParameters = $"max_time_in_seconds:{maxSegundos.ToString(System.Globalization.CultureInfo.InvariantCulture)} num_workers:8"
        };
        var status = solver.Solve(model);
        if (status == CpSolverStatus.Infeasible)
            return null;

        List<HorarioSimulado> horarios;
        if (status is CpSolverStatus.Optimal or CpSolverStatus.Feasible)
            horarios = variaveis.Select(v =>
            {
                var cais = v.Opcoes.FirstOrDefault(o => solver.BooleanValue(o.X))?.Cais;
                return cais is null
                    ? SemLugar(v.Autocarro)
                    : Horario(v.Autocarro, cais, (int)solver.Value(v.Chegada), (int)solver.Value(v.Partida));
            }).ToList();
        else
            horarios = gulosa; // sem solução no limite de tempo: fica a gulosa

        return new PlaneamentoAtrasos(horarios, horarios.Where(h => h.Cais is null).Select(h => h.AutocarroId).ToList(),
            status == CpSolverStatus.Optimal);
    }

    /// <summary>
    /// Custo de um cais no objetivo: o principal (categoria, reserva, posição e mudança face ao plano anterior) e,
    /// a desempatar, os segundos de circulação da matriz de tempos.
    /// </summary>
    private static long Custo(long custoCais, AutocarroAtrasoDto autocarro, int cais, ConfigTerminal config) =>
        (custoCais + (autocarro.CaisAnterior is { } anterior && anterior != cais ? PesoMudancaCais : 0)) * CaisService.EscalaTempo
        + config.PenalizacaoTempo(cais);

    /// <summary>Porta (entrada ou saída): no máximo <paramref name="capacidade"/> veículos no mesmo minuto.</summary>
    private static void Porta(CpModel model, List<IntervalVar> passagens, int capacidade)
    {
        if (passagens.Count <= capacidade) return;
        if (capacidade == 1)
            model.AddNoOverlap(passagens);
        else
            model.AddCumulative(capacidade).AddDemands(passagens, passagens.Select(_ => 1L));
    }

    private static HorarioSimulado Horario(AutocarroAtrasoDto a, int? cais, int chegada, int partida) =>
        new(a.AutocarroId, cais, chegada, partida,
            Math.Max(0, chegada - (a.ChegadaFixaMinutos ?? a.EtaMinutos)),
            a.Parte ? Math.Max(0, partida - a.PartidaPrevistaMinutos) : 0);

    /// <summary>Sem cais: fica com a hora real de chegada e a permanência prevista (pararia fora dos cais).</summary>
    private static HorarioSimulado SemLugar(AutocarroAtrasoDto a)
    {
        var chegada = a.ChegadaFixaMinutos ?? a.EtaMinutos;
        var partida = a.Parte ? Math.Max(a.PartidaPrevistaMinutos, chegada + PermanenciaMinima(a)) : chegada + PermanenciaMinima(a);
        return Horario(a, null, chegada, partida);
    }

    /// <summary>
    /// Solução gulosa (e de recurso): por ordem de chegada real, cada autocarro fica com o cais e a hora de entrada
    /// de menor custo, respeitando a entrada, a saída e os cais já ocupados. Os já atracados entram primeiro.
    /// </summary>
    private static List<HorarioSimulado> Gulosa(PlaneamentoAtrasosPedido pedido, Dictionary<string, List<(int Cais, long Custo)>> opcoesPorCategoria,
        ConfigTerminal config)
    {
        const long escala = CaisService.EscalaTempo;
        var ocupacao = Enumerable.Range(0, CaisService.TotalCais + 1).Select(_ => new List<(int Inicio, int Fim)>()).ToArray();
        var entradas = new Dictionary<int, int>();
        var saidas = new Dictionary<int, int>();
        var resultado = new HorarioSimulado[pedido.Autocarros.Count];
        static bool Livre(Dictionary<int, int> portas, int t, int capacidade) =>
            capacidade <= 0 || portas.GetValueOrDefault(t) < capacidade;
        static void Passar(Dictionary<int, int> portas, int t) => portas[t] = portas.GetValueOrDefault(t) + 1;

        var ordem = Enumerable.Range(0, pedido.Autocarros.Count)
            .OrderBy(i => pedido.Autocarros[i].ChegadaFixaMinutos is null ? 1 : 0)
            .ThenBy(i => pedido.Autocarros[i].ChegadaFixaMinutos ?? pedido.Autocarros[i].EtaMinutos)
            .ThenBy(i => pedido.Autocarros[i].PartidaPrevistaMinutos)
            .ThenBy(i => pedido.Autocarros[i].AutocarroId, StringComparer.Ordinal);

        foreach (var i in ordem)
        {
            var autocarro = pedido.Autocarros[i];
            var possiveis = opcoesPorCategoria[autocarro.Categoria];
            if (autocarro.CaisFixo is { } fixo)
                possiveis = [possiveis.FirstOrDefault(o => o.Cais == fixo, (Cais: fixo, Custo: 0L))];

            (int Cais, int Chegada, int Partida, long Custo)? melhor = null;
            foreach (var (cais, custoCais) in possiveis)
            {
                var custo = Custo(custoCais, autocarro, cais, config);
                var minima = PermanenciaMinima(autocarro, cais, config);
                var inicio = autocarro.ChegadaFixaMinutos ?? autocarro.EtaMinutos;
                var fimProcura = autocarro.ChegadaFixaMinutos ?? autocarro.EtaMinutos + FolgaMinutos;
                for (var t = inicio; t <= fimProcura; t++)
                {
                    if (autocarro.ChegadaFixaMinutos is null && !Livre(entradas, t, pedido.CapacidadeEntradaPorMinuto)) continue;
                    var partida = autocarro.PartidaFixaMinutos
                        ?? (autocarro.Parte ? Math.Max(t + minima, autocarro.PartidaPrevistaMinutos) : t + minima);
                    while (autocarro.PartidaFixaMinutos is null && !Livre(saidas, partida, pedido.CapacidadeSaidaPorMinuto)) partida++;
                    var (tFinal, fimFinal) = (t, partida);
                    var conflito = ocupacao[cais].Where(o => o.Inicio < fimFinal && tFinal < o.Fim).Select(o => (int?)o.Fim).Max();
                    if (conflito is { } livreA)
                    {
                        t = Math.Max(t, livreA - 1); // o cais só fica livre no fim da ocupação que colide
                        continue;
                    }

                    var atraso = autocarro.Parte ? Math.Max(0, partida - autocarro.PartidaPrevistaMinutos) : 0;
                    var total = (PesoAtrasoPartida * atraso + PesoEsperaEntrada * (t - inicio)) * escala + custo;
                    if (melhor is null || total < melhor.Value.Custo) melhor = (cais, t, partida, total);
                    break; // entrar mais tarde neste cais só piora
                }
            }

            if (melhor is not { } m)
            {
                resultado[i] = SemLugar(autocarro);
                continue;
            }
            ocupacao[m.Cais].Add((m.Chegada, m.Partida));
            if (autocarro.ChegadaFixaMinutos is null) Passar(entradas, m.Chegada);
            if (autocarro.PartidaFixaMinutos is null) Passar(saidas, m.Partida);
            resultado[i] = Horario(autocarro, m.Cais, m.Chegada, m.Partida);
        }
        return [.. resultado];
    }
}
