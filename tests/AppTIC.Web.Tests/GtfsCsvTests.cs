using System.IO.Compression;
using System.Text;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Regras de leitura e cópia dos CSV do GTFS (não podem mudar com a versão do CsvHelper).</summary>
public class GtfsCsvTests
{
    private const string Cab = "stop_id,stop_name\r\n";

    private static MemoryStream Zip(params (string Nome, string Texto)[] ficheiros)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (nome, texto) in ficheiros)
            {
                using var s = zip.CreateEntry(nome).Open();
                s.Write(Encoding.UTF8.GetBytes(texto));
            }
        ms.Position = 0;
        return ms;
    }

    [Theory]
    [InlineData(Cab + "A,Um\r\n", "Um")]
    [InlineData("\uFEFF" + Cab + "A,Um\r\n", "Um")]
    [InlineData("\uFEFF\"stop_id\",\"stop_name\"\r\n\"A\",\"Um\"\r\n", "Um")]
    [InlineData(Cab + "A,\"Rua \"\"X\"\", 1\"\r\n", "Rua \"X\", 1")]
    [InlineData(Cab + "A,\"L1\r\nL2\"\r\n", "L1\r\nL2")]
    [InlineData(Cab + "A,Rua \"X\" 1\r\n", "Rua \"X\" 1")]   // aspas soltas
    [InlineData(Cab + "A\r\n", "")]                            // campo em falta
    [InlineData(Cab + "A,x,y,z\r\n", "x")]                     // campos a mais
    [InlineData(Cab + "\r\nA,x\r\n", "x")]                     // linha vazia
    [InlineData(Cab + "A,a;b;c;d\r\n", "a;b;c;d")]             // o separador não é adivinhado
    public void LeORegisto(string texto, string nome)
    {
        using var zip = new ZipArchive(Zip(("stops.txt", texto)));
        var linha = Assert.Single(GtfsZip.Ler(zip, "stops.txt"));
        Assert.Equal("A", linha["stop_id"]);
        Assert.Equal(nome, linha["stop_name"]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(Cab)]
    public void SemRegistos(string texto)
    {
        using var zip = new ZipArchive(Zip(("stops.txt", texto)));
        Assert.Empty(GtfsZip.Ler(zip, "stops.txt"));
    }

    [Theory]
    [InlineData("\n", true)]
    [InlineData("\r\n", true)]
    [InlineData("\n", false)]
    [InlineData("\r\n", false)]
    public void OFiltroMantemOTextoEAsMudancasDeLinha(string nl, bool comFim)
    {
        var stops = $"stop_id,stop_name{nl}\"A\",\"Rua \"\"X\"\", 1\"{nl}Z,Fora{nl}B, Dois ";
        var entrada = Path.GetTempFileName();
        var saida = Path.GetTempFileName();
        try
        {
            using (var ms = Zip(
                ("stops.txt", stops + (comFim ? nl : "")),
                ("stop_times.txt", "trip_id,stop_id,stop_sequence\nT,A,1\nT,B,2\nU,Z,1\n"),
                ("trips.txt", "trip_id,route_id,service_id\nT,R,S\nU,R,S\n")))
                File.WriteAllBytes(entrada, ms.ToArray());

            var r = GtfsTicFilter.Filter(entrada, saida, ["A"]);

            Assert.Equal((1, 2, 2), (r.Viagens, r.Horarios, r.Paragens));
            using var zip = ZipFile.OpenRead(saida);
            using var leitor = new StreamReader(zip.GetEntry("stops.txt")!.Open());
            Assert.Equal($"stop_id,stop_name{nl}\"A\",\"Rua \"\"X\"\", 1\"{nl}B, Dois {nl}", leitor.ReadToEnd());
        }
        finally
        {
            File.Delete(entrada);
            File.Delete(saida);
        }
    }
}
