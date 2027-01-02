using System.Net;
using System.Text;
using AppTIC.Web.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AppTIC.Web.Tests;

public sealed class TransitoPortoTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "apptic-transito-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta)) Directory.Delete(_pasta, true);
    }

    private const string Json = """
        {"incidents":[
          {"type":"Feature","geometry":{"type":"LineString","coordinates":[[-8.60,41.16],[-8.59,41.165]]},
           "properties":{"id":"fila","iconCategory":6,"magnitudeOfDelay":2,"events":[{"description":"Trânsito lento"}],
             "startTime":"2027-01-02T15:00:00Z","endTime":null,"from":"Antas","to":"Campo Alegre","length":1234.6,"delay":301,"roadNumbers":["A20"]}},
          {"type":"Feature","geometry":{"type":"Point","coordinates":[-8.61,41.14]},
           "properties":{"id":"acidente","iconCategory":1,"magnitudeOfDelay":0,"events":[],"roadNumbers":[]}},
          {"type":"Feature","geometry":{"type":"Polygon","coordinates":[]},"properties":{"id":"forma"}},
          null
        ]}
        """;

    private sealed class Relogio : TimeProvider
    {
        public DateTimeOffset Agora = new(2027, 1, 2, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private sealed class Servidor : HttpMessageHandler
    {
        public readonly List<Uri> Pedidos = [];
        public HttpStatusCode Estado = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Pedidos.Add(r.RequestUri!);
            return Task.FromResult(new HttpResponseMessage(Estado) { Content = new StringContent(Json, Encoding.UTF8, "application/json") });
        }
    }

    private (TransitoPorto, Servidor, Relogio) Criar(string chave = "teste", int maxMes = 2475)
    {
        var (servidor, relogio) = (new Servidor(), new Relogio());
        var opt = Options.Create(new TransitoOptions { ApiKey = chave, MaxPedidosMes = maxMes, StoragePath = _pasta });
        var sp = new ServiceCollection()
            .AddTransient(_ => new TomTomClient(new HttpClient(servidor, false) { BaseAddress = new Uri("https://exemplo.test/") }, opt))
            .BuildServiceProvider();
        return (new TransitoPorto(sp.GetRequiredService<IServiceScopeFactory>(), opt, relogio, NullLogger<TransitoPorto>.Instance), servidor, relogio);
    }

    [Fact]
    public async Task ConverteAsOcorrenciasEPoeOsAcidentesPrimeiro()
    {
        var (transito, _, _) = Criar();
        await transito.AtualizarAsync();
        var s = transito.Atual;

        Assert.Null(s.Erro);
        Assert.Equal(["acidente", "fila"], s.Ocorrencias.Select(o => o.Id));
        var fila = s.Ocorrencias[1];
        Assert.Equal(("Congestionamento", "Trânsito lento", "A20", 6, 1235), (fila.Tipo, fila.Descricao, fila.Estradas, fila.AtrasoMinutos, fila.ComprimentoMetros));
        Assert.Equal(2, fila.Coordenadas.Count);
        Assert.Equal([-8.61, 41.14], Assert.Single(s.Ocorrencias[0].Coordenadas));
    }

    [Fact]
    public async Task PedeSoAZonaDoPortoComPontoDecimal()
    {
        var anterior = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new("pt-PT");
            var (transito, servidor, _) = Criar();
            await transito.AtualizarAsync();
            Assert.Contains("bbox=-8.7,41.1,-8.53,41.2&", Assert.Single(servidor.Pedidos).Query);
        }
        finally { Thread.CurrentThread.CurrentCulture = anterior; }
    }

    [Fact]
    public void OIntervaloEspalhaOLimitePorUmMesDe31Dias()
    {
        var opt = new TransitoOptions();
        Assert.Equal(2475, opt.MaxPedidosMes);
        Assert.InRange(TimeSpan.FromDays(31) / opt.Intervalo, 2470, 2475);
    }

    [Fact]
    public async Task ParaNoLimiteDoMesERecomecaNoSeguinte()
    {
        var (transito, servidor, relogio) = Criar(maxMes: 2);
        for (var i = 0; i < 4; i++) await transito.AtualizarAsync();
        Assert.Equal(2, servidor.Pedidos.Count);
        Assert.Contains("Limite mensal", transito.Atual.Erro);
        Assert.Equal(2, transito.Atual.Ocorrencias.Count);

        relogio.Agora = new(2027, 2, 1, 0, 0, 0, TimeSpan.Zero);
        await transito.AtualizarAsync();
        Assert.Null(transito.Atual.Erro);
        Assert.Equal(3, servidor.Pedidos.Count);
    }

    [Fact]
    public async Task UmReinicioMantemAContagemOsDadosEOIntervalo()
    {
        var (antes, _, relogio) = Criar(maxMes: 1);
        Assert.Equal(relogio.Agora, antes.ProximoPedido);
        await antes.AtualizarAsync();

        var (depois, servidor, _) = Criar(maxMes: 1);
        Assert.Equal(2, depois.Atual.Ocorrencias.Count);
        Assert.Equal(relogio.Agora + TimeSpan.FromDays(31), depois.ProximoPedido);
        await depois.AtualizarAsync();
        Assert.Empty(servidor.Pedidos);
    }

    [Fact]
    public async Task UmaFalhaMantemOsDadosEContaParaOLimite()
    {
        var (transito, servidor, _) = Criar(maxMes: 2);
        await transito.AtualizarAsync();
        servidor.Estado = HttpStatusCode.Forbidden;
        await transito.AtualizarAsync();
        Assert.Equal(2, transito.Atual.Ocorrencias.Count);
        Assert.Contains("recusou a chave", transito.Atual.Erro);

        await transito.AtualizarAsync();
        Assert.Equal(2, servidor.Pedidos.Count);
    }

    [Fact]
    public async Task SemChaveNaoFazPedidos()
    {
        var (transito, servidor, _) = Criar(chave: "");
        await transito.AtualizarAsync();
        Assert.Same(TransitoSnapshot.Vazio, transito.Atual);
        Assert.Empty(servidor.Pedidos);
    }
}
