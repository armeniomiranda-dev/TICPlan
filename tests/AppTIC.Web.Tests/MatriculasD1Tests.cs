using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.Terminal;
using AppTIC.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Matrículas e pedidos de dias pela API, plano diário, registo, retenção, exportação e emails dos alertas.</summary>
public sealed class MatriculasD1Tests : IAsyncLifetime
{
    private sealed class Cliente(string id, int? operadorId, string? api) : ICurrentUser
    {
        public string? UserId => id;
        public string? UserName => id;
        public bool IsAdmin => operadorId is null;
        public int? OperadorId => operadorId;
        public string? IpAddress => "10.0.0.1";
        public string? ApiCliente => api;
    }

    private sealed class Relogio : TimeProvider
    {
        public DateTime Local = new(2027, 3, 10, 9, 0, 0);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override DateTimeOffset GetUtcNow() => new(Local, TimeSpan.Zero);
    }

    private sealed class ConfigFixa : ITerminalConfigProvider
    {
        public ConfigTerminal Atual => ConfigTerminal.Omissao;
        public void Invalidar() { }
    }

    private sealed class SemRegisto : IActivityLog
    {
        public Task LogAsync(string categoria, string acao, string mensagem, NivelRegisto nivel = NivelRegisto.Info,
            int? gtfsFeedId = null, string? ownerId = null, string? userName = null) => Task.CompletedTask;
    }

    private sealed class Correio : IEnvioEmail
    {
        public bool Falha;
        public readonly List<(string Para, string Assunto, string Texto)> Enviados = [];
        public Task EnviarAsync(IReadOnlyList<string> destinatarios, string assunto, string texto, CancellationToken ct = default)
        {
            if (Falha) throw new IOException("sem ligação");
            Enviados.Add((string.Join(",", destinatarios), assunto, texto));
            return Task.CompletedTask;
        }
    }

    private static readonly DateOnly Hoje = new(2027, 3, 10), Amanha = new(2027, 3, 11);
    private readonly SqliteConnection _conexao = new("Data Source=:memory:");
    private readonly Relogio _relogio = new();
    private readonly IConfiguration _config = new ConfigurationBuilder().Build();
    private Cliente _a = null!, _b = null!;
    private int _v1, _v2;

    private DbContextOptions<ApplicationDbContext> Opcoes => new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_conexao).UseSnakeCaseNamingConvention().Options;
    private ApplicationDbContext Db(ICurrentUser? u = null) => new(Opcoes, u ?? UtilizadorSistema.Instancia);
    private PlanoDiarioMatriculas Plano() => new(Opcoes, _config, new CaisService(new ConfigFixa()), new ConfigFixa(), _relogio, NullLogger<PlanoDiarioMatriculas>.Instance);
    private OperacaoService Operacao(ApplicationDbContext db, ICurrentUser u) => new(db, _config, new CaisService(new ConfigFixa()), new ConfigFixa(), u);

    private async Task<IReadOnlyList<ResultadoServicoApi>> EnviarAsync(ICurrentUser u, DateOnly dia, params ServicoApi[] servicos)
    {
        await using var db = Db(u);
        return await new MatriculasD1Service(db, Operacao(db, u), _config, u, Plano(), _relogio).AplicarApiAsync(dia, servicos);
    }

    private async Task<ResultadoPedidoDias> PedirAsync(ICurrentUser u, bool retirar, PedidoDiasApi pedido)
    {
        await using var db = Db(u);
        var registo = new SemRegisto();
        var geracao = new GeracaoPlanoService(db, new PlanoOperacaoService(db, new ImportacaoService(db, Options.Create(new GtfsOptions()), null!, registo), u, registo), registo);
        return await new PedidoDiasApiService(db, new PedidoDiasService(db, geracao, new NumeracaoService(db, u)), registo, u, _relogio).CriarAsync(pedido, retirar);
    }

    /// <summary>V1 (operador A) passa às 10:00–10:30 e V2 (operador B) às 12:00–12:30, hoje e amanhã.</summary>
    public async Task InitializeAsync()
    {
        await _conexao.OpenAsync();
        await using var db = Db();
        await db.Database.EnsureCreatedAsync();
        var (opA, opB) = (new Operador { Nif = "A", Designacao = "Operador A", OwnerId = "admin" }, new Operador { Nif = "B", Designacao = "Operador B", OwnerId = "admin" });
        db.Roles.Add(new() { Id = "r", Name = Roles.Admin });
        db.Users.AddRange(new ApplicationUser { Id = "admin", UserName = "admin", Email = "admin@exemplo.pt" },
            new ApplicationUser { Id = "a", UserName = "a", Operador = opA }, new ApplicationUser { Id = "b", UserName = "b", Operador = opB });
        db.UserRoles.Add(new() { UserId = "admin", RoleId = "r" });
        Circulacao Nova(string viagem, string idTic, Operador op, int hora)
        {
            var h = new Horario { Codigo = "H1", Chegada = new(hora, 0), Partida = new(hora, 30) };
            return new Circulacao { OwnerId = "admin", Operador = op, ViagemId = viagem, IdTic = idTic, Horarios = [h],
                Dias = [new() { Data = Hoje, Horario = h }, new() { Data = Amanha, Horario = h }] };
        }
        var (c1, c2) = (Nova("V1", "8001", opA, 10), Nova("V2", "9001", opB, 12));
        db.Circulacoes.AddRange(c1, c2);
        await db.SaveChangesAsync();
        (_v1, _v2, _a, _b) = (c1.Id, c2.Id, new("a", opA.Id, "cli-a"), new("b", opB.Id, "cli-b"));
    }

    public Task DisposeAsync() => _conexao.DisposeAsync().AsTask();

    [Theory]
    [InlineData("09:30", "Aplicado")]
    [InlineData("09:31", "Rejeitado")]
    public async Task AlteraSeAteTrintaMinutosAntesDaEntrada(string agora, string estado)
    {
        _relogio.Local = Hoje.ToDateTime(TimeOnly.Parse(agora));
        var r = Assert.Single(await EnviarAsync(_a, Hoje, new ServicoApi("V1", null, "aa-00-bb", null)));
        Assert.Equal((estado, new DateTime(2027, 3, 10, 9, 30, 0)), (r.Estado, r.AlteravelAte));
        await using var db = Db();
        Assert.Equal(estado == "Aplicado" ? 1 : 0, await db.PlanoViaturas.CountAsync());
    }

    [Fact]
    public async Task APaginaFechaServicoAServicoEOAdminAlteraSempre()
    {
        var pagina = new Cliente("a", _a.OperadorId, null);
        var admin = new Cliente("admin", null, null);
        async Task<T> Com<T>(ICurrentUser u, Func<MatriculasD1Service, Task<T>> acao)
        {
            await using var db = Db(u);
            return await acao(new MatriculasD1Service(db, Operacao(db, u), _config, u, Plano(), _relogio));
        }
        await using (var db = Db())
        {
            // O operador A passa a ter também um serviço às 12:00.
            (await db.Circulacoes.SingleAsync(c => c.Id == _v2)).OperadorId = _a.OperadorId!.Value;
            await db.SaveChangesAsync();
        }
        Assert.Equal(1, (await Com(pagina, d => d.GuardarAsync(Hoje, new Dictionary<int, string?> { [_v1] = "AA00BB" }))).Servicos);

        _relogio.Local = Hoje.ToDateTime(new(9, 31)); // V1 (10:00) fechou, V2 (12:00) não
        var vista = await Com(pagina, d => d.VistaAsync(Hoje, null));
        Assert.Equal([false, true], vista.Linhas.Select(l => l.Editavel));
        Assert.True(vista.Editavel);
        var r = await Com(pagina, d => d.GuardarAsync(Hoje, new Dictionary<int, string?> { [_v1] = "CC11DD", [_v2] = "EE22FF" }));
        Assert.Equal(1, r.Servicos);
        Assert.StartsWith("V1: o prazo terminou a 10/03/2027 às 09:30", Assert.Single(r.Ignoradas));
        Assert.Empty((await Com(pagina, d => d.GuardarAsync(Hoje, new Dictionary<int, string?> { [_v1] = "AA00BB" }))).Ignoradas); // sem mudança não avisa
        Assert.Single((await Com(pagina, d => d.ImportarAsync(Hoje, "8001;GG33HH", false))).Ignoradas);

        _relogio.Local = Hoje.ToDateTime(new(11, 31));
        vista = await Com(pagina, d => d.VistaAsync(Hoje, null));
        Assert.False(vista.Editavel);
        Assert.NotNull(vista.Bloqueio);
        Assert.Equal(1, (await Com(admin, d => d.GuardarAsync(Hoje, new Dictionary<int, string?> { [_v1] = "CC11DD" }))).Servicos);
    }

    [Fact]
    public async Task OOperadorSoAlteraOsSeusServicosECadaServicoERespondidoPorSi()
    {
        var r = await EnviarAsync(_a, Amanha, new("V2", null, "AA00BB", null), new(null, "8001", "AA00BB", ["AA00BB"]), new("V1", null, null, null),
            new("V1", null, "AA00BB", ["CC11DD"]), new("v1", null, "EE22FF", null), null!);
        Assert.Equal(["Rejeitado", "Rejeitado", "Rejeitado", "Aplicado", "Rejeitado", "Rejeitado"], r.Select(x => x.Estado));
        await using var db = Db();
        Assert.Equal([("AA00BB", false), ("CC11DD", true)], (await db.PlanoViaturas.OrderBy(p => p.Id).ToListAsync()).Select(p => (p.Matricula, p.Desdobramento)));
    }

    [Fact]
    public async Task RegistaCadaAlteracaoEAtualizaOPlanoDoDia()
    {
        await EnviarAsync(_a, Amanha, new ServicoApi("V1", null, "AA00BB", ["CC11DD"]));
        Assert.Equal("SemAlteracao", (await EnviarAsync(_a, Amanha, new ServicoApi("V1", null, "AA00BB", ["CC11DD"])))[0].Estado);
        await EnviarAsync(_a, Amanha, new ServicoApi("V1", null, "CC11DD", null)); // a de desdobramento passa a principal

        await using var db = Db(_a);
        var registos = (await db.MatriculaRegistos.ToListAsync()).Select(r => (r.Acao, r.Matricula, r.Desdobramento, r.Origem, r.ApiCliente)).ToHashSet();
        Assert.Equal(new[]
        {
            (AcaoMatricula.Adicionada, "AA00BB", false, OrigemMatricula.Api, (string?)"cli-a"), (AcaoMatricula.Adicionada, "CC11DD", true, OrigemMatricula.Api, "cli-a"),
            (AcaoMatricula.Removida, "AA00BB", false, OrigemMatricula.Api, "cli-a"), (AcaoMatricula.Alterada, "CC11DD", false, OrigemMatricula.Api, "cli-a")
        }.ToHashSet(), registos);
        var linha = await db.MatriculasD1.SingleAsync(); // o filtro esconde o serviço do outro operador
        Assert.Equal(("V1", "CC11DD", 0, new DateTime(2027, 3, 11, 10, 0, 0)), (linha.ViagemId, linha.Matricula, linha.Desdobramentos.Count, linha.Entrada));
        await using var outro = Db(_b);
        Assert.Empty(await outro.MatriculaRegistos.ToListAsync());
        Assert.Equal("V2", (await outro.MatriculasD1.SingleAsync()).ViagemId);
    }

    [Fact]
    public async Task OJobAbreAmanhaFechaOntemEMantemOHistoricoSemACirculacao()
    {
        await Plano().ExecutarAsync();
        await EnviarAsync(_a, Hoje, new ServicoApi("V1", null, "AA00BB", ["CC11DD"]));
        await Plano().ExecutarAsync(); // repetir não muda nada
        await using (var db = Db())
        {
            Assert.Equal(4, await db.MatriculasD1.CountAsync());
            // V2 deixa de se realizar amanhã, já com o plano aberto.
            await db.CirculacaoDias.Where(d => d.CirculacaoId == _v2 && d.Data == Amanha).ExecuteDeleteAsync();
        }
        _relogio.Local = _relogio.Local.AddDays(1);
        await Plano().ExecutarAsync();
        await using (var db = Db())
        {
            Assert.True(await db.MatriculasD1.Where(m => m.Data == Hoje).AllAsync(m => m.FechadoEm != null && m.RetiradoEm == null));
            Assert.NotNull((await db.MatriculasD1.SingleAsync(m => m.Data == Amanha && m.CirculacaoId == _v2)).RetiradoEm);
            db.Circulacoes.Remove(await db.Circulacoes.SingleAsync(c => c.Id == _v1));
            await db.SaveChangesAsync();
        }
        await Plano().ExecutarAsync();
        await using (var db = Db())
        {
            var guardado = await db.MatriculasD1.SingleAsync(m => m.Data == Hoje && m.CirculacaoId == _v1);
            Assert.Equal(("AA00BB", "CC11DD"), (guardado.Matricula, Assert.Single(guardado.Desdobramentos)));
            Assert.Equal(2, await db.MatriculaRegistos.CountAsync());
        }
    }

    [Fact]
    public async Task ARetencaoApagaSoOQueTemMaisDeCincoAnos()
    {
        var limite = Hoje.AddYears(-5);
        await using (var db = Db())
        {
            foreach (var d in new[] { limite, limite.AddDays(-1) })
            {
                db.MatriculasD1.Add(new() { Data = d, CirculacaoId = 1, FechadoEm = DateTime.UtcNow });
                db.MatriculaRegistos.Add(new() { Data = d });
                db.PlanoViaturas.Add(new() { Data = d, CirculacaoId = _v1, Matricula = "AA00BB" });
            }
            await db.SaveChangesAsync();
        }
        await Plano().ExecutarAsync();
        await using var depois = Db();
        Assert.Equal((limite, limite, limite), (await depois.MatriculasD1.MinAsync(m => m.Data), (await depois.MatriculaRegistos.SingleAsync()).Data, (await depois.PlanoViaturas.SingleAsync()).Data));
    }

    [Fact]
    public async Task AExportacaoDuplicaODesdobramentoEIgnoraASimulacao()
    {
        await EnviarAsync(_a, Amanha, new ServicoApi("V1", null, "ZZ99ZZ", ["AA00BB"]));
        await using var db = Db();
        await Operacao(db, UtilizadorSistema.Instancia).AdicionarMatriculaAsync(Amanha, _v2, "SIM001");
        var linhas = new List<(string, string, string)>();
        await foreach (var l in new ExportacaoPlaneamento(db, _config, new CaisService(new ConfigFixa())).LinhasAsync(Amanha, Amanha, calcularCais: true)) linhas.Add((l.Trip, l.Matricula, l.Cais));
        Assert.Equal([("V1", "ZZ99ZZ"), ("V1", "AA00BB"), ("V2", "")], linhas.Select(l => (l.Item1, l.Item2)));
        Assert.NotEqual(linhas[0].Item3, linhas[1].Item3); // um cais por viatura
    }

    [Fact]
    public async Task PedirDiasCriaPedidoPendenteEAlertaSemMudarOPlano()
    {
        var novo = new DateOnly(2027, 3, 20);
        var r = await PedirAsync(_a, false, new("V1", null, null, [novo], "Reforço"));
        Assert.Empty(r.Erros);
        Assert.Single((await PedirAsync(_a, true, new(null, "8001", "H1", [Amanha], null))).Pedido!.Dias, d => d.Retirar && d.Data == Amanha);
        await using var db = Db();
        Assert.Equal(4, await db.CirculacaoDias.CountAsync());
        Assert.All(await db.PedidosAlteracao.ToListAsync(), p => Assert.Equal((TipoPedido.AlteracaoDias, EstadoPedido.Pendente, "a"), (p.Tipo, p.Estado, p.PedidoPorId)));
        var alertas = await db.Alertas.OrderBy(a => a.Id).ToListAsync();
        Assert.Equal(2, alertas.Count);
        Assert.Equal($"Pedidos/Details/{r.Pedido!.Id}", alertas[0].Caminho);
        Assert.Contains("20/03/2027", alertas[0].Mensagem);
    }

    [Fact]
    public async Task RecusaPedidosDeDiasInvalidosSemGravarNada()
    {
        var novo = new DateOnly(2027, 3, 20);
        PedidoDiasApi P(string? viagem, string? horario, params DateOnly[] d) => new(viagem, null, horario, [.. d], null);
        Assert.Single((await PedirAsync(_a, false, P("V2", null, novo))).Erros);          // de outro operador
        Assert.Single((await PedirAsync(_a, false, P("V1", null, Amanha))).Erros);        // já se realiza
        Assert.Single((await PedirAsync(_a, true, P("V1", null, novo))).Erros);           // não se realiza
        Assert.Single((await PedirAsync(_a, true, P("V1", null, Hoje))).Erros);           // só a partir de amanhã
        Assert.Single((await PedirAsync(_a, false, P("V1", "H9", novo))).Erros);          // horário inexistente
        Assert.Single((await PedirAsync(_a, false, P("V1", null, novo, novo.AddYears(1)))).Erros);
        Assert.Single((await PedirAsync(_a, false, P("V1", null))).Erros);
        await using (var db = Db()) Assert.Equal((0, 0), (await db.PedidosAlteracao.CountAsync(), await db.Alertas.CountAsync()));

        Assert.Empty((await PedirAsync(_a, false, P("V1", null, novo))).Erros);
        Assert.Contains("pendente", Assert.Single((await PedirAsync(_a, false, P("V1", null, novo))).Erros)); // repetido
    }

    [Fact]
    public async Task OsAlertasSeguemUmaVezPorEmailEVoltamATentarQuandoFalham()
    {
        await using (var db = Db())
        {
            db.Alertas.AddRange(new Alerta { Titulo = "Novo", Mensagem = "m", Caminho = "Pedidos/Details/1", CriadoEm = _relogio.Local },
                new Alerta { Titulo = "Antigo", CriadoEm = _relogio.Local.AddDays(-2) });
            await db.SaveChangesAsync();
        }
        var correio = new Correio { Falha = true };
        async Task Enviar()
        {
            await using var db = Db();
            await new AlertasEmail(db, correio, Options.Create(new EmailOptions { UrlBase = "https://tic.exemplo/" }), _relogio, NullLogger<AlertasEmail>.Instance).EnviarPendentesAsync();
        }
        await Enviar();
        correio.Falha = false;
        await Enviar(); // ainda à espera da próxima tentativa
        Assert.Empty(correio.Enviados);
        _relogio.Local = _relogio.Local.AddMinutes(6);
        await Enviar();
        await Enviar();
        var (para, assunto, texto) = Assert.Single(correio.Enviados);
        Assert.Equal(("admin@exemplo.pt", "[MobtTIC] Novo"), (para, assunto));
        Assert.EndsWith("https://tic.exemplo/Pedidos/Details/1", texto);
    }
}
