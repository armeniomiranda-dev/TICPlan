using System.Globalization;
using System.Xml;
using System.Text.Json;
using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

/// <summary>Feriados nacionais e dos municípios da Área Metropolitana do Porto, usados nos calendários das circulações. Só o Admin os altera; os outros utilizadores consultam-nos.</summary>
public class FeriadosController(ApplicationDbContext db, FeriadosService feriados, CalendarioService calendarios, IActivityLog log) : Controller
{
    public async Task<IActionResult> Index(int? ano = null)
    {
        var atual = DateTime.Today.Year;
        var anos = (await db.Feriados.Select(f => f.Data.Year).Distinct().ToListAsync()).Union([atual, atual + 1]);
        ViewBag.Ano = ano is >= FeriadosService.AnoMin and <= FeriadosService.AnoMax ? ano.Value : atual;
        ViewBag.Anos = anos.Union([(int)ViewBag.Ano]).Order().ToList();
        ViewBag.Tipos = await db.FeriadoTipos.OrderBy(t => t.Id).ToListAsync();
        return View();
    }

    [HttpGet]
    public async Task<IActionResult> Dados(int ano)
    {
        var pt = CultureInfo.GetCultureInfo("pt-PT");
        var lista = await db.Feriados.AsNoTracking().Include(f => f.FeriadoTipo).Where(f => f.Data.Year == ano)
            .OrderBy(f => f.Data).ThenBy(f => f.FeriadoTipo!.Municipio).ToListAsync();
        return Json(lista.Select(f => new
        {
            f.Id, Data = f.Data.ToString("yyyy-MM-dd"), DiaSemana = f.Data.ToString("dddd", pt), f.Descricao, TipoId = f.FeriadoTipoId,
            Tipo = f.FeriadoTipo!.Tipo.ToString(), f.FeriadoTipo.Municipio
        }));
    }

    public record FeriadoRequest(int Id, int TipoId, DateOnly? Data, string? Descricao);

    /// <summary>Cria (Id = 0) ou altera um feriado. Devolve as datas afetadas, para recalcular os calendários.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Guardar([FromBody] FeriadoRequest? req)
    {
        if (req is null) return BadRequest("Pedido inválido: verifique a data e o tipo do feriado.");
        if (req.Data is not { } data) return BadRequest("Indique a data do feriado.");
        if (req.Descricao?.Trim().Length > 150) return BadRequest("A descrição tem no máximo 150 caracteres.");
        var antes = await db.Feriados.Where(f => f.Id == req.Id).Select(f => (DateOnly?)f.Data).FirstOrDefaultAsync();
        try
        {
            var f = await feriados.GuardarAsync(req.Id, req.TipoId, data, req.Descricao);
            await log.LogAsync(CategoriaRegisto.Dados, req.Id == 0 ? "Criar feriado" : "Editar feriado", $"{f.Descricao} a {f.Data:dd/MM/yyyy}.");
            return Json(new { Datas = new[] { antes, data }.OfType<DateOnly>().Distinct() });
        }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Apagar(int id)
    {
        var f = await db.Feriados.FindAsync(id);
        if (f is null) return NotFound("O feriado já não existe.");
        db.Feriados.Remove(f);
        await db.SaveChangesAsync();
        await log.LogAsync(CategoriaRegisto.Dados, "Eliminar feriado", $"{f.Descricao} a {f.Data:dd/MM/yyyy}.", NivelRegisto.Aviso);
        return Json(new { Datas = new[] { f.Data } });
    }

    [HttpGet, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Prever(int ano, bool nacionais, FonteMunicipais fonte)
    {
        try
        {
            return Json(await feriados.PreverAsync(ano, nacionais, fonte, HttpContext.RequestAborted));
        }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or XmlException or FormatException
            || (ex is TaskCanceledException && !HttpContext.RequestAborted.IsCancellationRequested))
        {
            return BadRequest("Não foi possível obter os feriados municipais desta origem. Tente outra vez ou use os calculados.");
        }
    }

    public record ImportarItem(int TipoId, DateOnly Data, string? Descricao);

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Importar([FromBody] List<ImportarItem> itens)
    {
        try
        {
            var (total, datas) = await feriados.ImportarAsync(itens.Select(i => (i.TipoId, i.Data, i.Descricao)));
            if (total > 0)
                await log.LogAsync(CategoriaRegisto.Dados, "Importar feriados", $"{total} feriado(s) de {string.Join(", ", datas.Select(d => d.Year).Distinct().Order())}.");
            return Json(new { Total = total, Datas = datas });
        }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
    }

    /// <summary>Calendários cujo período inclui alguma das datas: é preciso recalculá-los para contarem com os feriados alterados.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Abrangidos([FromBody] List<DateOnly> datas)
    {
        if (datas.Count == 0) return Json(Array.Empty<object>());
        var (min, max) = (datas.Min(), datas.Max());
        var lista = await db.Calendarios.AsNoTracking().Where(c => c.DataInicio <= max && c.DataFim >= min).OrderBy(c => c.Descricao)
            .Select(c => new { c.Id, c.Descricao, c.DataInicio, c.DataFim, Circulacoes = c.Horarios.Select(h => h.Horario!.CirculacaoId).Distinct().Count() }).ToListAsync();
        return Json(lista.Where(c => datas.Any(d => d >= c.DataInicio && d <= c.DataFim)).Select(c => new
        {
            c.Id, c.Descricao, Periodo = $"{c.DataInicio:dd/MM/yyyy} a {c.DataFim:dd/MM/yyyy}", c.Circulacoes
        }));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Recalcular([FromBody] List<int> ids)
    {
        try
        {
            var n = await calendarios.RecalcularAsync(ids);
            await log.LogAsync(CategoriaRegisto.Dados, "Calendário", $"{n} calendário(s) recalculado(s) depois de alterar feriados.");
            return Json(new { Total = n });
        }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
    }
}
