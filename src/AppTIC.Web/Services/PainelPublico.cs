using System.Text.RegularExpressions;

namespace AppTIC.Web.Services;

/// <summary>
/// Uma linha do painel de informação ao público: uma partida ou chegada no TIC num dia.
/// Minutos contados desde as 00:00 do dia (a hora estimada pode passar da meia-noite).
/// TempoReal: hora estimada vinda do operador (por agora só a FlixBus); caso contrário só há o horário.
/// </summary>
public record LinhaPainel(
    TipoPassagem Tipo, int MinutoPrevisto, int? MinutoEstimado, int? AtrasoMinutos,
    string Operador, string? Linha, string? Local, bool TempoReal, bool Cancelada);

public record PainelPublicoDia(
    DateOnly Dia, IReadOnlyList<LinhaPainel> Partidas, IReadOnlyList<LinhaPainel> Chegadas,
    DateTimeOffset? TempoRealObtidoEm, string? TempoRealErro);

/// <summary>Painel ao público com o horário do dia, substituído pelo tempo real da FlixBus quando existe.</summary>
public static partial class PainelPublico
{
    /// <summary>Distância máxima entre a hora do horário e a hora planeada pela FlixBus para serem a mesma viagem.</summary>
    public const int ToleranciaMinutos = 90;

    [GeneratedRegex(@"^(?<linha>[A-Za-z0-9]+)-(?<viagem>\d+)-")]
    private static partial Regex ViagemFlix();

    /// <summary>Linha e nº de viagem FlixBus a partir do ID de viagem (ex.: "1000-10-0900102026-PGA#LBO-00" → 1000, 10).</summary>
    public static (string Linha, int Viagem)? ChaveFlixbus(SimulacaoPassagem p)
    {
        var flix = p.Operador.Contains("flix", StringComparison.OrdinalIgnoreCase)
                   || p.Linha?.StartsWith("flix", StringComparison.OrdinalIgnoreCase) == true;
        if (!flix) return null;
        var m = ViagemFlix().Match(p.ViagemId);
        return m.Success ? (m.Groups["linha"].Value, int.Parse(m.Groups["viagem"].Value)) : null;
    }

    public static PainelPublicoDia Montar(DateOnly dia, IReadOnlyList<SimulacaoPassagem> passagens, FlixbusSnapshot flix)
    {
        var inicioDia = dia.ToDateTime(TimeOnly.MinValue);
        int Minutos(DateTimeOffset t) => (int)Math.Round((t.DateTime - inicioDia).TotalMinutes);

        // Tempo real da FlixBus do dia, por (tipo, linha, viagem).
        var tempoReal = flix.Chegadas.Concat(flix.Partidas)
            .Where(f => DateOnly.FromDateTime(f.Planeada.DateTime) == dia && f.Linha is not null && f.Viagem is not null)
            .GroupBy(f => (f.Tipo, f.Linha!, f.Viagem!.Value))
            .ToDictionary(g => g.Key, g => g.ToList());
        var usadas = new HashSet<string>();

        LinhaPainel Linha(SimulacaoPassagem p, TipoPassagem tipo, int previsto)
        {
            var local = tipo == TipoPassagem.Partida ? p.Destino : p.Origem;
            if (ChaveFlixbus(p) is { } k && tempoReal.TryGetValue((tipo, k.Linha, k.Viagem), out var candidatas)
                && candidatas.Where(f => !usadas.Contains(Chave(f)))
                    .Select(f => (F: f, Dist: Math.Abs(Minutos(f.Planeada) - previsto)))
                    .Where(x => x.Dist <= ToleranciaMinutos).OrderBy(x => x.Dist).FirstOrDefault() is { F: { } f })
            {
                usadas.Add(Chave(f));
                return DoTempoReal(f, Minutos, p.Operador, p.Linha, local ?? f.Extremo);
            }
            return new LinhaPainel(tipo, previsto, null, null, p.Operador, p.Linha, local, false, false);
        }

        var partidas = new List<LinhaPainel>();
        var chegadas = new List<LinhaPainel>();
        foreach (var p in passagens)
        {
            if (p.Parte && p.FimSegundos is >= 0 and < 86400) partidas.Add(Linha(p, TipoPassagem.Partida, p.FimSegundos / 60));
            if (p.Chega && p.InicioSegundos is >= 0 and < 86400) chegadas.Add(Linha(p, TipoPassagem.Chegada, p.InicioSegundos / 60));
        }

        // Viagens FlixBus em tempo real que não estão registadas na aplicação também aparecem no painel.
        foreach (var f in tempoReal.Values.SelectMany(l => l).Where(f => !usadas.Contains(Chave(f))))
            (f.Tipo == TipoPassagem.Partida ? partidas : chegadas)
                .Add(DoTempoReal(f, Minutos, f.Marca ?? "FlixBus", f.Linha, f.Extremo));

        static List<LinhaPainel> Ordenar(List<LinhaPainel> l) =>
            l.OrderBy(x => x.MinutoPrevisto).ThenBy(x => x.Operador).ThenBy(x => x.Local).ToList();
        return new PainelPublicoDia(dia, Ordenar(partidas), Ordenar(chegadas), flix.ObtidoEm, flix.Erro);
    }

    private static string Chave(PassagemFlixbus f) => $"{f.Tipo}|{f.RideUuid}";

    private static LinhaPainel DoTempoReal(PassagemFlixbus f, Func<DateTimeOffset, int> minutos, string operador, string? linha, string? local) =>
        new(f.Tipo, minutos(f.Planeada), minutos(f.Estimada), f.AtrasoMinutos ?? 0,
            operador, linha, local, true, f.Cancelada);
}
