using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Como se obtém o código da circulação a partir do trip_id do GTFS. Cada operador tem a sua regra.</summary>
public enum MetodologiaGtfs { Flixbus, RedeExpressos }

public static partial class CodigoCirculacao
{
    [GeneratedRegex(@"^(?<linha>[A-Za-z0-9]+)-(?<viagem>\d+)-")]
    private static partial Regex TripIdFlixbus();

    [GeneratedRegex(@"^(?<linha>[A-Za-z0-9]+?)\s*TN\s*(?<viagem>\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex CodigoFlixbus();

    /// <summary>Metodologia do operador (ou do seu grupo); null = ainda não há regra para ele.</summary>
    public static MetodologiaGtfs? Metodologia(Operador? o)
    {
        if (o is null) return null;
        if (TempoRealAcesso.FonteDe(o.Designacao, o.Abreviatura) == FontesTempoReal.Flixbus) return MetodologiaGtfs.Flixbus;
        if (new[] { o.Designacao, o.Abreviatura }.Any(RedeExpressos)) return MetodologiaGtfs.RedeExpressos;
        return Metodologia(o.Grupo);
    }

    private static bool RedeExpressos(string? nome) =>
        nome is not null && (nome.Trim().Equals("RNE", StringComparison.OrdinalIgnoreCase)
            || (nome.IndexOf("rede", StringComparison.OrdinalIgnoreCase) is >= 0 and var i && nome.IndexOf("expresso", i, StringComparison.OrdinalIgnoreCase) >= 0));

    /// <summary>
    /// FlixBus: "1000-10-0900032027-PGA#LBO-00" → índices 0 e 1 → "1000TN10".
    /// Rede Expressos: "101750:00801:63:0" → índice 1, 3 + 2 dígitos → "008-01".
    /// Null quando o trip_id não tem essa forma.
    /// </summary>
    public static string? DoTripId(MetodologiaGtfs metodologia, string tripId)
    {
        if (metodologia == MetodologiaGtfs.Flixbus)
            return TripIdFlixbus().Match(tripId) is { Success: true } m ? Flixbus(m.Groups["linha"].Value, m.Groups["viagem"].Value) : null;
        var partes = tripId.Split(':');
        return partes.Length >= 3 && partes[1] is { Length: 5 } p && p.All(char.IsAsciiDigit) ? $"{p[..3]}-{p[3..]}" : null;
    }

    public static string Flixbus(string linha, string viagem) => $"{linha}TN{viagem}";

    /// <summary>Linha e nº de viagem FlixBus de um trip_id ou de um código ("1000TN10").</summary>
    public static (string Linha, int Viagem)? LinhaViagemFlixbus(string id)
    {
        var m = TripIdFlixbus().Match(id);
        if (!m.Success) m = CodigoFlixbus().Match(SemIdTic(id));
        return m.Success && int.TryParse(m.Groups["viagem"].Value, out var v) ? (m.Groups["linha"].Value, v) : null;
    }

    /// <summary>
    /// Código de uma circulação registada: o ID de viagem ou, se ela foi importada do GTFS, o que resulta do seu trip_id.
    /// Os códigos repetidos no Excel ficam "código/ID_TIC": só conta o código.
    /// </summary>
    public static string DaCirculacao(MetodologiaGtfs metodologia, string viagemId) => DoTripId(metodologia, viagemId) ?? SemIdTic(viagemId);

    private static string SemIdTic(string id) => id.Split('/')[0].Trim();

    /// <summary>Forma usada para comparar códigos: só letras e algarismos, em maiúsculas.</summary>
    public static string Chave(string codigo) => new(codigo.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}

/// <summary>Circulação registada na aplicação que se realiza num dia.</summary>
public record CirculacaoDoDia(int Id, string ViagemId, string Operador, string? Linha, TimeOnly? Chegada, TimeOnly? Partida,
    HoraCalculada Calculada = HoraCalculada.Nenhuma);

/// <summary>Viagem do GTFS no TIC num dia: arrival_time e departure_time do stop_times, em hora de Lisboa.</summary>
/// <param name="Linha">bus_number (Rede Expressos) ou, sem ele, a linha da rota.</param>
public record PassagemGtfs(string TripId, string? Codigo, string? Linha, DateTime Chegada, DateTime Partida)
{
    /// <summary>Dia da circulação: o da chegada ao TIC ou, se a viagem começa lá, o da partida.</summary>
    public DateOnly Dia { get; init; }
}

/// <summary>SemDiasComuns só existe no cruzamento por plano: o código é o mesmo, mas o horário e a viagem nunca se realizam no mesmo dia.</summary>
public enum EstadoCruzamento { Igual, HoraDiferente, SemDiasComuns, SemGtfs, SemCirculacao }

/// <param name="DiferencaMinutos">departure_time do GTFS menos a hora registada (positivo = mais tarde no GTFS).</param>
public record CruzamentoLinha(EstadoCruzamento Estado, string? Codigo, CirculacaoDoDia? Circulacao, PassagemGtfs? Gtfs, int? DiferencaMinutos)
{
    public string Texto => Estado.Texto();
}

public static class EstadoCruzamentoExtensions
{
    public static string Texto(this EstadoCruzamento e) => e switch
    {
        EstadoCruzamento.Igual => "Hora igual",
        EstadoCruzamento.HoraDiferente => "Hora diferente",
        EstadoCruzamento.SemDiasComuns => "Sem dias em comum",
        EstadoCruzamento.SemGtfs => "Sem viagem no GTFS",
        _ => "Sem circulação"
    };
}

/// <summary>Horário de uma circulação do plano, com os seus dias dentro do período do GTFS.</summary>
public record HorarioDoPlano(int Id, string Codigo, int CirculacaoId, string ViagemId, string Operador, string? Linha,
    TimeOnly? Chegada, TimeOnly? Partida, HoraCalculada Calculada, string? TripId, IReadOnlySet<DateOnly> Dias);

/// <summary>Horário do plano e a viagem do GTFS que lhe corresponde.</summary>
/// <param name="Gtfs">Passagem com a hora mais frequente da viagem, nos dias em comum.</param>
/// <param name="DiasComuns">Dias em que o horário e a viagem se realizam.</param>
/// <param name="OutrosTripIds">Outras viagens do GTFS com o mesmo código (a FlixBus publica um trip_id por mês): o horário só guarda um.</param>
public record CruzamentoPlanoLinha(EstadoCruzamento Estado, string? Codigo, HorarioDoPlano? Horario, PassagemGtfs? Gtfs, int? DiferencaMinutos,
    int DiasComuns, IReadOnlyList<string> OutrosTripIds)
{
    /// <summary>O horário já tem o trip_id desta viagem.</summary>
    public bool Aplicado => Horario is not null && Gtfs is not null && Horario.TripId == Gtfs.TripId;
    public bool LinhaDiferente => Horario?.Linha is { } a && Gtfs?.Linha is { } b && !a.Trim().Equals(b.Trim(), StringComparison.OrdinalIgnoreCase);
}

public record CruzamentoPlano(IReadOnlyList<CruzamentoPlanoLinha> Linhas, DateOnly? GtfsInicio, DateOnly? GtfsFim);

/// <summary>Linha avaliada pelo utilizador: o trip_id é o que ele viu na página.</summary>
public record TripIdEscolhido(int HorarioId, string TripId);

/// <param name="Substituidos">Dos aplicados, os que tinham outro trip_id.</param>
/// <param name="Ignorados">Escolhidos que entretanto mudaram e não foram aplicados.</param>
public record TripIdsAplicados(int Aplicados, int Substituidos, int Ignorados);

/// <summary>Cruza as circulações de um dia com as viagens do GTFS filtrado TIC, pelo código da circulação.</summary>
public static class CruzamentoGtfs
{
    public static readonly TimeZoneInfo Lisboa = FlixbusMapper.Fuso("Europe/Lisbon");

    /// <summary>
    /// Viagens que passam no TIC no dia (o da chegada ao TIC ou, se a viagem começa lá, o da partida).
    /// As horas do stop_times estão no fuso da agência (a FlixBus publica em UTC): são convertidas para a hora de Lisboa.
    /// </summary>
    public static List<PassagemGtfs> Passagens(GtfsDadosImportacao dados, MetodologiaGtfs metodologia, DateOnly dia) => Passagens(dados, metodologia, dia, dia);

    /// <summary>As mesmas passagens, em todos os dias de [inicio, fim].</summary>
    public static List<PassagemGtfs> Passagens(GtfsDadosImportacao dados, MetodologiaGtfs metodologia, DateOnly inicio, DateOnly fim)
    {
        var fuso = Fuso(dados.FusoHorario);
        var passagens = new List<PassagemGtfs>();
        foreach (var v in dados.Viagens)
        {
            if (v.SegundosChegadaTic is not { } sc || v.SegundosPartidaTic is not { } sp || !dados.Servicos.TryGetValue(v.ServiceId, out var servico)) continue;
            // As horas podem passar das 24:00 (dias de serviço anteriores) e o fuso pode mudar o dia para os dois lados.
            var codigo = CodigoCirculacao.DoTripId(metodologia, v.TripId);
            var linha = v.BusNumber ?? dados.Rotas.GetValueOrDefault(v.RouteId)?.Linha;
            foreach (var s in servico.GetViewBetween(inicio.AddDays(-1 - Math.Max(sc, sp) / 86400), fim.AddDays(1)))
            {
                var (chegada, partida) = (Local(s, sc, fuso), Local(s, sp, fuso));
                var dia = DateOnly.FromDateTime(v.Chegada is null ? partida : chegada);
                if (dia >= inicio && dia <= fim) passagens.Add(new PassagemGtfs(v.TripId, codigo, linha, chegada, partida) { Dia = dia });
            }
        }
        return passagens;
    }

    public static List<CruzamentoLinha> Cruzar(MetodologiaGtfs metodologia, IEnumerable<CirculacaoDoDia> circulacoes, IReadOnlyCollection<PassagemGtfs> passagens)
    {
        var porCodigo = passagens.Where(p => p.Codigo is not null).ToLookup(p => CodigoCirculacao.Chave(p.Codigo!));
        var usadas = new HashSet<PassagemGtfs>();
        var linhas = new List<CruzamentoLinha>();
        foreach (var c in circulacoes)
        {
            var codigo = CodigoCirculacao.DaCirculacao(metodologia, c.ViagemId);
            // Várias viagens com o mesmo código no mesmo dia: a de hora mais próxima.
            var melhor = porCodigo[CodigoCirculacao.Chave(codigo)].Select(p => (Passagem: p, Diferenca: Diferenca(c.Chegada, c.Partida, c.Calculada, p)))
                .OrderBy(x => Math.Abs(x.Diferenca ?? int.MaxValue)).FirstOrDefault();
            if (melhor.Passagem is null)
            {
                linhas.Add(new CruzamentoLinha(EstadoCruzamento.SemGtfs, codigo, c, null, null));
                continue;
            }
            usadas.Add(melhor.Passagem);
            linhas.Add(new CruzamentoLinha(melhor.Diferenca == 0 ? EstadoCruzamento.Igual : EstadoCruzamento.HoraDiferente, codigo, c, melhor.Passagem, melhor.Diferenca));
        }
        linhas.AddRange(passagens.Where(p => !usadas.Contains(p)).Select(p => new CruzamentoLinha(EstadoCruzamento.SemCirculacao, p.Codigo, null, p, null)));
        return linhas.OrderBy(l => l.Gtfs is { } g ? TimeOnly.FromDateTime(g.Partida) : l.Circulacao!.Partida ?? l.Circulacao.Chegada).ThenBy(l => l.Codigo, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Cruza os horários de um plano com as viagens do GTFS nesse ano, pelo código da circulação. Havendo várias viagens com o
    /// mesmo código, fica a que se realiza em dias do horário, com a mesma linha, à mesma hora e em mais dias.
    /// </summary>
    public static List<CruzamentoPlanoLinha> CruzarPlano(MetodologiaGtfs metodologia, IEnumerable<HorarioDoPlano> horarios, IReadOnlyCollection<PassagemGtfs> passagens)
    {
        var viagens = passagens.GroupBy(p => p.TripId).Select(g => g.ToList()).ToList();
        var porCodigo = viagens.Where(v => v[0].Codigo is not null).ToLookup(v => CodigoCirculacao.Chave(v[0].Codigo!));
        var usados = new HashSet<string>();
        var linhas = new List<CruzamentoPlanoLinha>();
        foreach (var h in horarios)
        {
            var codigo = CodigoCirculacao.DaCirculacao(metodologia, h.ViagemId);
            var chave = CodigoCirculacao.Chave(codigo);
            var candidatas = porCodigo[chave].Select(v => Comparar(h, codigo, v))
                .OrderBy(l => l.DiasComuns == 0).ThenBy(l => l.LinhaDiferente).ThenBy(l => l.DiferencaMinutos != 0).ThenByDescending(l => l.DiasComuns)
                .ThenBy(l => Math.Abs(l.DiferencaMinutos ?? int.MaxValue)).ThenBy(l => l.Gtfs!.TripId, StringComparer.Ordinal).ToList();
            if (candidatas.Count == 0)
            {
                linhas.Add(new CruzamentoPlanoLinha(EstadoCruzamento.SemGtfs, codigo, h, null, null, 0, []));
                continue;
            }
            usados.Add(chave);
            linhas.Add(candidatas[0] with { OutrosTripIds = candidatas.Skip(1).Select(l => l.Gtfs!.TripId).ToList() });
        }
        linhas.AddRange(viagens.Where(v => v[0].Codigo is not { } c || !usados.Contains(CodigoCirculacao.Chave(c)))
            .Select(v => new CruzamentoPlanoLinha(EstadoCruzamento.SemCirculacao, v[0].Codigo, null, MaisFrequente(v), null, 0, [])));
        return linhas.OrderBy(l => l.Codigo, StringComparer.Ordinal).ThenBy(l => l.Horario?.Id).ThenBy(l => l.Gtfs?.TripId, StringComparer.Ordinal).ToList();
    }

    private static CruzamentoPlanoLinha Comparar(HorarioDoPlano h, string codigo, List<PassagemGtfs> viagem)
    {
        var comuns = viagem.Where(p => h.Dias.Contains(p.Dia)).ToList();
        var p = MaisFrequente(comuns.Count > 0 ? comuns : viagem);
        var diferenca = Diferenca(h.Chegada, h.Partida, h.Calculada, p);
        var estado = comuns.Count == 0 ? EstadoCruzamento.SemDiasComuns : diferenca == 0 ? EstadoCruzamento.Igual : EstadoCruzamento.HoraDiferente;
        return new CruzamentoPlanoLinha(estado, codigo, h, p, diferenca, comuns.Count, []);
    }

    private static PassagemGtfs MaisFrequente(List<PassagemGtfs> passagens) =>
        passagens.GroupBy(p => p.Partida.TimeOfDay).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().First();

    /// <summary>
    /// Minutos entre o departure_time e a hora registada: 0 se for igual à partida ou à chegada; senão conta a partida
    /// (ou a chegada, quando a linha termina no TIC). As horas calculadas na importação não são reais e não contam.
    /// </summary>
    private static int? Diferenca(TimeOnly? chegada, TimeOnly? partida, HoraCalculada calculada, PassagemGtfs p)
    {
        if (calculada == HoraCalculada.Chegada) chegada = null;
        if (calculada == HoraCalculada.Partida) partida = null;
        var gtfs = TimeOnly.FromDateTime(p.Partida);
        int? Minutos(TimeOnly? h)
        {
            if (h is not { } x) return null;
            var d = (gtfs.Hour - x.Hour) * 60 + gtfs.Minute - x.Minute;
            return d > 720 ? d - 1440 : d < -720 ? d + 1440 : d;   // à volta da meia-noite
        }
        var (dp, dc) = (Minutos(partida), Minutos(chegada));
        return dc == 0 ? 0 : dp ?? dc;
    }

    private static TimeZoneInfo Fuso(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return Lisboa;
        return TimeZoneInfo.TryFindSystemTimeZoneById(id, out var f) ? f : Lisboa;
    }

    private static DateTime Local(DateOnly servico, int segundos, TimeZoneInfo fuso)
    {
        var hora = servico.ToDateTime(TimeOnly.MinValue).AddSeconds(segundos);
        if (fuso.Id == Lisboa.Id) return hora;
        if (fuso.IsInvalidTime(hora)) hora = hora.AddHours(1);
        return TimeZoneInfo.ConvertTime(hora, fuso, Lisboa);
    }
}

/// <summary>GTFS filtrados já lidos, para o tempo real (atualizado a cada 10 s) não abrir o ficheiro em cada pedido.</summary>
public class GtfsTicCache
{
    private readonly ConcurrentDictionary<int, (string Versao, Task<GtfsDadosImportacao> Dados)> _feeds = new();

    public async Task<GtfsDadosImportacao> LerAsync(int feedId, string caminho, IReadOnlyList<string> paragensTic)
    {
        var versao = $"{caminho}|{File.GetLastWriteTimeUtc(caminho).Ticks}|{string.Join(',', paragensTic)}";
        if (_feeds.TryGetValue(feedId, out var atual) && atual.Versao == versao && !atual.Dados.IsFaulted) return await atual.Dados;
        var leitura = Task.Run(() => GtfsImportService.Ler(caminho, paragensTic));
        _feeds[feedId] = (versao, leitura);
        return await leitura;
    }
}

public class CruzamentoGtfsService(ApplicationDbContext db, GtfsFeedService gtfs, GtfsTicCache cache, GeracaoPlanoService geracao)
{
    private async Task<GtfsDadosImportacao> LerAsync(GtfsFeed feed)
    {
        var caminho = gtfs.GetFullPathFiltrado(feed);
        if (caminho is null || !File.Exists(caminho)) throw new InvalidDataException("O feed ainda não tem GTFS filtrado TIC.");
        return await cache.LerAsync(feed.Id, caminho, gtfs.ParagensTic(feed.Operador));
    }

    /// <summary>Planos em vigor que se podem cruzar com o feed: os dos operadores com a mesma regra de trip_id.</summary>
    public async Task<List<PlanoOperacao>> PlanosAsync(MetodologiaGtfs metodologia, CancellationToken ct = default) =>
        (await db.PlanosOperacao.AsNoTracking().Include(p => p.Operador).Where(p => p.Estado == EstadoPlano.EmVigor)
            .OrderByDescending(p => p.Ano).ThenBy(p => p.OperadorId).ToListAsync(ct))
        .Where(p => CodigoCirculacao.Metodologia(p.Operador) == metodologia).ToList();

    /// <summary>Cruza os horários de um plano com o GTFS filtrado TIC, de 1 de janeiro a 31 de dezembro do ano do plano.</summary>
    public async Task<CruzamentoPlano> DoPlanoAsync(GtfsFeed feed, MetodologiaGtfs metodologia, PlanoOperacao plano, CancellationToken ct = default)
    {
        var dados = await LerAsync(feed);
        var passagens = CruzamentoGtfs.Passagens(dados, metodologia, PlanoOperacao.InicioAno(plano.Ano), PlanoOperacao.FimAno(plano.Ano));
        DateOnly? inicio = passagens.Count == 0 ? null : passagens.Min(p => p.Dia), fim = passagens.Count == 0 ? null : passagens.Max(p => p.Dia);
        // Só interessam os dias que o GTFS cobre.
        var dias = (await db.CirculacaoDias.AsNoTracking().Where(d => d.Circulacao!.PlanoOperacaoId == plano.Id && d.Data >= inicio && d.Data <= fim)
            .Select(d => new { d.HorarioId, d.Data }).ToListAsync(ct)).ToLookup(d => d.HorarioId, d => d.Data);
        var horarios = (await db.Horarios.AsNoTracking().Where(h => h.Circulacao!.PlanoOperacaoId == plano.Id).Select(h => new
            {
                h.Id, h.Codigo, h.CirculacaoId, h.Circulacao!.ViagemId, h.Circulacao.LinhaId, h.Chegada, h.Partida, h.Calculada, h.TripId,
                Operador = h.Circulacao.Operador!.Abreviatura == null || h.Circulacao.Operador.Abreviatura == "" ? h.Circulacao.Operador.Designacao : h.Circulacao.Operador.Abreviatura
            }).ToListAsync(ct))
            .Select(h => new HorarioDoPlano(h.Id, h.Codigo, h.CirculacaoId, h.ViagemId, h.Operador, h.LinhaId, h.Chegada, h.Partida, h.Calculada, h.TripId, dias[h.Id].ToHashSet()));
        return new CruzamentoPlano(CruzamentoGtfs.CruzarPlano(metodologia, horarios, passagens), inicio, fim);
    }

    /// <summary>
    /// Grava o trip_id nos horários do plano. Sem <paramref name="escolhidos"/>, em todos os que têm hora igual; com eles, só nesses
    /// (os de hora diferente ou sem dias em comum, depois de avaliados). O cruzamento é refeito: o que mudou desde que a página
    /// abriu não se aplica. As horas dos horários não mudam.
    /// </summary>
    public async Task<TripIdsAplicados> AplicarAsync(GtfsFeed feed, MetodologiaGtfs metodologia, PlanoOperacao plano,
        IReadOnlyCollection<TripIdEscolhido>? escolhidos = null, CancellationToken ct = default)
    {
        var linhas = (await DoPlanoAsync(feed, metodologia, plano, ct)).Linhas.Where(l => l.Horario is not null && l.Gtfs is { TripId.Length: <= 100 });
        linhas = escolhidos is null ? linhas.Where(l => l.Estado == EstadoCruzamento.Igual)
            : linhas.Where(l => escolhidos.Contains(new TripIdEscolhido(l.Horario!.Id, l.Gtfs!.TripId)));
        var encontradas = linhas.ToList();
        var novos = encontradas.Where(l => !l.Aplicado).ToDictionary(l => l.Horario!.Id, l => l.Gtfs!.TripId);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var horarios = await db.Horarios.Where(h => h.Circulacao!.PlanoOperacaoId == plano.Id && novos.Keys.Contains(h.Id)).ToListAsync(ct);
        var substituidos = horarios.Count(h => h.TripId is not null);
        // A origem fica como está: as importações continuam a atualizar o horário e mantêm o trip_id.
        foreach (var h in horarios) h.TripId = novos[h.Id];
        await db.SaveChangesAsync(ct);
        await geracao.AtualizarVigenteAsync(horarios.Select(h => h.CirculacaoId).Distinct().ToList(), ct);
        await tx.CommitAsync(ct);
        return new TripIdsAplicados(horarios.Count, substituidos, escolhidos is null ? 0 : escolhidos.Distinct().Count() - encontradas.Count);
    }

    /// <summary>Cruza um feed (só o GTFS filtrado TIC) com as circulações do operador, ou do seu grupo, nesse dia.</summary>
    public async Task<List<CruzamentoLinha>> DoFeedAsync(GtfsFeed feed, MetodologiaGtfs metodologia, DateOnly dia, CancellationToken ct = default)
    {
        var dados = await LerAsync(feed);
        var operadores = (await OperadoresAsync(ct)).Where(o => CodigoCirculacao.Metodologia(o) == metodologia).Select(o => o.Id).ToList();
        // Filtros globais: cada utilizador só vê as circulações do seu operador e as dos planos em vigor.
        var circulacoes = await db.CirculacaoDias.AsNoTracking()
            .Where(d => d.Data == dia && operadores.Contains(d.Circulacao!.OperadorId))
            .Select(d => new CirculacaoDoDia(d.CirculacaoId, d.Circulacao!.ViagemId,
                d.Circulacao.Operador!.Abreviatura == null || d.Circulacao.Operador.Abreviatura == "" ? d.Circulacao.Operador.Designacao : d.Circulacao.Operador.Abreviatura,
                d.Circulacao.LinhaId, d.Horario!.Chegada, d.Horario.Partida, d.Horario.Calculada))
            .ToListAsync(ct);
        return CruzamentoGtfs.Cruzar(metodologia, circulacoes, CruzamentoGtfs.Passagens(dados, metodologia, dia));
    }

    /// <summary>Junta a cada passagem da FlixBus e da Rede Expressos a sua circulação e a viagem do GTFS mais recente do operador.</summary>
    public async Task<IReadOnlyList<LinhaTempoReal>> JuntarAsync(IReadOnlyList<LinhaTempoReal> linhas, CancellationToken ct = default)
    {
        var aCruzar = linhas.Where(l => l.Codigo is not null && l.Dia is not null).ToList();
        if (aCruzar.Count == 0) return linhas;
        // Só enriquece linhas que o utilizador já pode ver: os membros de um grupo usam o feed do grupo.
        var operadores = (await OperadoresAsync(ct)).ToDictionary(o => o.Id);
        var feeds = await db.GtfsFeeds.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.OperadorId != null && f.CaminhoFiltrado != null && f.Estado != GtfsFeedEstado.Invalido)
            .OrderByDescending(f => f.CriadoEm).ToListAsync(ct);
        foreach (var f in feeds) f.Operador = operadores.GetValueOrDefault(f.OperadorId!.Value);

        var porCirculacao = new Dictionary<(int, DateOnly), CruzamentoLinha>();
        var flixbus = new Dictionary<DateOnly, List<CruzamentoLinha>>();
        foreach (var m in Enum.GetValues<MetodologiaGtfs>())
        {
            if (feeds.FirstOrDefault(f => CodigoCirculacao.Metodologia(f.Operador) == m && File.Exists(gtfs.GetFullPathFiltrado(f))) is not { } feed) continue;
            foreach (var dia in aCruzar.Where(l => l.CirculacaoId is null == (m == MetodologiaGtfs.Flixbus)).Select(l => l.Dia!.Value).Distinct())
            {
                var cruzadas = await DoFeedAsync(feed, m, dia, ct);
                if (m == MetodologiaGtfs.Flixbus) flixbus[dia] = cruzadas;
                foreach (var c in cruzadas.Where(c => c.Circulacao is not null)) porCirculacao[(c.Circulacao!.Id, dia)] = c;
            }
        }
        return linhas.Select(l => l switch
        {
            { Codigo: null } or { Dia: null } => l,
            { CirculacaoId: { } id } => l with { Cruzamento = porCirculacao.GetValueOrDefault((id, l.Dia.Value)) },
            _ => l with { Cruzamento = Escolher(flixbus.GetValueOrDefault(l.Dia.Value), l) }
        }).ToList();
    }

    /// <summary>Linha do cruzamento com o código da passagem em tempo real; havendo várias, a de hora mais próxima.</summary>
    public static CruzamentoLinha? Escolher(IEnumerable<CruzamentoLinha>? cruzadas, LinhaTempoReal l)
    {
        var chave = CodigoCirculacao.Chave(l.Codigo!);
        var hora = l.Prevista.DateTime;
        return cruzadas?.Where(c => c.Codigo is not null && CodigoCirculacao.Chave(c.Codigo) == chave)
            .OrderBy(c => c.Circulacao is null)
            .ThenBy(c => c.Gtfs is { } g ? Math.Min((g.Chegada - hora).Duration().TotalMinutes, (g.Partida - hora).Duration().TotalMinutes) : double.MaxValue)
            .FirstOrDefault();
    }

    private Task<List<Operador>> OperadoresAsync(CancellationToken ct) =>
        db.Operadores.IgnoreQueryFilters().AsNoTracking().Include(o => o.Grupo).ToListAsync(ct);
}
