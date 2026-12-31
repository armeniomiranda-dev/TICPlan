using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Circulação com dias no ano do plano a gerar que ainda não pertence a um plano desse ano.</summary>
public record CandidataPlano(int Id, string OwnerId, string ViagemId, int? PlanoId, bool TemDiasForaDoAno);

/// <summary>O que fazer às candidatas: passar inteiras para o plano, separar os dias do ano, ou deixar (ID de viagem já no plano).</summary>
public record DistribuicaoPlano(List<int> Associar, List<int> Separar, List<CandidataPlano> Conflitos);

/// <summary>Operador/grupo na página de geração: plano em vigor do ano (se existir) e circulações a associar.</summary>
public record LinhaGeracaoPlano(int TitularId, string Nome, bool EGrupo, PlanoOperacao? EmVigor, string Codigo, int JaNoPlano,
    int Associar, int Separar, IReadOnlyList<string> Conflitos)
{
    public int Total => Associar + Separar;
}

public record ResultadoGeracaoPlano(List<PlanoOperacao> Planos, int Criados, int Associadas, int Separadas, int Conflitos);

/// <summary>
/// Gera os planos de operação de um ano a partir das circulações já registadas: cada operador/grupo fica com o plano em
/// vigor do ano (criado se não existir) e as suas circulações com dias nesse ano passam para esse plano.
/// Uma circulação com dias também noutros anos é separada: os dias do ano vão para uma cópia no plano e os restantes
/// ficam na circulação original, que entra no plano do outro ano quando este for gerado.
/// </summary>
public class GeracaoPlanoService(ApplicationDbContext db, PlanoOperacaoService planos, IActivityLog log)
{
    /// <summary>Pré-visualização por operador/grupo (todos, ou só um). Não altera nada.</summary>
    public async Task<List<LinhaGeracaoPlano>> PreverAsync(int ano, int? titular = null, CancellationToken ct = default)
    {
        ValidarAno(ano);
        var titulares = await db.Operadores.Where(o => o.GrupoId == null && (titular == null || o.Id == titular))
            .OrderBy(o => o.Abreviatura ?? o.Designacao)
            .Select(o => new { o.Id, Nome = o.Abreviatura ?? o.Designacao, o.EGrupo }).ToListAsync(ct);
        var emVigor = (await planos.EmVigorAsync(ano, null, ct)).ToDictionary(p => p.OperadorId);
        var ultimos = await db.PlanosOperacao.Where(p => p.Ano == ano).GroupBy(p => p.OperadorId)
            .Select(g => new { g.Key, Numero = g.Max(p => p.Numero) }).ToDictionaryAsync(x => x.Key, x => x.Numero, ct);

        var linhas = new List<LinhaGeracaoPlano>();
        foreach (var t in titulares)
        {
            var plano = emVigor.GetValueOrDefault(t.Id);
            var d = await DistribuirAsync(ano, t.Id, plano?.Id, ct);
            linhas.Add(new LinhaGeracaoPlano(t.Id, t.Nome, t.EGrupo, plano,
                plano?.Codigo ?? PlanoOperacao.Formatar(ano, t.Id, ultimos.GetValueOrDefault(t.Id) + 1),
                plano is null ? 0 : await planos.ContarCirculacoesAsync(plano.Id, ct),
                d.Associar.Count, d.Separar.Count, d.Conflitos.Select(c => c.ViagemId).ToList()));
        }
        return linhas;
    }

    /// <summary>Cria (ou completa) os planos do ano dos operadores/grupos indicados, numa só transação.</summary>
    public async Task<ResultadoGeracaoPlano> GerarAsync(int ano, IReadOnlyCollection<int> titulares, CancellationToken ct = default)
    {
        ValidarAno(ano);
        var pedidos = titulares.Distinct().ToList();
        if (pedidos.Count == 0) throw new InvalidDataException("Escolha pelo menos um operador ou grupo.");
        if (await db.Operadores.CountAsync(o => pedidos.Contains(o.Id) && o.GrupoId == null, ct) != pedidos.Count)
            throw new InvalidDataException("Operador inválido: os operadores de um grupo ficam no plano do grupo.");

        var gerados = new List<PlanoOperacao>();
        int criados = 0, associadas = 0, separadas = 0, conflitos = 0;
        var resumo = new List<string>();
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            foreach (var t in pedidos)
            {
                var existia = await planos.EmVigorDoTitularAsync(ano, t, ct) is not null;
                var plano = await planos.ResolverAsync(new DestinoPlano(ModoPlano.ImportarNoSelecionado, ano, null), t,
                    "gerado a partir das circulações existentes", ct);
                if (!existia) criados++;
                var d = await DistribuirAsync(ano, t, plano.Id, ct);
                var agora = DateTime.UtcNow;
                await db.Circulacoes.IgnoreQueryFilters().Where(c => d.Associar.Contains(c.Id)).ExecuteUpdateAsync(s => s
                    .SetProperty(c => c.PlanoOperacaoId, plano.Id).SetProperty(c => c.AtualizadoEm, agora), ct);
                await SepararAsync(d.Separar, plano, ct);
                gerados.Add(plano);
                associadas += d.Associar.Count;
                separadas += d.Separar.Count;
                conflitos += d.Conflitos.Count;
                resumo.Add($"{plano.Codigo}: {d.Associar.Count} associada(s), {d.Separar.Count} separada(s), {d.Conflitos.Count} em conflito");
            }
            await tx.CommitAsync(ct);
        }
        await log.LogAsync(CategoriaRegisto.Plano, "Gerar plano", $"Planos de {ano}: {criados} criado(s). "
            + (resumo.Count <= 10 ? string.Join("; ", resumo) + "."
                : $"{gerados.Count} planos: {associadas} associada(s), {separadas} separada(s), {conflitos} em conflito."),
            conflitos > 0 ? NivelRegisto.Aviso : NivelRegisto.Info);
        return new ResultadoGeracaoPlano(gerados, criados, associadas, separadas, conflitos);
    }

    // ---- Associação pelo calendário ----

    /// <summary>O mesmo serviço (operador e ID de viagem) nos vários planos: uma circulação por ano, e talvez uma sem plano.</summary>
    public IQueryable<Circulacao> MesmoServico(Circulacao c) =>
        db.Circulacoes.Where(x => x.OwnerId == c.OwnerId && x.OperadorId == c.OperadorId && x.ViagemId == c.ViagemId);

    /// <summary>
    /// Marca dias de circulação. O ano de cada dia determina o plano: os dias vão para a circulação deste serviço no
    /// plano em vigor desse ano; o plano e a circulação são criados se ainda não existirem.
    /// </summary>
    public async Task MarcarDiasAsync(Circulacao c, IReadOnlyCollection<DateOnly> dias, CancellationToken ct = default)
    {
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        foreach (var g in dias.GroupBy(d => d.Year).OrderBy(g => g.Key))
        {
            var id = await CirculacaoDoAnoAsync(c, g.Key, ct);
            var (min, max) = (g.Min(), g.Max());
            var existentes = (await db.CirculacaoDias.Where(d => d.CirculacaoId == id && d.Data >= min && d.Data <= max)
                .Select(d => d.Data).ToListAsync(ct)).ToHashSet();
            db.CirculacaoDias.AddRange(g.Distinct().Where(d => !existentes.Contains(d)).Select(d => new CirculacaoDia { CirculacaoId = id, Data = d }));
            await db.SaveChangesAsync(ct);
        }
        if (tx is not null) await tx.CommitAsync(ct);
    }

    /// <summary>Desmarca dias em todos os planos deste serviço.</summary>
    public async Task DesmarcarDiasAsync(Circulacao c, IReadOnlyCollection<DateOnly> dias, CancellationToken ct = default)
    {
        var ids = await MesmoServico(c).Select(x => x.Id).ToListAsync(ct);
        await db.CirculacaoDias.Where(d => ids.Contains(d.CirculacaoId) && dias.Contains(d.Data)).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// Define as horas no TIC de um período nesta circulação (com HorariosTic carregados) e, na parte que lhes toca, nas do
    /// mesmo serviço nos planos de outros anos. Fica por gravar (SaveChanges do chamador).
    /// </summary>
    public async Task DefinirHorarioAsync(Circulacao c, DateOnly inicio, DateOnly fim, TimeOnly? chegada, TimeOnly? partida,
        DateOnly hoje, CancellationToken ct = default)
    {
        HorariosTic.Definir(c, inicio, fim, chegada, partida, OrigemHorario.Manual, hoje);
        foreach (var x in await MesmoServico(c).Where(x => x.Id != c.Id).Include(x => x.HorariosTic).Include(x => x.PlanoOperacao).ToListAsync(ct))
        {
            var (i, f) = x.PlanoOperacao is { } p ? PlanoOperacaoService.LimitarAoAno(p.Ano, inicio, fim) : (inicio, fim);
            if (i <= f) HorariosTic.Definir(x, i, f, chegada, partida, OrigemHorario.Manual, hoje);
        }
    }

    private async Task<int> CirculacaoDoAnoAsync(Circulacao c, int ano, CancellationToken ct)
    {
        ValidarAno(ano);
        var servico = await MesmoServico(c).Select(x => new { x.Id, x.PlanoOperacaoId, Ano = x.PlanoOperacao != null ? x.PlanoOperacao.Ano : (int?)null })
            .ToListAsync(ct);
        if (servico.FirstOrDefault(x => x.Ano == ano) is { } doAno) return doAno.Id;

        var plano = await planos.GarantirAsync(ano, c.OperadorId, $"calendário da circulação {c.ViagemId}", ct);
        if (await db.Circulacoes.AnyAsync(x => x.PlanoOperacaoId == plano.Id && x.OwnerId == c.OwnerId && x.ViagemId == c.ViagemId, ct))
            throw new InvalidDataException($"O plano {plano.Codigo} já tem uma circulação {c.ViagemId} de outro operador do grupo.");
        var semPlano = servico.FirstOrDefault(x => x.PlanoOperacaoId is null);
        if (semPlano is not null)
        {
            var (jan1, dez31) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
            if (!await db.CirculacaoDias.AnyAsync(d => d.CirculacaoId == semPlano.Id && (d.Data < jan1 || d.Data > dez31), ct))
            {
                await db.Circulacoes.IgnoreQueryFilters().Where(x => x.Id == semPlano.Id).ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.PlanoOperacaoId, plano.Id).SetProperty(x => x.AtualizadoEm, DateTime.UtcNow), ct);
                return semPlano.Id;
            }
        }
        var origem = semPlano?.Id ?? c.Id;
        return (await SepararAsync([origem], plano, ct))[origem];
    }

    private async Task<DistribuicaoPlano> DistribuirAsync(int ano, int titular, int? planoId, CancellationToken ct)
    {
        var (jan1, dez31) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
        // O filtro global já exclui as circulações de planos substituídos ou no lixo.
        var candidatas = await db.Circulacoes
            .Where(c => (c.Operador!.GrupoId ?? c.OperadorId) == titular
                && (c.PlanoOperacaoId == null || c.PlanoOperacao!.Ano != ano)
                && c.Dias.Any(d => d.Data >= jan1 && d.Data <= dez31))
            .Select(c => new CandidataPlano(c.Id, c.OwnerId, c.ViagemId, c.PlanoOperacaoId, c.Dias.Any(d => d.Data < jan1 || d.Data > dez31)))
            .ToListAsync(ct);
        var noPlano = planoId is null ? []
            : await db.Circulacoes.Where(c => c.PlanoOperacaoId == planoId).Select(c => new { c.OwnerId, c.ViagemId }).ToListAsync(ct);
        return Distribuir(candidatas, noPlano.Select(x => (x.OwnerId, x.ViagemId)));
    }

    /// <summary>O ID de viagem é único em cada plano (por login): as repetidas ficam em conflito; as sem plano têm prioridade.</summary>
    public static DistribuicaoPlano Distribuir(IEnumerable<CandidataPlano> candidatas, IEnumerable<(string OwnerId, string ViagemId)> noPlano)
    {
        var usados = noPlano.ToHashSet();
        var d = new DistribuicaoPlano([], [], []);
        foreach (var c in candidatas.OrderBy(c => c.PlanoId is null ? 0 : 1).ThenBy(c => c.Id))
        {
            if (!usados.Add((c.OwnerId, c.ViagemId))) d.Conflitos.Add(c);
            else if (c.TemDiasForaDoAno) d.Separar.Add(c.Id);
            else d.Associar.Add(c.Id);
        }
        return d;
    }

    /// <summary>Move os dias do ano (com viaturas planeadas e serviços registados nesses dias) para cópias no plano.</summary>
    /// <returns>Id da original → Id da cópia.</returns>
    private async Task<Dictionary<int, int>> SepararAsync(List<int> ids, PlanoOperacao plano, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var (jan1, dez31) = (PlanoOperacao.InicioAno(plano.Ano), PlanoOperacao.FimAno(plano.Ano));
        var originais = await db.Circulacoes.AsNoTracking().AsSplitQuery().Where(c => ids.Contains(c.Id))
            .Include(c => c.Dias).Include(c => c.Percurso).Include(c => c.HorariosTic).ToListAsync(ct);
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var copias = originais.Select(c => (Original: c.Id, Copia: CopiaParaOAno(c, plano.Ano, plano.Id, hoje))).ToList();
        db.Circulacoes.AddRange(copias.Select(x => x.Copia));
        await db.SaveChangesAsync(ct);

        await db.CirculacaoDias.Where(d => ids.Contains(d.CirculacaoId) && d.Data >= jan1 && d.Data <= dez31).ExecuteDeleteAsync(ct);
        foreach (var (original, copia) in copias)
        {
            await db.PlanoViaturas.Where(v => v.CirculacaoId == original && v.Data >= jan1 && v.Data <= dez31)
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.CirculacaoId, copia.Id), ct);
            await db.Set<EstadiaServico>().Where(e => e.CirculacaoId == original && e.Data >= jan1 && e.Data <= dez31)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.CirculacaoId, (int?)copia.Id), ct);
        }
        return copias.ToDictionary(x => x.Original, x => x.Copia.Id);
    }

    /// <summary>
    /// Cópia da circulação só com os dias do ano e as horas no TIC desse período. Mantém o ID de viagem, o ID TIC e a
    /// declaração: é o mesmo serviço, noutro plano.
    /// </summary>
    public static Circulacao CopiaParaOAno(Circulacao c, int ano, int planoId, DateOnly hoje)
    {
        var (jan1, dez31) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
        var copia = new Circulacao
        {
            OwnerId = c.OwnerId, OperadorId = c.OperadorId, LinhaId = c.LinhaId, DesignacaoLinha = c.DesignacaoLinha,
            Ambito = c.Ambito, Categoria = c.Categoria, Autorizacao = c.Autorizacao, AutorizacaoValidade = c.AutorizacaoValidade,
            DeclaracaoCapacidade = c.DeclaracaoCapacidade, IdDcp = c.IdDcp, DeclaracaoId = c.DeclaracaoId, ViagemId = c.ViagemId,
            IdTic = c.IdTic, OrigemId = c.OrigemId, DestinoId = c.DestinoId, Chegada = c.Chegada, Partida = c.Partida,
            TempoEmbarqueMinutos = c.TempoEmbarqueMinutos, Comentarios = c.Comentarios, GtfsFeedId = c.GtfsFeedId,
            ImportacaoId = c.ImportacaoId, PlanoOperacaoId = planoId,
            Dias = c.Dias.Where(d => d.Data >= jan1 && d.Data <= dez31).Select(d => new CirculacaoDia { Data = d.Data }).ToList(),
            Percurso = c.Percurso.Select(p => new PercursoParagem { Sequencia = p.Sequencia, ParagemId = p.ParagemId }).ToList(),
            HorariosTic = c.HorariosTic.Where(h => h.DataInicio <= dez31 && h.DataFim >= jan1).Select(h => new CirculacaoHorarioTic
            {
                DataInicio = h.DataInicio < jan1 ? jan1 : h.DataInicio, DataFim = h.DataFim > dez31 ? dez31 : h.DataFim,
                Chegada = h.Chegada, Partida = h.Partida, Origem = h.Origem, RegistadoEm = h.RegistadoEm
            }).ToList()
        };
        HorariosTic.AtualizarVigente(copia, hoje);
        return copia;
    }

    private static void ValidarAno(int ano)
    {
        if (ano is < 2000 or > 2100) throw new InvalidDataException($"Ano inválido: {ano}.");
    }
}
