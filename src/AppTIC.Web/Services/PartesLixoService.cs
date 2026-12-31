using System.IO.Compression;
using System.Text.Json;
using AppTIC.Web.Data;
using AppTIC.Web.Infrastructure;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Cópia dos horários, percursos e calendários apagados de um plano, com os Ids que tinham.</summary>
public class PartesLixoConteudo
{
    public record HorarioLixo(int Id, int CirculacaoId, string Codigo, string? Designacao, TimeOnly? Chegada, TimeOnly? Partida, string? TripId,
        DateOnly? VigenciaInicio, DateOnly? VigenciaFim, OrigemHorario Origem, DateTime RegistadoEm, HoraCalculada Calculada = HoraCalculada.Nenhuma);
    public record PercursoLixo(int HorarioId, int Sequencia, int ParagemId);
    /// <param name="Datas">DateOnly.DayNumber (ocupa menos do que a data por extenso).</param>
    public record DiasLixo(int CirculacaoId, int HorarioId, List<int> Datas);
    public record FeriadoLixo(int FeriadoTipoId, bool Circula);
    public record ExcecaoLixo(DateOnly Data, bool Circula);
    public record LigacaoLixo(int HorarioId, DateOnly? De, DateOnly? Ate);
    public record CalendarioLixo(int Id, string OwnerId, string Descricao, int? OperadorId, DateOnly DataInicio, DateOnly DataFim, List<int> DiasSemana,
        Recorrencia Recorrencia, int? Intervalo, DateOnly? DataReferencia, List<int> Ocorrencias, List<FeriadoLixo> Feriados, List<ExcecaoLixo> Excecoes,
        List<LigacaoLixo> Ligacoes);
    /// <summary>Pedido de alteração que indicava um horário (ao apagar o horário, o pedido fica sem ele).</summary>
    public record PedidoLixo(int PedidoId, int HorarioId);

    public List<HorarioLixo> Horarios { get; set; } = [];
    public List<PercursoLixo> Percursos { get; set; } = [];
    public List<DiasLixo> Dias { get; set; } = [];
    public List<CalendarioLixo> Calendarios { get; set; } = [];
    public List<PedidoLixo> Pedidos { get; set; } = [];

    public bool Vazio => Horarios.Count + Percursos.Count + Dias.Count + Calendarios.Count == 0;

    public static async Task<PartesLixoConteudo> LerAsync(ApplicationDbContext db, int planoId, PartesPlano partes, CancellationToken ct = default)
    {
        var r = new PartesLixoConteudo();
        if (partes.HasFlag(PartesPlano.Horarios))
        {
            r.Horarios = await db.Horarios.IgnoreQueryFilters().Where(h => h.Circulacao!.PlanoOperacaoId == planoId).OrderBy(h => h.Id)
                .Select(h => new HorarioLixo(h.Id, h.CirculacaoId, h.Codigo, h.Designacao, h.Chegada, h.Partida, h.TripId, h.VigenciaInicio, h.VigenciaFim,
                    h.Origem, h.RegistadoEm, h.Calculada)).ToListAsync(ct);
            r.Pedidos = await db.Set<PedidoAlteracao>().IgnoreQueryFilters().Where(p => p.HorarioId != null && p.Horario!.Circulacao!.PlanoOperacaoId == planoId)
                .Select(p => new PedidoLixo(p.Id, p.HorarioId!.Value)).ToListAsync(ct);
        }
        if (partes.HasFlag(PartesPlano.Percursos))
            r.Percursos = await db.Percursos.IgnoreQueryFilters().Where(p => p.Horario!.Circulacao!.PlanoOperacaoId == planoId)
                .OrderBy(p => p.HorarioId).ThenBy(p => p.Sequencia).Select(p => new PercursoLixo(p.HorarioId, p.Sequencia, p.ParagemId)).ToListAsync(ct);
        if (partes.HasFlag(PartesPlano.Calendarios))
        {
            r.Dias = (await db.CirculacaoDias.IgnoreQueryFilters().Where(d => d.Circulacao!.PlanoOperacaoId == planoId)
                    .Select(d => new { d.CirculacaoId, d.HorarioId, d.Data }).ToListAsync(ct))
                .GroupBy(d => (d.CirculacaoId, d.HorarioId))
                .Select(g => new DiasLixo(g.Key.CirculacaoId, g.Key.HorarioId, g.Select(d => d.Data.DayNumber).Order().ToList())).ToList();
            var ligacoes = (await db.CalendarioHorarios.IgnoreQueryFilters().Where(l => l.Horario!.Circulacao!.PlanoOperacaoId == planoId)
                .OrderBy(l => l.Id).Select(l => new { l.CalendarioId, l.HorarioId, l.De, l.Ate }).ToListAsync(ct)).ToLookup(l => l.CalendarioId);
            var ids = ligacoes.Select(g => g.Key).ToList();
            r.Calendarios = (await db.Calendarios.IgnoreQueryFilters().AsNoTracking().AsSplitQuery().Include(c => c.Feriados).Include(c => c.Excecoes)
                    .Where(c => ids.Contains(c.Id)).OrderBy(c => c.Id).ToListAsync(ct))
                .Select(c => new CalendarioLixo(c.Id, c.OwnerId, c.Descricao, c.OperadorId, c.DataInicio, c.DataFim, c.DiasSemana, c.Recorrencia, c.Intervalo,
                    c.DataReferencia, c.Ocorrencias, c.Feriados.Select(f => new FeriadoLixo(f.FeriadoTipoId, f.Circula)).ToList(),
                    c.Excecoes.Select(x => new ExcecaoLixo(x.Data, x.Circula)).ToList(),
                    ligacoes[c.Id].Select(l => new LigacaoLixo(l.HorarioId, l.De, l.Ate)).ToList())).ToList();
        }
        return r;
    }

    public byte[] Comprimir()
    {
        using var ms = new MemoryStream();
        using (var gz = new GZipStream(ms, CompressionLevel.Optimal)) JsonSerializer.Serialize(gz, this);
        return ms.ToArray();
    }

    public static PartesLixoConteudo Descomprimir(byte[] dados)
    {
        using var gz = new GZipStream(new MemoryStream(dados), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<PartesLixoConteudo>(gz)!;
    }
}

/// <param name="AtuaisNoLixo">O plano já tinha destas partes, que trocaram para o lixo.</param>
/// <param name="Ignorados">Registos que não se puderam repor (circulação, horário ou paragem que já não existe).</param>
public record PartesRestauradas(int PlanoId, string Codigo, PartesPlano Partes, bool AtuaisNoLixo, int Ignorados);

/// <summary>Caixote de lixo das partes de um plano: listar, restaurar e apagar definitivamente.</summary>
public class PartesLixoService(ApplicationDbContext db, PlanoOperacaoService planos, GeracaoPlanoService geracao, IActivityLog log)
{
    private const int Bloco = 5000;

    public async Task<List<PartesLixoRow>> ListarAsync(CancellationToken ct = default)
    {
        // Sem o conteúdo, que pode ser grande.
        var lista = await db.PlanoPartesLixo.AsNoTracking().OrderByDescending(x => x.Id)
            .Select(x => new { x.Id, x.PlanoOperacaoId, x.Partes, x.Horarios, x.Percursos, x.Dias, x.ApagadoEm, x.ApagadoPor }).ToListAsync(ct);
        var ids = lista.Select(x => x.PlanoOperacaoId).Distinct().ToList();
        var porId = await db.PlanosOperacao.AsNoTracking().IgnoreQueryFilters().Include(p => p.Operador).Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return lista.Select(x => new PartesLixoRow(x.Id, porId[x.PlanoOperacaoId], x.Partes, new ContagemPartes(0, x.Horarios, x.Percursos, x.Dias),
            x.ApagadoEm, x.ApagadoPor)).ToList();
    }

    /// <summary>
    /// Repõe as partes no plano, com os Ids que tinham. As mesmas partes que o plano tenha agora vão para o lixo. O que já
    /// não tem onde ficar é ignorado e, nesse caso, a cópia continua no lixo. Null se a cópia não existir.
    /// </summary>
    public async Task<PartesRestauradas?> RestaurarAsync(int id, CancellationToken ct = default)
    {
        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var lixo = await db.PlanoPartesLixo.AsNoTracking().Include(x => x.PlanoOperacao).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (lixo is null) return null;
        var plano = lixo.PlanoOperacao!;
        if (plano.Estado == EstadoPlano.Lixo) throw new InvalidDataException($"O plano {plano.Codigo} está no caixote de lixo: restaure-o primeiro.");
        var dados = PartesLixoConteudo.Descomprimir(lixo.Conteudo);

        var (_, atuaisNoLixo) = await planos.MoverPartesParaLixoAsync(plano.Id, lixo.Partes, ct);
        db.ChangeTracker.Clear();

        var (repostos, ignorados) = (0, 0);
        List<T> Validos<T>(IEnumerable<T> origem, Func<T, bool> valido, Func<T, int>? peso = null)
        {
            var ok = new List<T>();
            foreach (var x in origem)
                if (valido(x)) { ok.Add(x); repostos += peso?.Invoke(x) ?? 1; }
                else ignorados += peso?.Invoke(x) ?? 1;
            return ok;
        }

        var circulacoes = (await db.Circulacoes.IgnoreQueryFilters().Where(c => c.PlanoOperacaoId == plano.Id).Select(c => c.Id).ToListAsync(ct)).ToHashSet();
        await InserirAsync(Validos(dados.Horarios, h => circulacoes.Contains(h.CirculacaoId)).Select(h => new Horario
        {
            Id = h.Id, CirculacaoId = h.CirculacaoId, Codigo = h.Codigo, Designacao = h.Designacao, Chegada = h.Chegada, Partida = h.Partida, TripId = h.TripId,
            VigenciaInicio = h.VigenciaInicio, VigenciaFim = h.VigenciaFim, Origem = h.Origem, RegistadoEm = h.RegistadoEm, Calculada = h.Calculada
        }), ct);

        // Horário → circulação, já com os que acabaram de ser repostos.
        var horarios = await db.Horarios.IgnoreQueryFilters().Where(h => h.Circulacao!.PlanoOperacaoId == plano.Id)
            .Select(h => new { h.Id, h.CirculacaoId }).ToDictionaryAsync(h => h.Id, h => h.CirculacaoId, ct);
        var paragens = (await db.Paragens.IgnoreQueryFilters().Select(p => p.Id).ToListAsync(ct)).ToHashSet();
        await InserirAsync(Validos(dados.Percursos, p => horarios.ContainsKey(p.HorarioId) && paragens.Contains(p.ParagemId))
            .Select(p => new PercursoParagem { HorarioId = p.HorarioId, Sequencia = p.Sequencia, ParagemId = p.ParagemId }), ct);
        await InserirAsync(Validos(dados.Dias, d => horarios.TryGetValue(d.HorarioId, out var c) && c == d.CirculacaoId, d => d.Datas.Count)
            .SelectMany(d => d.Datas.Select(n => new CirculacaoDia { CirculacaoId = d.CirculacaoId, HorarioId = d.HorarioId, Data = DateOnly.FromDayNumber(n) })), ct);
        await ReporCalendariosAsync(dados.Calendarios.Select(c => c with { Ligacoes = Validos(c.Ligacoes, l => horarios.ContainsKey(l.HorarioId)) })
            .Where(c => c.Ligacoes.Count > 0).ToList(), ct);
        if (repostos == 0)
            throw new InvalidDataException($"Não foi possível restaurar {lixo.Partes.Descrever()} do plano {plano.Codigo}: "
                + "os horários a que pertencem já não estão no plano. Restaure primeiro esses horários.");

        foreach (var g in dados.Pedidos.Where(p => horarios.ContainsKey(p.HorarioId)).GroupBy(p => p.HorarioId, p => p.PedidoId))
        {
            var pedidos = g.ToList();
            await db.Set<PedidoAlteracao>().IgnoreQueryFilters().Where(p => pedidos.Contains(p.Id) && p.HorarioId == null)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.HorarioId, g.Key), ct);
        }
        if (lixo.Partes.HasFlag(PartesPlano.Calendarios)) await geracao.AtualizarVigenteAsync(circulacoes, ct);
        if (ignorados == 0) await db.PlanoPartesLixo.Where(x => x.Id == id).ExecuteDeleteAsync(ct);
        await tx.CommitAsync(ct);

        await log.LogAsync(CategoriaRegisto.Plano, "Restaurar partes", $"Plano {plano.Codigo}: {lixo.Partes.Descrever()} restaurados do lixo"
            + (atuaisNoLixo ? "; os que o plano tinha foram para o lixo" : "") + (ignorados > 0 ? $"; {ignorados} registo(s) não repostos." : "."));
        return new PartesRestauradas(plano.Id, plano.Codigo, lixo.Partes, atuaisNoLixo, ignorados);
    }

    /// <summary>Apaga definitivamente a cópia que está no lixo. Devolve o código do plano (null se a cópia não existir).</summary>
    public async Task<string?> EliminarAsync(int id, CancellationToken ct = default)
    {
        var x = await db.PlanoPartesLixo.Where(x => x.Id == id).Select(x => new { x.Partes, Plano = x.PlanoOperacao! }).AsNoTracking().FirstOrDefaultAsync(ct);
        if (x is null) return null;
        await db.PlanoPartesLixo.Where(p => p.Id == id).ExecuteDeleteAsync(ct);
        await log.LogAsync(CategoriaRegisto.Plano, "Apagar partes definitivamente",
            $"Plano {x.Plano.Codigo}: {x.Partes.Descrever()} apagados definitivamente do lixo.", NivelRegisto.Aviso);
        return x.Plano.Codigo;
    }

    /// <summary>Repõe as regras apagadas. As que ainda existem (têm horários de outros planos) só recebem as ligações.</summary>
    private async Task ReporCalendariosAsync(List<PartesLixoConteudo.CalendarioLixo> calendarios, CancellationToken ct)
    {
        if (calendarios.Count == 0) return;
        var ids = calendarios.Select(c => c.Id).ToList();
        var existentes = (await db.Calendarios.IgnoreQueryFilters().Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct)).ToHashSet();
        var operadores = (await db.Operadores.IgnoreQueryFilters().Select(o => o.Id).ToListAsync(ct)).ToHashSet();
        var donos = (await db.Users.Select(u => u.Id).ToListAsync(ct)).ToHashSet();
        await InserirAsync(calendarios.Where(c => !existentes.Contains(c.Id)).Select(c => new Calendario
        {
            // Sem dono (login apagado entretanto), fica com o de quem restaura.
            Id = c.Id, OwnerId = donos.Contains(c.OwnerId) ? c.OwnerId : string.Empty, Descricao = c.Descricao,
            OperadorId = c.OperadorId is { } o && operadores.Contains(o) ? o : null, DataInicio = c.DataInicio, DataFim = c.DataFim, DiasSemana = c.DiasSemana,
            Recorrencia = c.Recorrencia, Intervalo = c.Intervalo, DataReferencia = c.DataReferencia, Ocorrencias = c.Ocorrencias,
            Feriados = c.Feriados.Select(f => new CalendarioFeriado { FeriadoTipoId = f.FeriadoTipoId, Circula = f.Circula }).ToList(),
            Excecoes = c.Excecoes.Select(x => new CalendarioExcecao { Data = x.Data, Circula = x.Circula }).ToList()
        }), ct);
        await InserirAsync(calendarios.SelectMany(c => c.Ligacoes.Select(l =>
            new CalendarioHorario { CalendarioId = c.Id, HorarioId = l.HorarioId, De = l.De, Ate = l.Ate })), ct);
    }

    /// <summary>Insere em blocos, sem deixar as entidades no contexto (um plano pode ter centenas de milhares de dias).</summary>
    private async Task InserirAsync<T>(IEnumerable<T> entidades, CancellationToken ct) where T : class
    {
        foreach (var bloco in entidades.Chunk(Bloco))
        {
            db.AddRange(bloco);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();
        }
    }
}
