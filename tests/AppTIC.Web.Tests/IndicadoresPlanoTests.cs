using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

public class IndicadoresPlanoTests
{
    private static readonly Dictionary<int, HorarioPlano> Horarios = new HorarioPlano[]
    {
        new(1, new(8, 0), new(8, 20), HoraCalculada.Nenhuma, null, null),
        new(2, new(8, 6), new(8, 20), HoraCalculada.Chegada, null, null),   // inicia no TIC
        new(3, new(23, 50), new(0, 30), HoraCalculada.Nenhuma, null, null), // passa a meia-noite
        new(4, null, null, HoraCalculada.Nenhuma, null, null)
    }.ToDictionary(h => h.Id);

    private static OperacaoPlano Calcular(params (DateOnly, int)[] dias) =>
        IndicadoresPlano.Calcular(2026, Horarios, dias, new HashSet<DateOnly> { new(2026, 1, 1) }, 10);

    [Fact]
    public void MediasContamSoOPeriodoComOperacaoEFeriadosComoDomingos()
    {
        // 1/1/2026 é quinta-feira e feriado; sexta sem viagens; sábado com uma.
        var r = Calcular((new(2026, 1, 1), 1), (new(2026, 1, 1), 2), (new(2026, 1, 3), 1));
        Assert.Equal((3, 2, 1), (r.Viagens, r.DiasComOperacao, r.DiasSemOperacao));
        Assert.Equal(new MediasDia(0, 1, 2), r.Medias);
        Assert.Equal((new DateOnly(2026, 1, 1), 2), (r.DiaPico!.Value, r.ViagensDiaPico));
        Assert.Equal(3, r.Meses[0]);
        Assert.Equal(2, r.SemanaHora[3][8]);
    }

    [Fact]
    public void PicoIgualAOcupacaoDoTerminal()
    {
        var dia = new DateOnly(2026, 3, 2);
        var r = Calcular((dia, 1), (dia, 2), (dia, 3));
        Assert.Equal(new PicoPlano(dia, "08:00", 2, null), r.Pico);
        var permanencias = new[] { 1, 2, 3 }.Select(i => Horarios[i])
            .Select(h => OcupacaoTerminal.Permanencia(dia, h.Chegada, h.Partida, 10, h.Calculada)!).ToList();
        Assert.Equal(OcupacaoTerminal.Intervalos(dia, permanencias).Max(i => i.Veiculos), r.Pico!.Veiculos);
    }

    [Fact]
    public void PermanenciaTiposEViagensSemHoras()
    {
        var dia = new DateOnly(2026, 12, 31);
        var r = Calcular((dia, 1), (dia, 2), (dia, 3), (dia, 4));
        Assert.Equal(new PermanenciaPlano(20, 1, 1, 3), r.Permanencia);
        Assert.Equal((1, 0, 2, 1), (r.Origem, r.Destino, r.Passagem, r.SemHoras));
    }

    [Fact]
    public void SemDiasNaoFalha()
    {
        var r = Calcular();
        Assert.Equal(0, r.Viagens);
        Assert.Null(r.Pico);
    }

    [Fact]
    public void ComparaSoOPeriodoComumAosDoisAnos()
    {
        // 2026 começa a 1 de fevereiro; 2027 em janeiro, mas acaba a 2 de março.
        (DateOnly, int)[] antes = [(new(2026, 2, 1), 1), (new(2026, 3, 2), 1), (new(2026, 3, 3), 1)];
        (DateOnly, int)[] depois = [(new(2027, 1, 1), 1), (new(2027, 2, 1), 1), (new(2027, 2, 1), 2), (new(2027, 3, 2), 1)];
        var p = IndicadoresPlano.PeriodoComum(antes.Select(d => d.Item1), depois.Select(d => d.Item1))!.Value;
        Assert.Equal((201, 302), p);
        var a = IndicadoresPlano.NoPeriodo(2026, Horarios, antes, new HashSet<DateOnly>(), p, 10);
        var b = IndicadoresPlano.NoPeriodo(2027, Horarios, depois, new HashSet<DateOnly>(), p, 10);
        Assert.Equal((2, 3), (a.Viagens, b.Viagens));
        Assert.Equal([null, 1, 1, null], a.Meses.Take(4));
        Assert.Equal([null, 2, 1, null], b.Meses.Take(4));
        Assert.Null(IndicadoresPlano.PeriodoComum([new(2026, 1, 1)], [new(2027, 5, 1)]));
        Assert.Null(IndicadoresPlano.PeriodoComum([], [new(2027, 5, 1)]));
    }

    [Fact]
    public void ComparacaoGeralSoComTitularesDosDoisAnos()
    {
        PlanoOperacao P(int ano, int titular, string nome) => new() { Id = ano * 10 + titular, Ano = ano, OperadorId = titular, Operador = new() { Id = titular, Designacao = nome } };
        var r = IndicadoresPlano.TitularesComuns([P(2027, 1, "A"), P(2027, 2, "B")], [P(2026, 1, "A"), P(2026, 3, "C")]);
        Assert.Equal([20271], r.Atuais.Select(p => p.Id));
        Assert.Equal([20261], r.Anteriores.Select(p => p.Id));
        Assert.Equal(["B"], r.SoAtual);
        Assert.Equal(["C"], r.SoAnterior);
    }

    [Fact]
    public void VisaoGeralEscolheOAnoPedidoOAtualOuOMaisProximo()
    {
        Assert.Equal(2025, IndicadoresPlano.EscolherAno([2027, 2026, 2025], 2025, 2027));
        Assert.Equal(2027, IndicadoresPlano.EscolherAno([2028, 2027, 2026], null, 2027));
        Assert.Equal(2026, IndicadoresPlano.EscolherAno([2028, 2026, 2025], 2024, 2027));
        Assert.Equal(2028, IndicadoresPlano.EscolherAno([2029, 2028], null, 2027));
        Assert.Null(IndicadoresPlano.EscolherAno([], null, 2027));
    }

    [Fact]
    public void MesesForaDaOperacaoNaoSaoZeros()
    {
        var r = IndicadoresPlano.MesesComOperacao(Calcular((new(2026, 2, 1), 1), (new(2026, 4, 1), 1)));
        Assert.Equal([null, 1, 0, 1, null], r.Take(5));
        Assert.All(IndicadoresPlano.MesesComOperacao(Calcular()), m => Assert.Null(m));
    }

    [Fact]
    public void AgrupaPorGrupoEOperadorSoSemGrupo()
    {
        var ops = new Operador[]
        {
            new() { Id = 1, Designacao = "Grupo", EGrupo = true }, new() { Id = 2, Designacao = "A", GrupoId = 1 },
            new() { Id = 3, Designacao = "B", GrupoId = 1 }, new() { Id = 4, Designacao = "Só", Abreviatura = "S" }
        }.ToDictionary(o => o.Id);
        var r = IndicadoresPlano.AgruparPorTitular([(2, 5), (3, 6), (4, 7)], ops, 1);
        Assert.Equal([new QuotaTitular(1, "Grupo", true, 11, true), new QuotaTitular(4, "S", false, 7, false)], r);
    }
}
