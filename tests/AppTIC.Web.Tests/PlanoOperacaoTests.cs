using System.IO.Compression;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

public class PlanoOperacaoTests
{
    [Fact]
    public void CodigoTicAnoOperadorNumero() => Assert.Equal("TIC-2026-12-002", PlanoOperacao.Formatar(2026, 12, 2));

    [Fact]
    public void TitularEOGrupoOuOOperador()
    {
        Assert.Equal(7, PlanoOperacao.Titular(new Operador { Id = 12, GrupoId = 7 }));
        Assert.Equal(12, PlanoOperacao.Titular(new Operador { Id = 12 }));
    }

    [Fact]
    public void LimitaIntervaloAoAno()
    {
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)),
            PlanoOperacaoService.LimitarAoAno(2026, new DateOnly(2025, 12, 1), new DateOnly(2027, 2, 1)));
        Assert.Equal((new DateOnly(2026, 3, 1), new DateOnly(2026, 12, 31)),
            PlanoOperacaoService.LimitarAoAno(2026, new DateOnly(2026, 3, 1), null));
    }

    [Fact]
    public void ExcelSoImportaDiasDoAno()
    {
        var c = new ExcelCirculacao();
        foreach (var d in new[] { new DateOnly(2025, 12, 31), new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1) })
            c.Dias.Add(d);
        Assert.Equal([new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31)], ExcelImportService.DiasNoAno(c, 2026));
    }

    /// <summary>
    /// Serviço diário em dez/2026–jan/2027. V1 chega ao TIC às 23:50 e parte às 24:20 (dia seguinte): o dia da circulação é
    /// o da chegada, por isso 31/12/2026 fica no plano de 2026. V2 chega às 24:30: o dia é o seguinte ao dia de serviço.
    /// </summary>
    [Fact]
    public void ChegaAntesEParteDepoisDaMeiaNoiteFicaNoDiaDaChegada()
    {
        var zip = Path.Combine(Path.GetTempPath(), $"gtfs_{Guid.NewGuid():N}.zip");
        try
        {
            using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                void Txt(string nome, string conteudo)
                {
                    using var w = new StreamWriter(z.CreateEntry(nome).Open());
                    w.Write(conteudo.Replace("\r", ""));
                }
                Txt("stops.txt", "stop_id,stop_name,stop_lat,stop_lon\nA,Origem,41.1,-8.6\nTIC,Terminal,41.2,-8.6\nB,Destino,41.3,-8.6\n");
                Txt("routes.txt", "route_id,route_short_name,route_long_name\nR,1,Linha\n");
                Txt("trips.txt", "route_id,service_id,trip_id\nR,S,V1\nR,S,V2\n");
                Txt("stop_times.txt", "trip_id,arrival_time,departure_time,stop_id,stop_sequence\n"
                    + "V1,23:00:00,23:00:00,A,1\nV1,23:50:00,24:20:00,TIC,2\nV1,25:00:00,25:00:00,B,3\n"
                    + "V2,23:30:00,23:30:00,A,1\nV2,24:30:00,24:45:00,TIC,2\nV2,25:30:00,25:30:00,B,3\n");
                Txt("calendar.txt", "service_id,monday,tuesday,wednesday,thursday,friday,saturday,sunday,start_date,end_date\n"
                    + "S,1,1,1,1,1,1,1,20261230,20261231\n");
            }
            var dados = GtfsImportService.Ler(zip, ["TIC"]);
            var (inicio, fim) = PlanoOperacaoService.LimitarAoAno(2026, null, null);

            var v1 = dados.Viagens.Single(v => v.TripId == "V1");
            Assert.Equal(0, v1.DiasDesvio);
            Assert.Equal(new TimeOnly(23, 50), v1.Chegada);
            Assert.Equal(new TimeOnly(0, 20), v1.Partida);
            Assert.Equal([new DateOnly(2026, 12, 30), new DateOnly(2026, 12, 31)], dados.Dias(v1, inicio, fim));

            var v2 = dados.Viagens.Single(v => v.TripId == "V2");
            Assert.Equal(1, v2.DiasDesvio);
            // Serviço de 31/12 chega ao TIC a 01/01/2027: pertence ao plano de 2027.
            Assert.Equal([new DateOnly(2026, 12, 31)], dados.Dias(v2, inicio, fim));
            Assert.Equal([new DateOnly(2027, 1, 1)], dados.Dias(v2, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31)));
        }
        finally
        {
            File.Delete(zip);
        }
    }
}
