using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

public class RotacoesTerminalTests
{
    private static readonly DateOnly Dia = new(2026, 12, 1);
    private static ExtremoViagem V(int id, int op, string hora, int dias = 0) =>
        new(id, $"V{id}", op, Dia.AddDays(dias).ToDateTime(TimeOnly.Parse(hora)), null);

    [Fact]
    public void EmparelhaComAChegadaMaisRecenteDoMesmoOperador()
    {
        var chegadas = new[] { V(1, 10, "08:00"), V(2, 10, "08:40"), V(3, 20, "08:50") };
        var partidas = new[] { V(4, 10, "09:00") };
        var r = Assert.Single(RotacoesTerminal.Emparelhar(chegadas, partidas, 90));
        Assert.Equal(2, r.Chegada.CirculacaoId);
        Assert.Equal(20, r.IntervaloMinutos);
    }

    [Fact]
    public void CadaChegadaSoServeUmaPartidaEForaDaJanelaNaoConta()
    {
        var chegadas = new[] { V(1, 10, "08:00") };
        var partidas = new[] { V(2, 10, "08:30"), V(3, 10, "08:45"), V(4, 10, "12:00") };
        var r = Assert.Single(RotacoesTerminal.Emparelhar(chegadas, partidas, 60));
        Assert.Equal(2, r.Partida.CirculacaoId);
    }

    [Fact]
    public void AtravessaAMeiaNoite()
    {
        var r = Assert.Single(RotacoesTerminal.Emparelhar([V(1, 10, "23:50")], [V(2, 10, "00:20", 1)], 60));
        Assert.Equal(30, r.IntervaloMinutos);
    }

    [Fact]
    public void MinutosNaoPrevistosDescontamEmbarqueEDesembarque()
    {
        var r = new RotacaoTic(V(1, 10, "08:00") with { TempoEmbarqueMinutos = 5 }, V(2, 10, "08:45"));
        Assert.Equal(30, RotacoesTerminal.MinutosNaoPrevistos(r, 10));
    }
}
