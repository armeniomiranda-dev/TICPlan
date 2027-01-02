using System.IO.Compression;
using System.Text;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Um .xlsx só é aceite sem macros, objetos embutidos nem conteúdo disfarçado.</summary>
public class XlsxSegurancaTests
{
    private const string Tipos = "<Types><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/></Types>";

    private static MemoryStream Livro(params (string Nome, string Conteudo)[] extra)
    {
        var partes = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = Tipos, ["_rels/.rels"] = "<Relationships/>", ["xl/workbook.xml"] = "<workbook/>",
            ["xl/worksheets/sheet1.xml"] = "<worksheet/>"
        };
        foreach (var (nome, conteudo) in extra) partes[nome] = conteudo;
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (nome, conteudo) in partes)
            {
                using var s = zip.CreateEntry(nome).Open();
                s.Write(Encoding.Latin1.GetBytes(conteudo));
            }
        return ms;
    }

    private static string Recusa(Stream s) => Assert.Throws<InvalidDataException>(() => XlsxSeguranca.Validar(s)).Message;

    [Fact]
    public void AceitaUmLivroNormal() => XlsxSeguranca.Validar(Livro(
        ("xl/media/image1.png", "\u0089PNG\r\n"), ("xl/printerSettings/printerSettings1.bin", "\0\u0001H\0P\0"),
        ("xl/drawings/vmlDrawing1.vml", "<xml><br></xml>"),
        ("xl/worksheets/_rels/sheet1.xml.rels", "<Relationships><Relationship Type=\"http://x/hyperlink\" Target=\"https://x.pt\" TargetMode=\"External\"/></Relationships>")));

    [Theory]
    [InlineData("xl/vbaProject.bin", "macros")]
    [InlineData("xl/macrosheets/sheet1.xml", "macros")]
    [InlineData("xl/activeX/activeX1.xml", "controlos")]
    [InlineData("xl/embeddings/oleObject1.bin", "embutidos")]
    [InlineData("xl/x.dll", "não permitido")]
    [InlineData("xl/media/x.exe", "não permitido")]
    [InlineData("xl/outro.bin", "não permitido")]
    [InlineData("../x.xml", "Caminho")]
    public void RecusaPartesPerigosas(string nome, string motivo) => Assert.Contains(motivo, Recusa(Livro((nome, "<a/>"))));

    [Theory]
    [InlineData("application/vnd.ms-excel.sheet.macroEnabled.main+xml")]
    [InlineData("application/vnd.ms-office.vbaProject")]
    public void RecusaXlsmComONomeTrocado(string tipo) =>
        Assert.Contains("macros", Recusa(Livro(("[Content_Types].xml", $"<Types><Override PartName=\"/xl/workbook.xml\" ContentType=\"{tipo}\"/></Types>"))));

    [Fact]
    public void RecusaMacroGuardadaComOutroNome() => Assert.Contains("macros", Recusa(Livro(("xl/_rels/workbook.xml.rels",
        "<Relationships><Relationship Type=\"http://schemas.microsoft.com/office/2006/relationships/vbaProject\" Target=\"media/a.png\"/></Relationships>"))));

    [Theory]
    [InlineData("xl/media/image1.png", "MZ\u0090", "disfarçado")]
    [InlineData("xl/printerSettings/printerSettings1.bin", "\u00D0\u00CF\u0011\u00E0", "disfarçado")]
    [InlineData("xl/styles.xml", "MZ\u0090", "disfarçado")]
    [InlineData("xl/styles.xml", "echo 1", "corrompido")]
    [InlineData("xl/styles.xml", "<!DOCTYPE a [<!ENTITY b SYSTEM \"file:///c:/x\">]><a>&b;</a>", "corrompido")]
    [InlineData("xl/externalLinks/externalLink1.xml", "<externalLink><ddeLink ddeService=\"cmd\"/></externalLink>", "DDE")]
    public void RecusaConteudoPerigoso(string nome, string conteudo, string motivo) => Assert.Contains(motivo, Recusa(Livro((nome, conteudo))));

    [Fact]
    public void RecusaXlsAntigoOuComPalavraPasse() =>
        Assert.Contains("palavra-passe", Recusa(new MemoryStream([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1])));

    [Fact]
    public void RecusaConteudoDemasiadoGrande() =>
        Assert.Throws<InvalidDataException>(() => XlsxSeguranca.Validar(Livro(), maxTotalBytes: 50));

    [Fact]
    public void RecusaZipQueNaoEExcel()
    {
        var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true)) zip.CreateEntry("a.xml");
        Assert.Contains("válido", Recusa(ms));
    }
}
