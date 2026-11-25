using System.Globalization;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AppTIC.Web.Controllers;

/// <summary>Simulação do terminal: só para o Admin (os operadores não a veem).</summary>
[Authorize(Roles = Roles.Admin)]
public class SimulacaoController(SimulacaoService simulacao, ITerminalConfigProvider terminal) : Controller
{
    /// <summary>A planta, os cais operacionais e a matriz de tempos vão na página (configurados em Cais do terminal).</summary>
    public IActionResult Index() => View(terminal.Atual);

    [HttpGet]
    public async Task<IActionResult> Dados(string? data, CancellationToken ct)
    {
        if (!DateOnly.TryParseExact(data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ||
            dia.Year < 2 || dia.Year > 9998)
            return BadRequest("Indique uma data válida no formato AAAA-MM-DD.");

        Response.Headers.CacheControl = "no-store";
        return Json(await simulacao.DoDiaAsync(dia, ct));
    }
}
