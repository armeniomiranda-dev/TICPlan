using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

public class CalendarioTests
{
    private static Calendario Uteis(DateOnly de, DateOnly ate) => new() { DataInicio = de, DataFim = ate, DiasSemana = [1, 2, 3, 4, 5] };

    private static Feriado Feriado(int tipo, DateOnly data) => new() { FeriadoTipoId = tipo, Data = data, Descricao = $"F{tipo}" };

    private static List<int> Circula(Calendario c, params Feriado[] feriados) =>
        CalendarioRegras.Calcular(c, feriados).Where(d => d.Circula).Select(d => d.Data.Day).ToList();

    [Fact]
    public void FeriadosSeguemAEscolhaENaoCirculaPrevalece()
    {
        // 21 a 27 jun 2027: segunda a domingo; quinta 24 é São João.
        var c = Uteis(new(2027, 6, 21), new(2027, 6, 27));
        Feriado porto = Feriado(108, new(2027, 6, 24)), gaia = Feriado(117, new(2027, 6, 24)), domingo = Feriado(1, new(2027, 6, 27));
        Assert.Equal([21, 22, 23, 24, 25], Circula(c, porto, domingo));
        c.Feriados = [new() { FeriadoTipoId = 108, Circula = false }, new() { FeriadoTipoId = 1, Circula = true }];
        Assert.Equal([21, 22, 23, 25, 27], Circula(c, porto, domingo));
        c.Feriados.Add(new() { FeriadoTipoId = 117, Circula = true });
        Assert.Equal([21, 22, 23, 25, 27], Circula(c, porto, gaia, domingo));
    }

    [Fact]
    public void ExcecaoPrevaleceSobreARegra()
    {
        var c = Uteis(new(2027, 6, 21), new(2027, 6, 27));
        c.Excecoes = [new() { Data = new(2027, 6, 21), Circula = false }, new() { Data = new(2027, 6, 26), Circula = true }];
        Assert.Equal([22, 23, 24, 25, 26], Circula(c));
    }

    [Fact]
    public void Quinzenal()
    {
        var c = new Calendario
        {
            DataInicio = new(2027, 3, 1), DataFim = new(2027, 3, 31), DiasSemana = [1],
            Recorrencia = Recorrencia.CadaNSemanas, Intervalo = 2, DataReferencia = new(2027, 3, 10)
        };
        // A semana de referência é a de 8 de março; conta para trás e para a frente.
        Assert.Equal([8, 22], Circula(c));
    }

    [Fact]
    public void PrimeiraEUltimaDoMes()
    {
        var c = new Calendario
        {
            DataInicio = new(2027, 3, 1), DataFim = new(2027, 3, 31), DiasSemana = [1],
            Recorrencia = Recorrencia.OcorrenciasMes, Ocorrencias = [1, CalendarioRegras.Ultima]
        };
        Assert.Equal([1, 29], Circula(c));
    }

    [Theory]
    [InlineData(2025, 4, 20)]
    [InlineData(2027, 3, 28)]
    [InlineData(2028, 4, 16)]
    public void Pascoa(int ano, int mes, int dia) => Assert.Equal(new DateOnly(ano, mes, dia), FeriadosRegras.Pascoa(ano));

    // Datas do OpenHolidays e do SAPO (que coincidem).
    [Theory]
    [InlineData("Gondomar", "2022-10-03 2023-10-02 2024-10-07 2025-10-06 2026-10-05 2027-10-04 2028-10-02")]
    [InlineData("Maia", "2022-07-11 2023-07-10 2024-07-15 2025-07-14 2026-07-13 2027-07-12 2028-07-10")]
    [InlineData("Matosinhos", "2022-06-07 2023-05-30 2024-05-21 2025-06-10 2026-05-26 2027-05-18 2028-06-06")]
    [InlineData("Oliveira de Azeméis", "2022-08-08 2023-08-14 2024-08-12 2025-08-11 2026-08-10 2027-08-09 2028-08-14")]
    [InlineData("Paredes", "2022-07-18 2023-07-17 2024-07-22 2025-07-21 2026-07-20 2027-07-19 2028-07-17")]
    public void FeriadosMunicipaisMoveis(string municipio, string datas)
    {
        var regra = FeriadosRegras.Todas.Single(r => r.Municipio == municipio);
        Assert.Equal(datas.Split(' ').Select(DateOnly.Parse), Enumerable.Range(2022, 7).Select(regra.Data));
    }

    [Fact]
    public void SaoOs17MunicipiosDaAreaMetropolitana()
    {
        var municipais = FeriadosRegras.Todas.Where(r => r.Tipo == TipoFeriado.Municipal).ToList();
        Assert.Equal(17, municipais.Count);
        Assert.Equal(17, municipais.Select(m => m.Dico).Distinct().Count());
    }
}
