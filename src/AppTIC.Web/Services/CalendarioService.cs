using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

public record FeriadoEscolha(int TipoId, bool Circula);
public record ExcecaoEscolha(DateOnly Data, bool Circula);

/// <summary>Dados do formulário do calendário (criar, editar e pré-visualizar).</summary>
public record CalendarioRequest(int Id, string? Descricao, DateOnly? Inicio, DateOnly? Fim, List<int>? DiasSemana, Recorrencia Recorrencia,
    int? Intervalo, DateOnly? DataReferencia, List<int>? Ocorrencias, List<FeriadoEscolha>? Feriados, List<ExcecaoEscolha>? Excecoes, List<int>? Horarios);

/// <summary>Um dia do período: se se realiza, se foi definido à mão e o(s) feriado(s) desse dia.</summary>
public record DiaCalendario(DateOnly Data, bool Circula, bool Excecao, string? Feriado);

/// <summary>Cálculo dos dias de um calendário, como nas Frequências do CIMLT DARP (sem código/ID de frequência).</summary>
public static class CalendarioRegras
{
    public const int Ultima = -1;

    /// <summary>
    /// Dias da semana → feriados (os marcados como "não circula" ganham aos "circula"; os não escolhidos são dias
    /// normais) → recorrência → exceções.
    /// </summary>
    public static List<DiaCalendario> Calcular(Calendario c, IEnumerable<Feriado> feriados)
    {
        var porData = feriados.ToLookup(f => f.Data);
        var escolhas = c.Feriados.ToDictionary(f => f.FeriadoTipoId, f => f.Circula);
        var excecoes = c.Excecoes.ToDictionary(e => e.Data, e => e.Circula);
        var dias = new List<DiaCalendario>();
        for (var d = c.DataInicio; d <= c.DataFim; d = d.AddDays(1))
        {
            var circula = c.DiasSemana.Contains((int)d.DayOfWeek);
            var doDia = porData[d].Where(f => escolhas.ContainsKey(f.FeriadoTipoId)).Select(f => escolhas[f.FeriadoTipoId]).ToList();
            if (doDia.Count > 0) circula = doDia.All(x => x);
            circula = circula && Cumpre(c, d);
            var excecao = excecoes.TryGetValue(d, out var manual);
            var nomes = string.Join(", ", porData[d].Select(f => f.FeriadoTipo?.Municipio is { } m ? $"{f.Descricao} ({m})" : f.Descricao));
            dias.Add(new DiaCalendario(d, excecao ? manual : circula, excecao, nomes.Length > 0 ? nomes : null));
        }
        return dias;
    }

    public static bool Cumpre(Calendario c, DateOnly d)
    {
        switch (c.Recorrencia)
        {
            case Recorrencia.CadaNSemanas when c.Intervalo is > 1 and var n:
                var semanas = (Segunda(d).DayNumber - Segunda(c.DataReferencia ?? c.DataInicio).DayNumber) / 7;
                return semanas % n == 0;
            case Recorrencia.OcorrenciasMes when c.Ocorrencias.Count > 0:
                return c.Ocorrencias.Contains((d.Day - 1) / 7 + 1)
                    || (c.Ocorrencias.Contains(Ultima) && d.Day + 7 > DateTime.DaysInMonth(d.Year, d.Month));
            default:
                return true;
        }
    }

    private static DateOnly Segunda(DateOnly d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    /// <summary>Valida e passa os dados do formulário para o calendário (sem os horários).</summary>
    public static void Preencher(Calendario c, CalendarioRequest r)
    {
        if (r.Inicio is not { } inicio || r.Fim is not { } fim) throw new InvalidDataException("Indique as datas de início e de fim.");
        if (fim < inicio || fim.DayNumber - inicio.DayNumber > 731) throw new InvalidDataException("Período inválido (máximo 2 anos).");
        if (inicio.Year < 2000 || fim.Year > 2100) throw new InvalidDataException("Período inválido.");
        if (!Enum.IsDefined(r.Recorrencia)) throw new InvalidDataException("Recorrência inválida.");

        (c.DataInicio, c.DataFim, c.Recorrencia) = (inicio, fim, r.Recorrencia);
        c.DiasSemana = (r.DiasSemana ?? []).Where(d => d is >= 0 and <= 6).Distinct().Order().ToList();
        var semanas = r.Recorrencia == Recorrencia.CadaNSemanas;
        if (semanas && r.Intervalo is not (>= 2 and <= 52)) throw new InvalidDataException("Indique de quantas em quantas semanas se realiza (2 a 52).");
        c.Intervalo = semanas ? r.Intervalo : null;
        c.DataReferencia = semanas ? r.DataReferencia ?? inicio : null;
        c.Ocorrencias = r.Recorrencia == Recorrencia.OcorrenciasMes
            ? (r.Ocorrencias ?? []).Where(o => o is Ultima or (>= 1 and <= 5)).Distinct().Order().ToList() : [];
        if (r.Recorrencia == Recorrencia.OcorrenciasMes && c.Ocorrencias.Count == 0)
            throw new InvalidDataException("Escolha as ocorrências no mês (1.ª, 2.ª, …, última).");

        Sincronizar(c.Feriados, (r.Feriados ?? []).DistinctBy(f => f.TipoId), f => f.FeriadoTipoId, f => f.TipoId,
            f => new CalendarioFeriado { FeriadoTipoId = f.TipoId }, (x, f) => x.Circula = f.Circula);
        Sincronizar(c.Excecoes, (r.Excecoes ?? []).Where(e => e.Data >= inicio && e.Data <= fim).DistinctBy(e => e.Data), e => e.Data, e => e.Data,
            e => new CalendarioExcecao { Data = e.Data }, (x, e) => x.Circula = e.Circula);
    }

    /// <summary>Atualiza a lista existente em vez de a substituir (o EF não aceita apagar e inserir a mesma chave).</summary>
    private static void Sincronizar<T, TNovo, TChave>(List<T> atuais, IEnumerable<TNovo> novos, Func<T, TChave> chave, Func<TNovo, TChave> chaveNovo,
        Func<TNovo, T> criar, Action<T, TNovo> atualizar) where TChave : notnull
    {
        var pedidos = novos.ToDictionary(chaveNovo);
        atuais.RemoveAll(x => !pedidos.ContainsKey(chave(x)));
        var existentes = atuais.ToDictionary(chave);
        foreach (var (k, n) in pedidos)
        {
            if (!existentes.TryGetValue(k, out var x)) atuais.Add(x = criar(n));
            atualizar(x, n);
        }
    }

    private static readonly (int Dia, string Nome)[] Nomes = [(1, "Seg"), (2, "Ter"), (3, "Qua"), (4, "Qui"), (5, "Sex"), (6, "Sáb"), (0, "Dom")];

    public static string DescreverSemana(IReadOnlyCollection<int> dias) => string.Join(", ", Nomes.Where(n => dias.Contains(n.Dia)).Select(n => n.Nome));

    public static string DescreverRecorrencia(Calendario c) => c.Recorrencia switch
    {
        Recorrencia.CadaNSemanas => $"A cada {c.Intervalo} semanas",
        Recorrencia.OcorrenciasMes => string.Join(", ", c.Ocorrencias.OrderBy(o => o == Ultima ? 9 : o).Select(o => o == Ultima ? "última" : $"{o}.ª")) + " do mês",
        _ => "Todas as semanas"
    };
}

/// <summary>Grava os calendários e passa os seus dias para as circulações dos horários associados.</summary>
public class CalendarioService(ApplicationDbContext db, GeracaoPlanoService geracao)
{
    public Task<Calendario?> ObterAsync(int id, CancellationToken ct = default) =>
        db.Calendarios.AsSplitQuery().Include(c => c.Feriados).Include(c => c.Excecoes).Include(c => c.Horarios)
            .FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<List<DiaCalendario>> CalcularAsync(Calendario c, CancellationToken ct = default) =>
        CalendarioRegras.Calcular(c, await db.Feriados.AsNoTracking().Include(f => f.FeriadoTipo)
            .Where(f => f.Data >= c.DataInicio && f.Data <= c.DataFim).OrderBy(f => f.FeriadoTipoId).ToListAsync(ct));

    /// <summary>Operador do calendário, pelas circulações dos horários: o operador, o grupo comum, ou null se forem de vários.</summary>
    public async Task<int?> OperadorAsync(IReadOnlyCollection<int> horarioIds, CancellationToken ct = default)
    {
        // Sem filtros nos operadores: o utilizador de um operador não vê o grupo. Os horários já estão validados.
        var operadores = await db.Horarios.Where(h => horarioIds.Contains(h.Id)).Select(h => h.Circulacao!.OperadorId).Distinct().ToListAsync(ct);
        if (operadores.Count <= 1) return operadores.Count == 0 ? null : operadores[0];
        var titulares = await db.Operadores.IgnoreQueryFilters().Where(o => operadores.Contains(o.Id)).Select(o => o.GrupoId ?? o.Id).Distinct().ToListAsync(ct);
        return titulares.Count == 1 ? titulares[0] : null;
    }

    /// <summary>Todos os horários têm de existir (em planos em vigor).</summary>
    public async Task ValidarHorariosAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default)
    {
        if (ids.Count == 0) throw new InvalidDataException("Escolha pelo menos um horário.");
        if (await db.Horarios.CountAsync(h => ids.Contains(h.Id), ct) != ids.Count)
            throw new InvalidDataException("Um dos horários escolhidos já não existe. Atualize a página.");
    }

    /// <summary>Cria (Id = 0) ou altera o calendário e aplica-o aos horários escolhidos.</summary>
    /// <returns>O calendário e o número de dias em que se realiza (dentro da vigência dos horários).</returns>
    public async Task<(Calendario Calendario, int Dias)> GuardarAsync(CalendarioRequest r, CancellationToken ct = default)
    {
        var c = r.Id == 0 ? new Calendario() : await ObterAsync(r.Id, ct) ?? throw new InvalidDataException("O calendário já não existe.");
        var antes = r.Id == 0 ? ((DateOnly, DateOnly)?)null : (c.DataInicio, c.DataFim);
        var descricao = r.Descricao?.Trim();
        if (string.IsNullOrEmpty(descricao)) throw new InvalidDataException("Indique a descrição do calendário.");
        if (descricao.Length > 200) throw new InvalidDataException("A descrição tem no máximo 200 caracteres.");
        CalendarioRegras.Preencher(c, r);
        c.Descricao = descricao;

        var ids = (r.Horarios ?? []).Distinct().ToList();
        await ValidarHorariosAsync(ids, ct);
        c.OperadorId = await OperadorAsync(ids, ct);

        var mantidos = c.Horarios.Select(x => x.HorarioId).Intersect(ids).ToList();
        c.Horarios.RemoveAll(x => !ids.Contains(x.HorarioId));
        c.Horarios.AddRange(ids.Except(mantidos).Select(id => new CalendarioHorario { HorarioId = id }));

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (r.Id == 0) db.Calendarios.Add(c);
        await db.SaveChangesAsync(ct);
        var dias = await AplicarAsync(c, mantidos, antes, ct);
        await tx.CommitAsync(ct);
        return (c, dias);
    }

    /// <summary>Volta a calcular os dias (depois de mudar feriados). As alterações feitas à mão na circulação perdem-se.</summary>
    public async Task<int> RecalcularAsync(IReadOnlyCollection<int> ids, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var n = 0;
        foreach (var id in ids.Distinct())
        {
            if (await ObterAsync(id, ct) is not { } c) continue;
            await AplicarAsync(c, [], null, ct);
            n++;
        }
        await tx.CommitAsync(ct);
        return n;
    }

    /// <summary>
    /// Muda a vigência de um horário (null = sem limite), também nas cópias dele nos planos de outros anos. Os dias que
    /// ficam fora são retirados; os que passam a estar dentro voltam a ser marcados pelos calendários do horário.
    /// </summary>
    /// <param name="h">Horário de <paramref name="c"/>, com o percurso carregado.</param>
    public async Task<(int Retirados, int Acrescentados)> DefinirVigenciaAsync(Circulacao c, Horario h, DateOnly? inicio, DateOnly? fim, CancellationToken ct = default)
    {
        ValidarVigencia(inicio, fim);
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(ct) : null;
        var servico = await geracao.MesmoServico(c).Include(x => x.Horarios).ThenInclude(x => x.Percurso).ToListAsync(ct);
        var paragens = HorarioRegras.Paragens(h);
        var iguais = servico.SelectMany(x => x.Horarios).Where(x => HorarioRegras.Igual(x, h.Chegada, h.Partida, h.TripId, paragens)).ToList();
        var ids = iguais.Select(x => x.Id).ToList();
        var antes = iguais.ToDictionary(x => x.Id, x => new Horario { VigenciaInicio = x.VigenciaInicio, VigenciaFim = x.VigenciaFim });
        foreach (var x in iguais) (x.VigenciaInicio, x.VigenciaFim) = (inicio, fim);
        await db.SaveChangesAsync(ct);

        var retirados = await db.CirculacaoDias.Where(d => ids.Contains(d.HorarioId)
            && ((inicio != null && d.Data < inicio) || (fim != null && d.Data > fim))).ExecuteDeleteAsync(ct);

        var novos = new HashSet<DateOnly>();
        var ligacoes = await db.CalendarioHorarios.AsNoTracking().Include(l => l.Horario).Where(l => ids.Contains(l.HorarioId)).ToListAsync(ct);
        foreach (var g in ligacoes.GroupBy(l => l.CalendarioId))
            if (await ObterAsync(g.Key, ct) is { } calendario)
                novos.UnionWith((await CalcularAsync(calendario, ct)).Where(d => d.Circula && g.Any(l => l.Abrange(d.Data) && !antes[l.HorarioId].Vigente(d.Data))).Select(d => d.Data));

        var servicoIds = servico.Select(x => x.Id).ToList();
        var marcados = await db.CirculacaoDias.AsNoTracking().Where(d => servicoIds.Contains(d.CirculacaoId) && novos.Contains(d.Data))
            .Select(d => new { d.Data, d.HorarioId, d.Horario!.Codigo }).ToListAsync(ct);
        if (marcados.Where(d => !ids.Contains(d.HorarioId)).OrderBy(d => d.Data).ToList() is { Count: > 0 } conflitos)
            throw new InvalidDataException($"Com esta vigência, a circulação teria dois horários no mesmo dia: já se realiza com o horário {conflitos[0].Codigo} em {Listar(conflitos.Select(d => d.Data))}.");
        novos.ExceptWith(marcados.Select(d => d.Data));
        await geracao.MarcarDiasAsync(c, novos, h, ct);
        await geracao.AtualizarVigenteAsync(servicoIds, ct);
        if (tx is not null) await tx.CommitAsync(ct);
        return (retirados, novos.Count);
    }

    public static void ValidarVigencia(DateOnly? inicio, DateOnly? fim)
    {
        if (fim < inicio) throw new InvalidDataException("O fim da vigência tem de ser igual ou posterior ao início.");
        if (inicio?.Year is < 2000 or > 2100 || fim?.Year is < 2000 or > 2100) throw new InvalidDataException("Datas de vigência inválidas.");
    }

    /// <summary>
    /// No período do calendário, as circulações ficam com os dias calculados e o horário que lhes corresponde. Os dias que
    /// não se realizam são desmarcados, exceto os de outros calendários da mesma circulação (ex.: dias úteis num e sábados
    /// noutro). Cada horário só conta dentro da sua vigência. Nos horários que já lá estavam, os dias do período anterior que ficaram de fora também são desmarcados.
    /// </summary>
    private async Task<int> AplicarAsync(Calendario c, IReadOnlyCollection<int> mantidos, (DateOnly Inicio, DateOnly Fim)? antes, CancellationToken ct)
    {
        var dias = await CalcularAsync(c, ct);
        var circula = dias.Where(d => d.Circula).Select(d => d.Data).ToHashSet();
        var antigos = antes is not { } a ? [] : Enumerable.Range(0, a.Fim.DayNumber - a.Inicio.DayNumber + 1).Select(a.Inicio.AddDays)
            .Where(d => d < c.DataInicio || d > c.DataFim).ToList();
        var ligacoes = await db.CalendarioHorarios.AsNoTracking().Where(l => l.CalendarioId == c.Id)
            .Include(l => l.Horario).ThenInclude(h => h!.Percurso)
            .Include(l => l.Horario).ThenInclude(h => h!.Circulacao).ThenInclude(x => x!.PlanoOperacao).AsSplitQuery().ToListAsync(ct);
        var outrosDias = new Dictionary<int, HashSet<DateOnly>>();
        var realizados = new HashSet<DateOnly>();

        // Por serviço: a mesma circulação pode estar nos planos de vários anos.
        foreach (var servico in ligacoes.GroupBy(l => (l.Horario!.Circulacao!.OwnerId, l.Horario.Circulacao.OperadorId, l.Horario.Circulacao.ViagemId)))
        {
            var circulacao = servico.First().Horario!.Circulacao!;
            var porDia = PorDia(servico.ToList(), circula);
            realizados.UnionWith(porDia.Keys);
            var outros = await OutrosCalendariosAsync(c, circulacao, antes, outrosDias, ct);
            if (outros.Where(o => porDia.ContainsKey(o.Key)).OrderBy(o => o.Key).ToList() is { Count: > 0 } conflitos)
                throw new InvalidDataException($"A circulação {circulacao.ViagemId} já se realiza com o calendário \"{conflitos[0].Value}\" em {Listar(conflitos.Select(x => x.Key))}. Uma circulação só pode ter um horário por dia.");

            var desmarcar = dias.Select(d => d.Data).Where(d => !circula.Contains(d) && servico.Any(l => l.Abrange(d)))
                .Concat(antigos.Where(d => servico.Any(l => mantidos.Contains(l.HorarioId) && l.Abrange(d))))
                .Where(d => !outros.ContainsKey(d)).ToList();
            await geracao.DesmarcarDiasAsync(circulacao, desmarcar, ct);
            foreach (var g in porDia.GroupBy(x => x.Value, x => x.Key))
                await geracao.MarcarDiasAsync(circulacao, g.ToList(), g.Key, ct);
        }
        return realizados.Count;
    }

    /// <summary>
    /// Horário de cada dia, entre os da mesma circulação. Se um dia tiver vários, vale o da circulação do plano desse ano;
    /// se mesmo assim houver mais do que um, é um conflito.
    /// </summary>
    public static Dictionary<DateOnly, Horario> PorDia(IReadOnlyCollection<CalendarioHorario> ligacoes, IEnumerable<DateOnly> dias)
    {
        var resultado = new Dictionary<DateOnly, Horario>();
        var conflitos = new List<DateOnly>();
        foreach (var d in dias.Order())
        {
            var horarios = ligacoes.Where(l => l.Abrange(d)).Select(l => l.Horario!).DistinctBy(h => h.Id).ToList();
            if (horarios.Count > 1 && horarios.Where(h => h.Circulacao?.PlanoOperacao?.Ano == d.Year).ToList() is { Count: > 0 } doAno) horarios = doAno;
            if (horarios.Count > 1) conflitos.Add(d);
            else if (horarios.Count == 1) resultado[d] = horarios[0];
        }
        if (conflitos.Count > 0)
            throw new InvalidDataException($"A circulação {ligacoes.First().Horario!.Circulacao?.ViagemId} tem mais do que um horário escolhido para {Listar(conflitos)}. Use um calendário para cada horário.");
        return resultado;
    }

    /// <summary>Dias em que a circulação se realiza por outros calendários, com o nome do calendário.</summary>
    private async Task<Dictionary<DateOnly, string>> OutrosCalendariosAsync(Calendario c, Circulacao circulacao, (DateOnly Inicio, DateOnly Fim)? antes,
        Dictionary<int, HashSet<DateOnly>> calculados, CancellationToken ct)
    {
        var inicio = antes is { } a && a.Inicio < c.DataInicio ? a.Inicio : c.DataInicio;
        var fim = antes is { } b && b.Fim > c.DataFim ? b.Fim : c.DataFim;
        var servico = await geracao.MesmoServico(circulacao).Select(x => x.Id).ToListAsync(ct);
        // Sem filtros: também contam os calendários que o utilizador do operador não vê (ex.: do Admin, com vários operadores).
        var ligacoes = await db.CalendarioHorarios.IgnoreQueryFilters().AsNoTracking()
            .Include(l => l.Horario).Where(l => l.CalendarioId != c.Id && l.Calendario!.DataInicio <= fim && l.Calendario.DataFim >= inicio
                && servico.Contains(l.Horario!.CirculacaoId)).ToListAsync(ct);
        var resultado = new Dictionary<DateOnly, string>();
        foreach (var g in ligacoes.GroupBy(l => l.CalendarioId))
        {
            var outro = await db.Calendarios.IgnoreQueryFilters().AsNoTracking().AsSplitQuery().Include(x => x.Feriados).Include(x => x.Excecoes).FirstAsync(x => x.Id == g.Key, ct);
            if (!calculados.TryGetValue(g.Key, out var dias))
                calculados[g.Key] = dias = (await CalcularAsync(outro, ct)).Where(d => d.Circula).Select(d => d.Data).ToHashSet();
            foreach (var d in dias.Where(d => g.Any(l => l.Abrange(d)))) resultado.TryAdd(d, outro.Descricao);
        }
        return resultado;
    }

    private static string Listar(IEnumerable<DateOnly> dias)
    {
        var lista = dias.Order().ToList();
        return string.Join(", ", lista.Take(3).Select(d => d.ToString("dd/MM/yyyy"))) + (lista.Count > 3 ? $" e mais {lista.Count - 3} dia(s)" : "");
    }
}
