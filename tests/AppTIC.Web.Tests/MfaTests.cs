using System.Net;
using System.Text.RegularExpressions;
using AppTIC.Web.Controllers;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>Login com e sem o código por email, por HTTP, com o controlador, as vistas e o Identity reais.</summary>
public sealed class MfaTests
{
    private const string Email = "ana@exemplo.pt", Password = "Segredo123";

    private sealed class Correio : IEnvioEmail
    {
        public bool Falha;
        public readonly List<(string Para, string Texto)> Enviados = [];
        public string Codigo => Regex.Match(Enviados[^1].Texto, @"\b\d{6}\b").Value;
        public Task EnviarAsync(IReadOnlyList<string> destinatarios, string assunto, string texto, CancellationToken ct = default)
        {
            if (Falha) throw new IOException("sem ligação");
            Enviados.Add((string.Join(",", destinatarios), texto));
            return Task.CompletedTask;
        }
    }

    private sealed class Servidor(WebApplication app, SqliteConnection conexao, HttpClient http, Correio correio) : IAsyncDisposable
    {
        public Correio Correio => correio;

        public static async Task<Servidor> CriarAsync(bool mfa)
        {
            var conexao = new SqliteConnection("Data Source=:memory:");
            await conexao.OpenAsync();
            var correio = new Correio();
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ApplicationName = typeof(AccountController).Assembly.GetName().Name, EnvironmentName = "Testes" });
            // Só a configuração do teste: nunca a ligação à base de dados da aplicação.
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Mfa:Ativo"] = mfa.ToString(), ["Email:Servidor"] = "smtp.exemplo.pt", ["Email:Remetente"] = "tic@exemplo.pt"
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
            builder.Services.AddScoped<IActivityLog, ActivityLog>();
            builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseSqlite(conexao).UseSnakeCaseNamingConvention());
            builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o => o.Password.RequireNonAlphanumeric = false)
                .AddEntityFrameworkStores<ApplicationDbContext>().AddDefaultTokenProviders()
                .AddSignInManager<AppSignInManager>().AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();
            builder.Services.AddMfaEmail(builder.Configuration);
            builder.Services.AddScoped<IEnvioEmail>(_ => correio);
            builder.Services.AddControllersWithViews();

            var app = builder.Build();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapGet("/quem", (HttpContext c) => c.User.Identity!.Name).RequireAuthorization();
            app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
            using (var scope = app.Services.CreateScope())
            {
                await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.EnsureCreatedAsync();
                var r = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>()
                    .CreateAsync(new ApplicationUser { UserName = Email, Email = Email, EmailConfirmed = true }, Password);
                Assert.True(r.Succeeded);
            }
            await app.StartAsync();
            var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(app.Urls.First()) };
            return new Servidor(app, conexao, http, correio);
        }

        public async Task<string> LerAsync(string url)
        {
            var r = await http.GetAsync(url);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync());
        }

        /// <summary>Submete um formulário com o token antifalsificação da página indicada.</summary>
        public async Task<HttpResponseMessage> EnviarAsync(string pagina, string url, params (string, string)[] campos)
        {
            var token = Regex.Match(await LerAsync(pagina), "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
            return await http.PostAsync(url, new FormUrlEncodedContent(campos.Append(("__RequestVerificationToken", token))
                .Select(c => KeyValuePair.Create(c.Item1, c.Item2))));
        }

        public Task<HttpResponseMessage> LoginAsync(string password = Password) =>
            EnviarAsync("/Account/Login", "/Account/Login", ("Email", Email), ("Password", password), ("ReturnUrl", "/quem"));

        public Task<HttpResponseMessage> CodigoAsync(string codigo) =>
            EnviarAsync("/Account/Codigo", "/Account/Codigo", ("Codigo", codigo), ("ReturnUrl", "/quem"));

        public async Task<bool> SessaoAsync() => (await http.GetAsync("/quem")).StatusCode == HttpStatusCode.OK;

        public async ValueTask DisposeAsync()
        {
            http.Dispose();
            await app.DisposeAsync();
            await conexao.DisposeAsync();
        }
    }

    [Fact]
    public async Task Desligado_entra_so_com_a_palavra_passe()
    {
        await using var s = await Servidor.CriarAsync(mfa: false);
        Assert.Equal("/quem", (await s.LoginAsync()).Headers.Location!.ToString());
        Assert.True(await s.SessaoAsync());
        Assert.Empty(s.Correio.Enviados);
    }

    [Fact]
    public async Task Ligado_so_entra_com_o_codigo_do_email()
    {
        await using var s = await Servidor.CriarAsync(mfa: true);
        Assert.StartsWith("/Account/Codigo", (await s.LoginAsync()).Headers.Location!.ToString());
        Assert.False(await s.SessaoAsync());
        Assert.Equal(Email, Assert.Single(s.Correio.Enviados).Para);
        Assert.Contains("a•••@exemplo.pt", await s.LerAsync("/Account/Codigo"));

        var codigo = s.Correio.Codigo;
        var errado = await s.CodigoAsync(codigo == "000000" ? "111111" : "000000");
        Assert.Contains("Código errado ou expirado.", WebUtility.HtmlDecode(await errado.Content.ReadAsStringAsync()));
        Assert.False(await s.SessaoAsync());

        Assert.Equal("/quem", (await s.CodigoAsync(codigo.Insert(3, " "))).Headers.Location!.ToString());
        Assert.True(await s.SessaoAsync());
    }

    [Fact]
    public async Task Palavra_passe_errada_nao_envia_codigo()
    {
        await using var s = await Servidor.CriarAsync(mfa: true);
        Assert.Equal(HttpStatusCode.OK, (await s.LoginAsync("Errada123")).StatusCode);
        Assert.Empty(s.Correio.Enviados);
    }

    [Fact]
    public async Task Codigos_errados_bloqueiam_mesmo_repetindo_a_palavra_passe()
    {
        await using var s = await Servidor.CriarAsync(mfa: true);
        await s.LoginAsync();
        var codigo = s.Correio.Codigo;
        for (var i = 0; i < 5; i++)
        {
            await s.LoginAsync(); // a palavra-passe certa não pode repor a contagem
            await s.CodigoAsync(codigo == "000000" ? "111111" : "000000");
        }
        var r = await s.CodigoAsync(codigo);
        Assert.Contains("Conta bloqueada", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
        Assert.False(await s.SessaoAsync());
    }

    [Fact]
    public async Task Falha_no_envio_avisa_e_permite_reenviar_mas_so_um_por_minuto()
    {
        await using var s = await Servidor.CriarAsync(mfa: true);
        s.Correio.Falha = true;
        await s.LoginAsync();
        Assert.Contains("Não foi possível enviar o código", await s.LerAsync("/Account/Codigo"));

        s.Correio.Falha = false;
        await s.EnviarAsync("/Account/Codigo", "/Account/ReenviarCodigo");
        await s.EnviarAsync("/Account/Codigo", "/Account/ReenviarCodigo");
        Assert.Single(s.Correio.Enviados);
        await s.CodigoAsync(s.Correio.Codigo);
        Assert.True(await s.SessaoAsync());
    }

    [Fact]
    public void Ligado_sem_email_configurado_nao_arranca()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Mfa:Ativo"] = "true" }).Build();
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddMfaEmail(config));
    }
}
