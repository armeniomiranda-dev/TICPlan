using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.ViewModels;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

/// <summary>
/// Planos de operação anuais (TIC-Ano-Numero): consulta, apagar (para o caixote de lixo), restaurar e apagar definitivamente.
/// </summary>
[Authorize(Roles = Roles.Admin)]
public class PlanosOperacaoController(ApplicationDbContext db, PlanoOperacaoService planos) : Controller
{
    /// <summary>Planos por ano; o plano geral de cada ano é a soma dos planos em vigor dos operadores/grupos.</summary>
    public async Task<IActionResult> Index(int? ano, CancellationToken ct)
    {
        ViewBag.NoLixo = await db.PlanosOperacao.CountAsync(p => p.Estado == EstadoPlano.Lixo, ct);
        ViewBag.SemPlano = await db.Circulacoes.CountAsync(c => c.PlanoOperacaoId == null, ct);
        ViewBag.Anos = await db.PlanosOperacao.Where(p => p.Estado != EstadoPlano.Lixo).Select(p => p.Ano).Distinct()
            .OrderByDescending(a => a).ToListAsync(ct);
        ViewBag.Ano = ano;
        var lista = await ResumosAsync(p => p.Estado != EstadoPlano.Lixo && (ano == null || p.Ano == ano), ct);
        // Plano geral: dias de circulação e operadores distintos dos planos em vigor de cada ano.
        var anos = lista.Select(r => r.Plano.Ano).Distinct().ToList();
        ViewBag.Geral = (await db.Circulacoes.Where(c => c.PlanoOperacaoId != null && anos.Contains(c.PlanoOperacao!.Ano))
                .GroupBy(c => c.PlanoOperacao!.Ano)
                .Select(g => new { Ano = g.Key, Circulacoes = g.Count(), Operadores = g.Select(c => c.OperadorId).Distinct().Count() })
                .ToListAsync(ct))
            .ToDictionary(x => x.Ano, x => (x.Circulacoes, x.Operadores));
        return View(lista);
    }

    /// <summary>Caixote de lixo: planos apagados, que podem ser restaurados ou apagados definitivamente.</summary>
    public async Task<IActionResult> Lixo(CancellationToken ct) =>
        View(await ResumosAsync(p => p.Estado == EstadoPlano.Lixo, ct));

    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var resumo = (await ResumosAsync(p => p.Id == id, ct)).FirstOrDefault();
        if (resumo is null) return NotFound();
        ViewBag.Importacoes = await db.Importacoes.IgnoreQueryFilters().Where(i => i.PlanoOperacaoId == id).OrderByDescending(i => i.Id)
            .Select(i => new ImportacaoResumoPlano(i.Id, i.Origem, i.Nome, i.NomeFicheiro ?? (i.GtfsFeed != null ? i.GtfsFeed.Nome : null),
                i.DataInicio, i.DataFim, i.AplicadaEm, db.Circulacoes.IgnoreQueryFilters().Count(c => c.ImportacaoId == i.Id && c.PlanoOperacaoId == id)))
            .ToListAsync(ct);
        ViewBag.Substituidos = await db.PlanosOperacao.Where(p => p.Ano == resumo.Plano.Ano && p.OperadorId == resumo.Plano.OperadorId && p.Id != id)
            .OrderByDescending(p => p.Numero).ToListAsync(ct);
        return View(resumo);
    }

    /// <summary>Apaga o plano: vai para o caixote de lixo (as circulações deixam de estar visíveis, nada é eliminado).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Apagar(int id, CancellationToken ct)
    {
        var plano = await db.PlanosOperacao.FindAsync([id], ct);
        if (plano is null) return NotFound();
        await planos.MoverParaLixoAsync(plano, ct);
        TempData["Ok"] = $"Plano {plano.Codigo} movido para o caixote de lixo. Pode restaurá-lo ou apagá-lo definitivamente.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Restaurar(int id, CancellationToken ct)
    {
        var plano = await db.PlanosOperacao.FindAsync([id], ct);
        if (plano is null) return NotFound();
        var estado = await planos.RestaurarAsync(plano, ct);
        TempData["Ok"] = $"Plano {plano.Codigo} restaurado: {estado.DisplayName().ToLowerInvariant()}"
            + (estado == EstadoPlano.Substituido ? $" (o operador/grupo já tem outro plano em vigor em {plano.Ano})." : ".");
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Apaga definitivamente um plano que está no lixo (circulações, calendário, importações e ficheiros).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EliminarDefinitivamente(int id, CancellationToken ct)
    {
        var plano = await db.PlanosOperacao.FindAsync([id], ct);
        if (plano is null) return NotFound();
        if (plano.Estado != EstadoPlano.Lixo)
        {
            TempData["Erro"] = $"O plano {plano.Codigo} tem de estar no caixote de lixo para ser apagado definitivamente.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var codigo = plano.Codigo;
        var n = await planos.EliminarDefinitivamenteAsync(plano, ct);
        TempData["Ok"] = $"Plano {codigo} apagado definitivamente, com {n} circulação(ões).";
        return RedirectToAction(nameof(Lixo));
    }

    private async Task<List<PlanoResumo>> ResumosAsync(System.Linq.Expressions.Expression<Func<PlanoOperacao, bool>> filtro, CancellationToken ct)
    {
        var lista = await db.PlanosOperacao.IgnoreQueryFilters().Where(filtro).Include(p => p.Anterior).Include(p => p.Operador)
            .OrderByDescending(p => p.Ano).ThenBy(p => p.Estado).ThenBy(p => p.Operador!.Abreviatura ?? p.Operador.Designacao)
            .ThenByDescending(p => p.Numero).ToListAsync(ct);
        var ids = lista.Select(p => p.Id).ToList();
        var circ = await db.Circulacoes.IgnoreQueryFilters().Where(c => c.PlanoOperacaoId != null && ids.Contains(c.PlanoOperacaoId.Value))
            .GroupBy(c => c.PlanoOperacaoId!.Value)
            .Select(g => new { g.Key, Total = g.Count(), Operadores = g.Select(c => c.OperadorId).Distinct().Count() })
            .ToDictionaryAsync(x => x.Key, ct);
        var lotes = await db.Importacoes.IgnoreQueryFilters().Where(i => i.PlanoOperacaoId != null && ids.Contains(i.PlanoOperacaoId.Value))
            .GroupBy(i => i.PlanoOperacaoId!.Value).Select(g => new { g.Key, Total = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Total, ct);
        return lista.Select(p => new PlanoResumo(p, circ.GetValueOrDefault(p.Id)?.Total ?? 0, circ.GetValueOrDefault(p.Id)?.Operadores ?? 0,
            lotes.GetValueOrDefault(p.Id))).ToList();
    }
}
