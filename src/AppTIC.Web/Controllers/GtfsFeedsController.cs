using AppTIC.Web.Infrastructure;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.ViewModels;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTIC.Web.Controllers;

public class GtfsFeedsController(ApplicationDbContext db, GtfsFeedService gtfs, GtfsImportService importacao, PlanoOperacaoService planos,
    CruzamentoGtfsService cruzamento, IOptions<GtfsOptions> opcoes, ICurrentUser currentUser, IActivityLog log) : Controller
{
    public async Task<IActionResult> Index()
    {
        var isAdmin = currentUser.IsAdmin;
        var data = await db.GtfsFeeds.OrderByDescending(f => f.CriadoEm)
            .Select(f => new { f, Operador = f.Operador != null ? f.Operador.Abreviatura ?? f.Operador.Designacao : null, Dono = isAdmin ? f.Owner!.Email : null })
            .ToListAsync();
        var rows = data.Select(x => new GtfsFeedRow(x.f.Id, x.f.Nome, x.Operador, x.f.NomeFicheiroOriginal,
            Math.Round(x.f.TamanhoBytes / 1024d / 1024d, 2), x.f.Estado.ToString(),
            x.f.DataInicio.ToDateTime(), x.f.DataFim.ToDateTime(), x.f.NumRotas, x.f.NumViagens, x.f.NumViagensTic,
            x.f.CriadoEm.ToLocalTime(), x.Dono)).ToList();

        // Mapa geral: por operador, o feed mais recente com GTFS filtrado TIC.
        ViewBag.MapaFeeds = (await db.GtfsFeeds
                .Where(f => f.OperadorId != null && f.CaminhoFiltrado != null && f.Estado != GtfsFeedEstado.Invalido)
                .Select(f => new { f.Id, f.Nome, f.OperadorId, f.CriadoEm, Operador = f.Operador!.Abreviatura ?? f.Operador.Designacao,
                    f.Operador.Cor, CorGrupo = f.Operador.Grupo != null ? f.Operador.Grupo.Cor : null })
                .ToListAsync())
            .GroupBy(f => f.OperadorId).Select(g => g.MaxBy(f => f.CriadoEm)!)
            .OrderBy(f => f.Operador).Select(f => new { id = f.Id, nome = f.Nome, operador = f.Operador, cor = CoresOperador.De(f.OperadorId!.Value, f.Cor, f.CorGrupo) })
            .ToList<object>();
        return View(rows);
    }

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Upload(int? operadorId = null)
    {
        await LoadOperadores();
        return View(new GtfsUploadViewModel { OperadorId = operadorId });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin), RequestFormLimits(MultipartBodyLengthLimit = long.MaxValue), DisableRequestSizeLimit]
    public async Task<IActionResult> Upload(GtfsUploadViewModel model, CancellationToken ct)
    {
        if (model.OperadorId is not null && !await db.Operadores.AnyAsync(o => o.Id == model.OperadorId && o.OwnerId == currentUser.UserId, ct))
            ModelState.AddModelError(nameof(model.OperadorId), "Operador inválido.");
        if (!ModelState.IsValid)
        {
            await LoadOperadores();
            return View(model);
        }
        try
        {
            var feed = await gtfs.UploadAsync(model.Ficheiro!, model.Nome.Trim(), model.Descricao, currentUser.UserId!, model.OperadorId!.Value, ct);
            TempData[feed.Estado == GtfsFeedEstado.Invalido ? "Erro" : "Ok"] =
                $"Feed carregado. Estado: {feed.Estado.DisplayName()}. Consulte o registo para detalhes.";
            return RedirectToAction(nameof(Details), new { id = feed.Id });
        }
        catch (InvalidDataException ex)
        {
            await log.LogAsync(CategoriaRegisto.Gtfs, "Carregamento", $"Carregamento rejeitado ({model.Ficheiro?.FileName}): {ex.Message}", NivelRegisto.Erro);
            ModelState.AddModelError(nameof(model.Ficheiro), ex.Message);
            await LoadOperadores();
            return View(model);
        }
    }

    public async Task<IActionResult> Details(int id)
    {
        var feed = await db.GtfsFeeds.Include(f => f.Owner).Include(f => f.Operador!.Grupo).FirstOrDefaultAsync(f => f.Id == id);
        if (feed is null) return NotFound();
        ViewBag.Registos = await db.Registos.Where(r => r.GtfsFeedId == id).OrderByDescending(r => r.Id)
            .Select(r => new RegistoRow(r.Id, r.Data.ToLocalTime(), r.Nivel.ToString(), r.Categoria, r.Acao, r.Mensagem, r.GtfsFeedId, r.UserName, null))
            .ToListAsync();
        return View(feed);
    }

    public async Task<IActionResult> Download(int id)
    {
        var feed = await db.GtfsFeeds.FindAsync(id);
        if (feed is null) return NotFound();
        var path = gtfs.GetFullPath(feed);
        if (!System.IO.File.Exists(path)) return NotFound();
        await log.LogAsync(CategoriaRegisto.Gtfs, "Descarga", $"Feed \"{feed.Nome}\" descarregado.", gtfsFeedId: feed.Id, ownerId: feed.OwnerId);
        return PhysicalFile(path, "application/zip", feed.NomeFicheiroOriginal);
    }

    /// <summary>GTFS filtrado só com as viagens que passam no TIC.</summary>
    public async Task<IActionResult> DownloadTic(int id)
    {
        var feed = await db.GtfsFeeds.FindAsync(id);
        if (feed is null) return NotFound();
        var path = gtfs.GetFullPathFiltrado(feed);
        if (path is null || !System.IO.File.Exists(path)) return NotFound();
        await log.LogAsync(CategoriaRegisto.Gtfs, "Descarga", $"GTFS filtrado TIC do feed \"{feed.Nome}\" descarregado.", gtfsFeedId: feed.Id, ownerId: feed.OwnerId);
        return PhysicalFile(path, "application/zip", Path.GetFileNameWithoutExtension(feed.NomeFicheiroOriginal) + "_TIC.zip");
    }

    /// <summary>Paragens e traçados do feed (original ou filtrado TIC) em GeoJSON, para o mapa.</summary>
    public async Task<IActionResult> Mapa(int id, bool tic = false, CancellationToken ct = default)
    {
        var feed = await db.GtfsFeeds.Include(f => f.Operador).FirstOrDefaultAsync(f => f.Id == id, ct);
        if (feed is null) return NotFound();
        var path = tic ? gtfs.GetFullPathFiltrado(feed) : gtfs.GetFullPath(feed);
        if (path is null || !System.IO.File.Exists(path)) return NotFound();
        var paragensTic = gtfs.ParagensTic(feed.Operador);
        try
        {
            return Json(await Task.Run(() => GtfsMapa.GeoJson(path, paragensTic), ct));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or CsvHelper.CsvFormatException)
        {
            return Problem($"Não foi possível ler o feed: {ex.Message}");
        }
    }

    /// <summary>Horários de um plano de operação (o ano todo) ao lado das viagens do GTFS filtrado TIC, pelo código da circulação.</summary>
    public async Task<IActionResult> Cruzamento(int id, int? planoId, CancellationToken ct)
    {
        var feed = await db.GtfsFeeds.Include(f => f.Operador!.Grupo).FirstOrDefaultAsync(f => f.Id == id, ct);
        if (feed is null) return NotFound();
        if (CodigoCirculacao.Metodologia(feed.Operador) is not { } metodologia || feed.CaminhoFiltrado is null)
        {
            TempData["Erro"] = "Só se cruzam feeds da FlixBus e da Rede Expressos com GTFS filtrado TIC.";
            return RedirectToAction(nameof(Details), new { id });
        }
        var opcoesPlano = await cruzamento.PlanosAsync(metodologia, ct);
        // Por omissão, o plano deste ano; senão o mais recente.
        var plano = planoId is null ? opcoesPlano.FirstOrDefault(p => p.Ano == DateTime.Today.Year) ?? opcoesPlano.FirstOrDefault()
            : opcoesPlano.FirstOrDefault(p => p.Id == planoId);
        if (plano is null)
        {
            TempData["Erro"] = planoId is null ? "O operador deste feed não tem nenhum plano de operação em vigor para cruzar." : "O plano escolhido não está em vigor ou é de outro operador.";
            return RedirectToAction(nameof(Details), new { id });
        }
        ViewBag.Feed = feed;
        ViewBag.Planos = opcoesPlano;
        ViewBag.Plano = plano;
        ViewBag.Metodologia = metodologia;
        try
        {
            return View(await cruzamento.DoPlanoAsync(feed, metodologia, plano, ct));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or CsvHelper.CsvFormatException)
        {
            TempData["Erro"] = $"Não foi possível ler o GTFS filtrado TIC: {ex.Message}";
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    /// <param name="Escolhidos">null = todos os que têm hora igual; senão só estes, avaliados na página.</param>
    public record AplicarTripIdsRequest(int PlanoId, List<TripIdEscolhido>? Escolhidos);

    /// <summary>Grava o trip_id do GTFS nos horários do plano.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AplicarTripIds(int id, [FromBody] AplicarTripIdsRequest? req, CancellationToken ct)
    {
        if (req is null || req.Escolhidos is { Count: 0 }) return BadRequest("Escolha pelo menos um horário.");
        var feed = await db.GtfsFeeds.Include(f => f.Operador!.Grupo).FirstOrDefaultAsync(f => f.Id == id, ct);
        if (feed is null) return NotFound();
        if (CodigoCirculacao.Metodologia(feed.Operador) is not { } metodologia) return BadRequest("Só se cruzam feeds da FlixBus e da Rede Expressos.");
        if ((await cruzamento.PlanosAsync(metodologia, ct)).FirstOrDefault(p => p.Id == req.PlanoId) is not { } plano)
            return BadRequest("O plano já não está em vigor. Atualize a página.");
        TripIdsAplicados r;
        try { r = await cruzamento.AplicarAsync(feed, metodologia, plano, req.Escolhidos, ct); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or CsvHelper.CsvFormatException)
        {
            return BadRequest($"Não foi possível ler o GTFS filtrado TIC: {ex.Message}");
        }
        var texto = $"trip_id gravado em {r.Aplicados} horário(s) do plano {plano.Codigo}" + (r.Substituidos > 0 ? $", {r.Substituidos} dos quais tinham outro" : "")
            + (r.Ignorados > 0 ? $"; {r.Ignorados} não aplicado(s) porque entretanto mudaram" : "") + ".";
        await log.LogAsync(CategoriaRegisto.Gtfs, "Aplicar trip_id", $"{(req.Escolhidos is null ? "Hora igual" : "Escolhidos")}: {texto}", gtfsFeedId: feed.Id, ownerId: feed.OwnerId);
        TempData[r.Ignorados > 0 ? "Erro" : "Ok"] = texto;
        return Json(r);
    }

    // ---- Importação de paragens, circulações e calendário ----

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Importar(int id, DateOnly? inicio, DateOnly? fim, int? importacaoId,
        ModoPlano? modo, CancellationToken ct)
    {
        if (!opcoes.Value.ImportarCirculacoes) return ImportacaoDesativada(id);
        var feed = await db.GtfsFeeds.Include(f => f.Operador).FirstOrDefaultAsync(f => f.Id == id, ct);
        if (feed is null) return NotFound();
        if (feed.CaminhoFiltrado is null || feed.OperadorId is null)
        {
            TempData["Erro"] = "O feed tem de ter operador e GTFS filtrado TIC para importar.";
            return RedirectToAction(nameof(Details), new { id });
        }
        // Reimportação de um lote: por omissão, o mesmo intervalo e as mesmas rotas.
        var lote = importacaoId is null ? null
            : await db.Importacoes.Include(x => x.PlanoOperacao)
                .FirstOrDefaultAsync(x => x.Id == importacaoId && x.Origem == ImportacaoOrigem.Gtfs && x.GtfsFeedId == id, ct);
        if (importacaoId is not null && lote is null)
        {
            TempData["Erro"] = $"A importação #{importacaoId} não existe ou não é deste feed.";
            return RedirectToAction(nameof(Details), new { id });
        }
        if (lote?.PlanoOperacao is { Estado: not EstadoPlano.EmVigor } p)
        {
            TempData["Erro"] = $"A importação #{lote.Id} pertence ao plano {p.Codigo}, que não está em vigor. Faça uma importação nova.";
            return RedirectToAction(nameof(Importar), new { id });
        }
        var dados = await importacao.LerAsync(feed, ct);
        var intervalo = dados.Intervalo();
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var (i, f) = (inicio ?? lote?.DataInicio ?? feed.DataInicio ?? intervalo?.Inicio ?? hoje,
                      fim ?? lote?.DataFim ?? feed.DataFim ?? intervalo?.Fim ?? hoje);
        if (f < i) f = i;
        if (f.DayNumber - i.DayNumber > MaxDiasImportacao) f = i.AddDays(MaxDiasImportacao);
        // Os dias determinam os planos (um por ano), do operador do feed ou do seu grupo. Um lote que já tem plano fica nele.
        if (lote?.PlanoOperacao is { } doLote)
        {
            (i, f) = PlanoOperacaoService.LimitarAoAno(doLote.Ano, i, f);
            if (f < i) (i, f) = PlanoOperacaoService.LimitarAoAno(doLote.Ano, null, null);
        }
        var titular = PlanoOperacao.Titular(feed.Operador!);
        var anos = GtfsImportService.Anos(dados, dados.Viagens, i, f);
        var destino = await planos.EscolhaAsync(modo, lote?.PlanoOperacao, false, anos, anos.Select(a => (titular, a)).ToList(), false, ct);
        ViewBag.Feed = feed;
        ViewBag.Intervalo = intervalo;
        ViewBag.Importacao = lote;
        ViewBag.Destino = destino;
        ViewBag.Importacoes = await db.Importacoes.Where(x => x.GtfsFeedId == id).OrderByDescending(x => x.Id)
            .Select(x => new ImportacaoResumo(x.Id, x.AplicadaEm, x.DataInicio, x.DataFim, x.Circulacoes.Count)).ToListAsync(ct);
        return View(await importacao.PreverAsync(feed, dados, i, f, 
            (await planos.PlanosExistentesAsync(destino.Modo, destino.Anos, [titular], ct)).Keys, ct));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Importar(int id, DateOnly inicio, DateOnly fim, string[] rotas, int? importacaoId,
        ModoPlano modo, CancellationToken ct)
    {
        if (!opcoes.Value.ImportarCirculacoes) return ImportacaoDesativada(id);
        var feed = await db.GtfsFeeds.Include(f => f.Operador).FirstOrDefaultAsync(f => f.Id == id, ct);
        if (feed is null) return NotFound();
        if (fim < inicio || fim.DayNumber - inicio.DayNumber > MaxDiasImportacao || rotas.Length == 0)
        {
            TempData["Erro"] = "Escolha pelo menos uma rota e um intervalo válido (até 2 anos).";
            return RedirectToAction(nameof(Importar), new { id, inicio = inicio.ToString("yyyy-MM-dd"), fim = fim.ToString("yyyy-MM-dd"), importacaoId, modo });
        }
        try
        {
            var dados = await importacao.LerAsync(feed, ct);
            var r = await importacao.ImportarAsync(feed, dados, rotas.ToHashSet(StringComparer.Ordinal), inicio, fim,
                modo, importacaoId, ct);
            TempData[r.Ignoradas > 0 ? "Erro" : "Ok"] =
                $"Importação {string.Join(", ", r.Lotes.Select(l => $"#{l.Id} (plano {l.Plano})"))} concluída: {r.ParagensNovas} paragens novas, {r.ParagensAtualizadas} atualizadas; {r.CirculacoesNovas} circulações novas, "
                + $"{r.CirculacoesAtualizadas} atualizadas" + (r.Ignoradas > 0 ? $", {r.Ignoradas} ignoradas por conflito" : "") + $"; {r.Dias} dias de calendário.";
            return RedirectToAction("Details", "Importacoes", new { id = r.ImportacaoId });
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or CsvHelper.CsvFormatException or DbUpdateException)
        {
            await log.LogAsync(CategoriaRegisto.Gtfs, "Importação", $"Erro na importação: {ex.GetBaseException().Message}", NivelRegisto.Erro, feed.Id, feed.OwnerId);
            TempData["Erro"] = $"Erro na importação: {ex.GetBaseException().Message}";
            return RedirectToAction(nameof(Details), new { id });
        }
    }

    private IActionResult ImportacaoDesativada(int id)
    {
        TempData["Erro"] = "A importação de circulações a partir do GTFS está desativada: o GTFS só serve para cruzar com as circulações e o tempo real.";
        return RedirectToAction(nameof(Details), new { id });
    }

    private const int MaxDiasImportacao = 730;

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Revalidar(int id, CancellationToken ct)
    {
        var feed = await db.GtfsFeeds.FindAsync([id], ct);
        if (feed is null) return NotFound();
        await gtfs.ValidateAsync(feed, ct);
        await gtfs.FiltrarTicAsync(feed, ct);
        await gtfs.CarregarBdAsync(feed, ct);
        TempData["Ok"] = $"Validação concluída: {feed.Estado.DisplayName()}.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var feed = await db.GtfsFeeds.FindAsync([id], ct);
        if (feed is null) return NotFound();
        await gtfs.DeleteAsync(feed, ct);
        TempData["Ok"] = "Feed eliminado.";
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadOperadores() =>
        ViewBag.Operadores = await db.Operadores.Where(o => o.OwnerId == currentUser.UserId).OrderBy(o => o.Designacao)
            .Select(o => new LookupItem(o.Id.ToString(), o.Nif + " – " + (o.Abreviatura ?? o.Designacao))).ToListAsync();
}
