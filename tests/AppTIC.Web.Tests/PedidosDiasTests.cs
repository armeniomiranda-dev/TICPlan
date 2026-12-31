using System.Reflection;
using AppTIC.Web.Controllers;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Pedidos dos operadores de novo horário e de alteração de dias: criar não muda nada; só aceitar aplica.</summary>
public sealed class PedidosDiasTests : IAsyncLifetime
{
    private sealed class Utilizador(string id, int? operadorId) : ICurrentUser
    {
        public string? UserId => id;
        public string? UserName => id;
        public bool IsAdmin => operadorId is null;
        public int? OperadorId => operadorId;
        public string? IpAddress => null;
    }

    private sealed class SemRegisto : IActivityLog
    {
        public Task LogAsync(string categoria, string acao, string mensagem, NivelRegisto nivel = NivelRegisto.Info,
            int? gtfsFeedId = null, string? ownerId = null, string? userName = null) => Task.CompletedTask;
    }

    private sealed class SemTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(Microsoft.AspNetCore.Http.HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(Microsoft.AspNetCore.Http.HttpContext context, IDictionary<string, object> values) { }
    }

    private static readonly Utilizador Gestor = new("admin", null);
    private static readonly int Ano = DateOnly.FromDateTime(DateTime.Today).Year + 1;
    private static DateOnly Dia(int dia) => new(Ano, 3, dia);

    private readonly SqliteConnection _conexao = new("Data Source=:memory:");
    private Utilizador _operador = null!;
    private int _circulacao, _h1, _h2;

    private ApplicationDbContext Db(ICurrentUser u) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_conexao).UseSnakeCaseNamingConvention().Options, u);

    private static GeracaoPlanoService Geracao(ApplicationDbContext db, ICurrentUser u) =>
        new(db, new PlanoOperacaoService(db, new ImportacaoService(db, Options.Create(new GtfsOptions()), null!, new SemRegisto()), u, new SemRegisto()), new SemRegisto());

    private static PedidosController Controlador(ApplicationDbContext db, ICurrentUser u)
    {
        var (geracao, numeracao) = (Geracao(db, u), new NumeracaoService(db, u));
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        return new PedidosController(db, u, new SemRegisto(), numeracao, geracao, null!, new PedidoDiasService(db, geracao, numeracao))
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, new SemTempData())
        };
    }

    public async Task InitializeAsync()
    {
        await _conexao.OpenAsync();
        await using var db = Db(Gestor);
        await db.Database.EnsureCreatedAsync();
        db.Users.AddRange(new ApplicationUser { Id = "admin", UserName = "admin" }, new ApplicationUser { Id = "op", UserName = "op" });
        var op = new Operador { Nif = "B", Designacao = "Operador", OwnerId = "admin" };
        db.Paragens.AddRange(new Paragem { Codigo = "100", Nome = "TIC", OwnerId = "admin" }, new Paragem { Codigo = "1", Nome = "Destino", OwnerId = "admin" });
        await db.SaveChangesAsync();
        var paragens = await db.Paragens.OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
        var c = new Circulacao
        {
            ViagemId = "V1", OwnerId = "admin", Operador = op,
            Horarios =
            [
                new() { Codigo = "H1", Partida = new(9, 0), Percurso = HorarioRegras.Percurso(paragens) },
                new() { Codigo = "H2", Partida = new(10, 0), Percurso = HorarioRegras.Percurso(paragens) }
            ]
        };
        db.Circulacoes.Add(c);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var geracao = Geracao(db, Gestor);
        var completa = await db.Circulacoes.Include(x => x.Horarios).ThenInclude(h => h.Percurso).FirstAsync();
        await geracao.MarcarDiasAsync(completa, [Dia(1), Dia(2)], completa.Horarios.Single(h => h.Codigo == "H1"));
        await geracao.MarcarDiasAsync(completa, [Dia(3)], completa.Horarios.Single(h => h.Codigo == "H2"));
        db.ChangeTracker.Clear();
        // A circulação (e os horários) do plano do ano.
        var dia = await db.CirculacaoDias.Include(d => d.Horario).FirstAsync(d => d.Data == Dia(1));
        _circulacao = dia.CirculacaoId;
        _h1 = dia.HorarioId;
        _h2 = (await db.CirculacaoDias.FirstAsync(d => d.Data == Dia(3))).HorarioId;
        _operador = new Utilizador("op", op.Id);
    }

    public async Task DisposeAsync() => await _conexao.DisposeAsync();

    /// <summary>Dias marcados, ex.: "1 09".</summary>
    private async Task<string> Dias()
    {
        await using var db = Db(Gestor);
        var dias = await db.CirculacaoDias.OrderBy(d => d.Data).Select(d => new { d.Data, d.Horario!.Partida }).ToListAsync();
        return string.Join(", ", dias.Select(d => $"{d.Data.Day} {d.Partida:HH}"));
    }

    private static string Calendario(params int[] dias) => string.Join(",", dias.Select(d => Dia(d).ToString("yyyy-MM-dd")));

    private async Task<(IActionResult Resultado, PedidosController Controlador)> PedirAsync(PedidoAlteracao p, string calendario)
    {
        await using var db = Db(_operador);
        var controlador = Controlador(db, _operador);
        p.CirculacaoId ??= _circulacao;
        p.Descricao = "Motivo";
        return (await controlador.Criar(p, calendario, Ano), controlador);
    }

    private async Task<PedidoAlteracao> ResponderAsync(bool aceitar = true, bool aplicar = true, string? horaPartida = null)
    {
        int id;
        await using (var db = Db(Gestor))
        {
            id = await db.PedidosAlteracao.MaxAsync(p => p.Id);
            await Controlador(db, Gestor).Responder(id, aceitar ? EstadoPedido.Aceite : EstadoPedido.Rejeitado, "", aplicar, null, horaPartida: horaPartida is null ? null : TimeOnly.Parse(horaPartida));
        }
        await using var depois = Db(Gestor);
        return await depois.PedidosAlteracao.Include(p => p.Dias).SingleAsync(p => p.Id == id);
    }

    [Fact]
    public async Task AlteracaoDeDiasSoValeDepoisDeAceite()
    {
        // H1 estava em 1 e 2: passa a 2, 3 (que era do H2) e 4.
        var (r, _) = await PedirAsync(new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h1 }, Calendario(2, 3, 4));
        Assert.IsType<RedirectToActionResult>(r);
        Assert.Equal("1 09, 2 09, 3 10", await Dias());

        var p = await ResponderAsync();
        Assert.Equal((EstadoPedido.Aceite, true), (p.Estado, p.Aplicado));
        Assert.Equal([Dia(3), Dia(4)], p.DiasAMarcar());
        Assert.Equal([Dia(1)], p.DiasARetirar());
        Assert.Equal("2 09, 3 09, 4 09", await Dias());
    }

    [Fact]
    public async Task RejeitarOuAceitarSemAplicarNaoMudaOsDias()
    {
        await PedirAsync(new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h1 }, Calendario(4));
        Assert.Equal(EstadoPedido.Rejeitado, (await ResponderAsync(aceitar: false)).Estado);
        await PedirAsync(new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h1 }, Calendario(4));
        Assert.False((await ResponderAsync(aplicar: false)).Aplicado);
        Assert.Equal("1 09, 2 09, 3 10", await Dias());
    }

    [Fact]
    public async Task DiaQueEntretantoMudouDeHorarioNaoERetirado()
    {
        await PedirAsync(new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h1 }, Calendario(2));
        await using (var db = Db(Gestor))
        {
            var c = await db.Circulacoes.Include(x => x.Horarios).ThenInclude(h => h.Percurso).SingleAsync(x => x.Id == _circulacao);
            await Geracao(db, Gestor).MarcarDiasAsync(c, [Dia(1)], c.Horarios.Single(h => h.Id == _h2));
        }
        await ResponderAsync();
        Assert.Equal("1 10, 2 09, 3 10", await Dias());
    }

    [Fact]
    public async Task NovoHorarioCriaOHorarioComOPercursoEMarcaOsDias()
    {
        await PedirAsync(new() { Tipo = TipoPedido.NovoHorario, HorarioId = _h1, NovaPartida = new(11, 0), HorarioDesignacao = " Verão " }, Calendario(3, 5));
        Assert.Equal("1 09, 2 09, 3 10", await Dias());

        // A gestão pode aceitar com a hora sugerida pelo encaixe.
        var p = await ResponderAsync(horaPartida: "12:00");
        Assert.True(p.Aplicado);
        Assert.Equal("1 09, 2 09, 3 12, 5 12", await Dias());
        await using var db = Db(Gestor);
        var h = await db.Horarios.Include(x => x.Percurso).SingleAsync(x => x.CirculacaoId == _circulacao && x.Partida == new TimeOnly(12, 0));
        Assert.Equal(("Verão", 2, OrigemHorario.Manual), (h.Designacao, h.Percurso.Count, h.Origem));
    }

    [Fact]
    public async Task HorarioApagadoDeixaOPedidoPendente()
    {
        await PedirAsync(new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h2 }, Calendario(3, 6));
        await using (var db = Db(Gestor))
        {
            await db.CirculacaoDias.Where(d => d.HorarioId == _h2).ExecuteDeleteAsync();
            await db.Horarios.Where(h => h.Id == _h2).ExecuteDeleteAsync();
        }
        Assert.Equal(EstadoPedido.Pendente, (await ResponderAsync()).Estado);
        Assert.Equal("1 09, 2 09", await Dias());
    }

    [Fact]
    public async Task PedidosInvalidosSaoRecusados()
    {
        await using (var db = Db(Gestor))
            await db.Horarios.Where(h => h.Id == _h2).ExecuteUpdateAsync(s => s.SetProperty(h => h.VigenciaFim, Dia(5)));
        (PedidoAlteracao Pedido, string Calendario)[] casos =
        [
            (new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h1 }, Calendario(1, 2)),            // nada muda
            (new() { Tipo = TipoPedido.AlteracaoDias }, Calendario(4)),                                 // sem horário
            (new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h2 }, Calendario(3, 9)),            // fora da vigência
            (new() { Tipo = TipoPedido.AlteracaoDias, HorarioId = _h1 }, "2020-01-01"),                // passado
            (new() { Tipo = TipoPedido.NovoHorario, HorarioId = _h1, NovaPartida = new(11, 0) }, ""),  // sem dias
            (new() { Tipo = TipoPedido.NovoHorario, HorarioId = _h1 }, Calendario(4)),                 // sem horas
            (new() { Tipo = TipoPedido.NovoHorario, HorarioId = _h1, NovaPartida = new(9, 0) }, Calendario(4)) // já existe
        ];
        foreach (var (pedido, calendario) in casos)
        {
            var (r, controlador) = await PedirAsync(pedido, calendario);
            Assert.IsType<ViewResult>(r);
            Assert.False(controlador.ModelState.IsValid);
        }
        await using var depois = Db(Gestor);
        Assert.Equal(0, await depois.PedidosAlteracao.CountAsync());
    }

    [Fact]
    public async Task OperadorNaoPedeSobreCirculacoesDeOutro()
    {
        var outro = new Utilizador("op", 9999);
        await using var db = Db(outro);
        Assert.IsType<NotFoundResult>(await Controlador(db, outro).Criar(new() { Tipo = TipoPedido.AlteracaoDias, CirculacaoId = _circulacao, HorarioId = _h1, Descricao = "x" }, Calendario(4), Ano));
    }

    [Fact]
    public async Task OperadorNaoGravaDiretamente()
    {
        await using var db = Db(_operador);
        var c = await db.Circulacoes.SingleAsync(x => x.Id == _circulacao);
        c.Comentarios = "alterado";
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => db.SaveChangesAsync());

        static bool SoAdmin(Type t, string acao) => t.GetMethods().Where(m => m.Name == acao)
            .All(m => m.GetCustomAttribute<AuthorizeAttribute>()?.Roles == Roles.Admin);
        foreach (var acao in new[] { "Editor", "Prever", "Guardar", "Delete" }) Assert.True(SoAdmin(typeof(CalendarioController), acao), acao);
        foreach (var acao in new[] { "DefinirDias", "GuardarHorario", "MudarHoras", "RemoverHorario" }) Assert.True(SoAdmin(typeof(CirculacoesController), acao), acao);
    }
}
