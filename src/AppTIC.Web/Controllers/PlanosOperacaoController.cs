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
/// Planos de operação anuais (TIC-Ano-Numero): gerar a partir das circulações, consulta, apagar (para o caixote de lixo), restaurar e apagar definitivamente.
/// </summary>
[Authorize(Roles = Roles.Admin)]
public class PlanosOperacaoController(ApplicationDbContext db, PlanoOperacaoService planos, GeracaoPlanoService geracao, PartesLixoService partesLixo) : Controller
{
    /// <summary>Planos por ano; o plano geral de cada ano é a soma dos planos em vigor dos operadores/grupos.</summary>
    public async Task<IActionResult> Index(int? ano, CancellationToken ct)
    {
        ViewBag.NoLixo = await db.PlanosOperacao.CountAsync(p => p.Estado == EstadoPlano.Lixo, ct)
            + await db.PlanoPartesLixo.CountAsync(ct);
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

    /// <summary>Gerar o plano de um ano: pré-visualiza, por operador/grupo, as circulações com dias nesse ano a associar.</summary>
    [HttpGet]
    public async Task<IActionResult> Gerar(int? ano, int? titular, CancellationToken ct)
    {
        var atual = DateTime.Today.Year;
        var a = ano is >= 2000 and <= 2100 ? ano.Value : atual;
        var primeiro = await db.CirculacaoDias.MinAsync(d => (DateOnly?)d.Data, ct);
        var ultimo = await db.CirculacaoDias.MaxAsync(d => (DateOnly?)d.Data, ct);
        var (de, ate) = (Math.Min(primeiro?.Year ?? atual, atual), Math.Max(ultimo?.Year ?? atual, atual + 1));
        ViewBag.Anos = Enumerable.Range(de, ate - de + 1).Append(a).Distinct().Order().ToList();
        ViewBag.Ano = a;
        ViewBag.Titular = titular;
        return View(await geracao.PreverAsync(a, titular, ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Gerar(int ano, int[] titulares, int? titular, CancellationToken ct)
    {
        try
        {
            var r = await geracao.GerarAsync(ano, titulares, ct);
            TempData["Ok"] = $"Plano de {ano}: {r.Criados} plano(s) criado(s) e {r.Associadas + r.Separadas} circulação(ões) associada(s)"
                + (r.Separadas > 0 ? $", das quais {r.Separadas} separada(s) por terem dias noutros anos" : "")
                + (r.Conflitos > 0 ? $". {r.Conflitos} não associada(s): o ID de viagem já existe no plano." : ".");
            return r.Planos.Count == 1 ? RedirectToAction(nameof(Details), new { id = r.Planos[0].Id }) : RedirectToAction(nameof(Index), new { ano });
        }
        catch (InvalidDataException ex)
        {
            TempData["Erro"] = ex.Message;
            return RedirectToAction(nameof(Gerar), new { ano, titular });
        }
    }

    /// <summary>Caixote de lixo: planos e partes de planos apagados, que podem ser restaurados ou apagados definitivamente.</summary>
    public async Task<IActionResult> Lixo(CancellationToken ct)
    {
        ViewBag.Partes = await partesLixo.ListarAsync(ct);
        return View(await ResumosAsync(p => p.Estado == EstadoPlano.Lixo, ct));
    }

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

    /// <summary>Indicadores do plano (dashboard dos detalhes), pedidos à parte para a página não esperar pelo cálculo.</summary>
    [HttpGet, ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Indicadores(int id, [FromServices] IndicadoresPlano indicadores, CancellationToken ct) =>
        await indicadores.CalcularAsync(id, ct) is { } r ? Json(r) : NotFound();

    /// <summary>Os mesmos indicadores para o plano geral do ano (todos os planos em vigor).</summary>
    [HttpGet, ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> IndicadoresGerais(int ano, [FromServices] IndicadoresPlano indicadores, CancellationToken ct) =>
        await indicadores.CalcularGeralAsync(ano, ct) is { } r ? Json(r) : NotFound();

    /// <summary>Escolher o que apagar: o plano completo ou só horários, percursos e/ou calendários. Vai tudo para o caixote de lixo.</summary>
    [HttpGet]
    public async Task<IActionResult> Apagar(int id, CancellationToken ct)
    {
        var plano = await db.PlanosOperacao.Include(p => p.Operador).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (plano is null) return NotFound();
        if (plano.Estado == EstadoPlano.Lixo) return RedirectToAction(nameof(Details), new { id });
        return View(new ApagarPlanoVm(plano, await planos.ContarPartesAsync(id, ct)));
    }

    /// <summary>Envia só algumas partes do plano para o caixote de lixo; as circulações mantêm-se, para importar de novo o que foi corrigido.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ApagarPartes(int id, PartesPlano[] partes, CancellationToken ct)
    {
        var plano = await db.PlanosOperacao.FindAsync([id], ct);
        if (plano is null) return NotFound();
        try
        {
            var (antes, apagadas) = await planos.ApagarPartesAsync(plano, partes.Juntar(), ct);
            TempData["Ok"] = $"Plano {plano.Codigo}: {apagadas.Descrever()} no caixote de lixo ({antes.Descrever(apagadas)}). As {antes.Circulacoes} circulação(ões) mantêm-se. "
                + "Pode restaurá-los no caixote de lixo ou importar um Excel só com essas partes.";
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (InvalidDataException ex)
        {
            TempData["Erro"] = ex.Message;
            return RedirectToAction(nameof(Apagar), new { id });
        }
    }

    /// <summary>Apaga o plano: vai para o caixote de lixo (as circulações deixam de estar visíveis, nada é eliminado).</summary>
    [HttpPost, ActionName(nameof(Apagar)), ValidateAntiForgeryToken]
    public async Task<IActionResult> ApagarCompleto(int id, CancellationToken ct)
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

    /// <summary>Repõe em vigor um plano substituído: troca com o plano que está em vigor, que vai para o caixote de lixo.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Repor(int id, CancellationToken ct)
    {
        var plano = await db.PlanosOperacao.FindAsync([id], ct);
        if (plano is null) return NotFound();
        try
        {
            var (trocado, t) = await planos.ReporEmVigorAsync(plano, ct);
            TempData["Ok"] = $"Plano {plano.Codigo} reposto em vigor."
                + (trocado is null ? "" : $" O plano {trocado.Codigo} deixou de estar em vigor e está no caixote de lixo (pode ser reposto).")
                + (t.Total > 0 ? $" Acompanharam as circulações: {t.Pedidos} pedido(s) pendente(s), {t.Viaturas} viatura(s) planeada(s) e {t.Servicos} serviço(s) registado(s)." : "");
        }
        catch (DbUpdateException ex)
        {
            TempData["Erro"] = $"Não foi possível repor o plano {plano.Codigo} (nada foi alterado): {ex.GetBaseException().Message}";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>Repõe no plano os horários, percursos e/ou calendários que estão no lixo; os atuais vão para o lixo.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RestaurarPartes(int id, CancellationToken ct)
    {
        try
        {
            if (await partesLixo.RestaurarAsync(id, ct) is not { } r) return NotFound();
            TempData["Ok"] = $"Plano {r.Codigo}: {r.Partes.Descrever()} restaurados."
                + (r.AtuaisNoLixo ? " Os que o plano tinha foram para o caixote de lixo." : "")
                + (r.Ignorados > 0 ? $" {r.Ignorados} registo(s) não foram repostos, porque a circulação, o horário ou a paragem já não existe; a cópia continua no caixote de lixo." : "");
            return RedirectToAction(nameof(Details), new { id = r.PlanoId });
        }
        catch (InvalidDataException ex)
        {
            TempData["Erro"] = ex.Message;
            return RedirectToAction(nameof(Lixo));
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EliminarPartesDefinitivamente(int id, CancellationToken ct)
    {
        if (await partesLixo.EliminarAsync(id, ct) is not { } codigo) return NotFound();
        TempData["Ok"] = $"Plano {codigo}: partes apagadas definitivamente do caixote de lixo.";
        return RedirectToAction(nameof(Lixo));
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
