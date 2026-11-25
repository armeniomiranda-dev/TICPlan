using System.Text.Json;
using AppTIC.Web.Models.Terminal;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Planta do piso 0, cais operacionais e matriz de tempos (folha "Matriz de tempos – Terminal Rodoviário (piso 0)").</summary>
public class ConfigTerminalTests
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    [Fact]
    public void PlantaTemOitoCaisDeEmbarqueETrintaLugaresDeEstacionamento()
    {
        Assert.Equal(PlantaTerminal.TotalLugares, PlantaTerminal.Lugares.Count);
        Assert.Equal(Enumerable.Range(1, 38), PlantaTerminal.Lugares.Select(l => l.Numero));
        Assert.Equal(["C1", "C8", "P1", "P30"], new[] { 1, 8, 9, 38 }.Select(n => PlantaTerminal.Lugar(n).Codigo));
        Assert.Equal(8, PlantaTerminal.Lugares.Count(l => !l.MarchaAtras));
        Assert.Equal("C1–C4, P1, P3–P4", PlantaTerminal.FormatarCais([1, 2, 3, 4, 9, 11, 12]));
    }

    [Theory] // valores da folha de cálculo: entrada → cais (s) e cais → saída (s)
    [InlineData(1, 19.305, 63.45)]   // C1, entrada direta
    [InlineData(8, 77.445, 5.31)]    // C8
    [InlineData(9, 64.6, 58.725)]    // P1, marcha atrás
    [InlineData(10, 72.52, 50.895)]  // P2
    [InlineData(38, 122.785, 1.35)]  // P30
    public void TemposCoincidemComAMatriz(int cais, double entrada, double saida)
    {
        var config = ConfigTerminal.Omissao;
        Assert.Equal(entrada, config.TempoEntradaSegundos(cais), 3);
        Assert.Equal(saida, config.TempoSaidaSegundos(cais), 3);
        Assert.Equal(cais <= 8 ? 0 : 34, config.ManobraSegundos(cais), 3);
    }

    [Fact]
    public void PorOmissaoSaoOperacionaisOsCaisDeEmbarqueEOsNovePrimeirosLugares()
    {
        var config = ConfigTerminal.Omissao;
        Assert.Equal(Enumerable.Range(1, 17), config.Operacionais);
        // Do mais próximo ao mais distante da saída: C8, C7, C6, C5, P9, C4, P8, P7, P6, P5, C3, P4, P3, P2, C2, P1, C1.
        Assert.Equal([8, 7, 6, 5, 17, 4, 16, 15, 14, 13, 3, 12, 11, 10, 2, 9, 1], config.OrdemSaida);
        Assert.Equal([[1, 2, 3, 4], [5, 6, 7, 8], [9, 10], [11, 12, 13, 14, 15, 16, 17]], config.CategoriasRegionais.Select(c => c.Cais.ToArray()));
        Assert.Equal((2, 3), (config.CirculacaoMinutos(1), config.CirculacaoMinutos(9)));
        Assert.Equal(0, config.PenalizacaoTempo(1));
        Assert.InRange(config.PenalizacaoTempo(9), 30, 60);
    }

    [Fact]
    public void SoOsCaisOperacionaisEntramNoPlano()
    {
        // Só C1, C2 e P30 operacionais: três autocarros em simultâneo ocupam-nos; o quarto fica sem cais.
        var config = new ConfigTerminal([1, 2, 38]);
        Assert.Equal([38, 2, 1], config.OrdemSaida);
        var categoria = new CategoriaCaisDto("Livre", [1, 2, 38]);
        var plano = new CaisService(new ConfigFixa(config)).PlanearDia(new PlaneamentoPedido(
            [categoria], Enumerable.Range(0, 4).Select(i => new AutocarroPlanoDto($"A{i}", "Livre", 600, 620)).ToList()));

        Assert.NotNull(plano);
        Assert.Equal([1, 2, 38], plano.Alocacoes.Select(a => a.Cais).Order());
        Assert.Single(plano.SemCais);

        Assert.NotNull(CaisService.Validar(new([new("Livre", [1, 2, 3])], []), config)); // C3 não está operacional
        Assert.NotNull(CaisService.Validar(new([categoria], [], OrdemSaida: [1, 2, 3]), config));
        Assert.Null(CaisService.Validar(new([categoria], [], OrdemSaida: [38, 2, 1]), config));
    }

    [Fact]
    public void ComTudoIgualPrefereOCaisDeEntradaDiretaAoDeMarchaAtras()
    {
        // Zonamento livre com C1 e P1: um só autocarro vai para o cais sem manobra (menos tempo de circulação).
        var config = new ConfigTerminal([1, 9]);
        var plano = new CaisService(new ConfigFixa(config)).PlanearDia(new PlaneamentoPedido(
            [new("Livre", [9, 1])], [new("A", "Livre", 600, 620)]));
        Assert.Equal(1, Assert.Single(plano!.Alocacoes).Cais);

        var atrasos = PlaneadorAtrasos.Planear(new([new("Livre", [9, 1])], [new("A", "Livre", 600, 600, 620)]), configuracao: config);
        Assert.Equal(1, Assert.Single(atrasos!.Horarios).Cais);
    }

    [Fact]
    public void AtrasadoPrecisaDoEmbarqueMaisACirculacaoDoCais()
    {
        // Chega às 619 para partir às 620, com 3 min de embarque: num cais direto (2 min de circulação) sai às 624;
        // num lugar de marcha atrás (3 min) só às 625.
        AutocarroAtrasoDto[] autocarro = [new("A", "X", 619, 600, 620, PermanenciaMinimaMinutos: 3)];
        int Partida(int cais) => PlaneadorAtrasos.Planear(new([new("X", [cais])], autocarro))!.Horarios.Single().PartidaMinutos;
        Assert.Equal(624, Partida(1));
        Assert.Equal(625, Partida(9));
    }

    [Fact]
    public void ParametrosAlteramAMatriz()
    {
        var config = new ConfigTerminal([1, 9], new ParametrosTerminal(VelocidadeFrenteKmH: 16, TempoFixoMarchaAtrasSegundos: 0));
        Assert.Equal(19.305 / 2, config.TempoEntradaSegundos(1), 3);
        Assert.Equal(24, config.ManobraSegundos(9), 3);
        Assert.Equal([1, 9, 38], ConfigTerminal.LerLista("9, 1,38,99,x,1"));
    }

    [Fact]
    public void AliasSubstituiOCodigoNaApresentacao()
    {
        var (alias, erro) = PlantaTerminal.ValidarAlias([new(1, "  Lisboa   1 "), new(9, "Reserva"), new(10, ""), new(11, "P3")]);
        Assert.Null(erro);
        Assert.Equal(new Dictionary<int, string> { [1] = "Lisboa 1", [9] = "Reserva" }, alias); // vazio e o próprio código não contam

        var config = new ConfigTerminal([1, 2, 3, 9, 10, 11], alias: alias);
        Assert.Equal(("Lisboa 1", "C2", "Reserva"), (config.Nome(1), config.Nome(2), config.Nome(9)));
        Assert.Equal("Lisboa 1, C2–C3, Reserva, P2–P3", config.Codigos(config.Operacionais));
        Assert.Equal(("Lisboa 1", "Lisboa 1"), (config.ParaDto().Lugares[0].Alias, config.ParaDto().Lugares[0].Nome));
        Assert.Equal(("C2", (string?)null), (config.ParaDto().Lugares[1].Nome, config.ParaDto().Lugares[1].Alias));

        var json = PlantaTerminal.AliasParaJson(alias);
        Assert.Equal(alias, PlantaTerminal.AliasDeJson(json));
        Assert.Empty(PlantaTerminal.AliasDeJson("não é json"));
        Assert.Null(PlantaTerminal.AliasParaJson(new Dictionary<int, string>()));
    }

    [Theory]
    [InlineData(1, "Norte", 2, "norte")]         // repetido, sem distinguir maiúsculas
    [InlineData(9, "C2", 9, "C2")]                // código de outro lugar
    [InlineData(1, "Um nome muito comprido para caber", 2, "")] // mais de 30 caracteres
    public void AliasInvalidoERecusado(int a, string aliasA, int b, string aliasB)
    {
        var (_, erro) = PlantaTerminal.ValidarAlias([new(a, aliasA), new(b, aliasB)]);
        Assert.NotNull(erro);
    }

    /// <summary>
    /// A simulação em JavaScript recebe esta configuração do servidor; os testes de JS (tests/*.test.cjs) usam a cópia
    /// em tests/terminal-config.json. Para a regenerar depois de mudar a planta: ATUALIZAR_FIXTURES=1 dotnet test.
    /// </summary>
    [Fact]
    public void FixtureDosTestesDeJavaScriptEstaAtualizada()
    {
        var pasta = AppContext.BaseDirectory;
        while (pasta is not null && !File.Exists(Path.Combine(pasta, "AppTIC.slnx"))) pasta = Path.GetDirectoryName(pasta);
        Assert.NotNull(pasta);
        var ficheiro = Path.Combine(pasta, "tests", "terminal-config.json");
        var esperado = JsonSerializer.Serialize(ConfigTerminal.Omissao.ParaDto(), Json).ReplaceLineEndings("\n") + "\n";
        if (Environment.GetEnvironmentVariable("ATUALIZAR_FIXTURES") == "1") File.WriteAllText(ficheiro, esperado);
        Assert.Equal(esperado, File.ReadAllText(ficheiro).ReplaceLineEndings("\n"));
    }

    private sealed class ConfigFixa(ConfigTerminal config) : ITerminalConfigProvider
    {
        public ConfigTerminal Atual => config;
        public void Invalidar() { }
    }
}
