using System.Globalization;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.Terminal;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

/// <summary>
/// Backoffice do terminal rodoviário (piso 0): quais os cais operacionais e os parâmetros da matriz de tempos
/// (entrada → cais e cais → saída). Tudo o que aqui se guarda entra nos modelos da simulação.
/// </summary>
[Authorize(Roles = Roles.Admin)]
public class CaisTerminalController(ApplicationDbContext db, IActivityLog log, ITerminalConfigProvider terminal, ICurrentUser utilizador) : Controller
{
    public async Task<IActionResult> Index()
    {
        await TempoEmbarqueAsync();
        return View(terminal.Atual);
    }

    /// <summary>Tempo em vigor, para o formulário.</summary>
    private async Task<int> TempoEmbarqueAsync() => ViewBag.TempoEmbarque =
        (await db.ConfiguracoesTerminal.AsNoTracking().FirstOrDefaultAsync(c => c.Id == ConfiguracaoTerminal.IdUnico))?.TempoEmbarqueMinutos
        ?? ConfiguracaoTerminal.TempoEmbarquePorOmissao;

    /// <summary>Tempo de embarque/desembarque com que a importação do Excel preenche a chegada ou a partida em falta.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GuardarTempoEmbarque(int tempoEmbarqueMinutos)
    {
        if (tempoEmbarqueMinutos is < 1 or > 240)
        {
            TempData["Erro"] = "O tempo de embarque/desembarque tem de estar entre 1 e 240 minutos.";
            return RedirectToAction(nameof(Index));
        }
        var linha = await db.ConfiguracoesTerminal.FindAsync(ConfiguracaoTerminal.IdUnico);
        if (linha is null)
        {
            // Ainda sem configuração guardada: fica com os cais em vigor (por omissão).
            linha = new ConfiguracaoTerminal { CaisOperacionais = string.Join(',', terminal.Atual.Operacionais.Select(n => n.ToString(CultureInfo.InvariantCulture))) };
            db.ConfiguracoesTerminal.Add(linha);
        }
        var anterior = linha.TempoEmbarqueMinutos;
        linha.TempoEmbarqueMinutos = tempoEmbarqueMinutos;
        linha.AtualizadoEm = DateTime.UtcNow;
        linha.AtualizadoPor = utilizador.UserName;
        await db.SaveChangesAsync();
        terminal.Invalidar();
        await log.LogAsync(CategoriaRegisto.Administracao, "Tempo de embarque", $"Tempo de embarque/desembarque da importação do Excel: {anterior} → {tempoEmbarqueMinutos} min.");
        TempData["Ok"] = $"Tempo de embarque/desembarque: {tempoEmbarqueMinutos} min. Usa-se nas próximas importações do Excel; para corrigir as horas já importadas, volte a importar o ficheiro.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Guardar(int[]? operacionais, Dictionary<int, string?>? alias, decimal velocidadeFrenteKmH, decimal velocidadeMarchaAtrasKmH,
        decimal tempoFixoMarchaAtrasSegundos, decimal percursoMarchaAtrasMetros, decimal distanciaEntradaCanalMetros)
    {
        var cais = (operacionais ?? []).Where(n => n is >= 1 and <= PlantaTerminal.TotalLugares).Distinct().Order().ToList();
        var (novosAlias, erro) = PlantaTerminal.ValidarAlias(alias ?? []);
        if (erro is null && cais.Count == 0) erro = "Tem de haver pelo menos um cais operacional.";
        else if (erro is null && velocidadeFrenteKmH is < 1 or > 50) erro = "A velocidade em marcha à frente tem de estar entre 1 e 50 km/h.";
        else if (velocidadeMarchaAtrasKmH is < 0.5m or > 20) erro = "A velocidade em marcha atrás tem de estar entre 0,5 e 20 km/h.";
        else if (tempoFixoMarchaAtrasSegundos is < 0 or > 300) erro = "O tempo fixo da manobra de marcha atrás tem de estar entre 0 e 300 s.";
        else if (percursoMarchaAtrasMetros is < 0 or > 100) erro = "O percurso em marcha atrás tem de estar entre 0 e 100 m.";
        else if (distanciaEntradaCanalMetros is < 0 or > 500) erro = "A distância da entrada ao início do canal tem de estar entre 0 e 500 m.";
        if (erro is not null)
        {
            // Não guarda nada: volta ao formulário com o que foi escrito, para corrigir.
            TempData["Erro"] = erro;
            await TempoEmbarqueAsync();
            return View(nameof(Index), new ConfigTerminal(cais, terminal.Atual.Parametros, novosAlias));
        }

        var anterior = terminal.Atual;
        var linha = await db.ConfiguracoesTerminal.FindAsync(ConfiguracaoTerminal.IdUnico);
        if (linha is null)
        {
            linha = new ConfiguracaoTerminal();
            db.ConfiguracoesTerminal.Add(linha);
        }
        linha.CaisOperacionais = string.Join(',', cais.Select(n => n.ToString(CultureInfo.InvariantCulture)));
        linha.AliasCais = PlantaTerminal.AliasParaJson(novosAlias);
        linha.VelocidadeFrenteKmH = (double)velocidadeFrenteKmH;
        linha.VelocidadeMarchaAtrasKmH = (double)velocidadeMarchaAtrasKmH;
        linha.TempoFixoMarchaAtrasSegundos = (double)tempoFixoMarchaAtrasSegundos;
        linha.PercursoMarchaAtrasMetros = (double)percursoMarchaAtrasMetros;
        linha.DistanciaEntradaCanalMetros = (double)distanciaEntradaCanalMetros;
        linha.AtualizadoEm = DateTime.UtcNow;
        linha.AtualizadoPor = utilizador.UserName;
        await db.SaveChangesAsync();
        terminal.Invalidar();

        var nova = TerminalConfigProvider.DeLinha(linha);
        var alteracoes = new List<string>();
        var ativados = nova.Operacionais.Except(anterior.Operacionais).ToList();
        var desativados = anterior.Operacionais.Except(nova.Operacionais).ToList();
        if (ativados.Count > 0) alteracoes.Add($"passaram a operacionais {PlantaTerminal.FormatarCais(ativados)}");
        if (desativados.Count > 0) alteracoes.Add($"deixaram de estar operacionais {PlantaTerminal.FormatarCais(desativados)}");
        if (nova.Parametros != anterior.Parametros) alteracoes.Add("parâmetros da matriz de tempos alterados");
        var aliasMudados = PlantaTerminal.Lugares.Select(l => l.Numero)
            .Where(n => anterior.Alias.GetValueOrDefault(n) != nova.Alias.GetValueOrDefault(n))
            .Select(n => $"{PlantaTerminal.Lugar(n).Codigo} {(nova.Alias.TryGetValue(n, out var a) ? $"→ \"{a}\"" : "sem alias")}").ToList();
        if (aliasMudados.Count > 0) alteracoes.Add($"alias: {string.Join(", ", aliasMudados)}");
        await log.LogAsync(CategoriaRegisto.Administracao, "Cais do terminal",
            $"Cais operacionais: {PlantaTerminal.FormatarCais(nova.Operacionais)} ({nova.Operacionais.Count})" +
            (alteracoes.Count > 0 ? $" — {string.Join("; ", alteracoes)}." : " — sem alterações."));

        TempData["Ok"] = $"Configuração guardada: {nova.Operacionais.Count} cais operacionais. A simulação passa a usá-la no próximo planeamento.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Volta aos valores por omissão (C1–C8 e P1–P9; parâmetros da folha da matriz de tempos).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Repor()
    {
        if (await db.ConfiguracoesTerminal.FindAsync(ConfiguracaoTerminal.IdUnico) is { } linha)
        {
            // O tempo de embarque da importação não é da planta nem da matriz: mantém-se.
            db.Entry(linha).CurrentValues.SetValues(new ConfiguracaoTerminal
            {
                CaisOperacionais = string.Join(',', PlantaTerminal.OperacionaisPorOmissao.Select(n => n.ToString(CultureInfo.InvariantCulture))),
                TempoEmbarqueMinutos = linha.TempoEmbarqueMinutos, AtualizadoEm = DateTime.UtcNow, AtualizadoPor = utilizador.UserName
            });
            await db.SaveChangesAsync();
        }
        terminal.Invalidar();
        await log.LogAsync(CategoriaRegisto.Administracao, "Cais do terminal", "Configuração do terminal reposta nos valores por omissão.");
        TempData["Ok"] = "Configuração reposta nos valores por omissão.";
        return RedirectToAction(nameof(Index));
    }
}
