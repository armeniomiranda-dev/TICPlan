using System.IO.Compression;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Cruzamento com a base de dados: feed do grupo, circulações dos membros e passagens em tempo real.</summary>
public sealed class CruzamentoGtfsServiceTests : IAsyncLifetime
{
    private sealed class Admin : ICurrentUser
    {
        public string? UserId => "admin";
        public string? UserName => "admin";
        public bool IsAdmin => true;
        public int? OperadorId => null;
        public string? IpAddress => null;
    }

    private static readonly DateOnly Dia = new(2027, 1, 4);
    private readonly SqliteConnection _conexao = new("Data Source=:memory:");
    private readonly string _pasta = Directory.CreateTempSubdirectory("gtfs-tic").FullName;
    private ApplicationDbContext _db = null!;
    private CruzamentoGtfsService _servico = null!;

    private void Zip(string nome, string fuso, string tripId)
    {
        using var zip = new ZipArchive(File.Create(Path.Combine(_pasta, nome)), ZipArchiveMode.Create);
        foreach (var (ficheiro, texto) in new[]
        {
            ("agency.txt", $"agency_id,agency_timezone\nA,{fuso}\n"),
            ("stops.txt", "stop_id,stop_name\nTIC,TIC\nX,Fora\n"),
            ("routes.txt", "route_id,route_short_name\nR,1\n"),
            ("trips.txt", $"route_id,service_id,trip_id\nR,S,{tripId}\n"),
            ("stop_times.txt", $"trip_id,arrival_time,departure_time,stop_id,stop_sequence\n{tripId},10:00:00,10:00:00,TIC,1\n{tripId},12:00:00,12:00:00,X,2\n"),
            ("calendar_dates.txt", "service_id,date,exception_type\nS,20270104,1\n")
        })
        {
            using var w = new StreamWriter(zip.CreateEntry(ficheiro).Open());
            w.Write(texto);
        }
    }

    public async Task InitializeAsync()
    {
        await _conexao.OpenAsync();
        _db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_conexao).UseSnakeCaseNamingConvention().Options, new Admin());
        await _db.Database.EnsureCreatedAsync();
        _db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var grupo = new Operador { Designacao = "RNE", OwnerId = "admin", EGrupo = true, GtfsParagensTic = "TIC" };
        var membro = new Operador { Nif = "1", Designacao = "Membro", OwnerId = "admin", Grupo = grupo };
        var flix = new Operador { Nif = "2", Designacao = "Flixbus", OwnerId = "admin", GtfsParagensTic = "TIC" };
        Zip("rne.zip", "Europe/Lisbon", "1:00602:8:0");
        Zip("flix.zip", "UTC", "1000-10-1000012027-PGA#LBO-00");
        foreach (var (op, ficheiro) in new[] { (grupo, "rne.zip"), (flix, "flix.zip") })
            _db.GtfsFeeds.Add(new GtfsFeed { Nome = ficheiro, OwnerId = "admin", Operador = op, CaminhoArmazenamento = "o", CaminhoFiltrado = ficheiro, Estado = GtfsFeedEstado.Valido });
        foreach (var (op, id, h) in new[] { (membro, "006-02", 10), (flix, "1000TN10", 9) })
        {
            var horario = new Horario { Codigo = "H1", Partida = new(h, 0) };
            _db.Circulacoes.Add(new Circulacao { ViagemId = id, OwnerId = "admin", Operador = op, Horarios = [horario], Dias = [new CirculacaoDia { Data = Dia, Horario = horario }] });
        }
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var gtfs = new GtfsFeedService(_db, null!, Options.Create(new GtfsOptions { StoragePath = _pasta }), null!, null!);
        _servico = new CruzamentoGtfsService(_db, gtfs, new GtfsTicCache());
    }

    public async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        await _conexao.DisposeAsync();
        Directory.Delete(_pasta, true);
    }

    [Fact]
    public async Task JuntaAsPassagensAsCirculacoesEAoGtfs()
    {
        var hora = new DateTimeOffset(2027, 1, 4, 10, 0, 0, TimeSpan.Zero);
        var rne = await _db.Circulacoes.FirstAsync(c => c.ViagemId == "006-02");
        LinhaTempoReal L(string chave, string? codigo, int? circulacao) => new(chave, "", TipoServico.Autocarro, "", null, null, null, null, "TIC", null,
            "Partida", hora, hora, null, false, null, true, false, codigo, codigo is null ? null : Dia, circulacao);

        var r = await _servico.JuntarAsync([L("flixbus:a", "1000TN10", null), L("rne:1", "006-02", rne.Id), L("cp:1", null, null), L("flixbus:b", "9999TN1", null)]);

        Assert.Equal((EstadoCruzamento.HoraDiferente, 60), (r[0].Cruzamento!.Estado, r[0].Cruzamento!.DiferencaMinutos));
        Assert.Equal((EstadoCruzamento.Igual, rne.Id), (r[1].Cruzamento!.Estado, r[1].Cruzamento!.Circulacao!.Id));
        Assert.Null(r[2].Cruzamento);
        Assert.Null(r[3].Cruzamento);
    }
}
