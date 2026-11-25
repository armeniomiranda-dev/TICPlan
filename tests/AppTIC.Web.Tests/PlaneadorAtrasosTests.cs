using AppTIC.Web.Models.Terminal;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Simulação com atrasos: horas de entrada/saída decididas pelo OR-Tools (zonas curta, média e longa).</summary>
public class PlaneadorAtrasosTests
{
    // Ordem de saída por omissão (matriz de tempos): 8, 7, 6, 5, 17, 4 | 16, 15, 14, 13, 3 | 12, 11, 10, 2, 9, 1.
    private static readonly CategoriaCaisDto Curta = new("Curta", [8, 7, 6, 5, 17, 4], Preferencia: PreferenciaCais.Saida);
    private static readonly CategoriaCaisDto Media = new("Media", [16, 15, 14, 13, 3], Reserva: true);
    private static readonly CategoriaCaisDto Longa = new("Longa", [12, 11, 10, 2, 9, 1], Preferencia: PreferenciaCais.Fundo);

    private static PlaneamentoAtrasosPedido Pedido(IReadOnlyList<AutocarroAtrasoDto> autocarros, int entrada = 1, int saida = 1,
        IReadOnlyList<CategoriaCaisDto>? categorias = null) =>
        new(categorias ?? [Curta, Media, Longa], autocarros, UltimoRecurso: false, CapacidadeEntradaPorMinuto: entrada, CapacidadeSaidaPorMinuto: saida);

    private static HorarioSimulado De(PlaneamentoAtrasos plano, string id) => plano.Horarios.Single(h => h.AutocarroId == id);

    [Fact]
    public void SemAtrasoCumpreOHorarioPublicado()
    {
        var plano = PlaneadorAtrasos.Planear(Pedido([new("A", "Curta", 600, 600, 605), new("B", "Longa", 610, 610, 640)]));

        Assert.NotNull(plano);
        Assert.Empty(plano.SemCais);
        Assert.Equal((600, 605, 0), (De(plano, "A").ChegadaMinutos, De(plano, "A").PartidaMinutos, De(plano, "A").AtrasoPartidaMinutos));
        Assert.Equal((610, 640, 0), (De(plano, "B").ChegadaMinutos, De(plano, "B").PartidaMinutos, De(plano, "B").AtrasoPartidaMinutos));
        Assert.Equal(8, De(plano, "A").Cais); // curta: junto à saída (C8)
        Assert.Equal(1, De(plano, "B").Cais); // longa: no fundo
    }

    [Fact]
    public void AtrasadoEncurtaAPermanenciaParaRecuperar()
    {
        // Previsto 600–620, chega às 615; com 3 min de embarque e 2 de circulação (C1, entrada direta) sai às 620, sem atraso à partida.
        var plano = PlaneadorAtrasos.Planear(Pedido([new("A", "Longa", 615, 600, 620, PermanenciaMinimaMinutos: 3)]));

        Assert.NotNull(plano);
        var a = De(plano, "A");
        Assert.Equal((615, 620, 0), (a.ChegadaMinutos, a.PartidaMinutos, a.AtrasoPartidaMinutos));

        // Chega às 619: só sai às 624 (3 min de embarque + 2 de circulação) → 4 min de atraso.
        var tarde = De(PlaneadorAtrasos.Planear(Pedido([new("A", "Longa", 619, 600, 620, PermanenciaMinimaMinutos: 3)]))!, "A");
        Assert.Equal((619, 624, 4), (tarde.ChegadaMinutos, tarde.PartidaMinutos, tarde.AtrasoPartidaMinutos));
    }

    [Fact]
    public void EntradaUnicaObrigaAEsperarPelaVez()
    {
        var plano = PlaneadorAtrasos.Planear(Pedido(
            [new("A", "Longa", 600, 600, 630), new("B", "Longa", 600, 600, 630), new("C", "Longa", 600, 600, 630)], entrada: 1, saida: 1));

        Assert.NotNull(plano);
        var entradas = plano.Horarios.Select(h => h.ChegadaMinutos).Order().ToArray();
        Assert.Equal([600, 601, 602], entradas);
        var saidas = plano.Horarios.Select(h => h.PartidaMinutos).Order().ToArray();
        Assert.Equal(3, saidas.Distinct().Count());
        Assert.Equal(1 + 2, plano.Horarios.Sum(h => h.EsperaEntradaMinutos));
    }

    [Fact]
    public void CapacidadeDaPortaDeixaPassarVariosNoMesmoMinuto()
    {
        var autocarros = Enumerable.Range(0, 5).Select(i => new AutocarroAtrasoDto($"A{i}", "Longa", 600, 600, 630)).ToList();
        var plano = PlaneadorAtrasos.Planear(Pedido(autocarros, entrada: 3, saida: 3));

        Assert.NotNull(plano);
        Assert.Equal([600, 600, 600, 601, 601], plano.Horarios.Select(h => h.ChegadaMinutos).Order().ToArray());
        Assert.True(plano.Horarios.GroupBy(h => h.PartidaMinutos).All(g => g.Count() <= 3));
    }

    [Fact]
    public void CaisCheioAtrasaEmVezDeFicarSemCais()
    {
        // Uma categoria com um só cais: o segundo espera que o primeiro saia.
        var unico = new CategoriaCaisDto("Unica", [1]);
        var plano = PlaneadorAtrasos.Planear(Pedido(
            [new("A", "Unica", 600, 600, 620), new("B", "Unica", 605, 605, 615)], entrada: 0, saida: 0, categorias: [unico]));

        Assert.NotNull(plano);
        Assert.Empty(plano.SemCais);
        var (a, b) = (De(plano, "A"), De(plano, "B"));
        Assert.True(a.PartidaMinutos <= b.ChegadaMinutos || b.PartidaMinutos <= a.ChegadaMinutos);
        // O ótimo é A esperar à porta até B sair (15 min) e ainda partir à hora: ninguém fica sem cais.
        Assert.Equal((615, 620, 15, 0), (a.ChegadaMinutos, a.PartidaMinutos, a.EsperaEntradaMinutos, a.AtrasoPartidaMinutos));
        Assert.Equal((605, 615, 0), (b.ChegadaMinutos, b.PartidaMinutos, b.AtrasoPartidaMinutos));
    }

    [Fact]
    public void AtracadoMantemCaisEHoraDeEntrada()
    {
        var plano = PlaneadorAtrasos.Planear(Pedido([new("A", "Curta", 600, 600, 610, CaisFixo: 3, ChegadaFixaMinutos: 601)]));

        Assert.NotNull(plano);
        Assert.Equal((3, 601), (De(plano, "A").Cais!.Value, De(plano, "A").ChegadaMinutos));
    }

    [Fact]
    public void ValidaPedidosInvalidos()
    {
        Assert.NotNull(PlaneadorAtrasos.Validar(Pedido([new("A", "Inexistente", 600, 600, 610)])));
        Assert.NotNull(PlaneadorAtrasos.Validar(Pedido([new("A", "Curta", 600, 610, 600)])));
        Assert.NotNull(PlaneadorAtrasos.Validar(Pedido([new("A", "Curta", 600, 600, 610)], entrada: 99)));
        Assert.Null(PlaneadorAtrasos.Validar(Pedido([new("A", "Curta", 600, 600, 610)])));
    }
}
