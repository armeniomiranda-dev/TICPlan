using System.Globalization;
using System.Text.Json;
using AppTIC.Web.Data;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

/// <summary>
/// Matrículas do dia seguinte: os operadores indicam, até 30 minutos antes de cada entrada planeada, a viatura de cada serviço no TIC
/// (à mão, por ficheiro/Excel colado ou copiando da semana anterior). O Admin vê e altera tudo, sem prazo.
/// </summary>
public class MatriculasD1Controller(MatriculasD1Service d1, ICurrentUser utilizador, IActivityLog log, ApplicationDbContext db,
    PlanoDiarioMatriculas planoDiario) : Controller
{
    public async Task<IActionResult> Index(string? data, int? operador, CancellationToken ct)
    {
        var dia = LerData(data) ?? DateOnly.FromDateTime(DateTime.Today).AddDays(1);
        var vista = await d1.VistaAsync(dia, operador, ct);
        ViewBag.Operador = operador;
        ViewBag.Resultado = TempData["ResultadoD1"] is string json ? JsonSerializer.Deserialize<ResultadoD1>(json) : null;
        return View(vista);
    }

    /// <summary>Plano guardado de um dia e o registo das alterações às matrículas (da página, da API e da simulação).</summary>
    public async Task<IActionResult> Historico(string? data, CancellationToken ct)
    {
        var dia = LerData(data) ?? DateOnly.FromDateTime(DateTime.Today);
        ViewBag.Plano = await db.MatriculasD1.AsNoTracking().Where(m => m.Data == dia).OrderBy(m => m.Entrada).ThenBy(m => m.ViagemId).ToListAsync(ct);
        ViewBag.Registos = await db.MatriculaRegistos.AsNoTracking().Where(r => r.Data == dia).OrderByDescending(r => r.RegistadoEm).Take(2000).ToListAsync(ct);
        ViewBag.RetencaoAnos = planoDiario.RetencaoAnos;
        return View(dia);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Guardar(string data, int? operador, [FromForm(Name = "m")] Dictionary<int, string?>? m, CancellationToken ct)
    {
        if (LerData(data) is not { } dia) return BadRequest("Data inválida.");
        var r = await d1.GuardarAsync(dia, m ?? [], ct);
        return await Concluir(dia, operador, r, "gravou", ct);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Importar(string data, int? operador, string? texto, bool substituir, CancellationToken ct)
    {
        if (LerData(data) is not { } dia) return BadRequest("Data inválida.");
        if (string.IsNullOrWhiteSpace(texto))
        {
            TempData["Erro"] = "Cole as linhas a importar (viagem ou ID TIC ⇥ matrícula).";
            return RedirectToAction(nameof(Index), new { data, operador });
        }
        var r = await d1.ImportarAsync(dia, texto, substituir, ct);
        return await Concluir(dia, operador, r, "importou", ct);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Copiar(string data, int? operador, CancellationToken ct)
    {
        if (LerData(data) is not { } dia) return BadRequest("Data inválida.");
        var r = await d1.CopiarAsync(dia, dia.AddDays(-7), ct);
        return await Concluir(dia, operador, r, "copiou da semana anterior", ct);
    }

    private async Task<IActionResult> Concluir(DateOnly dia, int? operador, ResultadoD1 r, string acao, CancellationToken ct)
    {
        TempData["ResultadoD1"] = JsonSerializer.Serialize(r);
        if (r.Servicos > 0)
            await log.LogAsync("Operação", "Matrículas D-1",
                $"{utilizador.UserName} {acao} matrículas de {dia:dd/MM/yyyy}: {r.Servicos} serviço(s), {r.Matriculas} matrícula(s) nova(s)" +
                (r.Avisos.Count > 0 ? $", {r.Avisos.Count} aviso(s)." : "."));
        return RedirectToAction(nameof(Index), new { data = dia.ToString("yyyy-MM-dd"), operador });
    }

    private static DateOnly? LerData(string? data) =>
        DateOnly.TryParseExact(data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is > 1 and < 9999 ? d : null;
}
