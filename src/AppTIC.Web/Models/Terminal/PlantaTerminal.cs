using System.Globalization;
using System.Text.Json;

namespace AppTIC.Web.Models.Terminal;

public enum TipoLugar
{
    /// <summary>Cais de embarque em dente de serra (C1–C8): entrada direta.</summary>
    Embarque,
    /// <summary>Estacionamento prolongado paralelo ao muro (P1): o autocarro ultrapassa o lugar e recua.</summary>
    EstacionamentoParalelo,
    /// <summary>Estacionamento prolongado em espinha (P2–P30): o autocarro ultrapassa o lugar e recua.</summary>
    EstacionamentoEspinha
}

/// <summary>
/// Parâmetros da matriz de tempos do piso 0. Os valores por omissão são os da folha "Matriz de tempos – Terminal
/// Rodoviário (piso 0)"; a marcha atrás e a ligação da rotunda ao canal são pressupostos, a ajustar com medições reais.
/// </summary>
public record ParametrosTerminal(
    double VelocidadeFrenteKmH = 8,
    double VelocidadeMarchaAtrasKmH = 3,
    double TempoFixoMarchaAtrasSegundos = 10,
    double PercursoMarchaAtrasMetros = 20,
    double DistanciaEntradaCanalMetros = 18);

/// <summary>
/// Lugar do piso 0 (cais de embarque ou estacionamento prolongado), numerado de poente para nascente.
/// DistanciaCanalMetros: do início do canal até ao cais (nos lugares de marcha atrás, até ao ponto onde o autocarro para
/// antes de recuar). DistanciaSaidaMetros: do cais ao limite nascente da cobertura. X/Y: frente do autocarro parado (m).
/// </summary>
public record LugarTerminal(int Numero, string Codigo, TipoLugar Tipo, double DistanciaCanalMetros, double DistanciaSaidaMetros, double X, double Y)
{
    public bool MarchaAtras => Tipo != TipoLugar.Embarque;
}

/// <summary>Planta do piso 0 lida do DWG (1.05 Planta do piso 0): 8 cais de embarque e 30 lugares de estacionamento prolongado.</summary>
public static class PlantaTerminal
{
    public const int TotalLugares = 38;

    /// <summary>Sem configuração guardada: os 8 cais de embarque e os 9 primeiros lugares de estacionamento (17 cais).</summary>
    public static readonly IReadOnlyList<int> OperacionaisPorOmissao = [.. Enumerable.Range(1, 17)];

    public static readonly IReadOnlyList<LugarTerminal> Lugares =
    [
        new(1, "C1", TipoLugar.Embarque, 24.9, 141.0, 133.8, 95.5),
        new(2, "C2", TipoLugar.Embarque, 41.6, 124.3, 150.5, 95.5),
        new(3, "C3", TipoLugar.Embarque, 62.4, 103.5, 171.3, 95.5),
        new(4, "C4", TipoLugar.Embarque, 79.1, 86.8, 188.0, 95.5),
        new(5, "C5", TipoLugar.Embarque, 99.9, 66.0, 208.8, 95.5),
        new(6, "C6", TipoLugar.Embarque, 116.6, 49.3, 225.5, 95.5),
        new(7, "C7", TipoLugar.Embarque, 137.4, 28.5, 246.3, 95.5),
        new(8, "C8", TipoLugar.Embarque, 154.1, 11.8, 263.0, 95.5),
        new(9, "P1", TipoLugar.EstacionamentoParalelo, 50.0, 130.5, 145.0, 110.0),
        new(10, "P2", TipoLugar.EstacionamentoEspinha, 67.6, 113.1, 161.7, 103.6),
        new(11, "P3", TipoLugar.EstacionamentoEspinha, 71.6, 109.2, 165.7, 104.4),
        new(12, "P4", TipoLugar.EstacionamentoEspinha, 75.6, 105.2, 169.6, 105.1),
        new(13, "P5", TipoLugar.EstacionamentoEspinha, 79.6, 101.3, 173.5, 105.9),
        new(14, "P6", TipoLugar.EstacionamentoEspinha, 83.6, 97.4, 177.4, 106.7),
        new(15, "P7", TipoLugar.EstacionamentoEspinha, 87.6, 93.5, 181.3, 107.4),
        new(16, "P8", TipoLugar.EstacionamentoEspinha, 91.6, 89.6, 185.2, 108.2),
        new(17, "P9", TipoLugar.EstacionamentoEspinha, 95.5, 85.7, 189.1, 108.9),
        new(18, "P10", TipoLugar.EstacionamentoEspinha, 99.5, 81.7, 193.1, 109.7),
        new(19, "P11", TipoLugar.EstacionamentoEspinha, 103.5, 77.8, 197.0, 110.5),
        new(20, "P12", TipoLugar.EstacionamentoEspinha, 107.5, 73.9, 200.9, 111.2),
        new(21, "P13", TipoLugar.EstacionamentoEspinha, 111.5, 70.0, 204.8, 112.0),
        new(22, "P14", TipoLugar.EstacionamentoEspinha, 115.5, 66.1, 208.7, 112.7),
        new(23, "P15", TipoLugar.EstacionamentoEspinha, 119.5, 62.2, 212.6, 113.5),
        new(24, "P16", TipoLugar.EstacionamentoEspinha, 123.5, 58.3, 216.6, 114.3),
        new(25, "P17", TipoLugar.EstacionamentoEspinha, 127.4, 54.3, 220.5, 115.0),
        new(26, "P18", TipoLugar.EstacionamentoEspinha, 131.4, 50.4, 224.4, 115.8),
        new(27, "P19", TipoLugar.EstacionamentoEspinha, 135.4, 46.5, 228.3, 116.5),
        new(28, "P20", TipoLugar.EstacionamentoEspinha, 139.4, 42.6, 232.2, 117.3),
        new(29, "P21", TipoLugar.EstacionamentoEspinha, 143.4, 38.7, 236.1, 118.1),
        new(30, "P22", TipoLugar.EstacionamentoEspinha, 147.4, 34.8, 240.1, 118.8),
        new(31, "P23", TipoLugar.EstacionamentoEspinha, 151.4, 30.8, 244.0, 119.6),
        new(32, "P24", TipoLugar.EstacionamentoEspinha, 155.4, 26.9, 247.9, 120.3),
        new(33, "P25", TipoLugar.EstacionamentoEspinha, 159.4, 23.0, 251.8, 121.1),
        new(34, "P26", TipoLugar.EstacionamentoEspinha, 163.3, 19.1, 255.7, 121.8),
        new(35, "P27", TipoLugar.EstacionamentoEspinha, 167.3, 15.2, 259.6, 122.6),
        new(36, "P28", TipoLugar.EstacionamentoEspinha, 171.3, 11.3, 263.5, 123.4),
        new(37, "P29", TipoLugar.EstacionamentoEspinha, 175.3, 6.9, 267.5, 124.1),
        new(38, "P30", TipoLugar.EstacionamentoEspinha, 179.3, 3.0, 271.4, 124.9)
    ];

    public static LugarTerminal Lugar(int numero) => Lugares[numero - 1];

    /// <summary>Comprimento máximo de um alias.</summary>
    public const int MaxAlias = 30;

    /// <summary>
    /// "C1–C4, P1": números de cais agrupados por intervalos do mesmo tipo. Os lugares com alias aparecem pelo alias,
    /// um a um (não entram nos intervalos).
    /// </summary>
    public static string FormatarCais(IEnumerable<int> numeros, IReadOnlyDictionary<int, string>? alias = null)
    {
        var ordenados = numeros.Where(n => n is >= 1 and <= TotalLugares).Distinct().Order().ToList();
        bool TemAlias(int n) => alias?.ContainsKey(n) == true;
        var partes = new List<string>();
        for (var i = 0; i < ordenados.Count; i++)
        {
            if (TemAlias(ordenados[i]))
            {
                partes.Add(alias![ordenados[i]]);
                continue;
            }
            var j = i;
            while (j + 1 < ordenados.Count && ordenados[j + 1] == ordenados[j] + 1 && !TemAlias(ordenados[j + 1]) &&
                   Lugar(ordenados[j + 1]).Codigo[0] == Lugar(ordenados[i]).Codigo[0]) j++;
            partes.Add(j > i ? $"{Lugar(ordenados[i]).Codigo}–{Lugar(ordenados[j]).Codigo}" : Lugar(ordenados[i]).Codigo);
            i = j;
        }
        return partes.Count == 0 ? "—" : string.Join(", ", partes);
    }

    /// <summary>
    /// Limpa e valida os alias (número do lugar → nome): sem espaços nas pontas, vazio = sem alias. Erro se algum for
    /// longo de mais, repetido (sem distinguir maiúsculas) ou igual ao código de outro lugar (ex.: chamar "C2" ao P5).
    /// </summary>
    public static (Dictionary<int, string> Alias, string? Erro) ValidarAlias(IEnumerable<KeyValuePair<int, string?>> entrada)
    {
        var alias = new Dictionary<int, string>();
        foreach (var (numero, valor) in entrada)
        {
            if (numero is < 1 or > TotalLugares) continue;
            var nome = string.Join(' ', (valor ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (nome.Length == 0 || nome == Lugar(numero).Codigo) continue;
            if (nome.Length > MaxAlias)
                return (alias, $"O alias de {Lugar(numero).Codigo} tem mais de {MaxAlias} caracteres.");
            alias[numero] = nome;
        }
        var codigos = Lugares.ToDictionary(l => l.Codigo, l => l.Numero, StringComparer.OrdinalIgnoreCase);
        foreach (var (numero, nome) in alias)
            if (codigos.TryGetValue(nome, out var outro) && outro != numero)
                return (alias, $"O alias \"{nome}\" de {Lugar(numero).Codigo} é o código de outro lugar.");
        var repetido = alias.GroupBy(a => a.Value, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (repetido is not null)
            return (alias, $"O alias \"{repetido.Key}\" está repetido ({string.Join(", ", repetido.Select(a => Lugar(a.Key).Codigo))}).");
        return (alias, null);
    }

    public static string? AliasParaJson(IReadOnlyDictionary<int, string> alias) =>
        alias.Count == 0 ? null : JsonSerializer.Serialize(alias.OrderBy(a => a.Key).ToDictionary(a => a.Key.ToString(CultureInfo.InvariantCulture), a => a.Value));

    /// <summary>Lê os alias guardados (JSON); um texto ilegível conta como sem alias.</summary>
    public static Dictionary<int, string> AliasDeJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            var lido = JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? [];
            return ValidarAlias(lido.Select(p => new KeyValuePair<int, string?>(
                int.TryParse(p.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0, p.Value))).Alias;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

/// <summary>
/// Lugar com os tempos da matriz já calculados, como é enviado à simulação. Nome: o alias, se tiver, ou o código.
/// </summary>
public record LugarTerminalDto(
    int Numero, string Codigo, string? Alias, string Nome, string Tipo, bool MarchaAtras, bool Operacional,
    double DistanciaEntradaMetros, double DistanciaSaidaMetros,
    double TempoEntradaSegundos, double TempoSaidaSegundos, double ManobraSegundos, double X, double Y);

public record TerminalDto(ParametrosTerminal Parametros, IReadOnlyList<LugarTerminalDto> Lugares, IReadOnlyList<int> OrdemSaida);

/// <summary>
/// Configuração do terminal usada pelos modelos de simulação: os cais operacionais e a matriz de tempos
/// (entrada → cais e cais → saída) calculada com os parâmetros em vigor. Imutável.
/// </summary>
public sealed class ConfigTerminal
{
    private readonly bool[] _operacional = new bool[PlantaTerminal.TotalLugares + 1];
    private readonly double _circulacaoMinima;

    public ConfigTerminal(IEnumerable<int> operacionais, ParametrosTerminal? parametros = null, IReadOnlyDictionary<int, string>? alias = null)
    {
        Parametros = parametros ?? new ParametrosTerminal();
        Alias = alias is null ? new Dictionary<int, string>() : PlantaTerminal.ValidarAlias(alias.Select(a => new KeyValuePair<int, string?>(a.Key, a.Value))).Alias;
        Operacionais = [.. operacionais.Where(n => n is >= 1 and <= PlantaTerminal.TotalLugares).Distinct().Order()];
        foreach (var n in Operacionais) _operacional[n] = true;
        OrdemSaida = [.. Operacionais.OrderBy(n => PlantaTerminal.Lugar(n).DistanciaSaidaMetros).ThenBy(n => n)];
        _circulacaoMinima = Operacionais.Count == 0 ? 0 : Operacionais.Min(CirculacaoSegundos);

        var cais = Operacionais.Where(n => !PlantaTerminal.Lugar(n).MarchaAtras).ToList();
        var estacionamento = Operacionais.Where(n => PlantaTerminal.Lugar(n).MarchaAtras).ToList();
        CategoriasRegionais =
        [
            new(nameof(ZonaCais.Lisboa), [.. cais.Where(n => n <= 4)]),
            new(nameof(ZonaCais.Internacional), [.. cais.Where(n => n > 4)]),
            new(nameof(ZonaCais.Norte), [.. estacionamento.Take(2)]),
            new(nameof(ZonaCais.Comum), [.. estacionamento.Skip(2)], Reserva: true)
        ];
    }

    public static ConfigTerminal Omissao { get; } = new(PlantaTerminal.OperacionaisPorOmissao);

    public ParametrosTerminal Parametros { get; }

    /// <summary>Alias dos lugares (número → nome); os lugares sem alias não aparecem aqui.</summary>
    public IReadOnlyDictionary<int, string> Alias { get; }

    /// <summary>Nome a mostrar de um lugar: o alias ou, sem alias, o código (C1–C8, P1–P30).</summary>
    public string Nome(int cais) => Alias.TryGetValue(cais, out var alias) ? alias : PlantaTerminal.Lugar(cais).Codigo;

    /// <summary>Números dos cais operacionais, por ordem crescente.</summary>
    public IReadOnlyList<int> Operacionais { get; }

    /// <summary>Cais operacionais do mais próximo ao mais distante da saída (distância cais → saída da matriz).</summary>
    public IReadOnlyList<int> OrdemSaida { get; }

    /// <summary>
    /// Zonas por região (API de despacho): Lisboa C1–C4, Internacional C5–C8, Norte os dois primeiros lugares de
    /// estacionamento operacionais e Comum os restantes, que também são reserva de qualquer zona lotada.
    /// </summary>
    public IReadOnlyList<CategoriaCaisDto> CategoriasRegionais { get; }

    public bool Operacional(int cais) => cais is >= 1 and <= PlantaTerminal.TotalLugares && _operacional[cais];

    private double VelocidadeFrente => Parametros.VelocidadeFrenteKmH / 3.6;

    /// <summary>Manobra de marcha atrás: tempo fixo + recuo. Zero nos cais de entrada direta.</summary>
    public double ManobraSegundos(int cais) => PlantaTerminal.Lugar(cais).MarchaAtras
        ? Parametros.TempoFixoMarchaAtrasSegundos + Parametros.PercursoMarchaAtrasMetros / (Parametros.VelocidadeMarchaAtrasKmH / 3.6)
        : 0;

    public double DistanciaEntradaMetros(int cais) => Parametros.DistanciaEntradaCanalMetros + PlantaTerminal.Lugar(cais).DistanciaCanalMetros;

    /// <summary>Da referência de entrada (junto à rotunda) até estar parado no cais.</summary>
    public double TempoEntradaSegundos(int cais) => DistanciaEntradaMetros(cais) / VelocidadeFrente + ManobraSegundos(cais);

    /// <summary>Do cais até ao limite nascente (saída).</summary>
    public double TempoSaidaSegundos(int cais) => PlantaTerminal.Lugar(cais).DistanciaSaidaMetros / VelocidadeFrente;

    /// <summary>Tempo a circular dentro do terminal (entrada + saída), sem contar o tempo parado no cais.</summary>
    public double CirculacaoSegundos(int cais) => TempoEntradaSegundos(cais) + TempoSaidaSegundos(cais);

    /// <summary>O mesmo, em minutos inteiros (os modelos de otimização trabalham ao minuto).</summary>
    public int CirculacaoMinutos(int cais) => (int)Math.Ceiling(CirculacaoSegundos(cais) / 60 - 1e-9);

    /// <summary>
    /// Segundos de circulação a mais do que no cais operacional mais rápido: critério de desempate dos modelos de
    /// otimização (com tudo o resto igual, preferem o cais onde o autocarro passa menos tempo a manobrar).
    /// </summary>
    public long PenalizacaoTempo(int cais) => (long)Math.Round(CirculacaoSegundos(cais) - _circulacaoMinima);

    public string Codigos(IEnumerable<int> cais) => PlantaTerminal.FormatarCais(cais, Alias);

    public TerminalDto ParaDto() => new(
        Parametros,
        [.. PlantaTerminal.Lugares.Select(l => new LugarTerminalDto(
            l.Numero, l.Codigo, Alias.GetValueOrDefault(l.Numero), Nome(l.Numero), l.Tipo.ToString(), l.MarchaAtras, Operacional(l.Numero),
            Arredondar(DistanciaEntradaMetros(l.Numero)), l.DistanciaSaidaMetros,
            Arredondar(TempoEntradaSegundos(l.Numero)), Arredondar(TempoSaidaSegundos(l.Numero)), Arredondar(ManobraSegundos(l.Numero)),
            l.X, l.Y))],
        OrdemSaida);

    private static double Arredondar(double valor) => Math.Round(valor, 2);

    /// <summary>"1,2,3" → números de cais válidos.</summary>
    public static IReadOnlyList<int> LerLista(string? csv) =>
        [.. (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .Where(n => n is >= 1 and <= PlantaTerminal.TotalLugares).Distinct().Order()];
}
