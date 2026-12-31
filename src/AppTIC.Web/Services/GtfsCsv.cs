using System.IO.Compression;
using CsvHelper;

namespace AppTIC.Web.Services;

/// <summary>Abertura dos ficheiros CSV de um GTFS, com as mesmas regras em todas as leituras.</summary>
internal static class GtfsCsv
{
    /// <summary>
    /// O separador é fixo (o GTFS usa sempre vírgula; por omissão o CsvHelper tenta adivinhá-lo) e o cabeçalho é lido
    /// como um registo normal. Aspas mal formadas e campos em falta são tolerados.
    /// </summary>
    private static readonly CsvReaderOptions Opcoes = new()
    {
        Separator = ',',
        HasHeader = false,
        MalformedData = CsvMalformedDataHandling.Recover,
        FieldCountMismatch = CsvFieldCountHandling.Allow,
        MissingField = CsvMissingFieldHandling.ReturnEmpty
    };

    /// <summary>Leitor posicionado antes do cabeçalho; fecha o ficheiro quando é libertado.</summary>
    public static CsvReader Abrir(ZipArchiveEntry entry) => CsvReader.Create(entry.Open(), Opcoes);

    /// <summary>Valores do registo atual, sem espaços à volta nem BOM (para o cabeçalho).</summary>
    public static string[] Cabecalho(CsvReader csv)
    {
        var nomes = new string[csv.FieldCount];
        for (var i = 0; i < nomes.Length; i++) nomes[i] = csv.GetString(i).Trim().TrimStart('\uFEFF');
        return nomes;
    }

    /// <summary>Linha só com espaços (as linhas totalmente vazias já são saltadas pelo leitor).</summary>
    public static bool LinhaEmBranco(CsvReader csv) => csv.FieldCount == 1 && string.IsNullOrWhiteSpace(csv.GetString(0));

    /// <summary>Mudança de linha usada no ficheiro ("\n" ou "\r\n"), vista na primeira linha.</summary>
    public static string MudancaDeLinha(ZipArchiveEntry entry)
    {
        using var stream = new BufferedStream(entry.Open());
        int anterior = -1, b;
        while ((b = stream.ReadByte()) >= 0)
        {
            if (b == '\n') return anterior == '\r' ? "\r\n" : "\n";
            anterior = b;
        }
        return "\r\n";
    }
}
