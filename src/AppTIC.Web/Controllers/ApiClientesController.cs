using System.Security.Cryptography;
using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace AppTIC.Web.Controllers;

/// <summary>Clientes da API dos operadores (OAuth 2). O segredo só se mostra uma vez, ao criar ou renovar.</summary>
[Authorize(Roles = Roles.Admin)]
public class ApiClientesController(ApplicationDbContext db, IOpenIddictApplicationManager aplicacoes, ICurrentUser utilizador, IActivityLog log) : Controller
{
    public async Task<IActionResult> Index() => View(await VistaAsync());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Criar(string? nome, string? userId, CancellationToken ct)
    {
        nome = nome?.Trim();
        var user = await db.Users.Include(u => u.Operador).FirstOrDefaultAsync(u => u.Id == userId && u.Ativo && u.OperadorId != null, ct);
        if (string.IsNullOrEmpty(nome) || nome.Length > 100 || user is null)
        {
            TempData["Erro"] = "Indique o nome (até 100 caracteres) e um utilizador ativo associado a um operador.";
            return RedirectToAction(nameof(Index));
        }
        var clientId = $"tic-{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8))}";
        var segredo = NovoSegredo();
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await aplicacoes.CreateAsync(new OpenIddictApplicationDescriptor
        {
            ClientId = clientId, ClientSecret = segredo, ClientType = ClientTypes.Confidential, DisplayName = nome,
            Permissions = { Permissions.Endpoints.Token, Permissions.GrantTypes.ClientCredentials }
        }, ct);
        db.ApiClientes.Add(new ApiCliente { ClientId = clientId, Nome = nome, UserId = user.Id, CriadoPor = utilizador.UserName });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await log.LogAsync(CategoriaRegisto.Administracao, "Criar cliente da API", $"Cliente {clientId} ({nome}), em nome de {user.Email}.");
        return await MostrarSegredoAsync(clientId, segredo);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RenovarSegredo(int id, CancellationToken ct)
    {
        if (await db.ApiClientes.FindAsync([id], ct) is not { } c || await aplicacoes.FindByClientIdAsync(c.ClientId, ct) is not { } aplicacao) return NotFound();
        var segredo = NovoSegredo();
        await aplicacoes.UpdateAsync(aplicacao, segredo, ct);
        await log.LogAsync(CategoriaRegisto.Administracao, "Renovar segredo da API", $"Cliente {c.ClientId} ({c.Nome}): o segredo anterior deixou de servir.");
        return await MostrarSegredoAsync(c.ClientId, segredo);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Estado(int id, bool ativo, CancellationToken ct)
    {
        if (await db.ApiClientes.FindAsync([id], ct) is not { } c) return NotFound();
        c.Ativo = ativo;
        await db.SaveChangesAsync(ct);
        await log.LogAsync(CategoriaRegisto.Administracao, ativo ? "Ativar cliente da API" : "Desativar cliente da API", $"Cliente {c.ClientId} ({c.Nome}).");
        TempData["Ok"] = ativo ? "Cliente ativado." : "Cliente desativado: deixa de ter acesso de imediato.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Mostra-se na resposta ao POST, sem redirecionar, para o segredo não passar por cookies.</summary>
    private async Task<IActionResult> MostrarSegredoAsync(string clientId, string segredo)
    {
        Response.Headers.CacheControl = "no-store";
        (ViewBag.ClientId, ViewBag.Segredo) = (clientId, segredo);
        return View(nameof(Index), await VistaAsync());
    }

    private async Task<List<ApiCliente>> VistaAsync()
    {
        ViewBag.Utilizadores = await db.Users.Where(u => u.Ativo && u.OperadorId != null).OrderBy(u => u.Email)
            .Select(u => new LookupItem(u.Id, u.Email + " – " + (u.Operador!.Abreviatura ?? u.Operador.Designacao))).ToListAsync();
        return await db.ApiClientes.AsNoTracking().Include(c => c.User).ThenInclude(u => u!.Operador).OrderBy(c => c.Nome).ToListAsync();
    }

    private static string NovoSegredo() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
}
