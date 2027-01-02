using System.IO.Compression;
using System.Text;

namespace AppTIC.Web.Services;

/// <summary>Verificações comuns a qualquer .zip de origem externa (GTFS e .xlsx).</summary>
internal static class ZipSeguranca
{
    private static readonly (byte[] Inicio, string Tipo)[] Assinaturas =
    [
        ("MZ"u8.ToArray(), "programa ou biblioteca do Windows (.exe/.dll)"),
        ([0x7F, (byte)'E', (byte)'L', (byte)'F'], "programa do Linux"),
        ([(byte)'P', (byte)'K', 3, 4], "zip, documento Office ou .jar"),
        ([0xD0, 0xCF, 0x11, 0xE0], "documento Office antigo ou instalador (.doc/.xls/.msi)"),
        ("%PDF"u8.ToArray(), "PDF"),
        ("Rar!"u8.ToArray(), "arquivo .rar"),
        ([(byte)'7', (byte)'z', 0xBC, 0xAF], "arquivo .7z"),
        ([0x1F, 0x8B], "arquivo .gz"),
        ("#!"u8.ToArray(), "script")
    ];

    /// <summary>Tipo de ficheiro reconhecido pelos primeiros bytes; null se não for nenhum dos que se recusam.</summary>
    public static string? TipoProibido(ReadOnlySpan<byte> inicio)
    {
        foreach (var (assinatura, tipo) in Assinaturas)
            if (inicio.StartsWith(assinatura)) return tipo;
        return null;
    }

    /// <summary>O ficheiro tem de começar logo pela primeira entrada: um .exe auto-extraível também abre como zip.</summary>
    public static bool ComecaComoZip(Stream stream)
    {
        Span<byte> inicio = stackalloc byte[4];
        stream.Position = 0;
        var ok = stream.ReadAtLeast(inicio, 4, throwOnEndOfStream: false) == 4 && inicio.SequenceEqual("PK\x03\x04"u8);
        stream.Position = 0;
        return ok;
    }

    /// <summary>Recusa caminhos perigosos, ligações simbólicas, pastas com conteúdo e ficheiros cifrados.</summary>
    public static void VerificarEntrada(ZipArchiveEntry e)
    {
        var ePasta = e.Name.Length == 0;
        if (e.FullName.AsSpan().IndexOfAny('\\', ':') >= 0 || e.FullName.Split('/').SkipLast(ePasta ? 1 : 0).Any(p => p is "" or "." or "..")
            || e.FullName.Any(char.IsControl))
            throw new InvalidDataException($"Caminho não permitido no ficheiro: {Mostrar(e.FullName)}.");
        // Tipo Unix nos 16 bits altos: só ficheiros normais e pastas.
        var tipo = (e.ExternalAttributes >> 16) & 0xF000;
        if (tipo != 0 && tipo != (ePasta ? 0x4000 : 0x8000))
            throw new InvalidDataException($"O ficheiro tem uma ligação ou um ficheiro especial: {Mostrar(e.FullName)}.");
        if (ePasta && e.Length > 0) throw new InvalidDataException($"Pasta com conteúdo no ficheiro: {Mostrar(e.FullName)}.");
        if (e.IsEncrypted)
            throw new InvalidDataException($"Há conteúdo protegido por palavra-passe ({Mostrar(e.Name)}), que não pode ser verificado.");
    }

    /// <summary>Recusa entradas sobrepostas (o mesmo bloco contado várias vezes) e dados fora das entradas.</summary>
    public static void VerificarEspaco(ZipArchive zip, long tamanho)
    {
        if (zip.Entries.Sum(e => e.CompressedLength) > tamanho)
            throw new InvalidDataException("O ficheiro tem conteúdos sobrepostos: possível \"zip bomb\".");
        // Folga por entrada para os cabeçalhos do zip (o Excel reserva cerca de 500 bytes em algumas).
        if (tamanho > 2048 + zip.Entries.Sum(e => e.CompressedLength + 600 + 2 * Encoding.UTF8.GetByteCount(e.FullName)))
            throw new InvalidDataException("O ficheiro tem dados escondidos que não pertencem a nenhum conteúdo.");
    }

    /// <summary>Nome vindo do zip, para mensagens e registos: sem caracteres de controlo e curto.</summary>
    public static string Mostrar(string nome)
    {
        var limpo = string.Concat(nome.Select(c => char.IsControl(c) ? '?' : c));
        return limpo.Length > 100 ? limpo[..100] + "…" : limpo;
    }
}
