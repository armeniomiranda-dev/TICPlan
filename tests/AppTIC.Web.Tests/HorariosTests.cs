using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Horários da circulação: horas por dia, percurso, trip_id e ligação aos calendários.</summary>
public sealed class HorariosTests : IAsyncLifetime
{
    private sealed class Admin : ICurrentUser
    {
        public string? UserId => "admin";
        public string? UserName => "admin";
        public bool IsAdmin => true;
        public int? OperadorId => null;
        public string? IpAddress => null;
    }

    private sealed class SemRegisto : IActivityLog
    {
        public Task LogAsync(string categoria, string acao, string mensagem, NivelRegisto nivel = NivelRegisto.Info,
            int? gtfsFeedId = null, string? ownerId = null, string? userName = null) => Task.CompletedTask;
    }

    private readonly SqliteConnection _conexao = new("Data Source=:memory:");
    private ApplicationDbContext _db = null!;
    private GeracaoPlanoService _geracao = null!;
    private CalendarioService _calendarios = null!;

    public async Task InitializeAsync()
    {
        await _conexao.OpenAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_conexao).UseSnakeCaseNamingConvention().Options, new Admin());
        await _db.Database.EnsureCreatedAsync();
        _db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var op = new Operador { Nif = "B", Designacao = "Operador", OwnerId = "admin" };
        _db.Paragens.AddRange(new Paragem { Codigo = "100", Nome = "TIC", OwnerId = "admin" }, new Paragem { Codigo = "1", Nome = "Destino", OwnerId = "admin" });
        await _db.SaveChangesAsync();
        var paragens = await _db.Paragens.OrderBy(p => p.Id).Select(p => p.Id).ToListAsync();
        _db.Circulacoes.Add(new Circulacao
        {
            ViagemId = "V1", OwnerId = "admin", Operador = op,
            Horarios =
            [
                new() { Codigo = "H1", Partida = new(9, 0), TripId = "T1", Percurso = HorarioRegras.Percurso(paragens) },
                new() { Codigo = "H2", Partida = new(10, 0), Percurso = HorarioRegras.Percurso([paragens[0]]) }
            ]
        });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var planos = new PlanoOperacaoService(_db, new ImportacaoService(_db, Options.Create(new GtfsOptions()), null!, new SemRegisto()), new Admin(), new SemRegisto());
        _geracao = new GeracaoPlanoService(_db, planos, new SemRegisto());
        _calendarios = new CalendarioService(_db, _geracao);
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _conexao.DisposeAsync();
    }

    private static CalendarioRequest Calendario(string nome, DateOnly de, DateOnly ate, List<int> semana, params int[] horarios) =>
        new(0, nome, de, ate, semana, Recorrencia.Semanal, null, null, null, null, null, [.. horarios]);

    private async Task<int> GuardarAsync(CalendarioRequest r)
    {
        _db.ChangeTracker.Clear();
        return (await _calendarios.GuardarAsync(r)).Calendario.Id;
    }

    private async Task<int> HorarioId(string codigo) => await _db.Horarios.Where(h => h.Codigo == codigo).OrderBy(h => h.Id).Select(h => h.Id).FirstAsync();

    /// <summary>Partida de cada dia do serviço, ex.: "0104 9".</summary>
    private async Task<List<string>> Dias() => (await _db.CirculacaoDias.AsNoTracking().OrderBy(d => d.Data).Select(d => new { d.Data, d.Horario!.Partida }).ToListAsync())
        .Select(d => $"{d.Data:MMdd} {d.Partida!.Value.Hour}").ToList();

    private async Task<Circulacao> Circulacao() => await _db.Circulacoes.OrderBy(c => c.Id).FirstAsync();

    [Fact]
    public async Task CadaCalendarioDaOSeuHorarioAosDias()
    {
        // 4 a 10 jan 2027: segunda a domingo.
        var (h1, h2) = (await HorarioId("H1"), await HorarioId("H2"));
        var uteis = await GuardarAsync(Calendario("Úteis", new(2027, 1, 4), new(2027, 1, 10), [1, 2, 3, 4, 5], h1));
        await GuardarAsync(Calendario("Sábados", new(2027, 1, 4), new(2027, 1, 10), [6], h2));
        string[] esperado = ["0104 9", "0105 9", "0106 9", "0107 9", "0108 9", "0109 10"];
        Assert.Equal(esperado, await Dias());

        // Guardar outra vez o dos dias úteis não desmarca o sábado do outro calendário.
        await GuardarAsync(Calendario("Úteis", new(2027, 1, 4), new(2027, 1, 10), [1, 2, 3, 4, 5], h1) with { Id = uteis });
        Assert.Equal(esperado, await Dias());
    }

    [Fact]
    public async Task DoisHorariosNoMesmoDiaSaoRecusados()
    {
        var (h1, h2) = (await HorarioId("H1"), await HorarioId("H2"));
        await GuardarAsync(Calendario("A", new(2027, 1, 4), new(2027, 1, 10), [1, 2], h1));
        var antes = await Dias();
        var erro = await Assert.ThrowsAsync<InvalidDataException>(() => GuardarAsync(Calendario("B", new(2027, 1, 4), new(2027, 1, 10), [2, 3], h2)));
        Assert.Contains("\"A\" em 05/01/2027.", erro.Message);
        await Assert.ThrowsAsync<InvalidDataException>(() => GuardarAsync(Calendario("C", new(2027, 2, 1), new(2027, 2, 7), [1], h1, h2)));
        _db.ChangeTracker.Clear();
        Assert.Equal(antes, await Dias());
        Assert.Equal(1, await _db.Calendarios.CountAsync());
    }

    [Fact]
    public async Task MudarHorasSoAlteraOPeriodoEDivideOCalendario()
    {
        var h1 = await HorarioId("H1");
        var id = await GuardarAsync(Calendario("Todos", new(2027, 1, 4), new(2027, 1, 10), [0, 1, 2, 3, 4, 5, 6], h1));
        _db.ChangeTracker.Clear();
        Assert.Equal(2, await _geracao.DefinirHorarioAsync(await Circulacao(), new(2027, 1, 6), new(2027, 1, 7), null, new(11, 0)));
        string[] esperado = ["0104 9", "0105 9", "0106 11", "0107 11", "0108 9", "0109 9", "0110 9"];
        Assert.Equal(esperado, await Dias());

        // O horário novo mantém o percurso e o trip_id.
        var novo = await _db.Horarios.AsNoTracking().Include(h => h.Percurso).SingleAsync(h => h.Partida == new TimeOnly(11, 0));
        Assert.Equal(("T1", 2, OrigemHorario.Manual), (novo.TripId, novo.Percurso.Count, novo.Origem));
        var partes = await _db.CalendarioHorarios.AsNoTracking().OrderBy(l => l.De ?? DateOnly.MinValue).ToListAsync();
        Assert.Equal([(h1, null, new DateOnly(2027, 1, 5)), (novo.Id, new DateOnly(2027, 1, 6), new DateOnly(2027, 1, 7)), (h1, new DateOnly(2027, 1, 8), (DateOnly?)null)],
            partes.Select(p => (p.HorarioId, p.De, p.Ate)));

        // Recalcular o calendário (ex.: feriado novo) não repõe as horas antigas.
        _db.ChangeTracker.Clear();
        await _calendarios.RecalcularAsync([id]);
        Assert.Equal(esperado, await Dias());
    }

    [Fact]
    public async Task MudarHorasSemDiasNoPeriodoERecusado()
    {
        await GuardarAsync(Calendario("Todos", new(2027, 1, 4), new(2027, 1, 10), [1], await HorarioId("H1")));
        _db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await _geracao.DefinirHorarioAsync(await Circulacao(), new(2027, 3, 1), new(2027, 3, 31), null, new(11, 0)));
        Assert.Equal(["0104 9"], await Dias());
    }

    [Fact]
    public async Task CalendarioEmDoisAnosEMudancaDeHorasSeguemOServico()
    {
        // 28 dez 2026 a 3 jan 2027.
        var id = await GuardarAsync(Calendario("Passagem", new(2026, 12, 28), new(2027, 1, 3), [0, 1, 2, 3, 4, 5, 6], await HorarioId("H1")));
        Assert.Equal(2, await _db.Circulacoes.CountAsync(c => _db.CirculacaoDias.Any(d => d.CirculacaoId == c.Id)));
        _db.ChangeTracker.Clear();
        Assert.Equal(4, await _geracao.DefinirHorarioAsync(await Circulacao(), new(2026, 12, 31), new(2027, 12, 31), null, new(12, 0)));
        string[] esperado = ["1228 9", "1229 9", "1230 9", "1231 12", "0101 12", "0102 12", "0103 12"];
        Assert.Equal(esperado, await Dias());
        _db.ChangeTracker.Clear();
        await _calendarios.RecalcularAsync([id]);
        Assert.Equal(esperado, await Dias());
        Assert.False(await _db.CirculacaoDias.AnyAsync(d => d.Horario!.CirculacaoId != d.CirculacaoId));
    }

    [Fact]
    public async Task TerminarApagaOsDiasEOCalendarioNaoOsRepoe()
    {
        var id = await GuardarAsync(Calendario("Todos", new(2027, 1, 4), new(2027, 1, 10), [0, 1, 2, 3, 4, 5, 6], await HorarioId("H1")));
        _db.ChangeTracker.Clear();
        Assert.Equal(4, await _geracao.TerminarAsync(await Circulacao(), new(2027, 1, 7)));
        _db.ChangeTracker.Clear();
        await _calendarios.RecalcularAsync([id]);
        Assert.Equal(["0104 9", "0105 9", "0106 9"], await Dias());
    }

    [Fact]
    public async Task MudarOutraVezJuntaHorariosIguaisELimpaOsVazios()
    {
        await GuardarAsync(Calendario("Todos", new(2027, 1, 4), new(2027, 1, 10), [0, 1, 2, 3, 4, 5, 6], await HorarioId("H1")));
        foreach (var hora in new[] { 11, 12, 9 })
        {
            _db.ChangeTracker.Clear();
            await _geracao.DefinirHorarioAsync(await Circulacao(), new(2027, 1, 6), new(2027, 1, 7), null, new(hora, 0));
        }
        Assert.All(await Dias(), d => Assert.EndsWith(" 9", d));
        // Ficam só os que têm dias ou já existiam sem dias (H1 e H2).
        Assert.DoesNotContain(await _db.Horarios.AsNoTracking().Select(h => h.Partida!.Value.Hour).ToListAsync(), h => h is 11 or 12);
        Assert.Equal(new TimeOnly(9, 0), (await _db.Circulacoes.AsNoTracking().Where(c => c.Dias.Any()).SingleAsync()).Partida);
    }

    private async Task<(int, int)> VigenciaAsync(string codigo, DateOnly? inicio, DateOnly? fim)
    {
        _db.ChangeTracker.Clear();
        var h = await _db.Horarios.Include(x => x.Percurso).Include(x => x.Circulacao).FirstAsync(x => x.Codigo == codigo);
        return await _calendarios.DefinirVigenciaAsync(h.Circulacao!, h, inicio, fim);
    }

    private static readonly List<int> Todos = [0, 1, 2, 3, 4, 5, 6];

    [Fact]
    public async Task SoContamOsDiasDentroDaVigenciaDoHorario()
    {
        await VigenciaAsync("H1", null, new(2027, 1, 6));
        await VigenciaAsync("H2", new(2027, 1, 7), null);
        // Um só calendário com os dois horários: cada dia fica com o que está em vigor.
        _db.ChangeTracker.Clear();
        var (c, dias) = await _calendarios.GuardarAsync(Calendario("Ano", new(2027, 1, 4), new(2027, 1, 10), Todos, await HorarioId("H1"), await HorarioId("H2")));
        Assert.Equal(7, dias);
        string[] esperado = ["0104 9", "0105 9", "0106 9", "0107 10", "0108 10", "0109 10", "0110 10"];
        Assert.Equal(esperado, await Dias());
        _db.ChangeTracker.Clear();
        await _calendarios.RecalcularAsync([c.Id]);
        Assert.Equal(esperado, await Dias());
    }

    [Fact]
    public async Task MudarAVigenciaRetiraERepoeDias()
    {
        await GuardarAsync(Calendario("Ano", new(2027, 1, 4), new(2027, 1, 10), Todos, await HorarioId("H1")));
        Assert.Equal((4, 0), await VigenciaAsync("H1", null, new(2027, 1, 6)));
        Assert.Equal(["0104 9", "0105 9", "0106 9"], await Dias());
        Assert.Equal((1, 2), await VigenciaAsync("H1", new(2027, 1, 5), new(2027, 1, 8)));
        Assert.Equal(["0105 9", "0106 9", "0107 9", "0108 9"], await Dias());
        Assert.Equal((0, 3), await VigenciaAsync("H1", null, null));
        Assert.Equal(7, (await Dias()).Count);
        await Assert.ThrowsAsync<InvalidDataException>(() => VigenciaAsync("H1", new(2027, 1, 5), new(2027, 1, 4)));
    }

    [Fact]
    public async Task AlargarAVigenciaNaoTiraDiasAOutroHorario()
    {
        await GuardarAsync(Calendario("Ano", new(2027, 1, 4), new(2027, 1, 10), Todos, await HorarioId("H1")));
        await VigenciaAsync("H1", null, new(2027, 1, 6));
        _db.ChangeTracker.Clear();
        await _geracao.MarcarDiasAsync(await Circulacao(), [new(2027, 1, 8)], await _db.Horarios.Include(h => h.Percurso).FirstAsync(h => h.Codigo == "H2"));
        var antes = await Dias();
        var erro = await Assert.ThrowsAsync<InvalidDataException>(() => VigenciaAsync("H1", null, new(2027, 1, 9)));
        Assert.Contains("H2 em 08/01/2027", erro.Message);
        _db.ChangeTracker.Clear();
        Assert.Equal(antes, await Dias());
        Assert.Equal(new DateOnly(2027, 1, 6), (await _db.Horarios.AsNoTracking().FirstAsync(h => h.Codigo == "H1")).VigenciaFim);
    }

    [Fact]
    public async Task AVigenciaValeNosPlanosDeVariosAnos()
    {
        await GuardarAsync(Calendario("Passagem", new(2026, 12, 28), new(2027, 1, 3), Todos, await HorarioId("H1")));
        Assert.Equal((2, 0), await VigenciaAsync("H1", new(2026, 12, 29), new(2027, 1, 2)));
        Assert.Equal(["1229 9", "1230 9", "1231 9", "0101 9", "0102 9"], await Dias());
        Assert.All(await _db.Horarios.AsNoTracking().Where(h => h.Dias.Any()).ToListAsync(), h => Assert.Equal(new DateOnly(2027, 1, 2), h.VigenciaFim));
        // Fora da vigência não se marca à mão.
        _db.ChangeTracker.Clear();
        await _geracao.MarcarDiasAsync(await Circulacao(), [new(2027, 1, 3)], await _db.Horarios.Include(h => h.Percurso).FirstAsync(h => h.Codigo == "H1"));
        Assert.Equal(5, (await Dias()).Count);
    }

    [Fact]
    public async Task ImportarFeriadoSubstituiADataGravada()
    {
        const int trofa = 113;
        DateOnly d11 = new(2027, 11, 11), d19 = new(2027, 11, 19), d20 = new(2027, 11, 20);
        var servico = new FeriadosService(_db, new HttpClient());
        // Duas datas gravadas: a importação deixa só uma. A de outro ano não muda.
        _db.Feriados.AddRange(new[] { d19, d20, new DateOnly(2028, 11, 19) }.Select(d => new Feriado { FeriadoTipoId = trofa, Data = d, Descricao = "F" }));
        await _db.SaveChangesAsync();

        var r = await servico.ImportarAsync([(trofa, d11, null), (trofa, d20, null)]);
        Assert.Equal(1, r.Total);
        Assert.Equal([d11, d19, d20], r.Datas);
        Assert.Equal([d11, new(2028, 11, 19)], await _db.Feriados.OrderBy(f => f.Data).Select(f => f.Data).ToListAsync());

        r = await servico.ImportarAsync([(trofa, d11, null)]);
        Assert.Equal(0, r.Total);
        Assert.Empty(r.Datas);
    }
}
