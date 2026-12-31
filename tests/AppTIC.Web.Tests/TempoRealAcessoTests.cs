using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

public class TempoRealAcessoTests
{
    [Theory]
    [InlineData("Flixbus Portugal, Unipessoal Lda", "FLIXBUS", FontesTempoReal.Flixbus)]
    [InlineData("Sociedade de Transportes Colectivos do Porto, E.I.M., S.A.", "STCP", FontesTempoReal.Stcp)]
    [InlineData("CP - Comboios de Portugal, E.P.E.", null, FontesTempoReal.Cp)]
    [InlineData("Metro do Porto, S.A.", "MP", FontesTempoReal.Metro)]
    [InlineData("RNE - REDE NACIONAL DE EXPRESSOS LDA", "REDE EXPRESSOS", FontesTempoReal.Nenhuma)]
    [InlineData("AUTNA TRANSPORTES, LDA", "AUTNA", FontesTempoReal.Nenhuma)]
    [InlineData("STCP Serviços", null, FontesTempoReal.Nenhuma)]
    [InlineData(null, "", FontesTempoReal.Nenhuma)]
    public void ReconheceAFontePeloNomeDoOperador(string? designacao, string? abreviatura, FontesTempoReal esperada) =>
        Assert.Equal(esperada, TempoRealAcesso.FonteDe(designacao, abreviatura));

    [Fact]
    public void SoFicamOsDadosDoOperadorEAsLocalizacoes()
    {
        var agora = DateTimeOffset.UnixEpoch;
        var flix = new FlixbusSnapshot([new PassagemFlixbus(TipoPassagem.Chegada, "r1", "1000", 49, "FlixBus", "A → B", null, null,
            agora, agora, null, null, null, false, null)], [], agora, "erro");
        var stcp = StcpSnapshot.Vazio with { ParagensTic = [new ParagemStcp("TIC3", "TIC", 41, -8)], ObtidoEm = agora, Erro = "erro", VeiculosEmServico = 5 };

        Assert.Same(flix, TempoRealAcesso.Limitar(flix, FontesTempoReal.Flixbus));
        var f = TempoRealAcesso.Limitar(flix, FontesTempoReal.Stcp);
        Assert.Empty(f.Chegadas);
        Assert.Null(f.Erro);
        var s = TempoRealAcesso.Limitar(stcp, FontesTempoReal.Flixbus);
        Assert.Single(s.ParagensTic);
        Assert.Equal((null, null, 0), (s.ObtidoEm, s.Erro, s.VeiculosEmServico));

        Assert.True(TempoRealAcesso.PodeVer("flixbus:r1", FontesTempoReal.Flixbus));
        Assert.False(TempoRealAcesso.PodeVer("stcp:1832", FontesTempoReal.Flixbus));
    }
}
