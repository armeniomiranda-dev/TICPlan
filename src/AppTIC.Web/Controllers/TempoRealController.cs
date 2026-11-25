using AppTIC.Web.Data;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

public record TempoRealViewModel(
    FlixbusSnapshot Flixbus, StcpSnapshot Stcp, CpSnapshot Cp, MetroSnapshot Metro,
    IReadOnlyList<LinhaTempoReal> Linhas, int Horas);

/// <summary>
/// Tempo real no TIC: FlixBus, STCP, CP e Metro do Porto numa só tabela (dados em cache dos workers em segundo plano),
/// mais as circulações da RNE pelo horário registado na aplicação.
/// </summary>
public class TempoRealController(
    FlixbusRealtimeStore flixbus, StcpRealtimeStore stcp, CpRealtimeStore cp, MetroRealtimeStore metro, TimeProvider tempo,
    ApplicationDbContext db, SimulacaoService simulacao, ILogger<TempoRealController> log) : Controller
{
    public static readonly int[] HorasPossiveis = [1, 2, 4, 6];

    private static readonly TimeZoneInfo Fuso = FlixbusMapper.Fuso("Europe/Lisbon");

    /// <param name="horas">Janela da tabela: próximas N horas (e os últimos 15 min).</param>
    public async Task<IActionResult> Index(int horas = 1, CancellationToken ct = default)
    {
        if (!HorasPossiveis.Contains(horas)) horas = 1;
        var (f, s, c, m) = (flixbus.Atual, stcp.Atual, cp.Atual, metro.Atual);
        var agora = tempo.GetUtcNow();
        var rne = await RneAsync(agora, horas, ct);
        var linhas = TempoRealAgregado.Agregar(f, s, c, m, agora, TimeSpan.FromMinutes(15), TimeSpan.FromHours(horas), rne);
        return View(new TempoRealViewModel(f, s, c, m, linhas, horas));
    }

    /// <summary>Circulações da RNE (o grupo e os seus operadores) de hoje e, se a janela passar a meia-noite, de amanhã.</summary>
    private async Task<IReadOnlyList<LinhaTempoReal>> RneAsync(DateTimeOffset agora, int horas, CancellationToken ct)
    {
        try
        {
            var grupos = await db.Operadores.AsNoTracking()
                .Where(o => o.Abreviatura == "RNE" || EF.Functions.ILike(o.Designacao, "%rede%expressos%"))
                .Select(o => o.Id).ToListAsync(ct);
            if (grupos.Count == 0) return [];
            var operadores = await db.Operadores.AsNoTracking()
                .Where(o => grupos.Contains(o.Id) || (o.GrupoId != null && grupos.Contains(o.GrupoId.Value)))
                .Select(o => o.Id).ToListAsync(ct);

            var local = TimeZoneInfo.ConvertTime(agora, Fuso);
            var hoje = DateOnly.FromDateTime(local.DateTime);
            var dias = DateOnly.FromDateTime(local.AddHours(horas).DateTime) == hoje ? new[] { hoje } : [hoje, hoje.AddDays(1)];
            var linhas = new List<LinhaTempoReal>();
            foreach (var dia in dias)
                linhas.AddRange(TempoRealAgregado.DoPlaneamento(await simulacao.DoDiaAsync(dia, operadores, ct), dia, Fuso));
            return linhas.DistinctBy(l => l.Chave).ToList();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Sem base de dados não se perde o tempo real dos outros operadores.
            log.LogWarning(e, "Não foi possível ler as circulações da RNE para o tempo real.");
            return [];
        }
    }
}
