using AppTIC.Web.Models.Domain;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace AppTIC.Web.Services;

public class MfaOptions
{
    public const string Section = "Mfa";
    /// <summary>Pede a todos os utilizadores, depois da palavra-passe, um código enviado por email.</summary>
    public bool Ativo { get; set; }
}

public static class MfaExtensions
{
    /// <summary>Verificação em dois passos por email. Desligada, o login fica só com a palavra-passe.</summary>
    public static IServiceCollection AddMfaEmail(this IServiceCollection services, IConfiguration config)
    {
        var mfa = config.GetSection(MfaOptions.Section);
        // Sem SMTP ninguém receberia o código: é melhor não arrancar do que deixar todos de fora sem explicação.
        if (mfa.Get<MfaOptions>() is { Ativo: true } && config.GetSection(EmailOptions.Section).Get<EmailOptions>() is not { Configurado: true })
            throw new InvalidOperationException("Mfa:Ativo precisa do envio de email: defina Email:Servidor e Email:Remetente, ou desligue Mfa:Ativo. Ver o README.");

        services.Configure<MfaOptions>(mfa);
        services.AddMemoryCache();
        services.AddScoped<MfaEmail>();
        // Tempo para introduzir o código depois da palavra-passe (o Identity dá 5 min, pouco se o email se atrasar).
        services.Configure<CookieAuthenticationOptions>(IdentityConstants.TwoFactorUserIdScheme, o => o.ExpireTimeSpan = TimeSpan.FromMinutes(15));
        return services;
    }
}

/// <summary>O segundo passo depende da configuração da aplicação e não de cada utilizador (TwoFactorEnabled).</summary>
public class AppSignInManager(UserManager<ApplicationUser> userManager, IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<ApplicationUser> claimsFactory, IOptions<IdentityOptions> options, ILogger<SignInManager<ApplicationUser>> logger,
    IAuthenticationSchemeProvider schemes, IUserConfirmation<ApplicationUser> confirmation, IOptions<MfaOptions> mfa)
    : SignInManager<ApplicationUser>(userManager, contextAccessor, claimsFactory, options, logger, schemes, confirmation)
{
    public override Task<bool> IsTwoFactorEnabledAsync(ApplicationUser user) => Task.FromResult(mfa.Value.Ativo);
}

public enum EnvioCodigo { Enviado, EnviadoHaPouco, Falhou }

/// <summary>Envia o código do segundo passo para o email do utilizador.</summary>
public class MfaEmail(UserManager<ApplicationUser> userManager, IEnvioEmail email, IMemoryCache cache, ILogger<MfaEmail> logger)
{
    private static readonly TimeSpan IntervaloEnvios = TimeSpan.FromMinutes(1);

    public async Task<EnvioCodigo> EnviarAsync(ApplicationUser user, CancellationToken ct = default)
    {
        // Um email por minuto: o código anterior ainda é válido e não se enche a caixa de correio.
        var chave = $"mfa-envio:{user.Id}";
        if (cache.TryGetValue(chave, out _)) return EnvioCodigo.EnviadoHaPouco;
        cache.Set(chave, true, IntervaloEnvios);
        try
        {
            var codigo = await userManager.GenerateTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider);
            await email.EnviarAsync([user.Email!], "[MobtTIC] Código de verificação",
                $"O seu código para iniciar sessão no MobtTIC é: {codigo}{Environment.NewLine}{Environment.NewLine}"
                + $"É válido durante 5 minutos. Não o partilhe com ninguém.{Environment.NewLine}"
                + "Se não tentou iniciar sessão, altere a sua palavra-passe: alguém a conhece.", ct);
            return EnvioCodigo.Enviado;
        }
        catch (Exception ex)
        {
            cache.Remove(chave);
            if (ex is OperationCanceledException && ct.IsCancellationRequested) throw;
            logger.LogError(ex, "Falhou o envio do código de verificação ao utilizador {Id}.", user.Id);
            return EnvioCodigo.Falhou;
        }
    }

    /// <summary>ana.silva@exemplo.pt → a•••@exemplo.pt</summary>
    public static string Ocultar(string? endereco) =>
        endereco?.IndexOf('@') is > 0 and var i ? $"{endereco[0]}•••{endereco[i..]}" : "";
}
