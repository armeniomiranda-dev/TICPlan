using System.IO.Compression;
using System.Text;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Um .zip GTFS só é aceite se tiver apenas ficheiros de texto GTFS.</summary>
public class GtfsZipSegurancaTests
{
    private static readonly GtfsZipLimites Limites = new();

    private static Dictionary<string, byte[]> Feed() => new Dictionary<string, string>
    {
        ["agency.txt"] = "agency_id,agency_name,agency_url,agency_timezone\r\n1,Operador,https://x.pt,Europe/Lisbon\r\n",
        ["stops.txt"] = "\uFEFFstop_id,stop_name\r\nA,\"Estação, \"\"X\"\"\r\n2.ª linha\"\r\n",
        ["routes.txt"] = "route_id,route_type\nR,3\n",
        ["trips.txt"] = "route_id,service_id,trip_id\nR,S,T\n",
        ["stop_times.txt"] = "trip_id,stop_id,stop_sequence\nT,A,1\n",
        ["calendar_dates.txt"] = "service_id,date,exception_type\nS,20270102,1\n"
    }.ToDictionary(f => f.Key, f => Encoding.UTF8.GetBytes(f.Value));

    private static MemoryStream Zip(IEnumerable<KeyValuePair<string, byte[]>> ficheiros, Action<ZipArchiveEntry>? mudar = null)
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (nome, conteudo) in ficheiros)
            {
                var e = zip.CreateEntry(nome);
                mudar?.Invoke(e);
                using var s = e.Open();
                s.Write(conteudo);
            }
        return ms;
    }

    private static string Recusa(Stream zip, GtfsZipLimites? limites = null) =>
        Assert.Throws<InvalidDataException>(() => GtfsZipSeguranca.Validar(zip, limites ?? Limites)).Message;

    private static string RecusaCom(string nome, byte[] conteudo)
    {
        var feed = Feed();
        feed[nome] = conteudo;
        return Recusa(Zip(feed));
    }

    [Fact]
    public void AceitaUmGtfsNormal()
    {
        var feed = Feed();
        feed["shapes.txt"] = [];                                   // opcional vazio
        feed["bus_extra.txt"] = "id,valor\n1,2\n"u8.ToArray();    // extensão do operador
        feed["locations.geojson"] = """{"type":"FeatureCollection","features":[]}"""u8.ToArray();
        GtfsZipSeguranca.Validar(Zip(feed), Limites);
    }

    [Fact]
    public void AceitaTudoDentroDeUmaPasta() =>
        GtfsZipSeguranca.Validar(Zip(Feed().Select(f => new KeyValuePair<string, byte[]>("gtfs/" + f.Key, f.Value)).Prepend(new("gtfs/", []))), Limites);

    [Theory]
    [InlineData("x.dll")]
    [InlineData("x.exe")]
    [InlineData("x.ps1")]
    [InlineData("x.bat")]
    [InlineData("x.cshtml")]
    [InlineData("web.config")]
    [InlineData("plano.xlsm")]
    [InlineData("plano.docm")]
    [InlineData("outro.zip")]
    [InlineData("stops.txt.exe")]
    [InlineData("stops.exe.txt")]
    [InlineData("stops.txt ")]
    [InlineData("sem_extensao")]
    [InlineData("__MACOSX/._stops.txt")]
    public void RecusaOutrosFicheiros(string nome) => Assert.Contains("não permitido", RecusaCom(nome, "a,b\n"u8.ToArray()));

    [Theory]
    [InlineData("../x.txt")]
    [InlineData("/x.txt")]
    [InlineData("a/b/x.txt")]
    [InlineData("..\\x.txt")]
    [InlineData("C:x.txt")]
    [InlineData("x.txt:oculto.txt")]
    public void RecusaCaminhosPerigosos(string nome) => Assert.Contains("Caminho não permitido", RecusaCom(nome, "a,b\n"u8.ToArray()));

    [Theory]
    [InlineData("MZ\u0090", "Windows")]
    [InlineData("PK\u0003\u0004", "Office")]
    [InlineData("\u007FELF", "Linux")]
    [InlineData("#!/bin/sh\n", "script")]
    [InlineData("<script>", "HTML")]
    public void RecusaConteudoDisfarcadoDeTxt(string inicio, string motivo) =>
        Assert.Contains(motivo, RecusaCom("shapes.txt", Encoding.Latin1.GetBytes(inicio)));

    [Fact]
    public void RecusaBinarioAMeioDoTexto() =>
        Assert.Contains("binário", RecusaCom("shapes.txt", "shape_id,shape_pt_lat,shape_pt_lon,shape_pt_sequence\n1,2,3,\0\n"u8.ToArray()));

    [Fact]
    public void RecusaTextoQueNaoEUtf8() =>
        Assert.Contains("UTF-8", RecusaCom("stops.txt", Encoding.Latin1.GetBytes("stop_id,stop_name\nA,Estação\n")));

    [Fact]
    public void RecusaUtf8CortadoNoFim() =>
        Assert.Contains("UTF-8", RecusaCom("stops.txt", [.. "stop_id\nA"u8, 0xC3]));

    [Fact]
    public void AceitaCarateresPartidosEntreBlocosDeLeitura()
    {
        var feed = Feed();
        feed["stops.txt"] = Encoding.UTF8.GetBytes("stop_id,stop_name\n" + string.Concat(Enumerable.Repeat("A,€€ç\n", 40000)));
        GtfsZipSeguranca.Validar(Zip(feed), Limites);
    }

    [Theory]
    [InlineData("trips.txt", "route_id,service_id\nR,S\n", "trip_id")]
    [InlineData("calendar.txt", "a,b\n1,2\n", "monday")]
    [InlineData("stops.txt", "", "vazio")]
    [InlineData("notas.txt", "Remove-Item C:\\* ; echo 1\n", "cabeçalho")]
    [InlineData("locations.geojson", "{\"type\":\"x\"}", "GeoJSON")]
    public void RecusaBlocosQueNaoSaoGtfs(string nome, string texto, string motivo) =>
        Assert.Contains(motivo, RecusaCom(nome, Encoding.UTF8.GetBytes(texto)));

    [Theory]
    [InlineData("trips.txt")]
    [InlineData("calendar_dates.txt")]
    public void RecusaSemFicheiroObrigatorio(string nome)
    {
        var feed = Feed();
        feed.Remove(nome);
        Assert.Contains("falta " + nome.Split('_')[0].Replace("calendar", "calendar.txt"), Recusa(Zip(feed)));
    }

    [Fact]
    public void RecusaNomesRepetidos() => Assert.Contains("repetido", RecusaCom("STOPS.txt", "stop_id\nA\n"u8.ToArray()));

    [Fact]
    public void RecusaLigacoesSimbolicas() =>
        Assert.Contains("ligação", Recusa(Zip(Feed(), e => { if (e.Name == "stops.txt") e.ExternalAttributes = unchecked((int)0xA1FF0000); })));

    [Fact]
    public void RecusaZipBomb()
    {
        var bomba = new byte[5_000_000];
        Array.Fill(bomba, (byte)'a');
        Assert.Contains("zip bomb", RecusaCom("shapes.txt", bomba));
    }

    [Fact]
    public void RecusaTamanhosAcimaDoLimite()
    {
        Assert.Contains("demasiado grande", Recusa(Zip(Feed()), new GtfsZipLimites(MaxTotalBytes: 100)));
        Assert.Contains("demasiado grande", Recusa(Zip(Feed()), new GtfsZipLimites(MaxFicheiroBytes: 50)));
        Assert.Contains("demasiados", Recusa(Zip(Feed()), new GtfsZipLimites { MaxEntradas = 3 }));
    }

    [Fact]
    public void RecusaTamanhoDeclaradoFalso()
    {
        // Muda no índice do zip o tamanho declarado do primeiro ficheiro para 1 byte.
        var bytes = Zip(Feed()).ToArray();
        var i = bytes.AsSpan().IndexOf("PK\x01\x02"u8);
        BitConverter.GetBytes(1).CopyTo(bytes, i + 24);
        Recusa(new MemoryStream(bytes));
    }

    [Fact]
    public void RecusaAspasPorFechar() =>
        Assert.Contains("aspas", Recusa(Zip(new Dictionary<string, byte[]>(Feed())
        {
            ["stops.txt"] = Encoding.UTF8.GetBytes("stop_id,stop_name\nA,\"x\n" + string.Concat(Enumerable.Repeat("B,y\n", 500)))
        }), new GtfsZipLimites { MaxRegistoBytes = 1000 }));

    [Fact]
    public void RecusaPalavraPasse()
    {
        // Liga o bit de cifra no índice do zip.
        var bytes = Zip(Feed()).ToArray();
        bytes[bytes.AsSpan().IndexOf("PK\x01\x02"u8) + 8] |= 1;
        Assert.Contains("palavra-passe", Recusa(new MemoryStream(bytes)));
    }

    [Fact]
    public void RecusaExecutavelComZipNoFim()
    {
        byte[] sfx = [.. "MZ"u8, .. new byte[500], .. Zip(Feed()).ToArray()];
        Assert.Contains("zip válido", Recusa(new MemoryStream(sfx)));
    }

    [Fact]
    public void RecusaDadosEscondidosEntreAsEntradas()
    {
        // Carga extra antes do índice, com o deslocamento do índice corrigido para o zip continuar a abrir.
        var bytes = Zip(Feed()).ToArray();
        var indice = bytes.AsSpan().IndexOf("PK\x01\x02"u8);
        byte[] com = [.. bytes[..indice], .. new byte[50_000], .. bytes[indice..]];
        BitConverter.GetBytes(indice + 50_000).CopyTo(com, com.AsSpan().LastIndexOf("PK\x05\x06"u8) + 16);
        Assert.Contains("escondidos", Recusa(new MemoryStream(com)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("isto não é um zip")]
    [InlineData("PK\u0003\u0004 lixo")]
    public void RecusaOQueNaoEZip(string texto) => Recusa(new MemoryStream(Encoding.Latin1.GetBytes(texto)));

    [Fact]
    public void RecusaZipTruncado() => Recusa(new MemoryStream(Zip(Feed()).ToArray()[..^60]));
}
