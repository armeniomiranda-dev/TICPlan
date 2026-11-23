using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Painel ao público da página inicial: horário registado e tempo real da FlixBus.</summary>
public class PainelPublicoTests
{
    private static readonly DateOnly Dia = new(2026, 11, 23);
    private static readonly TimeSpan Lisboa = TimeSpan.Zero;

    private static SimulacaoPassagem Passagem(string viagemId, string operador, int? chegada, int? partida, string? origem = "Lisboa", string? destino = "Braga") =>
        new($"{viagemId}-x", viagemId, operador, operador == "Flixbus" ? "FlixBus 1000" : "L1", origem, destino, Dia,
            (chegada ?? partida!.Value - 10) * 60, (partida ?? chegada!.Value + 10) * 60, false, null, chegada is not null, partida is not null);

    private static PassagemFlixbus Flix(TipoPassagem tipo, string linha, int viagem, int minutoPlaneado, int atraso, string ride = "r1", bool cancelada = false)
    {
        var planeada = new DateTimeOffset(Dia.ToDateTime(TimeOnly.MinValue), Lisboa).AddMinutes(minutoPlaneado);
        return new(tipo, ride, linha, viagem, "FlixBus", null, null, "Viseu", planeada, planeada.AddMinutes(atraso), atraso, null, null, cancelada, null);
    }

    [Fact]
    public void ExtraiLinhaEViagemDoIdFlixbus()
    {
        Assert.Equal(("1000", 10), PainelPublico.ChaveFlixbus(Passagem("1000-10-0900102026-PGA#LBO-00", "Flixbus", null, 540)));
        Assert.Null(PainelPublico.ChaveFlixbus(Passagem("1000-10-0900102026-PGA#LBO-00", "RNE", null, 540)));
    }

    [Fact]
    public void FlixbusComTempoRealEOutrosComHorario()
    {
        var passagens = new[]
        {
            Passagem("1000-10-0900102026-PGA#LBO-00", "Flixbus", null, 540),
            Passagem("RNE-77", "RNE", 600, 620, destino: "Faro")
        };
        var flix = new FlixbusSnapshot([], [Flix(TipoPassagem.Partida, "1000", 10, 540, 7)], DateTimeOffset.Now, null);

        var painel = PainelPublico.Montar(Dia, passagens, flix);

        Assert.Equal(2, painel.Partidas.Count);
        var f = painel.Partidas[0];
        Assert.True(f.TempoReal);
        Assert.Equal((540, 547, 7, "Flixbus", "Braga"), (f.MinutoPrevisto, f.MinutoEstimado!.Value, f.AtrasoMinutos!.Value, f.Operador, f.Local));
        var r = painel.Partidas[1];
        Assert.False(r.TempoReal);
        Assert.Equal((620, "Faro"), (r.MinutoPrevisto, r.Local));
        Assert.Single(painel.Chegadas); // só o RNE chega ao TIC
        Assert.Equal("Lisboa", painel.Chegadas[0].Local);
    }

    [Fact]
    public void ViagemFlixbusNaoRegistadaApareceIgualmenteEUsaUmaSoVez()
    {
        var passagens = new[] { Passagem("1002-2-0900102026-BRG#VIS-00", "Flixbus", null, 545) };
        var flix = new FlixbusSnapshot([],
            [Flix(TipoPassagem.Partida, "1002", 2, 545, 0, "a"), Flix(TipoPassagem.Partida, "1002", 2, 1200, 0, "b"),
             Flix(TipoPassagem.Partida, "9999", 1, 700, 0, "c", cancelada: true)], DateTimeOffset.Now, null);

        var painel = PainelPublico.Montar(Dia, passagens, flix);

        Assert.Equal([545, 700, 1200], painel.Partidas.Select(p => p.MinutoPrevisto).ToArray());
        Assert.All(painel.Partidas, p => Assert.True(p.TempoReal));
        Assert.True(painel.Partidas[1].Cancelada);
    }

    [Fact]
    public void TempoRealDeOutroDiaNaoEntra()
    {
        var flix = new FlixbusSnapshot([], [Flix(TipoPassagem.Partida, "1000", 10, 540 + 1440, 0)], DateTimeOffset.Now, null);
        Assert.Empty(PainelPublico.Montar(Dia, [], flix).Partidas);
    }
}
