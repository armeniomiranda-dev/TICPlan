using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.Terminal;
using AppTIC.Web.Models.ViewModels;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

public class CirculacoesController(ApplicationDbContext db, ICurrentUser currentUser, IActivityLog log, GtfsFeedService gtfs, PlanoOperacaoService planos,
    NumeracaoService numeracao, GeracaoPlanoService geracao, CalendarioService calendarios) : Controller
{
    public async Task<IActionResult> Index(int? operadorId = null, int? importacaoId = null, int? planoId = null, int? anoPlano = null,
        ProblemaCirculacao? problema = null)
    {
        ViewBag.AnoPlano = anoPlano;
        var query = db.Circulacoes.AsQueryable();
        if (operadorId is not null) query = query.Where(c => c.OperadorId == operadorId);
        if (importacaoId is not null) query = query.Where(c => c.ImportacaoId == importacaoId);
        if (planoId is not null)
        {
            query = query.Where(c => c.PlanoOperacaoId == planoId);
            ViewBag.Plano = await db.PlanosOperacao.FindAsync(planoId);
        }
        // Plano geral do ano: as circulações dos planos em vigor desse ano (os outros já estão escondidos pelo filtro global).
        if (anoPlano is not null) query = query.Where(c => c.PlanoOperacaoId != null && c.PlanoOperacao!.Ano == anoPlano);
        if (problema is { } p && Enum.IsDefined(p))
        {
            query = query.Where(ProblemasCirculacao.Filtro(p, DateOnly.FromDateTime(DateTime.Today)));
            ViewBag.Problema = p;
        }
        ViewBag.ImportacaoId = importacaoId;

        var isAdmin = currentUser.IsAdmin;
        var data = await query
            .OrderBy(c => c.Partida ?? c.Chegada)
            .Select(c => new
            {
                c.Id, c.ViagemId, Operador = c.Operador!.Abreviatura ?? c.Operador.Designacao, c.LinhaId, c.DesignacaoLinha,
                c.Ambito, Origem = c.Origem!.Nome, Destino = c.Destino!.Nome, c.Chegada, c.Partida,
                NumDias = c.Dias.Count, Primeiro = c.Dias.Min(d => (DateOnly?)d.Data), Ultimo = c.Dias.Max(d => (DateOnly?)d.Data),
                c.AutorizacaoValidade, c.TripIds, Dono = isAdmin ? c.Owner!.Email : null, c.ImportacaoId
            })
            .ToListAsync();
        var rows = data.Select(c => new CirculacaoRow(c.Id, c.ViagemId, c.Operador, c.LinhaId, c.DesignacaoLinha,
            c.Ambito?.DisplayName(), c.Origem, c.Destino, c.Chegada?.ToString("HH:mm"), c.Partida?.ToString("HH:mm"),
            c.NumDias, c.Primeiro.ToDateTime(), c.Ultimo.ToDateTime(), c.AutorizacaoValidade.ToDateTime(), c.Dono, c.ImportacaoId, string.Join(", ", c.TripIds))).ToList();
        return View(rows);
    }

    /// <summary>
    /// Desdobramentos no TIC: circulações do mesmo operador que começam no terminal pouco depois de outra lá terminar,
    /// ficando o autocarro dentro do terminal entre as duas.
    /// </summary>
    public async Task<IActionResult> Rotacoes([FromServices] RotacoesTerminal rotacoes, DateOnly? de = null, DateOnly? ate = null,
        int janela = 20, int? operadorId = null)
    {
        var inicio = de ?? DateOnly.FromDateTime(DateTime.Today);
        var fim = ate ?? inicio.AddDays(30);
        if (fim < inicio) (inicio, fim) = (fim, inicio);
        if (fim.DayNumber - inicio.DayNumber > 366) fim = inicio.AddDays(366);
        janela = Math.Clamp(janela, 5, 720);
        ViewBag.OperadorId = operadorId;
        ViewBag.Operadores = await db.Operadores.OrderBy(o => o.Abreviatura ?? o.Designacao)
            .Select(o => new LookupItem(o.Id.ToString(), o.Abreviatura ?? o.Designacao)).ToListAsync();
        return View(await rotacoes.AnalisarAsync(inicio, fim, janela, operadorId, HttpContext.RequestAborted));
    }

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Create()
    {
        var model = new Circulacao();
        await LoadLookups(currentUser.UserId!);
        return View("Form", model);
    }

    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await db.Circulacoes.FindAsync(id);
        if (c is null) return NotFound();
        await LoadLookups(c.OwnerId);
        return View("Form", c);
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Save(Circulacao model, string? tripId = null)
    {
        ModelState.Remove(nameof(Circulacao.TripIds));
        if (tripId?.Trim().Length > 100) ModelState.AddModelError(nameof(Circulacao.TripIds), "O trip_id tem no máximo 100 caracteres.");
        ModelState.Remove(nameof(Circulacao.OwnerId));
        var entity = model.Id == 0 ? new Circulacao() : await db.Circulacoes.FindAsync(model.Id);
        if (entity is null) return NotFound();
        var ownerId = model.Id == 0 ? currentUser.UserId! : entity.OwnerId;

        // As referências têm de pertencer ao mesmo login que a circulação.
        if (!await db.Operadores.AnyAsync(o => o.Id == model.OperadorId && o.OwnerId == ownerId))
            ModelState.AddModelError(nameof(Circulacao.OperadorId), "Escolha um operador.");
        foreach (var (field, paragemId) in new[] { (nameof(Circulacao.OrigemId), model.OrigemId), (nameof(Circulacao.DestinoId), model.DestinoId) })
            if (paragemId is not null && !await db.Paragens.AnyAsync(p => p.Id == paragemId && p.OwnerId == ownerId))
                ModelState.AddModelError(field, "Paragem inválida.");
        // Plano de operação: uma circulação nova fica sem plano até se marcarem dias no calendário (o ano dos dias é que
        // determina o plano); ao mudar de operador, passa para o plano do novo operador no mesmo ano.
        var plano = entity.PlanoOperacaoId;
        int? anoOutroOperador = null;
        if (model.Id != 0 && model.OperadorId != entity.OperadorId && plano is { } atual
            && await db.PlanosOperacao.FindAsync(atual) is { } planoAtual && ModelState.IsValid)
        {
            anoOutroOperador = planoAtual.Ano;
            plano = (await planos.EmVigorDoTitularAsync(planoAtual.Ano, await planos.TitularAsync(model.OperadorId)))?.Id;
        }
        var viagemId = model.ViagemId?.Trim();
        if (model.Id == 0 && await db.Circulacoes.AnyAsync(c => c.OwnerId == ownerId && c.ViagemId == viagemId))
            ModelState.AddModelError(nameof(Circulacao.ViagemId), "Já existe uma circulação com este ID de viagem. Para outro ano, marque os dias no calendário dessa circulação.");
        else if (model.Id != 0 && (plano is not null || anoOutroOperador is null)
            && await db.Circulacoes.AnyAsync(c => c.Id != model.Id && c.OwnerId == ownerId && c.ViagemId == viagemId && c.PlanoOperacaoId == plano))
            ModelState.AddModelError(nameof(Circulacao.ViagemId), "Já existe uma circulação com este ID de viagem.");
        if (model.Id == 0 && model.Chegada is null && model.Partida is null)
            ModelState.AddModelError(nameof(Circulacao.Partida), "Indique a chegada e/ou a partida do TIC.");

        if (!ModelState.IsValid)
        {
            // ID TIC e declaração não vêm do formulário (só leitura).
            model.TripIds = string.IsNullOrWhiteSpace(tripId) ? entity.TripIds : [tripId.Trim()];
            (model.IdTic, model.IdDcp, model.DeclaracaoId) = (entity.IdTic, entity.IdDcp, entity.DeclaracaoId);
            if (model.Id != 0) (model.Chegada, model.Partida) = (entity.Chegada, entity.Partida);
            await LoadLookups(ownerId);
            return View("Form", model);
        }

        if (anoOutroOperador is { } anoPlano)
            plano = (await planos.GarantirAsync(anoPlano, model.OperadorId, $"mudança de operador da circulação {entity.ViagemId}")).Id;
        entity.OperadorId = model.OperadorId;
        entity.PlanoOperacaoId = plano;
        entity.LinhaId = model.LinhaId;
        entity.DesignacaoLinha = model.DesignacaoLinha;
        entity.Ambito = model.Ambito;
        entity.Categoria = model.Categoria;
        entity.Autorizacao = model.Autorizacao;
        entity.AutorizacaoValidade = model.AutorizacaoValidade;
        entity.DeclaracaoCapacidade = model.DeclaracaoCapacidade;
        entity.ViagemId = viagemId!;
        var operador = await db.Operadores.FirstAsync(o => o.Id == model.OperadorId);
        // O ID TIC não é editável: numa nova circulação é o seguinte da numeração do operador (ou do grupo).
        if (model.Id == 0) entity.IdTic = await numeracao.ProximoIdTicAsync(operador);
        entity.OrigemId = model.OrigemId;
        entity.DestinoId = model.DestinoId;
        // As horas e o trip_id são do horário: aqui só se define o primeiro; depois mudam-se no detalhe da circulação.
        if (model.Id == 0)
        {
            HorarioRegras.Obter(entity, model.Chegada, model.Partida, string.IsNullOrWhiteSpace(tripId) ? null : tripId.Trim(), [], OrigemHorario.Manual);
            (entity.Chegada, entity.Partida, entity.TripIds) = (model.Chegada, model.Partida, entity.Horarios.Select(h => h.TripId).OfType<string>().ToList());
        }
        entity.TempoEmbarqueMinutos = model.TempoEmbarqueMinutos;
        entity.Comentarios = model.Comentarios;
        if (model.Id == 0)
        {
            db.Circulacoes.Add(entity);
            // Cada nova circulação dá origem a uma nova declaração (número seguinte no ano, versão 00).
            await numeracao.AtribuirNovaDeclaracaoAsync(entity, operador, $"Nova circulação {entity.ViagemId}.");
        }
        await db.SaveChangesAsync();

        await log.LogAsync(CategoriaRegisto.Dados, model.Id == 0 ? "Criar circulação" : "Editar circulação",
            $"Circulação {entity.ViagemId} (ID TIC {entity.IdTic ?? "–"}, DCP {entity.IdDcp ?? "–"}).", ownerId: entity.OwnerId);
        TempData["Ok"] = "Circulação guardada.";
        return model.Id == 0 ? RedirectToAction(nameof(Details), new { id = entity.Id }) : RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await db.Circulacoes.FindAsync(id);
        if (c is null) return NotFound();
        db.Circulacoes.Remove(c);
        await db.SaveChangesAsync();
        await log.LogAsync(CategoriaRegisto.Dados, "Eliminar circulação", $"Circulação {c.ViagemId}.", NivelRegisto.Aviso, ownerId: c.OwnerId);
        TempData["Ok"] = "Circulação eliminada.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Detalhe com os horários (horas no TIC e percurso) e o calendário (dias em que se realiza, e com que horário).</summary>
    public async Task<IActionResult> Details(int id)
    {
        var c = await db.Circulacoes
            .Include(x => x.Operador).Include(x => x.Origem).Include(x => x.Destino)
            .Include(x => x.Horarios).ThenInclude(h => h.Percurso).ThenInclude(p => p.Paragem).AsSplitQuery()
            .Include(x => x.GtfsFeed).Include(x => x.Declaracao).Include(x => x.PlanoOperacao)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        var tic = gtfs.ParagensTic(c.Operador).ToHashSet(StringComparer.Ordinal);
        ViewBag.Paragens = await ParagensLookup(c.OwnerId);
        ViewBag.ParagensTic = await db.Paragens.Where(p => p.OwnerId == c.OwnerId && tic.Contains(p.Codigo))
            .OrderBy(p => p.Codigo).Select(p => new LookupItem(p.Id.ToString(), p.Codigo + " – " + p.Nome)).ToListAsync();
        var podeCalendario = currentUser.IsAdmin;
        ViewBag.PodeCalendario = podeCalendario;
        ViewBag.Horarios = await HorariosAsync(c, tic, podeCalendario);
        ViewBag.Calendarios = podeCalendario ? await CalendariosAsync(c) : new List<CalendarioResumo>();
        ViewBag.PrimeiroDia = await db.CirculacaoDias.Where(d => d.CirculacaoId == id).MinAsync(d => (DateOnly?)d.Data);
        ViewBag.UltimoDia = await db.CirculacaoDias.Where(d => d.CirculacaoId == id).MaxAsync(d => (DateOnly?)d.Data);
        // O mesmo serviço nos planos de outros anos: o calendário mostra-os todos.
        ViewBag.OutrosAnos = await geracao.MesmoServico(c).Where(x => x.Id != id).Include(x => x.PlanoOperacao)
            .OrderBy(x => x.PlanoOperacao!.Ano).ToListAsync();
        ViewBag.Pedidos = await db.PedidosAlteracao.Where(p => p.CirculacaoId == id).OrderByDescending(p => p.CriadoEm)
            .Include(p => p.PedidoPor).ToListAsync();
        return View(c);
    }

    /// <summary>Calendários do serviço, nos planos de todos os anos.</summary>
    private async Task<List<CalendarioResumo>> CalendariosAsync(Circulacao c)
    {
        var servico = await geracao.MesmoServico(c).Select(x => x.Id).ToListAsync();
        var lista = await db.Calendarios.AsNoTracking().AsSplitQuery().Where(x => x.Horarios.Any(h => servico.Contains(h.Horario!.CirculacaoId)))
            .Include(x => x.Feriados).ThenInclude(f => f.FeriadoTipo).Include(x => x.Horarios).ThenInclude(h => h.Horario)
            .OrderBy(x => x.DataInicio).ThenBy(x => x.Descricao).ToListAsync();
        var resumo = new List<CalendarioResumo>();
        foreach (var x in lista)
        {
            string Feriados(bool municipais)
            {
                var f = x.Feriados.Where(y => y.FeriadoTipo!.Tipo == TipoFeriado.Municipal == municipais).ToList();
                return f.Count == 0 ? "dia normal" : f.All(y => y.Circula) ? "circula" : f.All(y => !y.Circula) ? "não circula" : "alguns";
            }
            resumo.Add(new CalendarioResumo(x.Id, x.Descricao, $"{x.DataInicio:dd/MM/yyyy} a {x.DataFim:dd/MM/yyyy}", CalendarioRegras.DescreverSemana(x.DiasSemana),
                CalendarioRegras.DescreverRecorrencia(x), $"nacionais: {Feriados(false)}; municipais: {Feriados(true)}",
                string.Join(", ", x.Horarios.Where(h => servico.Contains(h.Horario!.CirculacaoId)).Select(h => h.Horario!.Codigo).Distinct().Order()),
                x.Horarios.Select(h => h.Horario!.CirculacaoId).Where(h => !servico.Contains(h)).Distinct().Count()));
        }
        return resumo;
    }

    // ---- Horários (horas no TIC e percurso) ----

    private static readonly string[] CoresHorario = ["#198754", "#0d6efd", "#fd7e14", "#6f42c1", "#d63384", "#0f8a9d", "#997404", "#6c757d"];

    /// <summary>Cor do horário no calendário da circulação, pelo número do código (H1, H2, …).</summary>
    private static string CorHorario(string codigo) =>
        CoresHorario[(Math.Max(1, int.TryParse(codigo.AsSpan(Math.Min(1, codigo.Length)), out var n) ? n : 1) - 1) % CoresHorario.Length];

    private async Task<List<HorarioItem>> HorariosAsync(Circulacao c, HashSet<string> tic, bool podeCalendario)
    {
        static string? Data(DateOnly? d) => d?.ToString("dd/MM/yyyy");
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var usos = await db.CirculacaoDias.Where(d => d.CirculacaoId == c.Id).GroupBy(d => d.HorarioId)
            .Select(g => new
            {
                g.Key, N = g.Count(), Primeiro = (DateOnly?)g.Min(d => d.Data), Ultimo = (DateOnly?)g.Max(d => d.Data),
                Proximo = g.Where(d => d.Data >= hoje).Min(d => (DateOnly?)d.Data)
            }).ToDictionaryAsync(g => g.Key);
        var ids = c.Horarios.Select(h => h.Id).ToList();
        var ligacoes = podeCalendario
            ? (await db.CalendarioHorarios.AsNoTracking().Include(l => l.Calendario).Where(l => ids.Contains(l.HorarioId)).ToListAsync()).ToLookup(l => l.HorarioId)
            : Array.Empty<CalendarioHorario>().ToLookup(l => l.HorarioId);
        var vigor = HorarioRegras.EmVigor(c.Horarios, h => usos.GetValueOrDefault(h.Id)?.Proximo, h => usos.GetValueOrDefault(h.Id)?.Ultimo, h => h.Id);
        return c.Horarios.OrderBy(h => h.Id).Select(h =>
        {
            var uso = usos.GetValueOrDefault(h.Id);
            var percurso = h.Percurso.OrderBy(p => p.Sequencia).Select(p => new HorarioParagem(p.ParagemId, $"{p.Paragem!.Codigo} – {p.Paragem.Nome}", tic.Contains(p.Paragem.Codigo))).ToList();
            // Só se mostra o percurso a partir da paragem do TIC (inclusive); as anteriores saem ao guardar.
            var ocultas = Math.Max(0, percurso.FindIndex(p => p.Tic));
            return new HorarioItem(h.Id, h.Codigo, h.Designacao, h.Chegada?.ToString("HH:mm"), h.Partida?.ToString("HH:mm"), h.TripId, h.Origem.DisplayName(),
                CorHorario(h.Codigo), h == vigor, uso?.N ?? 0, Data(uso?.Primeiro), Data(uso?.Ultimo), percurso.Skip(ocultas).ToList(), ocultas,
                ligacoes[h.Id].OrderBy(l => l.De ?? l.Calendario!.DataInicio)
                    .Select(l => new HorarioCalendario(l.CalendarioId, l.Calendario!.Descricao, $"{Data(l.De ?? l.Calendario.DataInicio)} a {Data(l.Ate ?? l.Calendario.DataFim)}")).ToList(),
                HorarioRegras.DescreverVigencia(h.VigenciaInicio, h.VigenciaFim), h.VigenciaInicio?.ToString("yyyy-MM-dd"), h.VigenciaFim?.ToString("yyyy-MM-dd"), h.Calculada.ToString());
        }).ToList();
    }

    public record HorarioRequest(int HorarioId, string? Designacao, TimeOnly? Chegada, TimeOnly? Partida, string? TripId, List<int>? Percurso,
        DateOnly? VigenciaInicio = null, DateOnly? VigenciaFim = null);

    /// <summary>
    /// Cria (HorarioId = 0) ou altera um horário. A alteração vale para todos os dias que o usam nesta circulação; ao mudar a
    /// vigência, os dias são retirados ou repostos.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> GuardarHorario(int id, [FromBody] HorarioRequest? req)
    {
        if (req is null) return BadRequest("Pedido inválido: verifique as horas e as datas indicadas.");
        var c = await db.Circulacoes.Include(x => x.Operador).Include(x => x.Horarios).ThenInclude(x => x.Percurso).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        var h = req.HorarioId == 0 ? null : c.Horarios.FirstOrDefault(x => x.Id == req.HorarioId);
        if (req.HorarioId != 0 && h is null) return BadRequest("O horário já não existe. Atualize a página.");
        // Num horário novo, vale o que já se sabe da circulação (inicia ou termina no TIC), se for igual em todos os horários.
        var modelo = h ?? (c.Horarios.Select(x => x.Calculada).Distinct().Count() == 1 ? c.Horarios.OrderBy(x => x.Chegada == c.Chegada && x.Partida == c.Partida ? 0 : 1).First() : null);
        var (chegada, partida) = (Minuto(req.Chegada), Minuto(req.Partida));
        var calculada = HoraCalculada.Nenhuma;
        if (modelo is not null) (chegada, partida, calculada) = HorarioRegras.Ajustar(modelo, chegada, partida);
        if (chegada is null && partida is null) return BadRequest("Indique a chegada e/ou a partida do TIC.");
        var tripId = string.IsNullOrWhiteSpace(req.TripId) ? null : req.TripId.Trim();
        if (tripId?.Length > 100) return BadRequest("O trip_id tem no máximo 100 caracteres.");
        var designacao = string.IsNullOrWhiteSpace(req.Designacao) ? null : req.Designacao.Trim();
        if (designacao?.Length > 100) return BadRequest("A designação tem no máximo 100 caracteres.");

        // O percurso tem de começar na paragem do TIC.
        var percurso = req.Percurso ?? [];
        var ids = percurso.Distinct().ToList();
        var codigos = await db.Paragens.Where(p => p.OwnerId == c.OwnerId && ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Codigo);
        if (ids.Any(p => !codigos.ContainsKey(p))) return BadRequest("Paragem inválida no percurso.");
        var tic = gtfs.ParagensTic(c.Operador);
        if (percurso.Count > 0 && tic.Count > 0 && !tic.Contains(codigos[percurso[0]]))
            return BadRequest($"O percurso tem de começar na paragem do TIC ({string.Join(", ", tic)}).");
        if (c.Horarios.FirstOrDefault(x => x != h && HorarioRegras.Igual(x, chegada, partida, tripId, percurso)) is { } igual)
            return BadRequest($"Já existe um horário igual nesta circulação: {HorarioRegras.Descrever(igual)}.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var novo = h is null;
        var dias = (Retirados: 0, Acrescentados: 0);
        try
        {
            CalendarioService.ValidarVigencia(req.VigenciaInicio, req.VigenciaFim);
            if (h is not null && (h.VigenciaInicio != req.VigenciaInicio || h.VigenciaFim != req.VigenciaFim))
                dias = await calendarios.DefinirVigenciaAsync(c, h, req.VigenciaInicio, req.VigenciaFim);
        }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
        var horasMudaram = novo || h!.Chegada != chegada || h.Partida != partida;
        if (h is null) c.Horarios.Add(h = new Horario { Codigo = HorarioRegras.ProximoCodigo(c.Horarios), Origem = OrigemHorario.Manual, Percurso = HorarioRegras.Percurso(percurso) });
        else if (!HorarioRegras.Igual(h, chegada, partida, tripId, percurso))
        {
            // Editado à mão: as importações deixam de o substituir.
            h.Origem = OrigemHorario.Manual;
            if (!HorarioRegras.Paragens(h).SequenceEqual(percurso))
            {
                db.Percursos.RemoveRange(h.Percurso);
                await db.SaveChangesAsync();
                h.Percurso = HorarioRegras.Percurso(percurso);
            }
        }
        (h.Designacao, h.Chegada, h.Partida, h.Calculada, h.TripId) = (designacao, chegada, partida, calculada, tripId);
        (h.VigenciaInicio, h.VigenciaFim) = (req.VigenciaInicio, req.VigenciaFim);
        await db.SaveChangesAsync();
        await geracao.AtualizarVigenteAsync([c.Id]);
        var d = horasMudaram ? await numeracao.NovaVersaoAsync(c, $"Horário de {c.ViagemId}: {HorarioRegras.Descrever(h)}.") : null;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await log.LogAsync(CategoriaRegisto.Dados, novo ? "Criar horário" : "Editar horário",
            $"Circulação {c.ViagemId}: {HorarioRegras.Descrever(h)}, vigência {HorarioRegras.DescreverVigencia(h.VigenciaInicio, h.VigenciaFim)}, {percurso.Count} paragem(ns)" + (tripId is null ? "." : $", trip_id {tripId}."), ownerId: c.OwnerId);
        TempData["Ok"] = $"Horário {HorarioRegras.Descrever(h)} guardado"
            + (dias.Retirados > 0 ? $"; {dias.Retirados} dia(s) retirado(s) por ficarem fora da vigência" : "")
            + (dias.Acrescentados > 0 ? $"; {dias.Acrescentados} dia(s) acrescentado(s) pelo calendário" : "") + (d is null ? "." : $"; declaração {d.Codigo}.");
        return Json(new { h.Id });
    }

    public record MudarHorasRequest(DateOnly Inicio, DateOnly Fim, TimeOnly? Chegada, TimeOnly? Partida, string? TripId = null);

    /// <summary>Muda as horas no TIC só num período: os dias desse período passam para outro horário.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> MudarHoras(int id, [FromBody] MudarHorasRequest? req)
    {
        if (req is null) return BadRequest("Pedido inválido: verifique as datas e as horas indicadas.");
        var c = await db.Circulacoes.FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        if (req.Fim < req.Inicio || req.Fim.DayNumber - req.Inicio.DayNumber > 3660)
            return BadRequest("Período inválido (a data de fim tem de ser igual ou posterior à de início; máximo 10 anos).");
        if (req.Chegada is null && req.Partida is null)
            return BadRequest("Indique a chegada e/ou a partida do TIC.");
        if (req.TripId?.Trim().Length > 100) return BadRequest("O trip_id tem no máximo 100 caracteres.");

        await using var tx = await db.Database.BeginTransactionAsync();
        int dias;
        try { dias = await geracao.DefinirHorarioAsync(c, req.Inicio, req.Fim, Minuto(req.Chegada), Minuto(req.Partida), req.TripId); }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
        var d = await numeracao.NovaVersaoAsync(c, $"Horário de {c.ViagemId} de {req.Inicio:dd/MM/yyyy} a {req.Fim:dd/MM/yyyy}.");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await log.LogAsync(CategoriaRegisto.Dados, "Horário TIC",
            $"Circulação {c.ViagemId}: de {req.Inicio:dd/MM/yyyy} a {req.Fim:dd/MM/yyyy} ({dias} dia(s)) chegada {req.Chegada:HH\\:mm} / partida {req.Partida:HH\\:mm}"
            + (string.IsNullOrWhiteSpace(req.TripId) ? "." : $", trip_id {req.TripId.Trim()}."),
            ownerId: c.OwnerId);
        TempData["Ok"] = $"Horas alteradas em {dias} dia(s)" + (d is null ? "." : $"; declaração {d.Codigo}.");
        return Json(new { dias });
    }

    /// <summary>Elimina um horário sem dias nem calendários.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> RemoverHorario(int id, int horarioId)
    {
        var c = await db.Circulacoes.Include(x => x.Horarios).FirstOrDefaultAsync(x => x.Id == id);
        var h = c?.Horarios.FirstOrDefault(x => x.Id == horarioId);
        if (c is null || h is null) return NotFound();
        if (c.Horarios.Count == 1) TempData["Erro"] = "Uma circulação tem de ter pelo menos um horário.";
        else if (await db.CirculacaoDias.AnyAsync(x => x.HorarioId == horarioId) || await db.CalendarioHorarios.AnyAsync(x => x.HorarioId == horarioId))
            TempData["Erro"] = $"O horário {h.Codigo} tem dias marcados ou está num calendário: passe primeiro os dias para outro horário.";
        else
        {
            db.Horarios.Remove(h);
            await db.SaveChangesAsync();
            await geracao.AtualizarVigenteAsync([c.Id]);
            await numeracao.NovaVersaoAsync(c, $"Horário de {c.ViagemId}: removido {HorarioRegras.Descrever(h)}.");
            await db.SaveChangesAsync();
            await log.LogAsync(CategoriaRegisto.Dados, "Eliminar horário", $"Circulação {c.ViagemId}: {HorarioRegras.Descrever(h)}.", NivelRegisto.Aviso, ownerId: c.OwnerId);
            TempData["Ok"] = $"Horário {h.Codigo} eliminado.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---- Declaração (DCP) e ID TIC ----

    /// <summary>Atribui o ID TIC seguinte da numeração do operador (ou grupo) a uma circulação sem ID TIC.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> AtribuirIdTic(int id)
    {
        var c = await db.Circulacoes.Include(x => x.Operador).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        if (c.IdTic is null)
        {
            c.IdTic = await numeracao.ProximoIdTicAsync(c.Operador!);
            if (c.IdTic is null)
            {
                TempData["Erro"] = "O operador (e o seu grupo) não tem prefixo de ID TIC: defina-o na ficha do operador.";
                return RedirectToAction(nameof(Details), new { id });
            }
            await db.SaveChangesAsync();
            await log.LogAsync(CategoriaRegisto.Dados, "ID TIC", $"Circulação {c.ViagemId}: ID TIC {c.IdTic}.", ownerId: c.OwnerId);
            TempData["Ok"] = $"ID TIC {c.IdTic} atribuído.";
        }
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---- Calendário ----

    /// <summary>Eventos "Circula" (FullCalendar) dos dias em que a circulação se realiza, em todos os planos (anos) do serviço.</summary>
    [HttpGet]
    public async Task<IActionResult> Dias(int id, DateTime start, DateTime end)
    {
        var c = await db.Circulacoes.FindAsync(id);
        if (c is null) return NotFound();
        var ids = await geracao.MesmoServico(c).Select(x => x.Id).ToListAsync();
        var (from, to) = (DateOnly.FromDateTime(start), DateOnly.FromDateTime(end));
        var dias = await db.CirculacaoDias
            .Where(d => ids.Contains(d.CirculacaoId) && d.Data >= from && d.Data < to)
            .Select(d => new { d.Data, d.Horario!.Codigo, d.Horario.Chegada, d.Horario.Partida }).ToListAsync();
        var feriados = (await db.Feriados.AsNoTracking().Include(f => f.FeriadoTipo).Where(f => f.Data >= from && f.Data < to).OrderBy(f => f.FeriadoTipoId).ToListAsync())
            .ToLookup(f => f.Data, f => f.FeriadoTipo?.Municipio is { } m ? $"{f.Descricao} ({m})" : f.Descricao);
        return Json(dias.OrderBy(d => d.Data).Select(d => new
        {
            start = d.Data.ToString("yyyy-MM-dd"), allDay = true, color = CorHorario(d.Codigo), title = "Circula",
            extendedProps = new
            {
                horario = $"{d.Codigo} {d.Chegada?.ToString("HH:mm") ?? "–"} / {d.Partida?.ToString("HH:mm") ?? "–"}",
                feriado = string.Join(", ", feriados[d.Data])
            }
        }));
    }

    public record DiasRequest(DateOnly Inicio, DateOnly Fim, int[]? DiasSemana, bool Realiza, int? HorarioId = null);

    /// <summary>
    /// Marca (com um horário) ou desmarca dias num intervalo (opcionalmente só alguns dias da semana; 0 = domingo). Ao marcar, a circulação
    /// fica associada ao plano de operação do ano desses dias, que é criado se não existir.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> DefinirDias(int id, [FromBody] DiasRequest req)
    {
        var c = await db.Circulacoes.FindAsync(id);
        if (c is null) return NotFound();
        if (req.Fim < req.Inicio || req.Fim.DayNumber - req.Inicio.DayNumber > 731)
            return BadRequest("Intervalo inválido (máximo 2 anos).");

        var dias = Enumerable.Range(0, req.Fim.DayNumber - req.Inicio.DayNumber + 1)
            .Select(i => req.Inicio.AddDays(i))
            .Where(d => req.DiasSemana is not { Length: > 0 } || req.DiasSemana.Contains((int)d.DayOfWeek))
            .ToList();

        try
        {
            if (req.Realiza)
            {
                var horario = await db.Horarios.Include(h => h.Percurso).FirstOrDefaultAsync(h => h.CirculacaoId == id && h.Id == req.HorarioId);
                if (horario is null) return BadRequest("Escolha o horário dos dias a marcar.");
                // Só contam os dias dentro da vigência do horário.
                var pedidos = dias.Count;
                dias = dias.Where(horario.Vigente).ToList();
                if (dias.Count == 0) return BadRequest($"Fora da vigência do horário {horario.Codigo} ({HorarioRegras.DescreverVigencia(horario.VigenciaInicio, horario.VigenciaFim)}).");
                if (dias.Count < pedidos) TempData["Ok"] = $"Marcados {dias.Count} dia(s). Os outros {pedidos - dias.Count} estão fora da vigência do horário {horario.Codigo}.";
                await geracao.MarcarDiasAsync(c, dias, horario);
            }
            else await geracao.DesmarcarDiasAsync(c, dias);
        }
        catch (InvalidDataException ex)
        {
            return BadRequest(ex.Message);
        }

        await log.LogAsync(CategoriaRegisto.Dados, "Calendário",
            $"Circulação {c.ViagemId}: {(req.Realiza ? "marcados" : "desmarcados")} {dias.Count} dia(s) entre {req.Inicio:dd/MM/yyyy} e {req.Fim:dd/MM/yyyy}.",
            ownerId: c.OwnerId);
        var servico = geracao.MesmoServico(c);
        return Json(new
        {
            total = await db.CirculacaoDias.CountAsync(d => servico.Any(x => x.Id == d.CirculacaoId)),
            planos = await servico.Where(x => x.PlanoOperacaoId != null).Select(x => x.PlanoOperacaoId).OrderBy(x => x).ToListAsync()
        });
    }

    private static TimeOnly? Minuto(TimeOnly? t) => t is { } x ? new TimeOnly(x.Hour, x.Minute) : null;

    private async Task LoadLookups(string ownerId)
    {
        ViewBag.Operadores = await db.Operadores.Where(o => o.OwnerId == ownerId).OrderBy(o => o.Designacao)
            .Select(o => new LookupItem(o.Id.ToString(), o.Nif + " – " + (o.Abreviatura ?? o.Designacao))).ToListAsync();
        ViewBag.Paragens = await ParagensLookup(ownerId);
        ViewBag.Ambitos = EnumExtensions.ToLookup<Ambito>();
        ViewBag.Categorias = EnumExtensions.ToLookup<ZonaCais>();
    }

    private Task<List<LookupItem>> ParagensLookup(string ownerId) =>
        db.Paragens.Where(p => p.OwnerId == ownerId).OrderBy(p => p.Codigo)
            .Select(p => new LookupItem(p.Id.ToString(), p.Codigo + " – " + p.Nome)).ToListAsync();
}
