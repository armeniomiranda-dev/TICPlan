using AppTIC.Web.Data;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

/// <summary>Alertas para os Admin (o sino do menu). A leitura é comum a todos os Admin.</summary>
[Authorize(Roles = Roles.Admin)]
public class AlertasController(ApplicationDbContext db, ICurrentUser utilizador) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct) =>
        View(await db.Alertas.AsNoTracking().OrderBy(a => a.LidoEm != null).ThenByDescending(a => a.Id).Take(200).ToListAsync(ct));

    /// <summary>Marca como lido e abre a página do alerta.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Abrir(int id, CancellationToken ct)
    {
        if (await db.Alertas.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct) is not { } a) return NotFound();
        await MarcarAsync(db.Alertas.Where(x => x.Id == id), ct);
        return a.Caminho is null ? RedirectToAction(nameof(Index)) : LocalRedirect("~/" + a.Caminho);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> LerTodos(CancellationToken ct)
    {
        await MarcarAsync(db.Alertas, ct);
        return RedirectToAction(nameof(Index));
    }

    private Task MarcarAsync(IQueryable<Models.Domain.Alerta> alertas, CancellationToken ct)
    {
        var (agora, quem) = (DateTime.UtcNow, utilizador.UserName);
        return alertas.Where(a => a.LidoEm == null).ExecuteUpdateAsync(s => s.SetProperty(a => a.LidoEm, agora).SetProperty(a => a.LidoPor, quem), ct);
    }
}

/// <summary>Sino do menu com o número de alertas por ler.</summary>
public class SinoAlertasViewComponent(ApplicationDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() => View(await db.Alertas.CountAsync(a => a.LidoEm == null));
}
