using AppTIC.Web.Data;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Controllers;

public record TempoRealViewModel(
    FlixbusSnapshot Flixbus, StcpSnapshot Stcp, CpSnapshot Cp, MetroSnapshot Metro,
    IReadOnlyList<LinhaTempoReal> Linhas, int Horas, FontesTempoReal Fontes, bool Todos)
{
    public bool Tem(FontesTempoReal fonte) => Fontes.HasFlag(fonte);
    /// <summary>Há posições GPS para mostrar no mapa (a Metro só tem horário).</summary>
    public bool TemMapa => (Fontes & (FontesTempoReal.Flixbus | FontesTempoReal.Stcp | FontesTempoReal.Cp)) != 0;
}

/// <summary>
/// Tempo real no TIC: FlixBus, STCP, CP e Metro do Porto numa só tabela (dados em cache dos workers em segundo plano),
/// mais as circulações da RNE pelo horário registado na aplicação. Os utilizadores dos operadores só veem o seu operador
/// (<see cref="TempoRealAcesso"/>): em tempo real ou, se não o houver, pelo horário registado.
/// </summary>
public class TempoRealController(
    TempoRealAcesso acesso, ICurrentUser utilizador, TimeProvider tempo, ApplicationDbContext db, SimulacaoService simulacao, CruzamentoGtfsService cruzamento, ILogger<TempoRealController> log) : Controller
{
    public static readonly int[] HorasPossiveis = [1, 2, 4, 6];

    private static readonly TimeZoneInfo Fuso = FlixbusMapper.Fuso("Europe/Lisbon");

    /// <param name="horas">Janela da tabela: próximas N horas (e os últimos 15 min).</param>
    public async Task<IActionResult> Index(int horas = 1, CancellationToken ct = default)
    {
        if (!HorasPossiveis.Contains(horas)) horas = 1;
        var (f, s, c, m) =
            (await acesso.FlixbusAsync(ct), await acesso.StcpAsync(ct), await acesso.CpAsync(ct), await acesso.MetroAsync(ct));
        var agora = tempo.GetUtcNow();
        var horarios = utilizador.IsAdmin ? await RneAsync(agora, horas, ct) : await DoOperadorAsync(agora, horas, ct);
        var linhas = TempoRealAgregado.Agregar(f, s, c, m, agora, TimeSpan.FromMinutes(15), TimeSpan.FromHours(horas), horarios);
        try { linhas = await cruzamento.JuntarAsync(linhas, ct); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // O cruzamento é um extra: sem ele a tabela continua a mostrar o tempo real.
            log.LogWarning(e, "Não foi possível cruzar o tempo real com o GTFS.");
        }
        return View(new TempoRealViewModel(f, s, c, m, linhas, horas, await acesso.FontesAsync(ct), utilizador.IsAdmin));
    }

    /// <summary>Circulações do operador do utilizador (ou do seu grupo) que não tem tempo real, pelo horário registado.</summary>
    private async Task<IReadOnlyList<LinhaTempoReal>> DoOperadorAsync(DateTimeOffset agora, int horas, CancellationToken ct)
    {
        var operadores = await acesso.SoComHorarioAsync(ct);
        if (operadores.Count == 0) return [];
        // As passagens trazem o nome do operador: a abreviatura ou, sem ela, a designação.
        var cores = operadores.GroupBy(o => string.IsNullOrEmpty(o.Abreviatura) ? o.Designacao : o.Abreviatura)
            .ToDictionary(g => g.Key, g => CoresOperador.De(g.First().Id, g.First().Cor, g.First().Grupo?.Cor));
        return await PeloHorarioAsync(operadores.Select(o => o.Id).ToList(), agora, horas, cores, ct);
    }

    /// <summary>Passagens de hoje e, se a janela passar a meia-noite, de amanhã, pelo horário registado.</summary>
    private async Task<IReadOnlyList<LinhaTempoReal>> PeloHorarioAsync(IReadOnlyCollection<int> operadores, DateTimeOffset agora, int horas,
        IReadOnlyDictionary<string, string>? cores, CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTime(agora, Fuso);
        var hoje = DateOnly.FromDateTime(local.DateTime);
        var dias = DateOnly.FromDateTime(local.AddHours(horas).DateTime) == hoje ? new[] { hoje } : [hoje, hoje.AddDays(1)];
        var linhas = new List<LinhaTempoReal>();
        foreach (var dia in dias)
            linhas.AddRange(TempoRealAgregado.DoPlaneamento(await simulacao.DoDiaAsync(dia, operadores, ct), dia, Fuso, cores));
        return linhas.DistinctBy(l => l.Chave).ToList();
    }

    /// <summary>Circulações da RNE (o grupo e os seus operadores), para o Admin.</summary>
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
            return await PeloHorarioAsync(operadores, agora, horas, null, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Sem base de dados não se perde o tempo real dos outros operadores.
            log.LogWarning(e, "Não foi possível ler as circulações da RNE para o tempo real.");
            return [];
        }
    }
}
