using System.IO.Compression;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Cruzamento das circulações e do tempo real com o GTFS filtrado TIC.</summary>
public class CruzamentoGtfsTests
{
    private const string Flix = "1000-10-0900032027-PGA#LBO-00";

    [Theory]
    [InlineData(MetodologiaGtfs.Flixbus, Flix, "1000TN10")]
    [InlineData(MetodologiaGtfs.Flixbus, "N785-2-2255012027-VGO#LBO-00", "N785TN2")]
    [InlineData(MetodologiaGtfs.Flixbus, "1000TN10", null)]
    [InlineData(MetodologiaGtfs.RedeExpressos, "101101:00602:8:0", "006-02")]
    [InlineData(MetodologiaGtfs.RedeExpressos, "101750:00801:63:0", "008-01")]
    [InlineData(MetodologiaGtfs.RedeExpressos, "008-01", null)]
    [InlineData(MetodologiaGtfs.RedeExpressos, "101101:602:8:0", null)]
    [InlineData(MetodologiaGtfs.RedeExpressos, "101101-00602-8-0", null)]
    public void CodigoAPartirDoTripId(MetodologiaGtfs m, string tripId, string? codigo) => Assert.Equal(codigo, CodigoCirculacao.DoTripId(m, tripId));

    [Theory]
    [InlineData(Flix, "1000TN10")]
    [InlineData("1000TN10", "1000TN10")]
    [InlineData("1000TN10/11001", "1000TN10")]
    public void CodigoDaCirculacaoRegistada(string viagemId, string codigo) =>
        Assert.Equal(codigo, CodigoCirculacao.DaCirculacao(MetodologiaGtfs.Flixbus, viagemId));

    [Fact]
    public void LinhaEViagemTambemDoCodigo() => Assert.Equal(("1000B", 12), CodigoCirculacao.LinhaViagemFlixbus("1000BTN12"));

    [Fact]
    public void MetodologiaDoOperadorOuDoGrupo()
    {
        Assert.Equal(MetodologiaGtfs.Flixbus, CodigoCirculacao.Metodologia(new Operador { Designacao = "Flixbus" }));
        Assert.Equal(MetodologiaGtfs.RedeExpressos, CodigoCirculacao.Metodologia(new Operador { Designacao = "Rede Nacional de Expressos" }));
        Assert.Equal(MetodologiaGtfs.RedeExpressos, CodigoCirculacao.Metodologia(new Operador { Designacao = "Outro", Grupo = new Operador { Designacao = "RNE" } }));
        Assert.Null(CodigoCirculacao.Metodologia(new Operador { Designacao = "STCP" }));
    }

    private static GtfsDadosImportacao Gtfs(string fuso, string stopTimes, string tripId, string inicio, string fim)
    {
        var caminho = Path.GetTempFileName();
        try
        {
            using (var zip = new ZipArchive(File.Create(caminho), ZipArchiveMode.Create))
                foreach (var (nome, texto) in new[]
                {
                    ("agency.txt", $"agency_id,agency_timezone\nA,{fuso}\n"),
                    ("stops.txt", "stop_id,stop_name\nTIC,TIC\nX,Fora\n"),
                    ("routes.txt", "route_id,route_short_name\nR,1000\n"),
                    ("trips.txt", $"route_id,service_id,trip_id\nR,S,{tripId}\n"),
                    ("stop_times.txt", "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n" + stopTimes),
                    ("calendar.txt", $"service_id,monday,tuesday,wednesday,thursday,friday,saturday,sunday,start_date,end_date\nS,1,1,1,1,1,1,1,{inicio},{fim}\n")
                })
                {
                    using var w = new StreamWriter(zip.CreateEntry(nome).Open());
                    w.Write(texto);
                }
            return GtfsImportService.Ler(caminho, ["TIC"]);
        }
        finally { File.Delete(caminho); }
    }

    [Theory]
    [InlineData(2026, 10, 24, 10)]  // hora de verão: 09:00 UTC = 10:00 em Lisboa
    [InlineData(2026, 10, 25, 9)]   // hora de inverno
    public void HorasDoGtfsPassamParaAHoraDeLisboa(int ano, int mes, int dia, int hora)
    {
        var g = Gtfs("UTC", $"{Flix},09:00:00,09:00:00,TIC,1\n{Flix},12:00:00,12:00:00,X,2\n", Flix, "20261001", "20261130");
        var p = Assert.Single(CruzamentoGtfs.Passagens(g, MetodologiaGtfs.Flixbus, new DateOnly(ano, mes, dia)));
        Assert.Equal(new DateTime(ano, mes, dia, hora, 0, 0), p.Partida);
    }

    [Fact]
    public void ODiaMudaComOFusoEComHorasDepoisDas24()
    {
        // 23:30 UTC no verão é 00:30 do dia seguinte; 37:40 é 13:40 do dia seguinte.
        var verao = Gtfs("UTC", $"{Flix},23:30:00,23:30:00,TIC,1\n{Flix},25:00:00,25:00:00,X,2\n", Flix, "20260701", "20260701");
        Assert.Empty(CruzamentoGtfs.Passagens(verao, MetodologiaGtfs.Flixbus, new DateOnly(2026, 7, 1)));
        Assert.Single(CruzamentoGtfs.Passagens(verao, MetodologiaGtfs.Flixbus, new DateOnly(2026, 7, 2)));
        var longa = Gtfs("Europe/Lisbon", $"{Flix},07:00:00,07:00:00,X,1\n{Flix},37:40:00,37:40:00,TIC,2\n", Flix, "20261201", "20261201");
        Assert.Equal(new DateTime(2026, 12, 2, 13, 40, 0),
            Assert.Single(CruzamentoGtfs.Passagens(longa, MetodologiaGtfs.Flixbus, new DateOnly(2026, 12, 2))).Partida);
    }

    private static PassagemGtfs P(string tripId, int h, int m) =>
        new(tripId, CodigoCirculacao.DoTripId(MetodologiaGtfs.RedeExpressos, tripId), null, new DateTime(2027, 1, 4, h, m, 0).AddMinutes(-5), new DateTime(2027, 1, 4, h, m, 0));

    [Fact]
    public void CruzaPeloCodigoEComparaADepartureTimeComAPartidaOuAChegada()
    {
        var linhas = CruzamentoGtfs.Cruzar(MetodologiaGtfs.RedeExpressos,
        [
            new(1, "006-02", "RNE", null, new(9, 50), new(10, 0)),
            new(2, "006-03", "RNE", null, new(11, 0), new(11, 10), HoraCalculada.Partida),  // termina no TIC
            new(3, "006-04", "RNE", null, null, new(12, 0)),
            new(4, "006-05", "RNE", null, null, new(13, 0))
        ],
        [P("1:00602:8:0", 10, 0), P("2:00602:8:0", 15, 0), P("3:00603:8:0", 11, 0), P("4:00604:8:0", 12, 15), P("5:00699:8:0", 14, 0)]);

        CruzamentoLinha De(int id) => linhas.Single(l => l.Circulacao?.Id == id);
        Assert.Equal((EstadoCruzamento.Igual, "1:00602:8:0"), (De(1).Estado, De(1).Gtfs!.TripId));
        Assert.Equal(EstadoCruzamento.Igual, De(2).Estado);
        Assert.Equal((EstadoCruzamento.HoraDiferente, 15), (De(3).Estado, De(3).DiferencaMinutos));
        Assert.Equal(EstadoCruzamento.SemGtfs, De(4).Estado);
        Assert.Equal(["006-99", "006-02"], linhas.Where(l => l.Estado == EstadoCruzamento.SemCirculacao).Select(l => l.Codigo));
    }

    private static HorarioDoPlano H(int id, string viagem, int h, int m, string? linha = null, params int[] dias) =>
        new(id, "H1", id, viagem, "RNE", linha, null, new(h, m), HoraCalculada.Nenhuma, null, dias.Select(d => new DateOnly(2027, 1, d)).ToHashSet());

    private static IEnumerable<PassagemGtfs> V(string tripId, int h, int m, string? linha, params int[] dias) =>
        dias.Select(d => new PassagemGtfs(tripId, CodigoCirculacao.DoTripId(MetodologiaGtfs.RedeExpressos, tripId), linha,
            new DateTime(2027, 1, d, h, m, 0), new DateTime(2027, 1, d, h, m, 0)) { Dia = new DateOnly(2027, 1, d) });

    [Fact]
    public void CruzaOPlanoPorHorario()
    {
        var linhas = CruzamentoGtfs.CruzarPlano(MetodologiaGtfs.RedeExpressos,
        [
            H(1, "006-02", 10, 0, "50", 4, 5, 6), H(2, "006-02", 10, 30, "50", 9, 10), // dias úteis e fim de semana
            H(3, "006-03", 11, 0, "12", 4), H(4, "006-04", 12, 0, null, 4), H(5, "006-05", 13, 0, null, 20), H(6, "006-06", 14, 0, null, 4)
        ],
        [
            .. V("1:00602:8:0", 10, 0, "50", 4), .. V("2:00602:8:0", 10, 0, "50", 5, 6), .. V("3:00602:8:0", 10, 30, "50", 9, 10),
            .. V("4:00603:8:0", 11, 0, "13", 4), .. V("5:00604:8:0", 12, 15, null, 4), .. V("6:00605:8:0", 13, 0, null, 4), .. V("7:00699:8:0", 15, 0, null, 4, 5)
        ]);

        CruzamentoPlanoLinha De(int id) => linhas.Single(l => l.Horario?.Id == id);
        Assert.Equal((EstadoCruzamento.Igual, "2:00602:8:0", 2), (De(1).Estado, De(1).Gtfs!.TripId, De(1).DiasComuns));
        Assert.Equal(["1:00602:8:0", "3:00602:8:0"], De(1).OutrosTripIds.Order());
        Assert.Equal((EstadoCruzamento.Igual, "3:00602:8:0"), (De(2).Estado, De(2).Gtfs!.TripId));
        Assert.Equal((EstadoCruzamento.Igual, true), (De(3).Estado, De(3).LinhaDiferente));
        Assert.Equal((EstadoCruzamento.HoraDiferente, 15), (De(4).Estado, De(4).DiferencaMinutos));
        Assert.Equal(EstadoCruzamento.SemDiasComuns, De(5).Estado);
        Assert.Equal(EstadoCruzamento.SemGtfs, De(6).Estado);
        Assert.Equal("7:00699:8:0", Assert.Single(linhas, l => l.Estado == EstadoCruzamento.SemCirculacao).Gtfs!.TripId);
    }

    [Fact]
    public void APassagemEmTempoRealEncontraACirculacao()
    {
        var hora = new DateTimeOffset(2027, 1, 4, 10, 0, 0, TimeSpan.Zero);
        var flix = new FlixbusSnapshot([], [new(TipoPassagem.Partida, "r", "1000", 10, null, null, null, null, hora, hora, 0, null, null, false, null)], hora, null);
        var l = Assert.Single(TempoRealAgregado.DaFlixbus(flix, hora));
        Assert.Equal(("1000TN10", new DateOnly(2027, 1, 4)), (l.Codigo, l.Dia!.Value));
        var g = new PassagemGtfs(Flix, "1000TN10", "1000", hora.DateTime, hora.DateTime);
        var cruzadas = CruzamentoGtfs.Cruzar(MetodologiaGtfs.Flixbus, [new(7, "1000TN10", "Flixbus", null, null, new(10, 0))], [g]);
        Assert.Equal((7, EstadoCruzamento.Igual), (CruzamentoGtfsService.Escolher(cruzadas, l)!.Circulacao!.Id, CruzamentoGtfsService.Escolher(cruzadas, l)!.Estado));
    }
}
