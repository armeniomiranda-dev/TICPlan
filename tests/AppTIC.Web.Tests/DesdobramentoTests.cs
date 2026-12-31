using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.Terminal;
using AppTIC.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Simulação de operação: as duas viaturas de um desdobramento ficam lado a lado quando há cais livres.</summary>
public class DesdobramentoTests
{
    private sealed class Admin : ICurrentUser
    {
        public string? UserId => "admin";
        public string? UserName => "admin";
        public bool IsAdmin => true;
        public int? OperadorId => null;
        public string? IpAddress => null;
    }

    private sealed class ConfigFixa : ITerminalConfigProvider
    {
        public ConfigTerminal Atual => ConfigTerminal.Omissao;
        public void Invalidar() { }
    }

    private const int Dez = 10 * 60;

    /// <summary>Serviços de passagem 10:00–10:30. Cada teste usa o seu dia (o plano de cais em vigor é guardado por dia).</summary>
    private static async Task ComServicosAsync(DateOnly dia, int quantos, Func<OperacaoService, List<int>, Task> teste)
    {
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        var opcoes = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options;
        await using var db = new ApplicationDbContext(opcoes, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        await db.SaveChangesAsync();
        var operador = new Operador { Designacao = "Operador Um", Nif = "111" };
        var circulacoes = Enumerable.Range(1, quantos).Select(i => new Circulacao
        {
            Operador = operador, ViagemId = $"V{i}", Categoria = ZonaCais.Lisboa, Horarios = [new Horario { Codigo = "H1", Chegada = new TimeOnly(10, 0), Partida = new TimeOnly(10, 30) }]
        }).ToList();
        db.AddRange(circulacoes);
        await db.SaveChangesAsync();
        db.AddRange(circulacoes.Select(c => new CirculacaoDia { CirculacaoId = c.Id, HorarioId = c.Horarios[0].Id, Data = dia }));
        await db.SaveChangesAsync();
        var servico = new OperacaoService(db, new ConfigurationBuilder().Build(), new CaisService(new ConfigFixa()), new ConfigFixa(), new Admin());
        await teste(servico, circulacoes.Select(c => c.Id).ToList());
    }

    private static void AssertLadoALado(ResultadoEntrada a, ResultadoEntrada b)
    {
        Assert.Equal("entrou", a.Resultado);
        Assert.Equal("entrou", b.Resultado);
        Assert.NotEqual(a.Estadia!.Cais, b.Estadia!.Cais);
        Assert.True(OperacaoService.LadoALado(b.Estadia.Cais!.Value, a.Estadia.Cais!.Value, ConfigTerminal.Omissao),
            $"{a.Estadia.CaisNome} e {b.Estadia.CaisNome} não estão lado a lado");
    }

    /// <summary>O cais ao lado está livre, só reservado no plano para outro serviço: fica para a 2.ª viatura.</summary>
    [Fact]
    public Task CaisAoLadoReservadoParaOutroServico() => ComServicosAsync(new DateOnly(2031, 1, 1), 8, async (op, ids) =>
    {
        var a = await op.ConfirmarEntradaAsync(new DateOnly(2031, 1, 1), Dez, "AA11AA", ids[0], viaturas: 2);
        var b = await op.ConfirmarEntradaAsync(new DateOnly(2031, 1, 1), Dez, "BB22BB", ids[0], viaturas: 2);
        AssertLadoALado(a, b);
    });

    /// <summary>O cais ao lado do planeado está ocupado: o par vai para outros dois cais livres lado a lado.</summary>
    [Fact]
    public Task VizinhoDoPlaneadoOcupado() => ComServicosAsync(new DateOnly(2031, 1, 2), 4, async (op, ids) =>
    {
        var dia = new DateOnly(2031, 1, 2);
        var estado = await op.EstadoAsync(dia);
        var planeado = estado.Servicos.Single(s => s.Servico.CirculacaoId == ids[0]).CaisPlaneado!.Value;
        var vizinho = ConfigTerminal.Omissao.Operacionais.First(c => c != planeado && OperacaoService.LadoALado(c, planeado, ConfigTerminal.Omissao));
        await op.DefinirCaisForaServicoAsync(dia, vizinho, true, Dez);
        AssertLadoALado(await op.ConfirmarEntradaAsync(dia, Dez, "AA11AA", ids[0], viaturas: 2),
            await op.ConfirmarEntradaAsync(dia, Dez, "BB22BB", ids[0], viaturas: 2));
    });

    /// <summary>Todos os lugares em espinha vizinhos contam como lado a lado, nos dois sentidos.</summary>
    [Fact]
    public void LugaresEmEspinhaVizinhos()
    {
        for (var c = 10; c < 17; c++)
        {
            Assert.True(OperacaoService.LadoALado(c + 1, c, ConfigTerminal.Omissao));
            Assert.True(OperacaoService.LadoALado(c, c + 1, ConfigTerminal.Omissao));
        }
    }
}
