using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Quartz;

namespace AppTIC.Web.Services;

/// <summary>
/// Trânsito rodoviário na zona do Porto (TomTom Traffic API, Incident Details v5): acidentes, congestionamentos, obras e cortes.
/// O plano gratuito dá 2500 pedidos por mês: o <see cref="TransitoJob"/> espalha <see cref="MaxPedidosMes"/> por igual.
/// </summary>
public class TransitoOptions
{
    public const string Section = "Transito";

    public bool Ativo { get; set; } = true;

    public string BaseUrl { get; set; } = "https://api.tomtom.com/";

    /// <summary>Chave da TomTom. Não fica no repositório (user-secrets ou variável de ambiente Transito__ApiKey).</summary>
    public string ApiKey { get; set; } = "";

    // Retângulo da zona do Porto: VCI, pontes do Douro, centro, Foz, nós da A3/A4 e norte de Gaia.
    public double LongitudeMin { get; set; } = -8.70;
    public double LatitudeMin { get; set; } = 41.10;
    public double LongitudeMax { get; set; } = -8.53;
    public double LatitudeMax { get; set; } = 41.20;

    /// <summary>1% abaixo dos 2500 pedidos mensais gratuitos.</summary>
    public int MaxPedidosMes { get; set; } = 2475;

    /// <summary>Pasta da contagem de pedidos do mês e dos últimos dados.</summary>
    public string StoragePath { get; set; } = "App_Data/transito";

    /// <summary>Tempo entre pedidos para o limite chegar a um mês de 31 dias (2475 → cerca de 18 min).</summary>
    public TimeSpan Intervalo => TimeSpan.FromSeconds(Math.Ceiling(31 * 86400.0 / Math.Max(1, MaxPedidosMes)));

    public bool Configurado => Ativo && !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>minLon,minLat,maxLon,maxLat, como a TomTom pede.</summary>
    public string Bbox => string.Create(CultureInfo.InvariantCulture, $"{LongitudeMin},{LatitudeMin},{LongitudeMax},{LatitudeMax}");
}

// ---- TomTom ----

public record TomTomResposta([property: JsonPropertyName("incidents")] List<TomTomIncidente?>? Incidents);

public record TomTomIncidente(
    [property: JsonPropertyName("geometry")] TomTomGeometria? Geometry,
    [property: JsonPropertyName("properties")] TomTomPropriedades? Properties);

/// <summary>GeoJSON: Point ([lon, lat]) ou LineString ([[lon, lat], ...]).</summary>
public record TomTomGeometria(
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("coordinates")] JsonElement Coordinates);

public record TomTomPropriedades(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("iconCategory")] int? IconCategory,
    [property: JsonPropertyName("magnitudeOfDelay")] int? MagnitudeOfDelay,
    [property: JsonPropertyName("events")] List<TomTomEvento>? Events,
    [property: JsonPropertyName("startTime")] DateTimeOffset? StartTime,
    [property: JsonPropertyName("endTime")] DateTimeOffset? EndTime,
    [property: JsonPropertyName("from")] string? From,
    [property: JsonPropertyName("to")] string? To,
    [property: JsonPropertyName("length")] double? Length,   // metros
    [property: JsonPropertyName("delay")] double? Delay,     // segundos face ao trânsito livre
    [property: JsonPropertyName("roadNumbers")] List<string>? RoadNumbers);

public record TomTomEvento([property: JsonPropertyName("description")] string? Description);

/// <summary>Ocorrência de trânsito, pronta para o mapa (um ponto ou uma linha em [lon, lat]).</summary>
public record OcorrenciaTransito(
    string Id,
    string Tipo,
    string? Descricao,
    int Gravidade,             // 0 desconhecida, 1 ligeira, 2 moderada, 3 grave, 4 corte/indefinida
    string? Estradas,
    string? De,
    string? Ate,
    int? AtrasoMinutos,
    int? ComprimentoMetros,
    DateTimeOffset? Inicio,
    DateTimeOffset? Fim,
    IReadOnlyList<double[]> Coordenadas);

public record TransitoSnapshot(IReadOnlyList<OcorrenciaTransito> Ocorrencias, DateTimeOffset? ObtidoEm, string? Erro)
{
    public static readonly TransitoSnapshot Vazio = new([], null, null);
}

public static class TransitoMapper
{
    private static readonly Dictionary<int, string> Tipos = new()
    {
        [1] = "Acidente", [2] = "Nevoeiro", [3] = "Condições perigosas", [4] = "Chuva", [5] = "Gelo", [6] = "Congestionamento",
        [7] = "Via cortada", [8] = "Estrada cortada", [9] = "Obras", [10] = "Vento", [11] = "Inundação", [14] = "Veículo avariado"
    };

    public static IReadOnlyList<OcorrenciaTransito> Converter(TomTomResposta? resposta) =>
        (resposta?.Incidents ?? []).OfType<TomTomIncidente>()
            .Select(Converter).OfType<OcorrenciaTransito>()
            // Primeiro o imprevisto (acidentes e avarias), depois o que mais atrasa.
            .OrderByDescending(o => o.Tipo is "Acidente" or "Veículo avariado")
            .ThenByDescending(o => o.AtrasoMinutos ?? 0)
            .ThenByDescending(o => o.Gravidade)
            .ToList();

    private static OcorrenciaTransito? Converter(TomTomIncidente i)
    {
        if (i.Properties is not { } p || Coordenadas(i.Geometry) is not { Count: > 0 } coordenadas) return null;
        var descricao = string.Join(" · ", (p.Events ?? []).Select(e => e.Description).Where(d => !string.IsNullOrWhiteSpace(d)).Distinct());
        return new OcorrenciaTransito(
            p.Id ?? "", Tipos.GetValueOrDefault(p.IconCategory ?? 0, "Ocorrência"), descricao.Length > 0 ? descricao : null,
            p.MagnitudeOfDelay ?? 0, p.RoadNumbers is { Count: > 0 } r ? string.Join(", ", r) : null, p.From, p.To,
            p.Delay is { } s && s > 0 ? (int)Math.Ceiling(s / 60) : null, p.Length is { } m && m > 0 ? (int)Math.Round(m) : null,
            p.StartTime, p.EndTime, coordenadas);
    }

    private static List<double[]>? Coordenadas(TomTomGeometria? g) => g switch
    {
        { Type: "Point", Coordinates.ValueKind: JsonValueKind.Array } => Ponto(g.Coordinates) is { } p ? [p] : null,
        { Type: "LineString", Coordinates.ValueKind: JsonValueKind.Array } => g.Coordinates.EnumerateArray().Select(Ponto).OfType<double[]>().ToList(),
        _ => null
    };

    private static double[]? Ponto(JsonElement e) =>
        e.ValueKind == JsonValueKind.Array && e.GetArrayLength() >= 2
        && e[0].ValueKind == JsonValueKind.Number && e[1].ValueKind == JsonValueKind.Number
            ? [e[0].GetDouble(), e[1].GetDouble()] : null;
}

public class TomTomClient(HttpClient http, IOptions<TransitoOptions> options)
{
    private const string Campos = "{incidents{type,geometry{type,coordinates},properties{id,iconCategory,magnitudeOfDelay,"
        + "events{description},startTime,endTime,from,to,length,delay,roadNumbers}}}";

    public async Task<TomTomResposta?> ObterAsync(CancellationToken ct)
    {
        var opt = options.Value;
        return await http.GetFromJsonAsync<TomTomResposta>(
            $"traffic/services/5/incidentDetails?key={Uri.EscapeDataString(opt.ApiKey.Trim())}&bbox={opt.Bbox}"
            + $"&fields={Uri.EscapeDataString(Campos)}&language=pt-PT&timeValidityFilter=present", ct);
    }
}

/// <summary>O que fica em disco: contagem do mês (um reinício não a põe a zero) e os últimos dados.</summary>
public record EstadoTransito(string Mes, int Pedidos, DateTimeOffset UltimoPedido, TransitoSnapshot Dados);

/// <summary>Último estado do trânsito, partilhado por todos os utilizadores e renovado pelo <see cref="TransitoJob"/>.</summary>
public class TransitoPorto
{
    private readonly IServiceScopeFactory _scopes;
    private readonly TransitoOptions _opt;
    private readonly TimeProvider _tempo;
    private readonly ILogger<TransitoPorto> _logger;
    private readonly string _ficheiro;
    private volatile EstadoTransito _estado;

    public TransitoPorto(IServiceScopeFactory scopes, IOptions<TransitoOptions> options, TimeProvider tempo, ILogger<TransitoPorto> logger)
    {
        (_scopes, _opt, _tempo, _logger) = (scopes, options.Value, tempo, logger);
        _ficheiro = Path.Combine(_opt.StoragePath, "estado.json");
        _estado = Ler() ?? new EstadoTransito("", 0, DateTimeOffset.MinValue, TransitoSnapshot.Vazio);
    }

    public TransitoSnapshot Atual => _estado.Dados;

    /// <summary>Hora do primeiro pedido depois de arrancar: respeita o intervalo desde o último, feito antes do reinício.</summary>
    public DateTimeOffset ProximoPedido
    {
        get
        {
            var agora = _tempo.GetUtcNow();
            var seguinte = _estado.UltimoPedido == DateTimeOffset.MinValue ? agora : _estado.UltimoPedido + _opt.Intervalo;
            return seguinte < agora ? agora : seguinte > agora + _opt.Intervalo ? agora + _opt.Intervalo : seguinte;
        }
    }

    /// <summary>Um pedido à TomTom, se ainda couber no limite do mês.</summary>
    public async Task AtualizarAsync(CancellationToken ct = default)
    {
        if (!_opt.Configurado) return;
        var agora = _tempo.GetUtcNow();
        var mes = agora.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var pedidos = _estado.Mes == mes ? _estado.Pedidos : 0;
        if (pedidos >= _opt.MaxPedidosMes)
        {
            _estado = _estado with { Dados = _estado.Dados with { Erro = "Limite mensal de pedidos à TomTom atingido; volta a atualizar no próximo mês." } };
            return;
        }

        // Conta e grava antes de pedir: as falhas também podem gastar a quota.
        _estado = _estado with { Mes = mes, Pedidos = pedidos + 1, UltimoPedido = agora };
        Gravar();
        try
        {
            using var scope = _scopes.CreateScope();
            var resposta = await scope.ServiceProvider.GetRequiredService<TomTomClient>().ObterAsync(ct);
            _estado = _estado with { Dados = new TransitoSnapshot(TransitoMapper.Converter(resposta), agora, null) };
            Gravar();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Falha ao obter o trânsito da TomTom.");
            _estado = _estado with { Dados = _estado.Dados with { Erro = Mensagem(ex) } };
        }
    }

    private EstadoTransito? Ler()
    {
        try
        {
            return File.Exists(_ficheiro) ? JsonSerializer.Deserialize<EstadoTransito>(File.ReadAllText(_ficheiro)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            _logger.LogWarning(ex, "Não foi possível ler {Ficheiro}; a contagem de pedidos à TomTom recomeça.", _ficheiro);
            return null;
        }
    }

    private void Gravar()
    {
        try
        {
            Directory.CreateDirectory(_opt.StoragePath);
            // Troca o ficheiro de uma vez: uma paragem a meio não o deixa estragado.
            File.WriteAllText(_ficheiro + ".tmp", JsonSerializer.Serialize(_estado));
            File.Move(_ficheiro + ".tmp", _ficheiro, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Não foi possível gravar {Ficheiro}; um reinício perde a contagem de pedidos à TomTom.", _ficheiro);
        }
    }

    private static string Mensagem(Exception ex) => (ex as HttpRequestException)?.StatusCode switch
    {
        HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized => "A TomTom recusou a chave (Transito:ApiKey).",
        HttpStatusCode.TooManyRequests => "Quota de pedidos à TomTom esgotada.",
        _ => "Sem ligação ao serviço de trânsito da TomTom."
    };
}

/// <summary>Job Quartz que renova o trânsito, com os pedidos espalhados por igual pelo mês (<see cref="TransitoOptions.Intervalo"/>).</summary>
[DisallowConcurrentExecution]
public class TransitoJob(TransitoPorto transito) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken ct) => await transito.AtualizarAsync(ct);
}
