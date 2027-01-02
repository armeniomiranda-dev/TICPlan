using System.Globalization;
using System.IO.Compression;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

public record GtfsParagem(string StopId, string Nome, decimal? Latitude, decimal? Longitude);
public record GtfsRota(string RouteId, string? Linha, string? Designacao);

/// <summary>
/// Viagem que passa no TIC. DiasDesvio &gt; 0 quando a chegada ao TIC (ou, sem chegada, a partida) é ≥ 24:00: o dia da
/// circulação é o dia da chegada ao TIC. Quando chega antes e parte depois da meia-noite, o dia é o da chegada e a partida
/// (hora menor que a chegada) fica no dia seguinte, como no resto da aplicação.
/// </summary>
public record GtfsViagem(string TripId, string RouteId, string ServiceId, IReadOnlyList<string> Paragens,
    TimeOnly? Chegada, TimeOnly? Partida, int DiasDesvio)
{
    /// <summary>arrival_time e departure_time na paragem do TIC, tal como no stop_times: segundos desde o início do dia de serviço, no fuso da agência.</summary>
    public int? SegundosChegadaTic { get; init; }
    public int? SegundosPartidaTic { get; init; }

    /// <summary>bus_number do trips.txt: coluna da Rede Expressos, fora do modelo GTFS, com a linha comercial (LinhaId da circulação).</summary>
    public string? BusNumber { get; init; }
}

/// <summary>Conteúdo do GTFS filtrado TIC, pronto a importar.</summary>
public class GtfsDadosImportacao
{
    public Dictionary<string, GtfsParagem> Paragens { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, GtfsRota> Rotas { get; } = new(StringComparer.Ordinal);
    public List<GtfsViagem> Viagens { get; } = [];
    public List<string> Avisos { get; } = [];

    /// <summary>agency_timezone: fuso das horas do stop_times.</summary>
    public string? FusoHorario { get; set; }

    /// <summary>Datas (dias de serviço) de cada service_id, de calendar.txt + calendar_dates.txt.</summary>
    public Dictionary<string, SortedSet<DateOnly>> Servicos { get; } = new(StringComparer.Ordinal);

    /// <summary>Dias em que a viagem passa no TIC, dentro de [inicio, fim].</summary>
    public IEnumerable<DateOnly> Dias(GtfsViagem v, DateOnly inicio, DateOnly fim) =>
        Servicos.TryGetValue(v.ServiceId, out var datas)
            ? datas.GetViewBetween(inicio.AddDays(-v.DiasDesvio), fim.AddDays(-v.DiasDesvio)).Select(d => d.AddDays(v.DiasDesvio))
            : [];

    public (DateOnly Inicio, DateOnly Fim)? Intervalo()
    {
        var todas = Servicos.Values.Where(s => s.Count > 0).ToList();
        return todas.Count == 0 ? null : (todas.Min(s => s.Min), todas.Max(s => s.Max));
    }
}

public record GtfsImportRotaPreview(string RouteId, string? Linha, string? Designacao, int Viagens, int Novas, int Atualizar, int Conflitos);

public record GtfsImportPreview(
    int ParagensNovas, int ParagensAtualizar, int ParagensIguais,
    IReadOnlyList<GtfsImportRotaPreview> Rotas, IReadOnlyList<string> Conflitos, IReadOnlyList<string> Avisos,
    DateOnly Inicio, DateOnly Fim, int DiasCirculacao);

public record GtfsImportResultado(int ImportacaoId, int ParagensNovas, int ParagensAtualizadas, int CirculacoesNovas, int CirculacoesAtualizadas, int Ignoradas, int Dias)
{
    /// <summary>Lotes criados ou atualizados (um por ano) e o código do plano de cada um.</summary>
    public IReadOnlyList<(int Id, string Plano)> Lotes { get; init; } = [];
}

/// <summary>
/// Importa paragens, circulações (com percurso) e calendário a partir do GTFS filtrado TIC de um feed.
/// Paragem ↔ stop_id (Código); Circulação ↔ trip_id (ID de viagem). Volta a importar atualiza os existentes.
/// Cada importação fica registada como um lote (<see cref="Importacao"/>): as circulações ficam com o Id do lote.
/// </summary>
public class GtfsImportService(ApplicationDbContext db, GtfsFeedService gtfs, PlanoOperacaoService planos, GeracaoPlanoService geracao, IActivityLog log)
{
    private const int MaxCodigo = 50;

    public async Task<GtfsDadosImportacao> LerAsync(GtfsFeed feed, CancellationToken ct = default)
    {
        var path = gtfs.GetFullPathFiltrado(feed);
        if (path is null || !File.Exists(path))
            throw new InvalidDataException("O feed ainda não tem GTFS filtrado TIC.");
        var operador = feed.OperadorId is null ? null : await db.Operadores.FindAsync([feed.OperadorId], ct);
        var tic = gtfs.ParagensTic(operador);
        return await Task.Run(() => Ler(path, tic), ct);
    }

    /// <summary>
    /// Anos com dias de circulação no intervalo: cada um vai para o seu plano de operação. Sem nenhum dia, o do início.
    /// </summary>
    public static List<int> Anos(GtfsDadosImportacao dados, IEnumerable<GtfsViagem> viagens, DateOnly inicio, DateOnly fim)
    {
        var lista = viagens.ToList();
        var anos = Enumerable.Range(inicio.Year, fim.Year - inicio.Year + 1).Where(a =>
        {
            var (i, f) = PlanoOperacaoService.LimitarAoAno(a, inicio, fim);
            return lista.Any(v => dados.Dias(v, i, f).Any());
        }).ToList();
        return anos.Count > 0 ? anos : [inicio.Year];
    }

    /// <param name="planoIds">Planos existentes onde a importação vai cair (vazio = plano novo, por substituição).</param>
    public async Task<GtfsImportPreview> PreverAsync(GtfsFeed feed, GtfsDadosImportacao dados, DateOnly inicio, DateOnly fim, IReadOnlyCollection<int> planoIds,
        CancellationToken ct = default)
    {
        var codigos = dados.Paragens.Keys.ToList();
        var existentes = await db.Paragens.Where(p => p.OwnerId == feed.OwnerId && codigos.Contains(p.Codigo)).ToDictionaryAsync(p => p.Codigo, ct);
        int novas = 0, atualizar = 0, iguais = 0;
        foreach (var p in dados.Paragens.Values)
        {
            if (!existentes.TryGetValue(p.StopId, out var e)) novas++;
            else if (Difere(e, p)) atualizar++;
            else iguais++;
        }

        var circulacoes = await CirculacoesExistentes(feed.OwnerId, dados, planoIds, ct);
        var conflitos = new List<string>();
        var rotas = dados.Viagens.GroupBy(v => v.RouteId).Select(g =>
        {
            int n = 0, u = 0, c = 0;
            foreach (var v in g)
                switch (Estado(feed, v, circulacoes, out var motivo))
                {
                    case null: n++; break;
                    case true: u++; break;
                    default: c++; if (conflitos.Count < 50) conflitos.Add(motivo!); break;
                }
            var r = dados.Rotas.GetValueOrDefault(g.Key);
            return new GtfsImportRotaPreview(g.Key, r?.Linha, r?.Designacao, g.Count(), n, u, c);
        }).OrderBy(r => r.Linha, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.RouteId).ToList();

        var dias = dados.Viagens.Sum(v => dados.Dias(v, inicio, fim).Count());
        return new GtfsImportPreview(novas, atualizar, iguais, rotas, conflitos, dados.Avisos, inicio, fim, dias);
    }

    /// <summary>
    /// Importa o intervalo, contado pelo dia de chegada ao TIC. Os dias determinam o plano de operação: cada ano com
    /// dias vai para o plano do operador nesse ano (criado se não existir), num lote próprio. Tudo ou nada.
    /// </summary>
    /// <param name="modo">Importar para os planos em vigor ou substituí-los por planos novos
    /// (ignorado na reimportação de um lote que já tem plano: fica no mesmo plano e só leva os dias desse ano).</param>
    /// <param name="importacaoId">Lote a atualizar (reimportação); null cria um lote novo por ano.</param>
    public async Task<GtfsImportResultado> ImportarAsync(GtfsFeed feed, GtfsDadosImportacao dados, ISet<string> routeIds,
        DateOnly inicio, DateOnly fim, ModoPlano modo, int? importacaoId = null, CancellationToken ct = default)
    {
        var lote = importacaoId is null ? null
            : await db.Importacoes.Include(i => i.PlanoOperacao)
                .FirstOrDefaultAsync(i => i.Id == importacaoId && i.Origem == ImportacaoOrigem.Gtfs && i.GtfsFeedId == feed.Id, ct)
              ?? throw new InvalidDataException($"A importação #{importacaoId} não existe ou não é deste feed.");
        var viagens = dados.Viagens.Where(v => routeIds.Contains(v.RouteId)).ToList();
        var anos = lote?.PlanoOperacao is { } fixo ? [fixo.Ano] : Anos(dados, viagens, inicio, fim);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var resultados = new List<GtfsImportResultado>();
        foreach (var ano in anos)
        {
            var (i, f) = PlanoOperacaoService.LimitarAoAno(ano, inicio, fim);
            // Com vários anos, cada plano só leva as viagens com dias nesse ano (as que não têm dias ficam no primeiro).
            var doAno = anos.Count == 1 ? viagens
                : viagens.Where(v => dados.Dias(v, i, f).Any() || (ano == anos[0] && !dados.Dias(v, inicio, fim).Any())).ToList();
            resultados.Add(await ImportarAnoAsync(feed, dados, doAno, routeIds, i, f, new DestinoPlano(modo, ano, null),
                ano == anos[0] ? lote : null, ct));
        }
        await tx.CommitAsync(ct);
        return new GtfsImportResultado(resultados[0].ImportacaoId, resultados.Sum(r => r.ParagensNovas), resultados.Sum(r => r.ParagensAtualizadas),
            resultados.Sum(r => r.CirculacoesNovas), resultados.Sum(r => r.CirculacoesAtualizadas), resultados.Sum(r => r.Ignoradas), resultados.Sum(r => r.Dias))
        {
            Lotes = resultados.SelectMany(r => r.Lotes).ToList()
        };
    }

    private async Task<GtfsImportResultado> ImportarAnoAsync(GtfsFeed feed, GtfsDadosImportacao dados, List<GtfsViagem> viagens, ISet<string> routeIds,
        DateOnly inicio, DateOnly fim, DestinoPlano destino, Importacao? lote, CancellationToken ct)
    {
        var reimportacao = lote is not null;
        var operador = await db.Operadores.FirstAsync(o => o.Id == feed.OperadorId, ct);
        var tic = gtfs.ParagensTic(operador).ToHashSet(StringComparer.Ordinal);

        // Plano de operação e truncagem do calendário ao ano do plano.
        // O plano é do operador do feed (ou do seu grupo).
        var titular = PlanoOperacao.Titular(operador);
        var plano = await planos.ResolverAsync(lote?.PlanoOperacaoId is { } planoLote
                ? new DestinoPlano(ModoPlano.ImportarNoSelecionado, 0, planoLote) : destino,
            titular, $"importação GTFS do feed \"{feed.Nome}\"", ct);
        (inicio, fim) = PlanoOperacaoService.LimitarAoAno(plano.Ano, inicio, fim);
        if (fim < inicio)
            throw new InvalidDataException($"O intervalo escolhido não tem dias no ano {plano.Ano} do plano {plano.Codigo}.");

        var circulacoes = await CirculacoesExistentes(feed.OwnerId, dados, [plano.Id], ct);
        // O mesmo serviço noutro ano: a circulação nova fica com o ID TIC, a declaração e os dados que não vêm no GTFS.
        var idsNovos = viagens.Select(v => v.TripId).Where(t => !circulacoes.ContainsKey(t)).ToList();
        var outrosAnos = (await db.Circulacoes.AsNoTracking()
                .Where(c => c.OwnerId == feed.OwnerId && c.OperadorId == operador.Id && idsNovos.Contains(c.ViagemId) && c.PlanoOperacao!.Ano != plano.Ano)
                .OrderByDescending(c => c.PlanoOperacao!.Ano).ToListAsync(ct))
            .GroupBy(c => c.ViagemId).ToDictionary(g => g.Key, g => g.First());
        var aImportar = viagens.Where(v => Estado(feed, v, circulacoes, out _) is not false).ToList();

        if (lote is null)
        {
            lote = new Importacao { OwnerId = feed.OwnerId, Origem = ImportacaoOrigem.Gtfs, GtfsFeedId = feed.Id, Nome = feed.Nome };
            db.Importacoes.Add(lote);
        }
        lote.PlanoOperacao = plano;
        lote.AnoPlano = plano.Ano;

        // 1) Paragens usadas pelas viagens importadas
        var codigos = aImportar.SelectMany(v => v.Paragens).Distinct().ToList();
        var paragens = await db.Paragens.Where(p => p.OwnerId == feed.OwnerId && codigos.Contains(p.Codigo)).ToDictionaryAsync(p => p.Codigo, ct);
        int paragensNovas = 0, paragensAtualizadas = 0;
        foreach (var codigo in codigos)
        {
            var g = dados.Paragens[codigo];
            if (!paragens.TryGetValue(codigo, out var p))
            {
                paragens[codigo] = p = new Paragem { OwnerId = feed.OwnerId, Codigo = codigo };
                db.Paragens.Add(p);
                paragensNovas++;
            }
            else if (Difere(p, g)) paragensAtualizadas++;
            else continue;
            p.Nome = Truncar(g.Nome, 200) ?? codigo;
            p.Latitude = g.Latitude;
            p.Longitude = g.Longitude;
        }
        await db.SaveChangesAsync(ct);

        // 2) Circulações existentes: substitui os dias dentro do intervalo importado
        var idsAtualizar = aImportar.Where(v => circulacoes.ContainsKey(v.TripId)).Select(v => circulacoes[v.TripId].Id).ToList();
        await db.Horarios.Include(h => h.Percurso).Where(h => idsAtualizar.Contains(h.CirculacaoId)).LoadAsync(ct);
        var manuais = await geracao.DiasManuaisAsync(idsAtualizar, ct);
        // (e os dias fora do ano do plano: o calendário de um plano fica sempre entre 1 jan e 31 dez)
        var (jan1, dez31) = (PlanoOperacao.InicioAno(plano.Ano), PlanoOperacao.FimAno(plano.Ano));
        await db.CirculacaoDias.Where(d => idsAtualizar.Contains(d.CirculacaoId)
            && ((d.Data >= inicio && d.Data <= fim) || d.Data < jan1 || d.Data > dez31)).ExecuteDeleteAsync(ct);

        // 3) Circulações, horários (horas e percurso) e calendário
        int novas = 0, totalDias = 0;
        var importadas = new List<(Circulacao Circulacao, Horario Horario)>();
        foreach (var v in aImportar)
        {
            if (!circulacoes.TryGetValue(v.TripId, out var c))
            {
                c = new Circulacao
                {
                    OwnerId = feed.OwnerId, OperadorId = operador.Id, ViagemId = v.TripId, Ambito = operador.Ambito,
                    Comentarios = $"Importado do feed GTFS \"{feed.Nome}\"."
                };
                if (outrosAnos.TryGetValue(v.TripId, out var o))
                {
                    (c.Ambito, c.Categoria, c.IdTic) = (o.Ambito, o.Categoria, o.IdTic);
                    (c.DeclaracaoCapacidade, c.DeclaracaoId, c.IdDcp) = (o.DeclaracaoCapacidade, o.DeclaracaoId, o.IdDcp);
                    (c.Autorizacao, c.AutorizacaoValidade, c.TempoEmbarqueMinutos) = (o.Autorizacao, o.AutorizacaoValidade, o.TempoEmbarqueMinutos);
                }
                db.Circulacoes.Add(c);
                novas++;
            }
            var rota = dados.Rotas.GetValueOrDefault(v.RouteId);
            c.LinhaId = Truncar(v.BusNumber ?? rota?.Linha, 50);
            c.DesignacaoLinha = Truncar(rota?.Designacao, 200);
            c.Origem = paragens[v.Paragens[0]];
            c.Destino = paragens[v.Paragens[^1]];
            c.GtfsFeedId = feed.Id;
            c.Importacao = lote;
            c.PlanoOperacao = plano;
            // Percurso a partir da paragem do TIC (inclusive).
            var noTic = Math.Max(0, v.Paragens.ToList().FindIndex(tic.Contains));
            var horario = HorarioRegras.Obter(c, v.Chegada, v.Partida, v.TripId, v.Paragens.Skip(noTic).Select(p => paragens[p].Id).ToList(), OrigemHorario.Gtfs);
            importadas.Add((c, horario));
            var dias = dados.Dias(v, inicio, fim).ToList();
            // Os dias com horas editadas à mão mantêm-nas.
            var aMao = manuais[c.Id].ToDictionary(d => d.Data, d => c.Horarios.First(h => h.Id == d.HorarioId));
            // Só contam os dias dentro da vigência do horário (se tiver sido definida).
            c.Dias = dias.Select(d => new CirculacaoDia { Data = d, Horario = aMao.GetValueOrDefault(d, horario) }).Where(d => d.Horario!.Vigente(d.Data)).ToList();
            totalDias += c.Dias.Count;
        }
        lote.Estado = ImportacaoEstado.Aplicada;
        lote.AplicadaEm = DateTime.UtcNow;
        lote.Aplicacoes++;
        lote.Rotas = string.Join("\n", routeIds.Order(StringComparer.Ordinal));
        lote.DataInicio = inicio;
        lote.DataFim = fim;
        lote.NumOperadores = 1;
        lote.NumParagens = codigos.Count;
        lote.NumCirculacoes = aImportar.Count;
        lote.NumDias = totalDias;
        await db.SaveChangesAsync(ct);
        await geracao.ConcluirImportacaoAsync(importadas, ct);

        var r = new GtfsImportResultado(lote.Id, paragensNovas, paragensAtualizadas, novas, aImportar.Count - novas, viagens.Count - aImportar.Count, totalDias)
        {
            Lotes = [(lote.Id, plano.Codigo)]
        };
        await log.LogAsync(CategoriaRegisto.Gtfs, "Importação",
            $"Importação #{lote.Id}{(reimportacao ? " (reimportação)" : "")} no plano {plano.Codigo} ({inicio:dd/MM/yyyy}–{fim:dd/MM/yyyy}, {routeIds.Count} rota(s)): paragens {r.ParagensNovas} novas / {r.ParagensAtualizadas} atualizadas; "
            + $"circulações {r.CirculacoesNovas} novas / {r.CirculacoesAtualizadas} atualizadas / {r.Ignoradas} ignoradas (conflito); {r.Dias} dias de calendário.",
            r.Ignoradas > 0 ? NivelRegisto.Aviso : NivelRegisto.Info, feed.Id, feed.OwnerId);
        return r;
    }

    /// <summary>Circulações do plano (e as antigas sem plano, que passam para o plano) com os trip_id do feed.</summary>
    private Task<Dictionary<string, Circulacao>> CirculacoesExistentes(string ownerId, GtfsDadosImportacao dados, IReadOnlyCollection<int> planoIds, CancellationToken ct)
    {
        var ids = dados.Viagens.Select(v => v.TripId).ToList();
        return PlanoOperacaoService.CirculacoesDoPlanoAsync(db.Circulacoes.Where(c => c.OwnerId == ownerId && ids.Contains(c.ViagemId)), planoIds, ct);
    }

    /// <summary>null = nova, true = atualiza existente, false = conflito (não importada).</summary>
    private static bool? Estado(GtfsFeed feed, GtfsViagem v, Dictionary<string, Circulacao> existentes, out string? motivo)
    {
        motivo = null;
        if (v.TripId.Length > MaxCodigo)
        {
            motivo = $"trip_id \"{v.TripId}\" tem mais de {MaxCodigo} caracteres.";
            return false;
        }
        if (!existentes.TryGetValue(v.TripId, out var c)) return null;
        if (c.OperadorId == feed.OperadorId) return true;
        motivo = $"Já existe a circulação {v.TripId} de outro operador.";
        return false;
    }

    private static bool Difere(Paragem e, GtfsParagem g) =>
        e.Nome != (Truncar(g.Nome, 200) ?? g.StopId) || e.Latitude != g.Latitude || e.Longitude != g.Longitude;

    private static string? Truncar(string? s, int max) =>
        string.IsNullOrWhiteSpace(s) ? null : s.Length <= max ? s : s[..max];

    // ---- Leitura do GTFS ----

    public static GtfsDadosImportacao Ler(string zipPath, IReadOnlyCollection<string> ticStopIds)
    {
        var tic = ticStopIds.ToHashSet(StringComparer.Ordinal);
        var dados = new GtfsDadosImportacao();
        using var zip = ZipFile.OpenRead(zipPath);
        var entries = zip.Entries.Where(e => !string.IsNullOrEmpty(e.Name))
            .GroupBy(e => e.Name.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.First());
        ZipArchiveEntry? Entry(string name) => entries.GetValueOrDefault(name);

        if (Entry("agency.txt") is { } agency)
            GtfsTicFilter.ForEachRow(agency, row => dados.FusoHorario ??= row.Get("agency_timezone"));

        if (Entry("stops.txt") is { } stops)
            GtfsTicFilter.ForEachRow(stops, row =>
            {
                if (row.Get("stop_id") is not { Length: > 0 } id) return;
                if (id.Length > MaxCodigo) { dados.Avisos.Add($"stop_id \"{id}\" tem mais de {MaxCodigo} caracteres; ignorado."); return; }
                dados.Paragens[id] = new GtfsParagem(id, row.Get("stop_name") ?? id, Coord(row.Get("stop_lat")), Coord(row.Get("stop_lon")));
            });

        if (Entry("routes.txt") is { } routes)
            GtfsTicFilter.ForEachRow(routes, row =>
            {
                if (row.Get("route_id") is not { Length: > 0 } id) return;
                var curto = row.Get("route_short_name");
                var longo = row.Get("route_long_name");
                dados.Rotas[id] = new GtfsRota(id, string.IsNullOrEmpty(curto) ? id : curto, string.IsNullOrEmpty(longo) ? null : longo);
            });

        var trips = new Dictionary<string, (string Route, string Service, string? Bus)>(StringComparer.Ordinal);
        if (Entry("trips.txt") is { } tripsEntry)
            GtfsTicFilter.ForEachRow(tripsEntry, row =>
            {
                if (row.Get("trip_id") is { Length: > 0 } id)
                    trips[id] = (row.Get("route_id") ?? "", row.Get("service_id") ?? "", row.Get("bus_number") is { Length: > 0 } bus ? bus : null);
            });

        var horarios = new Dictionary<string, List<(int Seq, string Stop, string? Chegada, string? Partida)>>(StringComparer.Ordinal);
        if (Entry("stop_times.txt") is { } stopTimes)
            GtfsTicFilter.ForEachRow(stopTimes, row =>
            {
                if (row.Get("trip_id") is not { Length: > 0 } t || row.Get("stop_id") is not { Length: > 0 } s) return;
                int.TryParse(row.Get("stop_sequence"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seq);
                if (!horarios.TryGetValue(t, out var list)) horarios[t] = list = [];
                list.Add((seq, s, row.Get("arrival_time"), row.Get("departure_time")));
            });

        foreach (var (tripId, (routeId, serviceId, busNumber)) in trips)
        {
            if (!horarios.TryGetValue(tripId, out var list)) continue;
            list.Sort((a, b) => a.Seq.CompareTo(b.Seq));
            var noTic = list.Select((h, i) => (h, i)).Where(x => tic.Contains(x.h.Stop)).Select(x => x.i).ToList();
            if (noTic.Count == 0) continue;
            var paragens = list.Select(h => h.Stop).Where(dados.Paragens.ContainsKey).ToList();
            if (paragens.Count == 0) continue;

            // Chegada ao TIC (se não for a origem) e partida do TIC (se não for o destino).
            var chegada = noTic[0] > 0 ? Hora(list[noTic[0]].Chegada ?? list[noTic[0]].Partida) : null;
            var partida = noTic[^1] < list.Count - 1 ? Hora(list[noTic[^1]].Partida ?? list[noTic[^1]].Chegada) : null;
            if (chegada is null && partida is null) partida = Hora(list[noTic[0]].Partida);
            var (hPartida, dPartida) = partida ?? (null, 0);
            var (hChegada, dChegada) = chegada ?? (null, 0);
            // O dia da circulação é o da chegada ao TIC: chega às 23:50 e parte às 24:20 → dia de serviço, partida no dia seguinte.
            dados.Viagens.Add(new GtfsViagem(tripId, routeId, serviceId, paragens, hChegada, hPartida, chegada is not null ? dChegada : dPartida)
            {
                SegundosChegadaTic = Segundos(list[noTic[0]].Chegada) ?? Segundos(list[noTic[0]].Partida),
                SegundosPartidaTic = Segundos(list[noTic[^1]].Partida) ?? Segundos(list[noTic[^1]].Chegada),
                BusNumber = busNumber
            });
        }

        LerCalendario(dados, Entry("calendar.txt"), Entry("calendar_dates.txt"));
        return dados;
    }

    private static void LerCalendario(GtfsDadosImportacao dados, ZipArchiveEntry? calendar, ZipArchiveEntry? calendarDates)
    {
        SortedSet<DateOnly> Servico(string id) =>
            dados.Servicos.TryGetValue(id, out var s) ? s : dados.Servicos[id] = [];
        string[] semana = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"];

        if (calendar is not null)
            GtfsTicFilter.ForEachRow(calendar, row =>
            {
                if (row.Get("service_id") is not { Length: > 0 } id
                    || Data(row.Get("start_date")) is not { } inicio || Data(row.Get("end_date")) is not { } fim || fim < inicio) return;
                var dias = semana.Select(d => row.Get(d) == "1").ToArray();
                var set = Servico(id);
                for (var d = inicio; d <= fim; d = d.AddDays(1))
                    if (dias[(int)d.DayOfWeek]) set.Add(d);
            });

        if (calendarDates is not null)
            GtfsTicFilter.ForEachRow(calendarDates, row =>
            {
                if (row.Get("service_id") is not { Length: > 0 } id || Data(row.Get("date")) is not { } d) return;
                if (row.Get("exception_type") == "1") Servico(id).Add(d);
                else if (row.Get("exception_type") == "2") Servico(id).Remove(d);
            });
    }

    /// <summary>"HH:MM:SS" do GTFS (pode passar das 24:00) → hora do dia e nº de dias a somar.</summary>
    private static (TimeOnly?, int)? Hora(string? s)
    {
        var partes = s?.Split(':');
        if (partes is not { Length: >= 2 }
            || !int.TryParse(partes[0], out var h) || !int.TryParse(partes[1], out var m) || h < 0 || m is < 0 or > 59) return null;
        var seg = partes.Length > 2 && int.TryParse(partes[2], out var x) && x is >= 0 and < 60 ? x : 0;
        return (new TimeOnly(h % 24, m, seg), h / 24);
    }

    private static int? Segundos(string? s) =>
        Hora(s) is var (hora, dias) && hora is { } h ? dias * 86400 + (int)h.ToTimeSpan().TotalSeconds : null;

    private static DateOnly? Data(string? s) =>
        DateOnly.TryParseExact(s, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static decimal? Coord(string? s) =>
        decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? Math.Round(d, 6) : null;
}
