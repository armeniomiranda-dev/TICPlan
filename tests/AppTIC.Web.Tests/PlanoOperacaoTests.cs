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
    public void GerarPlanoAssociaSeparaEAssinalaConflitos()
    {
        var d = GeracaoPlanoService.Distribuir(
        [
            new CandidataPlano(1, "a", "V1", null, false),
            new CandidataPlano(2, "a", "V2", null, true),
            new CandidataPlano(3, "a", "V3", null, false),
            new CandidataPlano(4, "a", "V4", 9, true),
            new CandidataPlano(5, "a", "V4", null, false),
            new CandidataPlano(6, "b", "V3", null, false)
        ], [("a", "V3")]);
        // V3 do login "a" já está no plano; V4 sem plano tem prioridade sobre a de outro plano.
        Assert.Equal([1, 5, 6], d.Associar);
        Assert.Equal([2], d.Separar);
        Assert.Equal([3, 4], d.Conflitos.Select(c => c.Id));
    }

    [Fact]
    public void CopiaParaOAnoSoLevaDiasEHorasDoAno()
    {
        var c = new Circulacao
        {
            Id = 5, OwnerId = "a", OperadorId = 1, ViagemId = "V1", IdTic = "1001",
            Dias = [new() { Data = new(2026, 12, 31) }, new() { Data = new(2027, 1, 1) }, new() { Data = new(2027, 1, 2) }],
            Percurso = [new() { Sequencia = 1, ParagemId = 3 }],
            HorariosTic = [new() { DataInicio = new(2026, 12, 1), DataFim = new(2027, 1, 31), Partida = new(10, 0) },
                new() { DataInicio = new(2026, 1, 1), DataFim = new(2026, 11, 30), Partida = new(9, 0) }]
        };
        var copia = GeracaoPlanoService.CopiaParaOAno(c, 2027, 8, new DateOnly(2026, 12, 31));
        Assert.Equal((0, 8, "V1", "1001"), (copia.Id, copia.PlanoOperacaoId, copia.ViagemId, copia.IdTic));
        Assert.Equal([new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 2)], copia.Dias.Select(d => d.Data));
        var h = Assert.Single(copia.HorariosTic);
        Assert.Equal((new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 31)), (h.DataInicio, h.DataFim));
        Assert.Equal(new TimeOnly(10, 0), copia.Partida);
        Assert.Equal(3, Assert.Single(copia.Percurso).ParagemId);
        Assert.Equal(3, c.Dias.Count);
    }

    [Fact]
    public void AnosDaFolhaExcelVemDosDias()
    {
        var a = new ExcelCirculacao();
        a.Dias.Add(new DateOnly(2027, 1, 1));
        a.Dias.Add(new DateOnly(2026, 12, 31));
        var semDias = new ExcelCirculacao();
        var dados = new ExcelDados();
        dados.Circulacoes.AddRange([a, semDias]);
        var anos = ExcelImportService.Anos(dados);
        Assert.Equal([2026, 2027], anos);
        Assert.Equal([2026, 2027], ExcelImportService.AnosDaCirculacao(a, anos));
        Assert.Equal([2026], ExcelImportService.AnosDaCirculacao(semDias, anos));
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

            // Os planos vêm das datas: V2 chega a 2027, por isso o intervalo abrange dois anos; só com V1, um.
            var (de, ate) = (new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31));
            Assert.Equal([2026, 2027], GtfsImportService.Anos(dados, dados.Viagens, de, ate));
            Assert.Equal([2026], GtfsImportService.Anos(dados, [v1], de, ate));
        }
        finally
        {
            File.Delete(zip);
        }
    }
}
