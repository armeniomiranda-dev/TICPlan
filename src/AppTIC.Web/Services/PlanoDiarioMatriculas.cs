using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;
using Quartz;

namespace AppTIC.Web.Services;

/// <summary>Tarefas da aplicação, sem sessão iniciada: veem os dados de todos os operadores.</summary>
public sealed class UtilizadorSistema : ICurrentUser
{
    public static readonly UtilizadorSistema Instancia = new();
    public string? UserId => null;
    public string? UserName => "sistema";
    public bool IsAdmin => true;
    public int? OperadorId => null;
    public string? IpAddress => null;
}

/// <summary>
/// Plano MatriculasD1 (<see cref="MatriculaD1"/>): abre o dia seguinte, acompanha o plano de operação e as matrículas
/// enquanto o dia não termina, fecha os dias passados e apaga o que excede a retenção. Trabalha sempre com um contexto do
/// sistema, porque o pedido de um operador só vê os serviços dele.
/// </summary>
public class PlanoDiarioMatriculas(DbContextOptions<ApplicationDbContext> opcoes, IConfiguration config, ICaisService solver,
    ITerminalConfigProvider terminal, TimeProvider relogio, ILogger<PlanoDiarioMatriculas> logger)
{
    /// <summary>Dias que o job recupera, no máximo, se a aplicação esteve parada.</summary>
    private const int MaxDiasRecuperar = 366;
    // O job e os pedidos da API podem atualizar o mesmo dia ao mesmo tempo.
    private static readonly SemaphoreSlim Vez = new(1, 1);

    private DateOnly Hoje => DateOnly.FromDateTime(relogio.GetLocalNow().DateTime);

    /// <summary>Último dia aberto à indicação de matrículas pela API (amanhã).</summary>
    public DateOnly UltimoDiaAberto => Hoje.AddDays(1);

    public int RetencaoAnos => Math.Max(1, config.GetValue("Operacao:RetencaoMatriculasAnos", 5));

    private ApplicationDbContext Db() => new(opcoes, UtilizadorSistema.Instancia);

    /// <summary>Trabalho diário. Pode correr as vezes que for preciso: o resultado é o mesmo.</summary>
    public async Task ExecutarAsync(CancellationToken ct = default)
    {
        DateOnly primeiro;
        await using (var db = Db())
        {
            var ultimoFechado = await db.MatriculasD1.Where(m => m.FechadoEm != null).MaxAsync(m => (DateOnly?)m.Data, ct);
            primeiro = ultimoFechado?.AddDays(1) ?? await db.MatriculasD1.MinAsync(m => (DateOnly?)m.Data, ct) ?? Hoje;
        }
        if (primeiro < Hoje.AddDays(-MaxDiasRecuperar)) primeiro = Hoje.AddDays(-MaxDiasRecuperar);
        for (var dia = primeiro; dia < Hoje; dia = dia.AddDays(1)) await SincronizarAsync(dia, fechar: true, ct);
        await SincronizarAsync(Hoje, fechar: false, ct);
        var n = await SincronizarAsync(UltimoDiaAberto, fechar: false, ct);
        var apagados = await AplicarRetencaoAsync(ct);
        logger.LogInformation("MatriculasD1: plano de {Dia:yyyy-MM-dd} com {Servicos} serviço(s); {Apagados} registo(s) apagados pela retenção.", UltimoDiaAberto, n, apagados);
    }

    /// <summary>
    /// Depois de gravar matrículas: de hoje em diante atualiza o dia todo; num dia passado (correção do Admin) só os
    /// serviços indicados. Uma falha não anula a gravação: o job seguinte corrige.
    /// </summary>
    public async Task AtualizarAsync(DateOnly dia, IReadOnlyCollection<int> circulacoes, CancellationToken ct = default)
    {
        if (dia > UltimoDiaAberto || circulacoes.Count == 0) return;
        try
        {
            if (dia >= Hoje) { await SincronizarAsync(dia, fechar: false, ct); return; }
            await using var db = Db();
            var linhas = await db.MatriculasD1.Where(m => m.Data == dia && circulacoes.Contains(m.CirculacaoId)).ToListAsync(ct);
            var matriculas = await MatriculasAsync(db, dia, ct);
            foreach (var l in linhas) DefinirMatriculas(l, matriculas.GetValueOrDefault(l.CirculacaoId) ?? []);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "MatriculasD1: falhou a atualização de {Dia:yyyy-MM-dd}; o job diário volta a tentar.", dia);
        }
    }

    /// <returns>Serviços do dia (0 num dia já fechado).</returns>
    private async Task<int> SincronizarAsync(DateOnly dia, bool fechar, CancellationToken ct)
    {
        await Vez.WaitAsync(ct);
        try
        {
            await using var db = Db();
            var linhas = await db.MatriculasD1.Where(m => m.Data == dia).ToDictionaryAsync(m => m.CirculacaoId, ct);
            if (linhas.Values.Any(l => l.FechadoEm is not null)) return 0;

            var servicos = await new OperacaoService(db, config, solver, terminal, UtilizadorSistema.Instancia).ServicosAsync(dia, ct);
            var matriculas = await MatriculasAsync(db, dia, ct);
            var agora = relogio.GetUtcNow().UtcDateTime;
            var meiaNoite = dia.ToDateTime(TimeOnly.MinValue);
            foreach (var s in servicos)
            {
                if (!linhas.TryGetValue(s.CirculacaoId, out var l))
                    db.MatriculasD1.Add(l = new MatriculaD1 { Data = dia, CirculacaoId = s.CirculacaoId, GeradoEm = agora, AtualizadoEm = agora });
                (l.ViagemId, l.IdTic, l.Linha, l.OperadorId, l.Operador, l.Origem, l.Destino) =
                    (s.ViagemId, s.IdTic, s.Linha, s.OperadorId, s.Operador, s.Origem, s.Destino);
                (l.Entrada, l.Saida, l.RetiradoEm) = (meiaNoite.AddMinutes(s.Inicio), meiaNoite.AddMinutes(s.Fim), null);
                DefinirMatriculas(l, matriculas.GetValueOrDefault(s.CirculacaoId) ?? []);
            }
            var doDia = servicos.Select(s => s.CirculacaoId).ToHashSet();
            foreach (var l in linhas.Values.Where(l => !doDia.Contains(l.CirculacaoId))) l.RetiradoEm ??= agora;

            db.ChangeTracker.DetectChanges();
            foreach (var e in db.ChangeTracker.Entries<MatriculaD1>().Where(e => e.State == EntityState.Modified)) e.Entity.AtualizadoEm = agora;
            if (fechar) foreach (var e in db.ChangeTracker.Entries<MatriculaD1>()) e.Entity.FechadoEm = agora;
            await db.SaveChangesAsync(ct);
            return servicos.Count;
        }
        finally { Vez.Release(); }
    }

    private static async Task<Dictionary<int, List<PlanoViatura>>> MatriculasAsync(ApplicationDbContext db, DateOnly dia, CancellationToken ct) =>
        (await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia && p.Origem != OrigemMatricula.Simulacao)
            .OrderBy(p => p.Desdobramento).ThenBy(p => p.Id).ToListAsync(ct))
        .GroupBy(p => p.CirculacaoId).ToDictionary(g => g.Key, g => g.ToList());

    private static void DefinirMatriculas(MatriculaD1 l, List<PlanoViatura> viaturas)
    {
        l.Matricula = viaturas.FirstOrDefault()?.Matricula;
        var desdobramentos = viaturas.Skip(1).Select(v => v.Matricula).ToList();
        if (!l.Desdobramentos.SequenceEqual(desdobramentos)) l.Desdobramentos = desdobramentos;
    }

    private async Task<int> AplicarRetencaoAsync(CancellationToken ct)
    {
        var limite = Hoje.AddYears(-RetencaoAnos);
        await using var db = Db();
        return await db.MatriculasD1.Where(m => m.Data < limite).ExecuteDeleteAsync(ct)
            + await db.MatriculaRegistos.Where(m => m.Data < limite).ExecuteDeleteAsync(ct)
            + await db.PlanoViaturas.Where(m => m.Data < limite).ExecuteDeleteAsync(ct);
    }
}

[DisallowConcurrentExecution]
public class MatriculasD1Job(PlanoDiarioMatriculas plano) : IJob
{
    public async ValueTask Execute(IJobExecutionContext context, CancellationToken ct) => await plano.ExecutarAsync(ct);
}
