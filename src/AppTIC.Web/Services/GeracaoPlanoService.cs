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
    /// Marca dias de circulação com um horário (com o percurso carregado); os dias já marcados passam para esse horário.
    /// O ano de cada dia determina o plano: os dias vão para a circulação deste serviço no plano em vigor desse ano; o
    /// plano, a circulação e o horário nessa circulação são criados se ainda não existirem. Os dias fora da vigência do
    /// horário não se marcam.
    /// </summary>
    public async Task MarcarDiasAsync(Circulacao c, IReadOnlyCollection<DateOnly> dias, Horario horario, CancellationToken ct = default)
    {
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var alteradas = new List<int>();
        foreach (var doAno in dias.Where(horario.Vigente).GroupBy(d => d.Year).OrderBy(g => g.Key))
        {
            var id = await CirculacaoDoAnoAsync(c, doAno.Key, ct);
            var destino = await HorarioNaCirculacaoAsync(id, horario, ct);
            var horarioId = destino.Id;
            var g = doAno.Where(destino.Vigente).ToList();
            if (g.Count == 0) continue;
            var (min, max) = (g.Min(), g.Max());
            var existentes = await db.CirculacaoDias.AsNoTracking().Where(d => d.CirculacaoId == id && d.Data >= min && d.Data <= max)
                .ToDictionaryAsync(d => d.Data, d => d.HorarioId, ct);
            var mudar = g.Where(d => existentes.TryGetValue(d, out var h) && h != horarioId).ToList();
            if (mudar.Count > 0)
                await db.CirculacaoDias.Where(d => d.CirculacaoId == id && mudar.Contains(d.Data)).ExecuteUpdateAsync(s => s.SetProperty(d => d.HorarioId, horarioId), ct);
            var novos = g.Distinct().Where(d => !existentes.ContainsKey(d)).Select(d => new CirculacaoDia { CirculacaoId = id, HorarioId = horarioId, Data = d }).ToList();
            db.CirculacaoDias.AddRange(novos);
            await db.SaveChangesAsync(ct);
            // Os dias também se apagam e mudam sem passar pelo contexto: não ficam seguidos.
            foreach (var d in novos) db.Entry(d).State = EntityState.Detached;
            alteradas.Add(id);
        }
        await AtualizarVigenteAsync(alteradas, ct);
        if (tx is not null) await tx.CommitAsync(ct);
    }

    /// <summary>Desmarca dias em todos os planos deste serviço.</summary>
    public async Task DesmarcarDiasAsync(Circulacao c, IReadOnlyCollection<DateOnly> dias, CancellationToken ct = default)
    {
        if (dias.Count == 0) return;
        var ids = await MesmoServico(c).Select(x => x.Id).ToListAsync(ct);
        await db.CirculacaoDias.Where(d => ids.Contains(d.CirculacaoId) && dias.Contains(d.Data)).ExecuteDeleteAsync(ct);
        await AtualizarVigenteAsync(ids, ct);
    }

    /// <summary>O mesmo horário (horas, trip_id e percurso) noutra circulação do serviço; é copiado se não existir.</summary>
    private async Task<Horario> HorarioNaCirculacaoAsync(int circulacaoId, Horario h, CancellationToken ct)
    {
        if (h.CirculacaoId == circulacaoId && h.Id != 0) return h;
        var c = await db.Circulacoes.Include(x => x.Horarios).ThenInclude(x => x.Percurso).FirstAsync(x => x.Id == circulacaoId, ct);
        var antes = c.Horarios.Count;
        var destino = HorarioRegras.Obter(c, h.Chegada, h.Partida, h.TripId, HorarioRegras.Paragens(h), h.Origem, calculada: h.Calculada);
        if (c.Horarios.Count > antes)
        {
            if (h.Codigo.Length > 0 && c.Horarios.All(x => x == destino || x.Codigo != h.Codigo)) destino.Codigo = h.Codigo;
            (destino.Designacao, destino.VigenciaInicio, destino.VigenciaFim) = (h.Designacao, h.VigenciaInicio, h.VigenciaFim);
            await db.SaveChangesAsync(ct);
        }
        return destino;
    }

    /// <summary>
    /// Muda as horas no TIC de um período, em todos os planos do serviço: os dias desse período passam para um horário com
    /// as horas novas e o percurso que tinham. Os outros dias ficam como estão, e os calendários ligados aos horários
    /// antigos passam para os novos só nesse período.
    /// </summary>
    /// <param name="tripId">trip_id das horas novas; "" = sem trip_id; null = mantém o que cada dia tinha.</param>
    /// <returns>Dias alterados.</returns>
    public async Task<int> DefinirHorarioAsync(Circulacao c, DateOnly inicio, DateOnly fim, TimeOnly? chegada, TimeOnly? partida,
        string? tripId = null, CancellationToken ct = default)
    {
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var servico = await MesmoServico(c).Include(x => x.Horarios).ThenInclude(h => h.Percurso).ToListAsync(ct);
        var ids = servico.Select(x => x.Id).ToList();
        var usados = await db.CirculacaoDias.Where(d => ids.Contains(d.CirculacaoId) && d.Data >= inicio && d.Data <= fim)
            .GroupBy(d => d.HorarioId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.N, ct);
        if (usados.Count == 0)
            throw new InvalidDataException($"A circulação {c.ViagemId} não se realiza entre {inicio:dd/MM/yyyy} e {fim:dd/MM/yyyy}: marque primeiro os dias no calendário.");
        var horarioIds = servico.SelectMany(x => x.Horarios).Select(h => h.Id).ToList();
        var ligacoes = await db.CalendarioHorarios.Include(l => l.Calendario).Where(l => horarioIds.Contains(l.HorarioId)
            && l.Calendario!.DataInicio <= fim && l.Calendario.DataFim >= inicio
            && (l.De == null || l.De <= fim) && (l.Ate == null || l.Ate >= inicio)).ToListAsync(ct);

        var novoTrip = string.IsNullOrWhiteSpace(tripId) ? null : tripId.Trim();
        var trocas = new List<(Horario Antigo, Horario Novo)>();
        foreach (var x in servico)
            foreach (var h in x.Horarios.Where(h => usados.ContainsKey(h.Id) || ligacoes.Any(l => l.HorarioId == h.Id)).ToList())
            {
                var (ch, pt, calculada) = HorarioRegras.Ajustar(h, chegada, partida);
                var novo = HorarioRegras.Obter(x, ch, pt, tripId is null ? h.TripId : novoTrip, HorarioRegras.Paragens(h), OrigemHorario.Manual, calculada: calculada);
                if (novo == h) continue;
                if (novo.Id == 0 && trocas.All(t => t.Novo != novo))
                {
                    novo.Designacao ??= h.Designacao;
                    (novo.VigenciaInicio, novo.VigenciaFim) = (h.VigenciaInicio, h.VigenciaFim);
                }
                trocas.Add((h, novo));
            }
        await db.SaveChangesAsync(ct);

        // Uma só instrução por horário antigo, com os dias escolhidos antes, para um dia não ser trocado duas vezes.
        var dias = await db.CirculacaoDias.AsNoTracking().Where(d => ids.Contains(d.CirculacaoId) && d.Data >= inicio && d.Data <= fim)
            .Select(d => new { d.CirculacaoId, d.Data, d.HorarioId }).ToListAsync(ct);
        foreach (var (antigo, novo) in trocas)
        {
            var datas = dias.Where(d => d.HorarioId == antigo.Id).Select(d => d.Data).ToList();
            if (datas.FirstOrDefault(d => !novo.Vigente(d)) is var fora && fora != default)
                throw new InvalidDataException($"O horário {HorarioRegras.Descrever(novo)} já existe e a sua vigência ({HorarioRegras.DescreverVigencia(novo.VigenciaInicio, novo.VigenciaFim)}) não inclui {fora:dd/MM/yyyy}: altere primeiro a vigência.");
            if (datas.Count > 0)
                await db.CirculacaoDias.Where(d => d.CirculacaoId == antigo.CirculacaoId && datas.Contains(d.Data))
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.HorarioId, novo.Id), ct);
        }
        foreach (var l in ligacoes)
            if (trocas.FirstOrDefault(t => t.Antigo.Id == l.HorarioId) is { Novo: { } novo })
                db.CalendarioHorarios.AddRange(DividirLigacao(l, novo.Id, inicio, fim));
        await db.SaveChangesAsync(ct);

        await LimparHorariosAsync(trocas.Select(t => t.Antigo.Id).ToList(), ct);
        await AtualizarVigenteAsync(ids, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return usados.Values.Sum();
    }

    /// <summary>
    /// Passa a parte [inicio, fim] de uma ligação ao calendário para outro horário. A ligação existente fica com essa parte
    /// e devolvem-se as que sobram, antes e depois, com o horário que tinha.
    /// </summary>
    public static List<CalendarioHorario> DividirLigacao(CalendarioHorario l, int novoHorarioId, DateOnly inicio, DateOnly fim)
    {
        var (de, ate) = (l.De ?? l.Calendario!.DataInicio, l.Ate ?? l.Calendario!.DataFim);
        var resto = new List<CalendarioHorario>();
        if (inicio > de) resto.Add(new CalendarioHorario { CalendarioId = l.CalendarioId, HorarioId = l.HorarioId, De = l.De, Ate = inicio.AddDays(-1) });
        if (fim < ate) resto.Add(new CalendarioHorario { CalendarioId = l.CalendarioId, HorarioId = l.HorarioId, De = fim.AddDays(1), Ate = l.Ate });
        if (inicio > de) l.De = inicio;
        if (fim < ate) l.Ate = fim;
        l.HorarioId = novoHorarioId;
        return resto;
    }

    /// <summary>A circulação deixa de se realizar a partir de uma data, em todos os planos: apaga os dias e encurta os calendários.</summary>
    public async Task<int> TerminarAsync(Circulacao c, DateOnly desde, CancellationToken ct = default)
    {
        var ids = await MesmoServico(c).Select(x => x.Id).ToListAsync(ct);
        var dias = await db.CirculacaoDias.Where(d => ids.Contains(d.CirculacaoId) && d.Data >= desde).ExecuteDeleteAsync(ct);
        var ligacoes = await db.CalendarioHorarios.Include(l => l.Calendario).Where(l => ids.Contains(l.Horario!.CirculacaoId)
            && l.Calendario!.DataFim >= desde && (l.Ate == null || l.Ate >= desde)).ToListAsync(ct);
        foreach (var l in ligacoes)
            if ((l.De ?? l.Calendario!.DataInicio) >= desde) db.CalendarioHorarios.Remove(l);
            else l.Ate = desde.AddDays(-1);
        await db.SaveChangesAsync(ct);
        await AtualizarVigenteAsync(ids, ct);
        return dias;
    }

    /// <summary>Apaga, dos horários indicados, os que já não têm dias nem calendários (a circulação fica sempre com um).</summary>
    public async Task LimparHorariosAsync(IReadOnlyCollection<int> horarioIds, CancellationToken ct = default)
    {
        var vazios = await db.Horarios.IgnoreQueryFilters().AsNoTracking()
            .Where(h => horarioIds.Contains(h.Id) && !h.Dias.Any() && !db.CalendarioHorarios.Any(l => l.HorarioId == h.Id))
            .Select(h => new { h.Id, h.CirculacaoId, Total = h.Circulacao!.Horarios.Count }).ToListAsync(ct);
        // Se todos os da circulação estiverem vazios, fica o mais recente.
        var apagar = vazios.GroupBy(h => h.CirculacaoId)
            .SelectMany(g => g.OrderBy(h => h.Id).Take(g.Count() == g.First().Total ? g.Count() - 1 : g.Count())).Select(h => h.Id).ToList();
        foreach (var e in db.ChangeTracker.Entries<Horario>().Where(e => apagar.Contains(e.Entity.Id)).ToList())
        {
            foreach (var p in e.Entity.Percurso.ToList()) db.Entry(p).State = EntityState.Detached;
            e.State = EntityState.Detached;
        }
        await db.Percursos.IgnoreQueryFilters().Where(p => apagar.Contains(p.HorarioId)).ExecuteDeleteAsync(ct);
        await db.Horarios.IgnoreQueryFilters().Where(h => apagar.Contains(h.Id)).ExecuteDeleteAsync(ct);
    }

    /// <summary>Importações, depois de gravar: retira os horários importados antes que ficaram sem dias e atualiza as horas em vigor.</summary>
    public async Task ConcluirImportacaoAsync(IReadOnlyCollection<(Circulacao Circulacao, Horario Horario)> importadas, CancellationToken ct = default)
    {
        await LimparHorariosAsync(importadas.SelectMany(x => x.Circulacao.Horarios
            .Where(h => h.Id != x.Horario.Id && h.Origem != OrigemHorario.Manual).Select(h => h.Id)).ToList(), ct);
        await AtualizarVigenteAsync(importadas.Select(x => x.Circulacao.Id).ToList(), ct);
    }

    /// <summary>
    /// Importações: horário manual de cada dia a substituir (os dias com horas editadas à mão mantêm-nas), por circulação.
    /// </summary>
    public async Task<ILookup<int, (DateOnly Data, int HorarioId)>> DiasManuaisAsync(IReadOnlyCollection<int> circulacaoIds, CancellationToken ct = default) =>
        (await db.CirculacaoDias.AsNoTracking().Where(d => circulacaoIds.Contains(d.CirculacaoId) && d.Horario!.Origem == OrigemHorario.Manual)
            .Select(d => new { d.CirculacaoId, d.Data, d.HorarioId }).ToListAsync(ct))
        .ToLookup(d => d.CirculacaoId, d => (d.Data, d.HorarioId));

    /// <summary>Atualiza as cópias na circulação: horas do horário em vigor e trip_id de todos os horários.</summary>
    public async Task AtualizarVigenteAsync(IReadOnlyCollection<int> circulacaoIds, CancellationToken ct = default)
    {
        var hoje = DateOnly.FromDateTime(DateTime.Today);
        var horarios = (await db.Horarios.IgnoreQueryFilters().AsNoTracking().Where(h => circulacaoIds.Contains(h.CirculacaoId))
            .Select(h => new
            {
                h.Id, h.CirculacaoId, h.Chegada, h.Partida, h.TripId,
                Proximo = h.Dias.Where(d => d.Data >= hoje).Min(d => (DateOnly?)d.Data), Ultimo = h.Dias.Max(d => (DateOnly?)d.Data)
            }).ToListAsync(ct)).ToLookup(h => h.CirculacaoId);
        foreach (var c in await db.Circulacoes.IgnoreQueryFilters().Where(c => circulacaoIds.Contains(c.Id)).ToListAsync(ct))
        {
            if (HorarioRegras.EmVigor(horarios[c.Id], h => h.Proximo, h => h.Ultimo, h => h.Id) is not { } vigor) continue;
            (c.Chegada, c.Partida) = (vigor.Chegada, vigor.Partida);
            var trips = horarios[c.Id].OrderBy(h => h.Id).Select(h => h.TripId).OfType<string>().Distinct().ToList();
            if (!c.TripIds.SequenceEqual(trips)) c.TripIds = trips;
        }
        await db.SaveChangesAsync(ct);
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
            .Include(c => c.Dias).Include(c => c.Horarios).ThenInclude(h => h.Percurso).ToListAsync(ct);
        var copias = originais.Select(c => (Original: c.Id, Copia: CopiaParaOAno(c, plano.Ano, plano.Id))).ToList();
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
        await AtualizarVigenteAsync([.. ids, .. copias.Select(x => x.Copia.Id)], ct);
        return copias.ToDictionary(x => x.Original, x => x.Copia.Id);
    }

    /// <summary>
    /// Cópia da circulação só com os dias do ano e os horários desses dias. Mantém o ID de viagem, o ID TIC e a
    /// declaração: é o mesmo serviço, noutro plano.
    /// </summary>
    public static Circulacao CopiaParaOAno(Circulacao c, int ano, int planoId)
    {
        var (jan1, dez31) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
        var dias = c.Dias.Where(d => d.Data >= jan1 && d.Data <= dez31).ToList();
        var horarios = c.Horarios.Where(h => dias.Any(d => d.HorarioId == h.Id)).ToDictionary(h => h.Id, h => new Horario
        {
            Codigo = h.Codigo, Designacao = h.Designacao, Chegada = h.Chegada, Partida = h.Partida, Calculada = h.Calculada, TripId = h.TripId,
            VigenciaInicio = h.VigenciaInicio, VigenciaFim = h.VigenciaFim, Origem = h.Origem, RegistadoEm = h.RegistadoEm, Percurso = HorarioRegras.Percurso(HorarioRegras.Paragens(h))
        });
        return new Circulacao
        {
            OwnerId = c.OwnerId, OperadorId = c.OperadorId, LinhaId = c.LinhaId, DesignacaoLinha = c.DesignacaoLinha,
            Ambito = c.Ambito, Categoria = c.Categoria, Autorizacao = c.Autorizacao, AutorizacaoValidade = c.AutorizacaoValidade,
            DeclaracaoCapacidade = c.DeclaracaoCapacidade, IdDcp = c.IdDcp, DeclaracaoId = c.DeclaracaoId, ViagemId = c.ViagemId,
            IdTic = c.IdTic, OrigemId = c.OrigemId, DestinoId = c.DestinoId, Chegada = c.Chegada, Partida = c.Partida, TripIds = [.. c.TripIds],
            TempoEmbarqueMinutos = c.TempoEmbarqueMinutos, Comentarios = c.Comentarios, GtfsFeedId = c.GtfsFeedId,
            ImportacaoId = c.ImportacaoId, PlanoOperacaoId = planoId,
            Horarios = [.. horarios.Values],
            Dias = dias.Select(d => new CirculacaoDia { Data = d.Data, Horario = horarios[d.HorarioId] }).ToList()
        };
    }

    private static void ValidarAno(int ano)
    {
        if (ano is < 2000 or > 2100) throw new InvalidDataException($"Ano inválido: {ano}.");
    }
}
