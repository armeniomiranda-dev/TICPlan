using System.Security.Claims;
using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace AppTIC.Web.Api;

public record PedidoMatriculasApi(DateOnly? Data, List<ServicoApi>? Servicos);

/// <summary>
/// API dos operadores (/api/v1), com OAuth 2 client credentials. Cada cliente age em nome de um utilizador do operador: em
/// cada pedido a identidade é refeita a partir desse utilizador, por isso os filtros por operador são os mesmos das
/// páginas e desativar o cliente ou o utilizador tem efeito imediato.
/// </summary>
public static class ApiOperador
{
    public const string CaminhoToken = "/api/oauth/token";
    private const int MaxServicos = 2000;

    public static IServiceCollection AddApiOperador(this IServiceCollection services, IHostEnvironment ambiente)
    {
        services.AddScoped<PedidoDiasApiService>();
        services.AddOpenIddict()
            .AddCore(o => o.UseEntityFrameworkCore().UseDbContext<ApplicationDbContext>())
            .AddServer(o =>
            {
                o.SetTokenEndpointUris(CaminhoToken).AllowClientCredentialsFlow();
                o.SetAccessTokenLifetime(TimeSpan.FromHours(1));
                // Tokens protegidos com as chaves do Data Protection (DataProtection:KeysPath), que sobrevivem às reciclagens
                // do application pool. O OpenIddict exige também chaves próprias, mas não são usadas neste formato.
                o.AddEphemeralEncryptionKey().AddEphemeralSigningKey().UseDataProtection();
                o.DisableTokenStorage();
                var aspnet = o.UseAspNetCore().EnableTokenEndpointPassthrough();
                if (ambiente.IsDevelopment()) aspnet.DisableTransportSecurityRequirement();
            })
            .AddValidation(o =>
            {
                o.UseLocalServer();
                o.UseDataProtection();
                o.UseAspNetCore();
            });
        return services;
    }

    public static void MapApiOperador(this WebApplication app)
    {
        app.MapPost(CaminhoToken, TokenAsync).AllowAnonymous().DisableAntiforgery();

        var api = app.MapGroup("/api/v1").DisableAntiforgery()
            .RequireAuthorization(p => p.AddAuthenticationSchemes(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme).RequireAuthenticatedUser());
        api.AddEndpointFilter(IdentificarAsync);

        api.MapPost("/circulacoes/dias/adicionar", (PedidoDiasApi pedido, PedidoDiasApiService s, CancellationToken ct) => DiasAsync(pedido, false, s, ct));
        api.MapPost("/circulacoes/dias/retirar", (PedidoDiasApi pedido, PedidoDiasApiService s, CancellationToken ct) => DiasAsync(pedido, true, s, ct));

        api.MapGet("/pedidos/{id:int}", async (int id, ApplicationDbContext db, CancellationToken ct) =>
            await db.PedidosAlteracao.AsNoTracking().Where(p => p.Id == id)
                .Select(p => new { PedidoId = p.Id, Estado = p.Estado.ToString(), p.Aplicado, p.Resposta, p.CriadoEm, p.RespondidoEm })
                .FirstOrDefaultAsync(ct) is { } pedido ? Results.Ok(pedido) : Results.NotFound(new { Mensagem = "O pedido não existe." }));

        api.MapGet("/matriculas", async (DateOnly? data, MatriculasD1Service d1, CancellationToken ct) =>
        {
            var dia = data ?? d1.UltimoDiaAberto;
            return Results.Ok(new { Data = dia, Servicos = await d1.ServicosApiAsync(dia, ct) });
        });
        api.MapPost("/matriculas", MatriculasAsync);
    }

    private static async Task<IResult> DiasAsync(PedidoDiasApi pedido, bool retirar, PedidoDiasApiService servico, CancellationToken ct)
    {
        var r = await servico.CriarAsync(pedido, retirar, ct);
        return r.Pedido is null
            ? Results.UnprocessableEntity(new { Mensagem = "O pedido não foi aceite.", r.Erros })
            : Results.Accepted($"~/api/v1/pedidos/{r.Pedido.Id}", new
            {
                PedidoId = r.Pedido.Id, Estado = r.Pedido.Estado.ToString(), r.Horario, Datas = r.Pedido.Dias.Select(d => d.Data),
                Mensagem = "Pedido registado. O plano só muda depois de aceite pela gestão do TIC."
            });
    }

    private static async Task<IResult> MatriculasAsync(PedidoMatriculasApi pedido, MatriculasD1Service d1, IActivityLog log, ICurrentUser utilizador, CancellationToken ct)
    {
        if (pedido.Data is not { } dia || pedido.Servicos is not { Count: > 0 } servicos)
            return Results.BadRequest(new { Mensagem = "Indique a Data e pelo menos um serviço." });
        if (servicos.Count > MaxServicos) return Results.BadRequest(new { Mensagem = $"No máximo {MaxServicos} serviços por pedido." });
        if (dia > d1.UltimoDiaAberto)
            return Results.Conflict(new { Mensagem = $"O plano de {dia:dd/MM/yyyy} ainda não está aberto: cada dia abre na véspera." });
        IReadOnlyList<ResultadoServicoApi> r;
        try { r = await d1.AplicarApiAsync(dia, servicos, ct); }
        catch (DbUpdateException) { return Results.Conflict(new { Mensagem = "As matrículas foram alteradas ao mesmo tempo por outro pedido. Envie de novo." }); }

        var (aplicados, rejeitados) = (r.Count(x => x.Estado == "Aplicado"), r.Count(x => x.Estado == "Rejeitado"));
        await log.LogAsync("Operação", "Matrículas D-1 (API)",
            $"{utilizador.ApiCliente}: matrículas de {dia:dd/MM/yyyy}, {aplicados} serviço(s) alterado(s), {rejeitados} rejeitado(s) em {r.Count}.",
            rejeitados > 0 ? NivelRegisto.Aviso : NivelRegisto.Info);
        var resposta = new { Data = dia, Aplicados = aplicados, SemAlteracao = r.Count - aplicados - rejeitados, Rejeitados = rejeitados, Servicos = r };
        return rejeitados == r.Count ? Results.UnprocessableEntity(resposta) : Results.Ok(resposta);
    }

    /// <summary>O OpenIddict já confirmou o client_id e o segredo; falta ver se o cliente e o seu utilizador estão ativos.</summary>
    private static async Task<IResult> TokenAsync(HttpContext http, ApplicationDbContext db)
    {
        var pedido = http.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("Pedido OAuth em falta.");
        if (await ClienteAsync(db, pedido.ClientId, http.RequestAborted) is null)
            return Results.Forbid(new(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidClient,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "The client is disabled." // só ASCII: também vai no cabeçalho WWW-Authenticate
            }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);

        var identidade = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme, Claims.Name, Claims.Role);
        identidade.SetClaim(Claims.Subject, pedido.ClientId);
        return Results.SignIn(new ClaimsPrincipal(identidade), authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async ValueTask<object?> IdentificarAsync(EndpointFilterInvocationContext contexto, EndpointFilterDelegate seguinte)
    {
        var http = contexto.HttpContext;
        var db = http.RequestServices.GetRequiredService<ApplicationDbContext>();
        if (await ClienteAsync(db, http.User.FindFirstValue(Claims.Subject), http.RequestAborted) is not { } cliente)
            return Results.Json(new { Mensagem = "O cliente está desativado." }, statusCode: StatusCodes.Status403Forbidden);

        // Os filtros da base de dados leem a identidade em cada query, por isso passam já a valer os do operador.
        var principal = await http.RequestServices.GetRequiredService<IUserClaimsPrincipalFactory<ApplicationUser>>().CreateAsync(cliente.User!);
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(AppClaims.ApiCliente, cliente.ClientId));
        http.User = principal;
        return principal.IsInRole(Roles.Admin)
            ? Results.Json(new { Mensagem = "A API é só para utilizadores de operadores." }, statusCode: StatusCodes.Status403Forbidden)
            : await seguinte(contexto);
    }

    private static Task<ApiCliente?> ClienteAsync(ApplicationDbContext db, string? clientId, CancellationToken ct) =>
        db.ApiClientes.Include(c => c.User).FirstOrDefaultAsync(c => c.ClientId == clientId && c.Ativo && c.User!.Ativo && c.User.OperadorId != null, ct);
}
