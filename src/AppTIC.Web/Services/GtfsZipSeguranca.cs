using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AppTIC.Web.Services;

/// <summary>Limites de um .zip GTFS, contra ficheiros que se descomprimem para tamanhos enormes ("zip bombs").</summary>
public record GtfsZipLimites(long MaxTotalBytes = 2L * 1024 * 1024 * 1024, long MaxFicheiroBytes = 1024L * 1024 * 1024)
{
    public int MaxEntradas { get; init; } = 100;
    /// <summary>Os feeds reais ficam abaixo de 30; o máximo teórico do deflate é cerca de 1000.</summary>
    public int MaxRacioCompressao { get; init; } = 200;
    public int MaxRegistoBytes { get; init; } = 1024 * 1024;
    public long MaxGeoJsonBytes { get; init; } = 50L * 1024 * 1024;
}

/// <summary>
/// Verificação de segurança de um .zip GTFS de origem externa, antes de ser guardado ou lido. Só aceita ficheiros de texto
/// do GTFS: tudo é lido até ao fim em memória, nada é extraído para disco nem executado. Executáveis, bibliotecas, scripts,
/// documentos com macros e zips dentro do zip são recusados pelo nome e, se tiverem o nome trocado para .txt, pelo conteúdo.
/// </summary>
public static partial class GtfsZipSeguranca
{
    private static readonly string[] Obrigatorios = ["agency.txt", "stops.txt", "routes.txt", "trips.txt", "stop_times.txt"];

    /// <summary>Colunas sem as quais o ficheiro não é o bloco GTFS que o nome indica.</summary>
    private static readonly Dictionary<string, string[]> Colunas = new()
    {
        ["agency.txt"] = ["agency_name", "agency_url", "agency_timezone"],
        ["stops.txt"] = ["stop_id"],
        ["routes.txt"] = ["route_id", "route_type"],
        ["trips.txt"] = ["route_id", "service_id", "trip_id"],
        ["stop_times.txt"] = ["trip_id", "stop_sequence"],
        ["calendar.txt"] = ["service_id", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday", "start_date", "end_date"],
        ["calendar_dates.txt"] = ["service_id", "date", "exception_type"],
        ["shapes.txt"] = ["shape_id", "shape_pt_lat", "shape_pt_lon", "shape_pt_sequence"],
        ["frequencies.txt"] = ["trip_id", "start_time", "end_time", "headway_secs"],
        ["feed_info.txt"] = ["feed_publisher_name", "feed_publisher_url", "feed_lang"]
    };

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_-]{0,63}\.txt\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NomeTxt();

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_ .:-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NomeColuna();

    public static void Validar(string caminho, GtfsZipLimites limites, CancellationToken ct = default)
    {
        using var f = File.OpenRead(caminho);
        Validar(f, limites, ct);
    }

    /// <summary>Lança <see cref="InvalidDataException"/>, com o motivo, se o zip não puder ser aceite. A stream fica aberta.</summary>
    public static void Validar(Stream stream, GtfsZipLimites limites, CancellationToken ct = default)
    {
        if (!ZipSeguranca.ComecaComoZip(stream)) throw new InvalidDataException("O ficheiro não é um zip válido.");

        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            Validar(zip, stream.Length, limites, ct);
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("O zip está truncado ou corrompido.");
        }
    }

    private static void Validar(ZipArchive zip, long tamanhoZip, GtfsZipLimites limites, CancellationToken ct)
    {
        if (zip.Entries.Count > limites.MaxEntradas)
            throw new InvalidDataException($"O zip tem demasiados ficheiros ({zip.Entries.Count}; máximo {limites.MaxEntradas}).");

        // Primeiro só a lista (nomes, tipos e tamanhos declarados); o conteúdo só se lê se tudo isto estiver bem.
        var ficheiros = new Dictionary<string, ZipArchiveEntry>();
        var pastas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long declarado = 0;
        foreach (var e in zip.Entries)
        {
            ZipSeguranca.VerificarEntrada(e);
            var partes = e.FullName.Split('/');
            if (partes.Length > 2)
                throw new InvalidDataException($"Caminho não permitido no zip: {ZipSeguranca.Mostrar(e.FullName)}.");
            if (e.Name.Length == 0) continue;

            var nome = e.Name.ToLowerInvariant();
            if (nome != "locations.geojson" && !NomeTxt().IsMatch(nome))
                throw new InvalidDataException($"Ficheiro não permitido no zip: {ZipSeguranca.Mostrar(e.FullName)}. Um GTFS só pode ter ficheiros .txt (e locations.geojson).");
            if (!ficheiros.TryAdd(nome, e))
                throw new InvalidDataException($"Ficheiro repetido no zip: {ZipSeguranca.Mostrar(e.Name)}.");
            pastas.Add(partes.Length == 2 ? partes[0] : "");

            declarado += e.Length;
            if (e.Length > (nome.EndsWith(".geojson") ? limites.MaxGeoJsonBytes : limites.MaxFicheiroBytes) || declarado > limites.MaxTotalBytes)
                throw new InvalidDataException($"O conteúdo do zip é demasiado grande depois de descomprimido ({ZipSeguranca.Mostrar(e.Name)}).");
            if (e.Length > 1024 * 1024 && e.Length / Math.Max(1, e.CompressedLength) > limites.MaxRacioCompressao)
                throw new InvalidDataException($"Compressão anormal em {ZipSeguranca.Mostrar(e.Name)}: possível \"zip bomb\".");
        }
        if (pastas.Count > 1)
            throw new InvalidDataException("Os ficheiros GTFS têm de estar todos na raiz do zip.");
        ZipSeguranca.VerificarEspaco(zip, tamanhoZip);

        foreach (var nome in Obrigatorios.Where(n => !ficheiros.ContainsKey(n)))
            throw new InvalidDataException($"O zip não é um GTFS: falta {nome}.");
        if (!ficheiros.ContainsKey("calendar.txt") && !ficheiros.ContainsKey("calendar_dates.txt"))
            throw new InvalidDataException("O zip não é um GTFS: falta calendar.txt e/ou calendar_dates.txt.");

        foreach (var (nome, e) in ficheiros)
        {
            var cabecalho = LerTexto(nome, e, limites, ct);
            if (nome.EndsWith(".geojson")) ValidarGeoJson(nome, e);
            else ValidarCabecalho(nome, cabecalho);
        }
    }

    /// <summary>Lê o ficheiro todo e confirma que é texto UTF-8 e que tem o tamanho declarado. Devolve o primeiro registo.</summary>
    private static string LerTexto(string nome, ZipArchiveEntry entry, GtfsZipLimites limites, CancellationToken ct)
    {
        var buffer = new byte[81920];
        var chars = new char[buffer.Length + 4];
        var utf8 = new UTF8Encoding(false, throwOnInvalidBytes: true).GetDecoder();
        var primeiro = new List<byte>();
        var temPrimeiro = false;
        var csv = nome.EndsWith(".txt");
        long total = 0, linha = 1;
        var registo = 0;
        // Aspas como no CSV: só abrem no início do campo, e dentro delas a mudança de linha não acaba o registo.
        bool inicioCampo = true, aspas = false, talvezFecho = false;

        using var s = entry.Open();
        int n;
        while ((n = s.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            var bloco = buffer.AsSpan(0, n);
            if (total == 0)
            {
                if ((ZipSeguranca.TipoProibido(bloco) ?? (bloco[0] == '<' ? "HTML, XML ou script" : null)) is { } tipo)
                    throw new InvalidDataException($"{nome} não é um ficheiro de texto GTFS: o conteúdo é de {tipo}.");
                if (bloco.StartsWith(Encoding.UTF8.Preamble)) bloco = bloco[3..];
            }
            total += n;
            if (total > entry.Length)
                throw new InvalidDataException($"{nome} é maior do que o zip declara: possível \"zip bomb\".");

            foreach (var b in bloco)
            {
                if (b == '\n') linha++;
                if ((b < 0x20 && b is not ((byte)'\t' or (byte)'\n' or (byte)'\r')) || b == 0x7F)
                    throw new InvalidDataException($"{nome} tem conteúdo binário (byte 0x{b:X2} na linha {linha}); só são aceites ficheiros de texto.");
                if (!csv) continue;

                if (aspas)
                {
                    if (b == '"') talvezFecho = !talvezFecho;
                    else if (talvezFecho) aspas = talvezFecho = false;
                }
                else if (b == '"' && inicioCampo) aspas = true;
                inicioCampo = !aspas && b is (byte)',' or (byte)'\n' or (byte)'\r';

                if (!aspas && b is (byte)'\n' or (byte)'\r')
                {
                    if (registo > 0) temPrimeiro = true;
                    registo = 0;
                    continue;
                }
                if (!temPrimeiro) primeiro.Add(b);
                if (++registo > limites.MaxRegistoBytes)
                    throw new InvalidDataException($"{nome} tem um registo demasiado grande junto da linha {linha} (aspas por fechar?).");
            }
            Descodificar(buffer.AsSpan(0, n), false);
        }
        Descodificar([], true);
        if (total != entry.Length)
            throw new InvalidDataException($"{nome} não tem o tamanho que o zip declara: o ficheiro está corrompido.");
        return Encoding.UTF8.GetString(primeiro.ToArray());

        void Descodificar(ReadOnlySpan<byte> bytes, bool fim)
        {
            try { utf8.GetChars(bytes, chars, fim); }
            catch (DecoderFallbackException)
            {
                throw new InvalidDataException($"{nome} não está em UTF-8, como o GTFS exige (perto da linha {linha}). Grave-o em UTF-8 e volte a carregar.");
            }
        }
    }

    private static void ValidarCabecalho(string nome, string cabecalho)
    {
        if (string.IsNullOrWhiteSpace(cabecalho))
        {
            // Os opcionais podem vir vazios.
            if (Obrigatorios.Contains(nome)) throw new InvalidDataException($"{nome} está vazio.");
            return;
        }
        var colunas = GtfsFeedService.SplitCsv(cabecalho);
        if (colunas.Count > 200 || colunas.FirstOrDefault(c => c.Length > 0 && !NomeColuna().IsMatch(c)) is not null)
            throw new InvalidDataException($"{nome} não começa por um cabeçalho GTFS (nomes de colunas separados por vírgulas).");
        var falta = Colunas.GetValueOrDefault(nome, []).Except(colunas, StringComparer.OrdinalIgnoreCase).ToList();
        if (falta.Count > 0)
            throw new InvalidDataException($"{nome} não é um bloco GTFS válido: falta(m) a(s) coluna(s) {string.Join(", ", falta)}.");
    }

    private static void ValidarGeoJson(string nome, ZipArchiveEntry entry)
    {
        try
        {
            using var s = entry.Open();
            using var doc = JsonDocument.Parse(s);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("type", out var t)
                && t.ValueKind == JsonValueKind.String && t.GetString() == "FeatureCollection"
                && doc.RootElement.TryGetProperty("features", out var f) && f.ValueKind == JsonValueKind.Array) return;
        }
        catch (JsonException) { }
        throw new InvalidDataException($"{nome} não é um GeoJSON válido (FeatureCollection).");
    }
}
