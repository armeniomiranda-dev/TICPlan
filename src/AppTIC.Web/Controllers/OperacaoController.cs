using System.Globalization;
using System.Text;
using System.Text.Json;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

/// <summary>
/// Simulação real de operação (só Admin): plano de viaturas do dia, ecrã da entrada do terminal e registo das
/// estadias (matrícula planeada × matrícula real, cais, atrasos e tarifa).
/// </summary>
[Authorize(Roles = Roles.Admin)]
public class OperacaoController(OperacaoService operacao, ApplicationDbContext db, IActivityLog log, MatriculasD1Service d1) : Controller
{
    /// <summary>
    /// Serviços dos dias vizinhos que caem nas margens da escala do tempo: os da última hora da véspera (minutos
    /// −60…0) e os da primeira hora do dia seguinte (1440…1500). Só para contexto na escala.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Margens(string? data, CancellationToken ct)
    {
        if (LerData(data) is not { } dia) return BadRequest("Data inválida.");
        var vespera = (await operacao.ServicosAsync(dia.AddDays(-1), ct)).Where(s => s.Inicio >= 1380 && s.Inicio < 1440)
            .Select(s => new { minuto = s.Inicio - 1440, s.Operador, s.ViagemId, s.Tipo, vespera = true });
        var seguinte = (await operacao.ServicosAsync(dia.AddDays(1), ct)).Where(s => s.Inicio >= 0 && s.Inicio < 60)
            .Select(s => new { minuto = s.Inicio + 1440, s.Operador, s.ViagemId, s.Tipo, vespera = false });
        return Camel(vespera.Concat(seguinte).ToList());
    }

    /// <summary>Estado do envio das matrículas do dia pelos operadores (D-1), por operador, e o prazo.</summary>
    [HttpGet]
    public async Task<IActionResult> EnvioD1(string? data, CancellationToken ct)
    {
        if (LerData(data) is not { } dia) return BadRequest("Data inválida.");
        Response.Headers.CacheControl = "no-store";
        var prazo = d1.Prazo(dia);
        return Camel(new { prazo = prazo.ToString("yyyy-MM-ddTHH:mm"), terminou = DateTime.Now > prazo, operadores = await d1.EnvioAsync(dia, ct) });
    }

    public record PedidoMatricula(string Data, int CirculacaoId, string Matricula);
    public record PedidoGerar(string Data, bool Substituir);
    public record PedidoData(string Data);
    public record PedidoEntrada(string Data, string Hora, string Matricula, int? CirculacaoId = null, int Viaturas = 1);
    public record PedidoContinuar(int EstadiaId, int CirculacaoId, string? Hora = null);
    public record PedidoSaida(int EstadiaId, string Data, string Hora);

    public IActionResult Index() => RedirectToAction(nameof(Plano));

    /// <summary>Simulação de operação num só ecrã: entrada → permanência → saída/tarifa, e o plano de viaturas do dia.</summary>
    public IActionResult Plano(string? data) { ViewBag.Data = LerData(data) ?? DateOnly.FromDateTime(DateTime.Today); return View(); }

    /// <summary>Antigo ecrã da entrada: agora faz parte da simulação (Plano).</summary>
    public IActionResult Entrada(string? data) => RedirectToAction(nameof(Plano), new { data });

    public async Task<IActionResult> Registo(string? data, CancellationToken ct)
    {
        var dia = LerData(data) ?? DateOnly.FromDateTime(DateTime.Today);
        var servicos = await operacao.ServicosAsync(dia, ct);
        var estadias = (await operacao.RegistoAsync(dia, ct)).Select(e => operacao.ParaDto(e, servicos)).ToList();
        ViewBag.Data = dia;
        return View(estadias);
    }

    public async Task<IActionResult> RegistoCsv(string? data, CancellationToken ct)
    {
        var dia = LerData(data) ?? DateOnly.FromDateTime(DateTime.Today);
        var servicos = await operacao.ServicosAsync(dia, ct);
        var estadias = (await operacao.RegistoAsync(dia, ct)).Select(e => operacao.ParaDto(e, servicos)).ToList();
        var sb = new StringBuilder();
        sb.AppendLine("data;estadia;matricula_real;operador_frota;autorizada;entrada;saida;cais_planeado;cais;cais_reatribuido;ordem;viagem;operador;tipo;modo;matricula_planeada;matricula_coincide;hora_prevista;atraso_min;atraso_partida_min;categoria_tarifa;tarifa_iva");
        foreach (var e in estadias)
            for (var i = 0; i < e.Servicos.Count; i++)
            {
                var s = e.Servicos[i];
                sb.AppendJoin(';',
                    dia.ToString("yyyy-MM-dd"), e.Id, e.Matricula, Csv(e.OperadorFrota), e.Autorizada switch { true => "SIM", false => "NÃO", _ => "" },
                    Hora(e.Entrada), e.Saida is { } sa ? Hora(sa) : "", e.CaisPlaneadoNome ?? "", e.CaisNome ?? "", e.Reatribuido ? "SIM" : "NÃO",
                    i + 1, Csv(s.ViagemId), Csv(s.Operador), s.Tipo ?? "", s.Modo, Csv(s.MatriculaPlaneada), s.Coincide ? "SIM" : "NÃO",
                    s.HoraPrevista is { } hp ? Hora(hp) : "", s.Atraso?.ToString(CultureInfo.InvariantCulture) ?? "",
                    s.AtrasoPartida?.ToString(CultureInfo.InvariantCulture) ?? "",
                    i == 0 ? e.CategoriaTarifa ?? "" : "", i == 0 && e.Tarifa is { } t ? t.ToString("0.00", CultureInfo.GetCultureInfo("pt-PT")) : "");
                sb.AppendLine();
            }
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv",
            $"operacao_tic_{dia:yyyyMMdd}.csv");

        static string Csv(string? v) => (v ?? "").Replace(';', ',');
    }

    public async Task<IActionResult> Frota(CancellationToken ct)
    {
        var viaturas = await db.Viaturas.AsNoTracking().OrderBy(v => v.OperadorNome).ThenBy(v => v.Matricula).ToListAsync(ct);
        var operadores = await db.Operadores.AsNoTracking().OrderBy(o => o.Designacao).ToListAsync(ct);
        ViewBag.Correspondencias = viaturas.Select(v => v.OperadorNome).Distinct()
            .ToDictionary(n => n, n => operadores.Where(o => FrotaOperadores.Corresponde(n, o))
                .Select(o => string.IsNullOrWhiteSpace(o.Abreviatura) ? o.Designacao : o.Abreviatura!).ToList());
        ViewBag.Operadores = operadores;
        return View(viaturas);
    }

    /// <summary>Acrescenta uma matrícula à frota (ou atualiza a autorização se já existir para esse operador).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FrotaAdicionar(string? matricula, int? operadorId, bool autorizada, CancellationToken ct)
    {
        var chapa = Matriculas.Normalizar(matricula);
        if (chapa.Length is 0 or > 15)
        {
            TempData["Erro"] = "Indique uma matrícula válida (até 15 letras e algarismos).";
            return RedirectToAction(nameof(Frota));
        }
        var op = operadorId is { } id ? await db.Operadores.AsNoTracking().FirstOrDefaultAsync(o => o.Id == id, ct) : null;
        if (op is null)
        {
            TempData["Erro"] = "Escolha o operador.";
            return RedirectToAction(nameof(Frota));
        }
        var nome = FrotaOperadores.Normalizar(op.Designacao);
        if (nome.Length > 100) nome = nome[..100];

        var existente = await db.Viaturas.FirstOrDefaultAsync(v => v.Matricula == chapa && v.OperadorNome == nome, ct);
        string mensagem;
        if (existente is null)
        {
            db.Viaturas.Add(new Viatura { Matricula = chapa, OperadorNome = nome, Autorizada = autorizada });
            mensagem = $"Matrícula {chapa} acrescentada a {nome} ({(autorizada ? "autorizada" : "não autorizada")}).";
        }
        else
        {
            existente.Autorizada = autorizada;
            mensagem = $"Matrícula {chapa} de {nome} já existia: autorização atualizada para {(autorizada ? "SIM" : "NÃO")}.";
        }
        await db.SaveChangesAsync(ct);
        await log.LogAsync("Operação", "Frota", mensagem);
        TempData["Ok"] = mensagem;
        return RedirectToAction(nameof(Frota));
    }

    /// <summary>Altera matrícula, operador e autorização de uma viatura da frota. Sem operador escolhido, mantém o atual.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FrotaEditar(int id, string? matricula, int? operadorId, bool autorizada, CancellationToken ct)
    {
        var viatura = await db.Viaturas.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (viatura is null)
        {
            TempData["Erro"] = "A matrícula já não existe na frota.";
            return RedirectToAction(nameof(Frota));
        }
        var chapa = Matriculas.Normalizar(matricula);
        if (chapa.Length is 0 or > 15)
        {
            TempData["Erro"] = "Indique uma matrícula válida (até 15 letras e algarismos).";
            return RedirectToAction(nameof(Frota));
        }
        var nome = viatura.OperadorNome;
        if (operadorId is > 0)
        {
            var op = await db.Operadores.AsNoTracking().FirstOrDefaultAsync(o => o.Id == operadorId, ct);
            if (op is null)
            {
                TempData["Erro"] = "Operador não encontrado.";
                return RedirectToAction(nameof(Frota));
            }
            nome = FrotaOperadores.Normalizar(op.Designacao);
            if (nome.Length > 100) nome = nome[..100];
        }
        if (await db.Viaturas.AnyAsync(v => v.Id != id && v.Matricula == chapa && v.OperadorNome == nome, ct))
        {
            TempData["Erro"] = $"A matrícula {chapa} já existe para {nome}.";
            return RedirectToAction(nameof(Frota));
        }
        var antes = $"{viatura.Matricula} / {viatura.OperadorNome} / {(viatura.Autorizada ? "SIM" : "NÃO")}";
        viatura.Matricula = chapa;
        viatura.OperadorNome = nome;
        viatura.Autorizada = autorizada;
        await db.SaveChangesAsync(ct);
        var mensagem = $"Matrícula editada: {antes} → {chapa} / {nome} / {(autorizada ? "SIM" : "NÃO")}.";
        await log.LogAsync("Operação", "Frota", mensagem);
        TempData["Ok"] = mensagem;
        return RedirectToAction(nameof(Frota));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FrotaApagar(int id, CancellationToken ct)
    {
        var viatura = await db.Viaturas.FirstOrDefaultAsync(v => v.Id == id, ct);
        if (viatura is null)
        {
            TempData["Erro"] = "A matrícula já não existe na frota.";
            return RedirectToAction(nameof(Frota));
        }
        db.Viaturas.Remove(viatura);
        await db.SaveChangesAsync(ct);
        var mensagem = $"Matrícula {viatura.Matricula} de {viatura.OperadorNome} apagada da frota.";
        await log.LogAsync("Operação", "Frota", mensagem);
        TempData["Ok"] = mensagem;
        return RedirectToAction(nameof(Frota));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> FrotaImportar(string? texto, bool substituir, bool referencia, CancellationToken ct)
    {
        var conteudo = referencia ? OperacaoService.FrotaReferencia() : texto ?? "";
        if (string.IsNullOrWhiteSpace(conteudo))
        {
            TempData["Erro"] = "Cole as linhas da frota (Operador ⇥ Matrícula ⇥ SIM/NÃO).";
            return RedirectToAction(nameof(Frota));
        }
        var (novas, atualizadas, ignoradas) = await operacao.ImportarFrotaAsync(conteudo, substituir, ct);
        var mensagem = $"Frota carregada: {novas} novas, {atualizadas} atualizadas, {ignoradas} linhas ignoradas" + (substituir ? " (lista substituída)." : ".");
        await log.LogAsync("Operação", "Frota", mensagem);
        TempData["Ok"] = mensagem;
        return RedirectToAction(nameof(Frota));
    }

    // ───────────── JSON ─────────────

    [HttpGet]
    public async Task<IActionResult> Estado(string? data, CancellationToken ct)
    {
        if (LerData(data) is not { } dia) return BadRequest("Indique uma data válida (AAAA-MM-DD).");
        Response.Headers.CacheControl = "no-store";
        return Camel(await operacao.EstadoAsync(dia, ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PlanoAdicionar([FromBody] PedidoMatricula pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia) return BadRequest("Data inválida.");
        var erro = await operacao.AdicionarMatriculaAsync(dia, pedido.CirculacaoId, pedido.Matricula, ct);
        return erro is null ? Camel(new { ok = true, matricula = Matriculas.Normalizar(pedido.Matricula) }) : BadRequest(erro);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PlanoRemover([FromBody] PedidoMatricula pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia) return BadRequest("Data inválida.");
        await operacao.RemoverMatriculaAsync(dia, pedido.CirculacaoId, pedido.Matricula, ct);
        return Camel(new { ok = true });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PlanoGerar([FromBody] PedidoGerar pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia) return BadRequest("Data inválida.");
        var r = await operacao.GerarPlanoAsync(dia, pedido.Substituir, ct);
        await log.LogAsync("Operação", "Plano de viaturas",
            $"Plano de viaturas de {dia:dd/MM/yyyy} gerado: {r.Atribuicoes} atribuições, {r.Viaturas} viaturas, {r.Encadeamentos} encadeamentos.");
        return Camel(r);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> PlanoLimpar([FromBody] PedidoData pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia) return BadRequest("Data inválida.");
        var n = await operacao.LimparPlanoAsync(dia, ct);
        await log.LogAsync("Operação", "Plano de viaturas", $"Plano de viaturas de {dia:dd/MM/yyyy} limpo ({n} atribuições).");
        return Camel(new { removidas = n });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistarEntrada([FromBody] PedidoEntrada pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia || LerHora(pedido.Hora) is not { } hora) return BadRequest("Data ou hora inválida.");
        return Camel(await operacao.RegistarEntradaAsync(dia, hora, pedido.Matricula, ct));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmarEntrada([FromBody] PedidoEntrada pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia || LerHora(pedido.Hora) is not { } hora) return BadRequest("Data ou hora inválida.");
        return Camel(await operacao.ConfirmarEntradaAsync(dia, hora, pedido.Matricula, pedido.CirculacaoId, ct, pedido.Viaturas));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Continuar([FromBody] PedidoContinuar pedido, CancellationToken ct) =>
        Camel(await operacao.ContinuarAsync(pedido.EstadiaId, pedido.CirculacaoId, ct, LerHora(pedido.Hora)));

    /// <summary>Serviços com que uma viatura que está no terminal pode sair (partir do TIC sem voltar a entrar).</summary>
    [HttpGet]
    public async Task<IActionResult> ServicosSaida(int estadiaId, string? hora, CancellationToken ct)
    {
        if (LerHora(hora) is not { } h) return BadRequest("Hora inválida.");
        Response.Headers.CacheControl = "no-store";
        return Camel(await operacao.ServicosSaidaAsync(estadiaId, h, ct));
    }

    /// <summary>Quadro de informação ao público (partidas e chegadas com o cais), para abrir num ecrã à parte.</summary>
    public IActionResult Publico(string? data) { ViewBag.Data = LerData(data) ?? DateOnly.FromDateTime(DateTime.Today); return View(); }

    /// <summary>Recalcula o plano de cais a partir da hora simulada, com o terminal como está.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecalcularCais([FromBody] PedidoHora pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia || LerHora(pedido.Hora) is not { } hora) return BadRequest("Data ou hora inválida.");
        var alteracoes = await operacao.RecalcularCaisAsync(dia, hora, ct);
        var mensagem = alteracoes.Count == 0
            ? $"Plano de cais verificado às {Hora(hora)}: sem conflitos, nada mudou."
            : $"Plano de cais recalculado às {Hora(hora)}: {alteracoes.Count} serviço(s) com novo cais.";
        await log.LogAsync("Operação", "Simulação", $"{dia:dd/MM/yyyy}: {mensagem}");
        return Camel(new ResultadoContingencia(mensagem, alteracoes));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistarSaida([FromBody] PedidoSaida pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is null || LerHora(pedido.Hora) is not { } hora) return BadRequest("Hora inválida.");
        var (estadia, erro, atribuidos) = await operacao.RegistarSaidaAsync(pedido.EstadiaId, hora, ct);
        return erro is null ? Camel(new { estadia, atribuidos }) : BadRequest(erro);
    }

    // ───────────── Contingências da simulação ─────────────

    public record PedidoCais(string Data, int Cais, bool Fora, string Hora);
    /// <summary>De/Ate: gama horária opcional ("HH:mm") que isola a simulação.</summary>
    public record PedidoHora(string Data, string Hora, string? De = null, string? Ate = null);

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CaisForaServico([FromBody] PedidoCais pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia || LerHora(pedido.Hora) is not { } hora) return BadRequest("Data ou hora inválida.");
        var r = await operacao.DefinirCaisForaServicoAsync(dia, pedido.Cais, pedido.Fora, hora, ct);
        await log.LogAsync("Operação", "Simulação", $"{dia:dd/MM/yyyy}: {r.Mensagem}");
        return Camel(r);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> EncherTerminal([FromBody] PedidoHora pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia || LerHora(pedido.Hora) is not { } hora) return BadRequest("Data ou hora inválida.");
        var r = await operacao.EncherTerminalAsync(dia, hora, LerHora(pedido.De), LerHora(pedido.Ate), ct);
        await log.LogAsync("Operação", "Simulação", $"{dia:dd/MM/yyyy}: {r.Mensagem}");
        return Camel(r);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Reiniciar([FromBody] PedidoData pedido, CancellationToken ct)
    {
        if (LerData(pedido.Data) is not { } dia) return BadRequest("Data inválida.");
        var n = await operacao.ReiniciarDiaAsync(dia, ct);
        await log.LogAsync("Operação", "Simulação", $"Simulação de operação de {dia:dd/MM/yyyy} reiniciada ({n} estadias apagadas).");
        return Camel(new { removidas = n });
    }

    private static DateOnly? LerData(string? data) =>
        DateOnly.TryParseExact(data, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is > 1 and < 9999 ? d : null;

    /// <summary>
    /// "HH:mm" → minutos desde a meia-noite; aceita horas além das 24 (p.ex. "25:10") para a madrugada seguinte e
    /// negativas ("-00:30") para a véspera (os carros dos serviços da meia-noite chegam no dia anterior).
    /// </summary>
    private static int? LerHora(string? hora)
    {
        var texto = (hora ?? "").Trim();
        var negativo = texto.StartsWith('-');
        var partes = texto.TrimStart('-').Split(':');
        return partes.Length >= 2 && int.TryParse(partes[0], out var h) && int.TryParse(partes[1], out var m) && h is >= 0 and < 48 && m is >= 0 and < 60
            && (!negativo || h < 24)
            ? (negativo ? -1 : 1) * (h * 60 + m) : null;
    }

    /// <summary>Minutos → "HH:mm"; a véspera aparece como "23:30 (v)".</summary>
    public static string Hora(int minutos) => OperacaoService.Hora(minutos);

    /// <summary>JSON em camelCase para os scripts destas páginas (a aplicação usa PascalCase por omissão).</summary>
    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    private JsonResult Camel(object? valor) => Json(valor, JsonWeb);
}
