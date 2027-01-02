using System.IO.Compression;
using System.Xml;

namespace AppTIC.Web.Services;

/// <summary>
/// Verificação de segurança de um .xlsx antes de ser guardado: recusa macros (mesmo com o nome trocado de .xlsm para .xlsx),
/// controlos ActiveX, objetos embutidos, ligações DDE/OLE e qualquer parte que não seja XML, imagem ou definição de impressora.
/// </summary>
public static class XlsxSeguranca
{
    private const int MaxPartes = 2000;
    public const long MaxTotalBytes = 500L * 1024 * 1024;

    private static readonly XmlReaderSettings Xml = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
    private static readonly string[] Imagens = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".emf", ".wmf"];
    private static readonly string[] TiposProibidos = ["macro", "vbaProject", "activeX", "oleObject"];

    /// <summary>Lança <see cref="InvalidDataException"/>, com o motivo, se o ficheiro não puder ser aceite. A stream fica aberta.</summary>
    public static void Validar(Stream stream, long maxTotalBytes = MaxTotalBytes, CancellationToken ct = default)
    {
        // Os .xls antigos e os .xlsx com palavra-passe não são zips.
        if (!ZipSeguranca.ComecaComoZip(stream))
            throw new InvalidDataException("O ficheiro não é um .xlsx válido (pode ser um .xls antigo ou estar protegido por palavra-passe).");
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > MaxPartes) throw new InvalidDataException("O ficheiro .xlsx tem demasiadas partes.");
            var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            foreach (var e in zip.Entries)
            {
                ZipSeguranca.VerificarEntrada(e);
                if (!nomes.Add(e.FullName)) throw new InvalidDataException($"Parte repetida no .xlsx: {ZipSeguranca.Mostrar(e.FullName)}.");
                if (e.Name.Length > 0) VerificarNome(e.FullName.ToLowerInvariant());
                if ((total += e.Length) > maxTotalBytes) throw new InvalidDataException("O conteúdo do .xlsx é demasiado grande depois de descomprimido.");
            }
            ZipSeguranca.VerificarEspaco(zip, stream.Length);
            if (!nomes.Contains("[Content_Types].xml") || !nomes.Contains("xl/workbook.xml"))
                throw new InvalidDataException("O ficheiro não é um .xlsx válido.");
            foreach (var e in zip.Entries.Where(e => e.Name.Length > 0))
            {
                ct.ThrowIfCancellationRequested();
                VerificarConteudo(e);
            }
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("O ficheiro .xlsx está truncado ou corrompido.");
        }
    }

    private static void VerificarNome(string nome)
    {
        if (nome.Contains("vba") || nome.StartsWith("xl/macrosheets/"))
            throw new InvalidDataException("O ficheiro tem macros. Grave-o no Excel como \"Livro do Excel (*.xlsx)\" e volte a carregar.");
        if (nome.StartsWith("xl/activex/") || nome.StartsWith("xl/embeddings/"))
            throw new InvalidDataException("O ficheiro tem controlos ou objetos embutidos. Retire-os no Excel e volte a carregar.");
        var ext = Path.GetExtension(nome);
        if (ext is ".xml" or ".rels" or ".vml" || (nome.StartsWith("xl/media/") && Imagens.Contains(ext))
            || (nome.StartsWith("xl/printersettings/") && ext == ".bin")) return;
        throw new InvalidDataException($"Conteúdo não permitido no .xlsx: {ZipSeguranca.Mostrar(nome)}.");
    }

    private static void VerificarConteudo(ZipArchiveEntry entry)
    {
        // Lê tudo uma vez: os tamanhos declarados podem ser falsos.
        var buffer = new byte[81920];
        long total = 0;
        using (var s = entry.Open())
            while (s.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) is > 0 and var n)
            {
                if (total == 0 && ZipSeguranca.TipoProibido(buffer.AsSpan(0, n)) is { } tipo)
                    throw new InvalidDataException($"{ZipSeguranca.Mostrar(entry.FullName)} tem conteúdo disfarçado: {tipo}.");
                if ((total += n) > entry.Length) break;
            }
        if (total != entry.Length)
            throw new InvalidDataException($"{ZipSeguranca.Mostrar(entry.FullName)} não tem o tamanho declarado: o ficheiro está corrompido.");

        if (Path.GetExtension(entry.Name).ToLowerInvariant() is not (".xml" or ".rels")) return;
        try
        {
            using var s = entry.Open();
            using var r = XmlReader.Create(s, Xml);
            while (r.Read())
            {
                if (r.NodeType != XmlNodeType.Element) continue;
                // Podem lançar programas no computador de quem abrir o ficheiro.
                if (r.LocalName is "ddeLink" or "oleLink" or "oleObject")
                    throw new InvalidDataException("O ficheiro tem ligações DDE/OLE a outros programas. Retire-as no Excel e volte a carregar.");
                var tipo = r.LocalName switch
                {
                    "Override" or "Default" => r.GetAttribute("ContentType"),
                    "Relationship" => r.GetAttribute("Type"),
                    _ => null
                };
                if (tipo is not null && TiposProibidos.Any(t => tipo.Contains(t, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("O ficheiro tem macros, controlos ou objetos embutidos. Grave-o no Excel como \"Livro do Excel (*.xlsx)\", sem eles, e volte a carregar.");
            }
        }
        catch (XmlException ex)
        {
            throw new InvalidDataException($"O ficheiro .xlsx está corrompido ({ZipSeguranca.Mostrar(entry.FullName)}): {ex.Message}");
        }
    }
}
