using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.ViewModels;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace AppTIC.Web.Controllers;

public class AccountController(
    SignInManager<ApplicationUser> signInManager,
    UserManager<ApplicationUser> userManager,
    MfaEmail mfa,
    IActivityLog log) : Controller
{
    [AllowAnonymous]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await userManager.FindByEmailAsync(model.Email);
        if (user is null || !user.Ativo)
        {
            ModelState.AddModelError(string.Empty, "Email ou palavra-passe inválidos.");
            return View(model);
        }

        var result = await signInManager.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded) return await SessaoIniciadaAsync(user, model.ReturnUrl);
        // Palavra-passe certa e Mfa:Ativo: falta o código enviado por email.
        if (result.RequiresTwoFactor) return await EnviarCodigoAsync(user, model.RememberMe, model.ReturnUrl);

        await log.LogAsync(CategoriaRegisto.Sessao, "Login falhado",
            result.IsLockedOut ? "Conta bloqueada temporariamente após várias tentativas falhadas." : "Palavra-passe errada.",
            NivelRegisto.Aviso, ownerId: user.Id, userName: user.UserName);
        ModelState.AddModelError(string.Empty, result.IsLockedOut
            ? "Conta bloqueada temporariamente. Tente novamente dentro de 15 minutos."
            : "Email ou palavra-passe inválidos.");
        return View(model);
    }

    [AllowAnonymous]
    public async Task<IActionResult> Codigo(bool rememberMe = false, string? returnUrl = null)
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is not { Ativo: true } user) return CodigoExpirado(returnUrl);
        return CodigoView(user, new CodigoViewModel { RememberMe = rememberMe, ReturnUrl = returnUrl });
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Codigo(CodigoViewModel model)
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is not { Ativo: true } user) return CodigoExpirado(model.ReturnUrl);
        if (!ModelState.IsValid) return CodigoView(user, model);

        var codigo = model.Codigo.Replace(" ", "");
        var result = await signInManager.TwoFactorSignInAsync(TokenOptions.DefaultEmailProvider, codigo, model.RememberMe, rememberClient: false);
        if (result.Succeeded) return await SessaoIniciadaAsync(user, model.ReturnUrl);

        // Os códigos errados contam para o bloqueio da conta, como as palavras-passe erradas.
        await log.LogAsync(CategoriaRegisto.Sessao, "Login falhado",
            result.IsLockedOut ? "Conta bloqueada temporariamente após várias tentativas falhadas." : "Código de verificação errado ou expirado.",
            NivelRegisto.Aviso, ownerId: user.Id, userName: user.UserName);
        ModelState.AddModelError(string.Empty, result.IsLockedOut
            ? "Conta bloqueada temporariamente. Tente novamente dentro de 15 minutos."
            : "Código errado ou expirado.");
        return CodigoView(user, model);
    }

    [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReenviarCodigo(bool rememberMe = false, string? returnUrl = null)
    {
        if (await signInManager.GetTwoFactorAuthenticationUserAsync() is not { Ativo: true } user) return CodigoExpirado(returnUrl);
        return await EnviarCodigoAsync(user, rememberMe, returnUrl);
    }

    private async Task<IActionResult> SessaoIniciadaAsync(ApplicationUser user, string? returnUrl)
    {
        await log.LogAsync(CategoriaRegisto.Sessao, "Login", "Sessão iniciada.", ownerId: user.Id, userName: user.UserName);
        // "~/" = raiz da aplicação (no IIS, /TICPlanner/), não a raiz do site.
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : Url.Content("~/"));
    }

    private async Task<IActionResult> EnviarCodigoAsync(ApplicationUser user, bool rememberMe, string? returnUrl)
    {
        switch (await mfa.EnviarAsync(user, HttpContext.RequestAborted))
        {
            case EnvioCodigo.Enviado: TempData["Ok"] = "Código enviado por email."; break;
            case EnvioCodigo.EnviadoHaPouco: TempData["Ok"] = "Já foi enviado um código há menos de um minuto. Verifique o email (e a pasta de spam)."; break;
            default: TempData["Erro"] = "Não foi possível enviar o código por email. Tente reenviar dentro de momentos."; break;
        }
        return RedirectToAction(nameof(Codigo), new { rememberMe, returnUrl });
    }

    private ViewResult CodigoView(ApplicationUser user, CodigoViewModel model)
    {
        ViewData["EmailOculto"] = MfaEmail.Ocultar(user.Email);
        return View(nameof(Codigo), model);
    }

    private RedirectToActionResult CodigoExpirado(string? returnUrl)
    {
        TempData["Erro"] = "O tempo para introduzir o código terminou. Inicie sessão novamente.";
        return RedirectToAction(nameof(Login), new { returnUrl });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await log.LogAsync(CategoriaRegisto.Sessao, "Logout", "Sessão terminada.");
        await signInManager.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    public IActionResult AccessDenied() => View();

    public IActionResult AlterarPassword() => View(new AlterarPasswordViewModel());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> AlterarPassword(AlterarPasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var result = await userManager.ChangePasswordAsync(user, model.Atual, model.Nova);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError(string.Empty, e.Description);
            return View(model);
        }
        await signInManager.RefreshSignInAsync(user);
        await log.LogAsync(CategoriaRegisto.Sessao, "Palavra-passe", "Palavra-passe alterada.");
        TempData["Ok"] = "Palavra-passe alterada.";
        return RedirectToAction("Index", "Home");
    }
}
