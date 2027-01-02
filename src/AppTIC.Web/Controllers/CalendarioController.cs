using AppTIC.Web.Services;
using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

/// <summary>
/// Calendários das circulações (como as Frequências do CIMLT DARP), geridos no calendário anual do detalhe da circulação, e
/// vista geral (FullCalendar) das chegadas e partidas na paragem do TIC. Só o Admin gere calendários: os operadores pedem a alteração de dias.
/// </summary>
public class CalendarioController(ApplicationDbContext db, CalendarioService calendarios,
    GeracaoPlanoService geracao, IActivityLog log) : Controller
{
    public IActionResult Index() => RedirectToAction(nameof(Vista));

    /// <summary>
    /// Editor de um calendário (id) ou de um novo para um horário (horarioId), para abrir no detalhe da circulação.
    /// </summary>
    [HttpGet, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Editor(int circulacaoId, int? id = null, int? horarioId = null)
    {
        var circulacao = await db.Circulacoes.FindAsync(circulacaoId);
        if (circulacao is null) return NotFound();
        Calendario model;
        if (id is { } calendarioId)
        {
            if (await calendarios.ObterAsync(calendarioId) is not { } c) return NotFound("O calendário já não existe.");
            model = c;
        }
        else
        {
            var h = await db.Horarios.Include(x => x.Circulacao).FirstOrDefaultAsync(x => x.Id == horarioId && x.CirculacaoId == circulacaoId);
            if (h is null) return NotFound("O horário já não existe.");
            model = await NovoAsync(h);
        }
        await PrepararEditorAsync(circulacao);
        return PartialView("_Editor", model);
    }

    private async Task<Calendario> NovoAsync(Horario h)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var ano = hoje.Month == 12 ? hoje.Year + 1 : hoje.Year;
        var model = new Calendario
        {
            DataInicio = new DateOnly(ano, 1, 1), DataFim = new DateOnly(ano, 12, 31), DiasSemana = [1, 2, 3, 4, 5],
            Descricao = $"{h.Circulacao!.LinhaId} {h.Circulacao.ViagemId} {h.Designacao ?? h.Codigo}".Trim(),
            Horarios = [new CalendarioHorario { HorarioId = h.Id }]
        };
        // Parte dos dias que o horário já tem: o período e os dias da semana.
        var dias = await db.CirculacaoDias.Where(d => d.HorarioId == h.Id).Select(d => d.Data).ToListAsync();
        if (dias.Count > 0 && dias.Max().DayNumber - dias.Min().DayNumber <= 731)
            (model.DataInicio, model.DataFim, model.DiasSemana) = (dias.Min(), dias.Max(), dias.Select(d => (int)d.DayOfWeek).Distinct().ToList());
        // O período começa por ser o da vigência do horário, quando está definida.
        else if (h.VigenciaInicio is { } de && h.VigenciaFim is { } ate && ate.DayNumber - de.DayNumber <= 731) (model.DataInicio, model.DataFim) = (de, ate);
        // Por omissão não circula nos feriados nacionais; os municipais são dias normais até serem escolhidos.
        model.Feriados = await db.FeriadoTipos.Where(t => t.Tipo != TipoFeriado.Municipal)
            .Select(t => new CalendarioFeriado { FeriadoTipoId = t.Id, Circula = false }).ToListAsync();
        return model;
    }

    /// <summary>Dias calculados para o que está no formulário, sem gravar.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Prever([FromBody] CalendarioRequest? req)
    {
        if (req is null) return BadRequest("Pedido inválido: verifique as datas e os valores indicados.");
        try
        {
            var c = new Calendario();
            CalendarioRegras.Preencher(c, req);
            var ids = req.Horarios ?? [];
            var horarios = await db.Horarios.AsNoTracking().Where(h => ids.Contains(h.Id)).ToListAsync();
            var anos = await db.Feriados.Select(f => f.Data.Year).Distinct().ToListAsync();
            return Json(new
            {
                Dias = (await calendarios.CalcularAsync(c)).Select(d => new { Data = d.Data.ToString("yyyy-MM-dd"), d.Circula, d.Excecao, d.Feriado,
                    ForaVigencia = horarios.Count > 0 && !horarios.Any(h => h.Vigente(d.Data)) }),
                AnosSemFeriados = Enumerable.Range(c.DataInicio.Year, c.DataFim.Year - c.DataInicio.Year + 1).Where(a => !anos.Contains(a))
            });
        }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
    }

    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Guardar([FromBody] CalendarioRequest? req)
    {
        if (req is null) return BadRequest("Pedido inválido: verifique as datas e os valores indicados.");
        try
        {
            var (c, dias) = await calendarios.GuardarAsync(req);
            var horarios = c.Horarios.Select(h => h.HorarioId).Distinct().Count();
            await log.LogAsync(CategoriaRegisto.Dados, req.Id == 0 ? "Criar calendário" : "Editar calendário",
                $"Calendário \"{c.Descricao}\" ({c.DataInicio:dd/MM/yyyy} a {c.DataFim:dd/MM/yyyy}): {dias} dia(s) em {horarios} horário(s).");
            TempData["Ok"] = $"Calendário guardado: {dias} dia(s) em {horarios} horário(s).";
            return Json(new { c.Id });
        }
        catch (InvalidDataException ex) { return BadRequest(ex.Message); }
    }

    /// <summary>Elimina o calendário; as circulações mantêm os dias que têm.</summary>
    [HttpPost, ValidateAntiForgeryToken, Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> Delete(int id, int circulacaoId)
    {
        var c = await db.Calendarios.FindAsync(id);
        if (c is null) return NotFound();
        db.Calendarios.Remove(c);
        await db.SaveChangesAsync();
        await log.LogAsync(CategoriaRegisto.Dados, "Eliminar calendário", $"Calendário \"{c.Descricao}\".", NivelRegisto.Aviso);
        TempData["Ok"] = "Calendário eliminado. As circulações mantêm os dias que tinham.";
        return RedirectToAction("Details", "Circulacoes", new { id = circulacaoId });
    }

    private async Task PrepararEditorAsync(Circulacao circulacao)
    {
        ViewBag.FeriadoTipos = await db.FeriadoTipos.AsNoTracking().OrderBy(t => t.Id).ToListAsync();
        var servico = await geracao.MesmoServico(circulacao).Select(x => x.Id).ToListAsync();
        ViewBag.Horarios = (await db.Horarios.AsNoTracking()
            .OrderBy(h => h.Circulacao!.ViagemId).ThenBy(h => h.Circulacao!.PlanoOperacao!.Ano).ThenBy(h => h.Id).Select(h => new
        {
            h.Id, h.CirculacaoId, h.Circulacao!.ViagemId, Operador = h.Circulacao.Operador!.Abreviatura ?? h.Circulacao.Operador.Designacao, h.Circulacao.LinhaId, h.Circulacao.DesignacaoLinha,
            h.Codigo, h.Designacao, h.Chegada, h.Partida, h.VigenciaInicio, h.VigenciaFim, Ano = h.Circulacao.PlanoOperacao != null ? (int?)h.Circulacao.PlanoOperacao.Ano : null
        }).ToListAsync()).Select(h => new CalendarioHorarioItem(h.Id, h.ViagemId, h.Operador, $"{h.LinhaId} {h.DesignacaoLinha}".Trim(), $"{h.Codigo} {h.Designacao}".Trim(),
            $"{h.Chegada?.ToString("HH:mm") ?? "–"} / {h.Partida?.ToString("HH:mm") ?? "–"}", h.Ano, servico.Contains(h.CirculacaoId),
            h.VigenciaInicio is null && h.VigenciaFim is null ? null : HorarioRegras.DescreverVigencia(h.VigenciaInicio, h.VigenciaFim))).ToList();
    }

    // ---- Vista de chegadas e partidas ----

    public async Task<IActionResult> Vista()
    {
        var titulares = (await TitularesAsync()).Values.DistinctBy(t => t.Id).OrderBy(t => t.Nome).ToList();
        ViewBag.Titulares = titulares.Select(t => new LookupItem(t.Id.ToString(), t.Nome)).ToList();
        ViewBag.Legenda = titulares;
        return View();
    }

    /// <param name="titularId">Grupo, ou operador sem grupo.</param>
    /// <param name="tipos">"C" (chegadas), "P" (partidas) ou ambos ("CP").</param>
    [HttpGet]
    public async Task<IActionResult> Eventos(DateTime start, DateTime end, int? titularId = null, string tipos = "CP")
    {
        var (from, to) = (DateOnly.FromDateTime(start), DateOnly.FromDateTime(end));
        if (to.DayNumber - from.DayNumber > 62) return BadRequest("Intervalo demasiado grande.");

        var titulares = await TitularesAsync();

        // A partida pode ser no dia seguinte ao dia da circulação (chegada antes da meia-noite), daí o dia anterior.
        var query = db.CirculacaoDias.Where(d => d.Data >= from.AddDays(-1) && d.Data < to);
        if (titularId is not null)
        {
            var operadores = titulares.Where(t => t.Value.Id == titularId).Select(t => t.Key).ToList();
            query = query.Where(d => operadores.Contains(d.Circulacao!.OperadorId));
        }

        // Dias e horários em consultas separadas: numa só, os filtros globais da circulação e do horário repetem-se e o PostgreSQL
        // estima 1 linha, escolhe ciclos encadeados (todas as circulações × todos os horários) e demora 10 segundos ou mais.
        var dias = await query.Select(d => new { d.Data, d.HorarioId }).ToListAsync();
        var horarios = await db.Horarios.Where(h => query.Any(d => d.HorarioId == h.Id)).Select(h => new
        {
            h.Id,
            h.CirculacaoId,
            h.Circulacao!.ViagemId,
            h.Circulacao.LinhaId,
            h.Circulacao.DesignacaoLinha,
            h.Circulacao.OperadorId,
            Operador = h.Circulacao.Operador!.Abreviatura ?? h.Circulacao.Operador.Designacao,
            Origem = h.Circulacao.Origem!.Nome,
            Destino = h.Circulacao.Destino!.Nome,
            h.Chegada,
            h.Partida,
            h.Calculada
        }).ToDictionaryAsync(h => h.Id);

        var eventos = dias.Where(d => horarios.ContainsKey(d.HorarioId)).SelectMany(dia =>
        {
            var d = horarios[dia.HorarioId];
            var titular = titulares.GetValueOrDefault(d.OperadorId);
            var lista = new List<object>();
            void Evento(string tipo, DateOnly data, TimeOnly hora)
            {
                if (!tipos.Contains(tipo) || data < from || data >= to) return;
                var cor = titular?.Cor ?? CoresOperador.PorOmissao(d.OperadorId);
                lista.Add(new
                {
                    id = $"{d.CirculacaoId}-{dia.Data:yyyyMMdd}-{tipo}",
                    title = $"{(tipo == "C" ? "↓" : "↑")} {titular?.Nome ?? d.Operador} {d.LinhaId}",
                    start = data.ToDateTime(hora).ToString("yyyy-MM-ddTHH:mm"),
                    url = Url.Action("Details", "Circulacoes", new { id = d.CirculacaoId }),
                    // Partida: cor cheia; chegada: contorno da cor do grupo ou operador.
                    backgroundColor = tipo == "P" ? cor : "#ffffff",
                    borderColor = cor,
                    textColor = tipo == "P" ? "#ffffff" : cor,
                    extendedProps = new
                    {
                        tipo,
                        // Num grupo, também o operador que faz a circulação.
                        operador = titular is null || titular.Id == d.OperadorId ? d.Operador : $"{titular.Nome} · {d.Operador}",
                        viagem = d.ViagemId,
                        linha = $"{d.LinhaId} {d.DesignacaoLinha}".Trim(),
                        percurso = $"{d.Origem ?? "?"} → {d.Destino ?? "?"}",
                        chegada = d.Chegada?.ToString("HH:mm"),
                        partida = d.Partida?.ToString("HH:mm")
                    }
                });
            }
            // As horas calculadas (a linha inicia ou termina no TIC) não são chegadas nem partidas.
            if (d.Calculada != HoraCalculada.Chegada && d.Chegada is { } c) Evento("C", dia.Data, c);
            if (d.Calculada != HoraCalculada.Partida && d.Partida is { } p) Evento("P", d.Calculada != HoraCalculada.Chegada && d.Chegada is { } c2 && p < c2 ? dia.Data.AddDays(1) : dia.Data, p);
            return lista;
        });
        return Json(eventos);
    }

    public record TitularCor(int Id, string Nome, string Cor);

    /// <summary>
    /// Por operador com pelo menos uma circulação visível: o seu grupo ou, sem grupo, o próprio operador, com a cor respetiva
    /// (sem cor, a da paleta).
    /// </summary>
    private async Task<Dictionary<int, TitularCor>> TitularesAsync()
    {
        var ops = await db.Operadores.AsNoTracking().Where(o => db.Circulacoes.Any(c => c.OperadorId == o.Id)).Select(o => new
        {
            OperadorId = o.Id,
            Id = o.Grupo != null ? o.Grupo.Id : o.Id,
            Nome = o.Grupo != null ? o.Grupo.Abreviatura ?? o.Grupo.Designacao : o.Abreviatura ?? o.Designacao,
            Cor = o.Grupo != null ? o.Grupo.Cor : o.Cor
        }).ToListAsync();
        return ops.ToDictionary(o => o.OperadorId, o => new TitularCor(o.Id, o.Nome, CoresOperador.De(o.Id, o.Cor)));
    }
}
