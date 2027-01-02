using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

public class DeclaracaoRegrasTests
{
    private static IEnumerable<DateOnly> Dias(DateOnly de, DateOnly ate) => Enumerable.Range(0, ate.DayNumber - de.DayNumber + 1).Select(de.AddDays);

    [Fact]
    public void UmHorarioSubstituidoNoVeraoTemDoisPeriodos()
    {
        DateOnly jan = new(2027, 1, 1), jul = new(2027, 7, 1), ago = new(2027, 8, 31), dez = new(2027, 12, 31);
        var r = DeclaracaoRegras.Periodos(Dias(jan, dez).Select(d => (d, d >= jul && d <= ago ? 2 : 1)));
        Assert.Equal([(jan, jul.AddDays(-1)), (ago.AddDays(1), dez)], r[1]);
        Assert.Equal([(jul, ago)], r[2]);
    }

    [Fact]
    public void HorariosAlternadosEOcorrenciasMensaisNaoPartemOPeriodo()
    {
        DateOnly jan = new(2027, 1, 1), dez = new(2027, 12, 31);
        // Dias úteis com um horário e fins de semana com outro.
        var r = DeclaracaoRegras.Periodos(Dias(jan, dez).Select(d => (d, d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? 2 : 1)));
        Assert.Equal([(jan, dez)], r[1]);
        Assert.Single(r[2]);
        Assert.Single(DeclaracaoRegras.Periodos(Enumerable.Range(1, 12).Select(m => (new DateOnly(2027, m, 1), 1)))[1]);
        // Só no verão e no Natal: dois períodos, mesmo sem outro horário.
        Assert.Equal(2, DeclaracaoRegras.Periodos(Dias(new(2027, 7, 1), new(2027, 7, 31)).Concat(Dias(new(2027, 12, 1), dez)).Select(d => (d, 1)))[1].Count);
    }

    [Fact]
    public void ADeclaracaoEmVigorNaoTemFimEAEncerradaFicaNoSeuAno()
    {
        Assert.Equal((new DateOnly(2026, 1, 1), DateOnly.MaxValue), DeclaracaoRegras.Janela(2026, false));
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)), DeclaracaoRegras.Janela(2026, true));
    }
}
