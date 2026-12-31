using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AppTIC.Web.Services;

public record ExcelImportOperadorPreview(string Nif, string Nome, bool Novo, int Circulacoes, int Novas, int Atualizar, int Conflitos, int Dias);

public record ExcelImportPreview(
    int OperadoresNovos, int ParagensNovas, int ParagensAtualizar, int ParagensIguais,
    IReadOnlyList<ExcelImportOperadorPreview> Operadores, IReadOnlyList<string> Conflitos, IReadOnlyList<string> Avisos,
    DateOnly? Inicio, DateOnly? Fim, int Dias, int Ausentes, PartesPlano Partes, int SemCirculacao,
    int TempoEmbarque, int Terminam, int Iniciam)
{
    public int Novas => Operadores.Sum(o => o.Novas);
    public int Atualizar => Operadores.Sum(o => o.Atualizar);
    public int EmConflito => Operadores.Sum(o => o.Conflitos);
}

public record ExcelImportResultado(int OperadoresNovos, int ParagensNovas, int ParagensAtualizadas, int CirculacoesNovas,
    int CirculacoesAtualizadas, int Ignoradas, int Removidas, int Dias, int SemCirculacao);

/// <summary>
/// Importa operadores, paragens, circulações (com percurso) e calendário a partir da folha Excel de planeamento.
/// Operador ↔ NIF; Paragem ↔ paragem_id (Código); Circulação ↔ viagem_id (ID de viagem). Voltar a importar atualiza os existentes.
/// Pode importar-se só algumas partes (<see cref="PartesPlano"/>): sem "Circulações", só se atualizam as que já estão nos planos em vigor.
/// </summary>
public class ExcelImportService(ApplicationDbContext db, IOptions<GtfsOptions> options, IActivityLog log, NumeracaoService numeracao,
    PlanoOperacaoService planos, GeracaoPlanoService geracao)
{
    private const int MaxConflitos = 50;

    /// <summary>O que cada linha da folha "circulações" vai fazer: criar, atualizar ou ficar de fora (conflito).</summary>
    private sealed record Plano(
        Dictionary<string, Operador> Operadores,
        Dictionary<string, Paragem> Paragens,
        List<Linha> Linhas);

    /// <summary>Linha da folha com os anos em que tem dias e a circulação que já existe para cada ano (se existir).</summary>
    /// <param name="SemCirculacao">Anos com dias na folha sem circulação no plano, quando não se importam circulações.</param>
    private sealed record Linha(ExcelCirculacao Excel, IReadOnlyList<int> Anos, IReadOnlyDictionary<int, Circulacao> Existentes, string? Conflito, int SemCirculacao);

    /// <summary>Os dias do período que tinham o horário antigo passam para o novo.</summary>
    private sealed record Troca(Horario Antigo, Horario Novo, DateOnly De, DateOnly Ate);

    /// <summary>Anos com dias no calendário da folha (sem nenhum dia, o do início do calendário ou o atual).</summary>
    public static List<int> Anos(ExcelDados dados)
    {
        var anos = dados.Circulacoes.SelectMany(c => c.Dias).Select(d => d.Year).Distinct().Order().ToList();
        return anos.Count > 0 ? anos : [dados.Inicio?.Year ?? DateTime.Today.Year];
    }

    /// <summary>Anos da circulação; sem dias, fica no primeiro ano da folha.</summary>
    public static List<int> AnosDaCirculacao(ExcelCirculacao x, IReadOnlyList<int> anosFolha)
    {
        var anos = x.Dias.Select(d => d.Year).Distinct().Order().ToList();
        return anos.Count > 0 ? anos : [anosFolha[0]];
    }

    /// <summary>Planos a que a folha se destina: operador/grupo já existente e ano com circulações.</summary>
    public async Task<List<(int Titular, int Ano)>> AlvosAsync(string ownerId, ExcelDados dados, CancellationToken ct = default)
    {
        var anos = Anos(dados);
        var nifs = dados.Circulacoes.Select(c => c.Nif).Where(n => n.Length > 0).Distinct().ToList();
        var titulares = (await db.Operadores.Where(o => o.OwnerId == ownerId && nifs.Contains(o.Nif!))
            .Select(o => new { o.Nif, Titular = o.GrupoId ?? o.Id }).ToListAsync(ct)).ToDictionary(o => o.Nif!, o => o.Titular, StringComparer.OrdinalIgnoreCase);
        return dados.Circulacoes.Where(c => titulares.ContainsKey(c.Nif))
            .SelectMany(c => AnosDaCirculacao(c, anos).Select(a => (titulares[c.Nif], a))).Distinct().ToList();
    }

    /// <summary>Dias de calendário da circulação dentro do ano do plano (1 jan – 31 dez).</summary>
    public static SortedSet<DateOnly> DiasNoAno(ExcelCirculacao x, int ano) =>
        x.Dias.GetViewBetween(PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));

    /// <summary>
    /// Depois de aplicada, a importação volta sempre aos planos em vigor (não os substitui). Sem importar circulações também
    /// não: o plano novo ficaria vazio.
    /// </summary>
    public static ModoPlano ModoEfetivo(Importacao importacao, ModoPlano modo, PartesPlano partes = PartesPlano.Todas) =>
        importacao.AnoPlano is not null || !partes.HasFlag(PartesPlano.Circulacoes) ? ModoPlano.ImportarNoSelecionado : modo;

    /// <summary>Numa importação parcial, uma folha em falta não pode apagar o que já existe.</summary>
    private static void Validar(ExcelDados dados, PartesPlano partes)
    {
        if (partes == PartesPlano.Nenhuma) throw new InvalidDataException("Escolha pelo menos uma parte do ficheiro a importar.");
        if (partes == PartesPlano.Todas) return;
        if (partes.HasFlag(PartesPlano.Calendarios) && dados.Inicio is null)
            throw new InvalidDataException("O ficheiro não tem dias na folha \"calendário\": não é possível importar os calendários.");
        if (partes.HasFlag(PartesPlano.Percursos) && dados.Circulacoes.All(c => c.Percurso.Count == 0))
            throw new InvalidDataException("O ficheiro não tem percursos na folha \"percursos\": não é possível importar os percursos.");
    }

    /// <summary>Operadores/grupos (titulares dos planos) já existentes que constam da folha.</summary>
    public async Task<List<int>> TitularesAsync(string ownerId, ExcelDados dados, CancellationToken ct = default)
    {
        var nifs = dados.Circulacoes.Select(c => c.Nif).Where(n => n.Length > 0).Distinct().ToList();
        return await db.Operadores.Where(o => o.OwnerId == ownerId && nifs.Contains(o.Nif!))
            .Select(o => o.GrupoId ?? o.Id).Distinct().ToListAsync(ct);
    }

    public async Task<ExcelImportPreview> PreverAsync(Importacao importacao, ExcelDados dados, ModoPlano modo,
        PartesPlano partes = PartesPlano.Todas, CancellationToken ct = default)
    {
        Validar(dados, partes);
        var criar = partes.HasFlag(PartesPlano.Circulacoes);
        var anos = Anos(dados);
        var planosAno = await planos.PlanosExistentesAsync(ModoEfetivo(importacao, modo, partes), anos, await TitularesAsync(importacao.OwnerId, dados, ct), ct);
        var plano = await PlanearAsync(importacao.OwnerId, dados, anos, planosAno, partes, seguir: false, ct);

        int paragensNovas = 0, paragensAtualizar = 0, paragensIguais = 0;
        foreach (var p in partes.HasFlag(PartesPlano.Paragens) ? dados.Paragens.Values.AsEnumerable() : [])
        {
            if (!plano.Paragens.TryGetValue(p.Codigo, out var e)) paragensNovas++;
            else if (Difere(e, p)) paragensAtualizar++;
            else paragensIguais++;
        }

        var operadores = plano.Linhas.Where(l => l.Excel.Nif.Length > 0).GroupBy(l => l.Excel.Nif, StringComparer.OrdinalIgnoreCase).Select(g =>
        {
            var nome = plano.Operadores.TryGetValue(g.Key, out var o) ? o.Abreviatura ?? o.Designacao
                : dados.Operadores.TryGetValue(g.Key, out var x) ? x.Abreviatura ?? x.Designacao
                : g.First().Excel.OperadorNome ?? g.Key;
            var validas = g.Where(l => l.Conflito is null).ToList();
            return new ExcelImportOperadorPreview(g.Key, nome, criar && o is null, g.Count(), validas.Sum(l => l.Anos.Count - l.Existentes.Count),
                validas.Sum(l => l.Existentes.Count), g.Count() - validas.Count,
                !partes.HasFlag(PartesPlano.Calendarios) ? 0 : validas.Sum(l => l.Anos.Sum(a => DiasNoAno(l.Excel, a).Count)));
        }).OrderBy(o => o.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();

        var conflitos = plano.Linhas.Where(l => l.Conflito is not null)
            .Select(l => $"Linha {l.Excel.Linha}, viagem {l.Excel.ViagemId}: {l.Conflito}.").ToList();
        if (conflitos.Count > MaxConflitos)
            conflitos = [.. conflitos.Take(MaxConflitos), $"… e mais {conflitos.Count - MaxConflitos}."];

        var ids = plano.Linhas.Where(l => l.Conflito is null).SelectMany(l => l.Existentes.Values).Select(c => c.Id).ToList();
        // Por aplicar ainda não há circulações desta importação.
        var ausentes = importacao.AnoPlano is null || !criar ? 0 : await Ausentes(importacao.Id, anos, ids).CountAsync(ct);

        return new ExcelImportPreview(operadores.Count(o => o.Novo), paragensNovas, paragensAtualizar, paragensIguais,
            operadores, conflitos, dados.Avisos, dados.Inicio, dados.Fim, operadores.Sum(o => o.Dias), ausentes,
            partes, plano.Linhas.Sum(l => l.SemCirculacao), await TempoEmbarqueAsync(ct),
            plano.Linhas.Count(l => l.Conflito is null && l.Excel is { Chegada: not null, Partida: null }),
            plano.Linhas.Count(l => l.Conflito is null && l.Excel is { Chegada: null, Partida: not null }));
    }

    /// <summary>Tempo de embarque/desembarque definido no backoffice (Cais do terminal), para as horas em falta na folha.</summary>
    private async Task<int> TempoEmbarqueAsync(CancellationToken ct) =>
        await db.ConfiguracoesTerminal.Where(c => c.Id == ConfiguracaoTerminal.IdUnico).Select(c => (int?)c.TempoEmbarqueMinutos).FirstOrDefaultAsync(ct)
        ?? ConfiguracaoTerminal.TempoEmbarquePorOmissao;

    /// <summary>
    /// Circulações desta importação que já não constam do ficheiro, nos anos que ele abrange (as dos planos de outros
    /// anos não são afetadas).
    /// </summary>
    private IQueryable<Circulacao> Ausentes(int importacaoId, List<int> anos, List<int> presentes) =>
        db.Circulacoes.Where(c => c.ImportacaoId == importacaoId && !presentes.Contains(c.Id)
            && (c.PlanoOperacaoId == null || anos.Contains(c.PlanoOperacao!.Ano)));

    private static (DateOnly?, DateOnly?) LimitarAoAno(ExcelDados dados, int ano)
    {
        var (i, f) = PlanoOperacaoService.LimitarAoAno(ano, dados.Inicio, dados.Fim);
        return f < i ? (null, null) : (i, f);
    }

    /// <summary>
    /// Aplica a folha: cria os operadores e paragens em falta, cria ou atualiza as circulações (percurso, horas no TIC e
    /// dias dentro do intervalo do calendário da folha) e marca-as com o Id da importação.
    /// Com <paramref name="removerAusentes"/>, elimina as circulações desta importação que já não constam do ficheiro.
    /// </summary>
    /// <param name="modo">Planos de operação: os dias determinam o ano, e cada operador (ou o seu grupo) tem um plano por ano.
    /// Substituir: planos novos. Importar: os planos em vigor (criados se não existirem). Depois da primeira aplicação,
    /// volta sempre aos planos em vigor.</param>
    /// <param name="partes">O que importar. Sem "Circulações" não se cria nem se muda a importação a que as circulações pertencem:
    /// só se corrigem os horários, percursos e/ou calendários das que já estão nos planos. As circulações novas entram completas.</param>
    /// <remarks>Uma circulação com dias em dois anos dá uma circulação em cada plano. O dia de uma circulação é o da chegada
    /// ao TIC (a partida pode ser no dia seguinte, mesmo que seja já 1 jan do ano seguinte).</remarks>
    public async Task<ExcelImportResultado> AplicarAsync(Importacao importacao, ExcelDados dados, bool removerAusentes,
        ModoPlano modo, PartesPlano partes = PartesPlano.Todas, CancellationToken ct = default)
    {
        Validar(dados, partes);
        var owner = importacao.OwnerId;
        modo = ModoEfetivo(importacao, modo, partes);
        var criar = partes.HasFlag(PartesPlano.Circulacoes);
        var comCalendario = partes.HasFlag(PartesPlano.Calendarios);
        var servico = partes & PartesPlano.Servico;
        var anos = Anos(dados);
        var tempoEmbarque = await TempoEmbarqueAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var planosAno = await planos.PlanosExistentesAsync(modo, anos, await TitularesAsync(owner, dados, ct), ct);
        var plano = await PlanearAsync(owner, dados, anos, planosAno, partes, seguir: true, ct);
        var aImportar = plano.Linhas.Where(l => l.Conflito is null && l.Anos.Count > 0).ToList();

        // 1) Operadores em falta (os existentes não são alterados)
        var operadoresNovos = 0;
        foreach (var nif in aImportar.Select(l => l.Excel.Nif).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (plano.Operadores.ContainsKey(nif)) continue;
            var x = dados.Operadores.GetValueOrDefault(nif);
            var o = new Operador
            {
                OwnerId = owner, Nif = nif,
                Designacao = x?.Designacao ?? aImportar.First(l => l.Excel.Nif.Equals(nif, StringComparison.OrdinalIgnoreCase)).Excel.OperadorNome ?? nif,
                Alvara = x?.Alvara, AlvaraValidade = x?.AlvaraValidade, Ambito = x?.Ambito, Abreviatura = x?.Abreviatura, Comentarios = x?.Comentarios
            };
            db.Operadores.Add(o);
            plano.Operadores[nif] = o;
            operadoresNovos++;
        }

        // 2) Paragens da folha "paragens"
        int paragensNovas = 0, paragensAtualizadas = 0;
        foreach (var x in partes.HasFlag(PartesPlano.Paragens) ? dados.Paragens.Values.AsEnumerable() : [])
        {
            if (!plano.Paragens.TryGetValue(x.Codigo, out var p))
            {
                plano.Paragens[x.Codigo] = p = new Paragem { OwnerId = owner, Codigo = x.Codigo };
                db.Paragens.Add(p);
                paragensNovas++;
            }
            else if (Difere(p, x)) paragensAtualizadas++;
            else continue;
            p.Nome = x.Nome;
            p.Latitude = x.Latitude;
            p.Longitude = x.Longitude;
            if (x.Comentarios is not null) p.Comentarios = x.Comentarios;
        }
        await db.SaveChangesAsync(ct);

        // Plano de operação de cada operador/grupo em cada ano com dias (os operadores novos já têm Id).
        var planosPorTitular = new Dictionary<(int Titular, int Ano), PlanoOperacao>();
        foreach (var alvo in aImportar.SelectMany(l => l.Anos.Select(a => (Titular: PlanoOperacao.Titular(plano.Operadores[l.Excel.Nif]), Ano: a)))
                     .Distinct().OrderBy(a => a.Ano))
            planosPorTitular[alvo] = await planos.ResolverAsync(new DestinoPlano(modo, alvo.Ano, null), alvo.Titular,
                $"importação Excel #{importacao.Id} \"{importacao.Nome}\"", ct);
        if (aImportar.Count > 0) importacao.AnoPlano = anos[0];

        var idsExistentes = aImportar.SelectMany(l => l.Existentes.Values).Select(c => c.Id).ToList();
        var manuais = await geracao.DiasManuaisAsync(idsExistentes, ct);
        // Importação parcial: o que a folha não traz (dias, horas ou percurso) vem do que a circulação já tem.
        var diasAtuais = (servico is PartesPlano.Nenhuma or PartesPlano.Servico ? []
            : await db.CirculacaoDias.AsNoTracking().Where(d => idsExistentes.Contains(d.CirculacaoId))
                .Select(d => new { d.CirculacaoId, d.Data, d.HorarioId }).ToListAsync(ct))
            .ToLookup(d => d.CirculacaoId, d => (d.Data, d.HorarioId));

        // 3) Circulações existentes: substitui os dias dentro do intervalo do calendário da folha
        foreach (var ano in comCalendario ? anos : [])
        {
            var idsAtualizar = aImportar.Where(l => l.Existentes.ContainsKey(ano)).Select(l => l.Existentes[ano].Id).ToList();
            // (e os dias fora do ano do plano: o calendário de um plano fica sempre entre 1 jan e 31 dez)
            var (jan1, dez31) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
            var (inicioAno, fimAno) = LimitarAoAno(dados, ano);
            var (de, ate) = (inicioAno ?? DateOnly.MaxValue, fimAno ?? DateOnly.MinValue);
            await db.CirculacaoDias.Where(d => idsAtualizar.Contains(d.CirculacaoId)
                && ((d.Data >= de && d.Data <= ate) || d.Data < jan1 || d.Data > dez31)).ExecuteDeleteAsync(ct);
        }

        // 4) Circulações, horários (horas e percurso) e calendário
        int novas = 0, totalDias = 0;
        var tocadas = new List<Circulacao>();
        var importadas = new List<(Circulacao Circulacao, Horario Horario)>();
        var parciais = new List<Circulacao>();
        var trocas = new List<Troca>();
        // Declarações (id_DCP): Ano.Numero.Versao; sem ano no ficheiro, vale o (primeiro) ano do calendário da folha.
        var anoDcp = anos[0];
        var declaracoes = new Dictionary<(int, int), Declaracao>();
        var ticPorOperador = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (linha, ano) in aImportar.SelectMany(l => l.Anos.Select(a => (l, a))))
        {
            var x = linha.Excel;
            var operador = plano.Operadores[x.Nif];
            var horas = HorarioRegras.Preencher(x.Chegada, x.Partida, tempoEmbarque);
            var existente = linha.Existentes.GetValueOrDefault(ano);
            var c = existente;
            if (c is null)
            {
                c = new Circulacao { OwnerId = owner, ViagemId = x.ViagemId };
                db.Circulacoes.Add(c);
                novas++;
            }
            tocadas.Add(c);
            if (criar)
            {
                c.Operador = operador;
                c.LinhaId = x.LinhaId;
                c.DesignacaoLinha = x.DesignacaoLinha;
                c.Ambito = x.Ambito ?? c.Ambito ?? operador.Ambito;
                c.Autorizacao = x.Autorizacao;
                c.AutorizacaoValidade = x.AutorizacaoValidade;
                c.DeclaracaoCapacidade = x.DeclaracaoCapacidade;
                if (await numeracao.DeclaracaoDoFicheiroAsync(x.IdDcp, anoDcp, operador,
                        $"Importação Excel #{importacao.Id} ({importacao.NomeFicheiro})", declaracoes, ct) is { } dcp)
                    c.Declaracao = dcp;
                else if (x.IdDcp is not null)
                {
                    // Texto que não é Ano.Numero.Versao: fica como está, sem declaração.
                    c.Declaracao = null;
                    c.DeclaracaoId = null;
                    c.IdDcp = x.IdDcp;
                }
                c.IdTic = x.IdTic;
                c.Origem = x.OrigemCodigo is null ? null : plano.Paragens[x.OrigemCodigo];
                c.Destino = x.DestinoCodigo is null ? null : plano.Paragens[x.DestinoCodigo];
                c.TempoEmbarqueMinutos = x.TempoEmbarqueMinutos;
                if (x.Comentarios is not null || existente is null) c.Comentarios = x.Comentarios ?? $"Importado do Excel \"{importacao.NomeFicheiro}\".";
                c.Importacao = importacao;
                c.PlanoOperacao = planosPorTitular[(PlanoOperacao.Titular(operador), ano)];
            }
            if (existente is not null && servico == PartesPlano.Nenhuma) continue;

            // Nas linhas que iniciam ou terminam no TIC, o tempo é o que preencheu a hora em falta.
            if (horas.Calculada != HoraCalculada.Nenhuma && (existente is null || partes.HasFlag(PartesPlano.Horarios)))
                c.TempoEmbarqueMinutos = tempoEmbarque;

            // Percurso a partir da paragem do TIC (inclusive), como na importação do GTFS.
            if (!ticPorOperador.TryGetValue(x.Nif, out var tic))
                ticPorOperador[x.Nif] = tic = ParagensTic(operador).ToHashSet(StringComparer.Ordinal);
            var noTic = Math.Max(0, x.Percurso.FindIndex(tic.Contains));
            var dias = DiasNoAno(x, ano);
            if (existente is not null && servico != PartesPlano.Servico)
            {
                var (de, ate) = LimitarAoAno(dados, ano);
                // Sem linha na folha "percursos", mantém-se o percurso que tinha.
                var percurso = partes.HasFlag(PartesPlano.Percursos) && x.Percurso.Count > 0
                    ? x.Percurso.Skip(noTic).Select(p => plano.Paragens[p].Id).ToList() : null;
                totalDias += AtualizarParcial(c, horas, partes, percurso, dias, diasAtuais[c.Id].ToList(),
                    de ?? DateOnly.MaxValue, ate ?? DateOnly.MinValue, trocas);
                parciais.Add(c);
                continue;
            }
            // A folha não tem trip_id: um horário igual que já exista mantém o seu.
            var horario = HorarioRegras.Obter(c, horas.Chegada, horas.Partida, c.TripIds.Count == 1 ? c.TripIds[0] : null,
                x.Percurso.Skip(noTic).Select(p => plano.Paragens[p].Id).ToList(), OrigemHorario.Excel, qualquerTripId: true, horas.Calculada);
            importadas.Add((c, horario));

            // Os dias com horas editadas à mão mantêm-nas.
            var aMao = manuais[c.Id].ToDictionary(d => d.Data, d => c.Horarios.First(h => h.Id == d.HorarioId));
            // Só contam os dias dentro da vigência do horário (se tiver sido definida).
            c.Dias = dias.Select(d => new CirculacaoDia { Data = d, Horario = aMao.GetValueOrDefault(d, horario) }).Where(d => d.Horario!.Vigente(d.Data)).ToList();
            totalDias += c.Dias.Count;
        }

        foreach (var e in db.ChangeTracker.Entries<Circulacao>().Where(e => e.Entity.Declaracao is not null))
            e.Entity.IdDcp = e.Entity.Declaracao!.Codigo;

        importacao.Estado = ImportacaoEstado.Aplicada;
        importacao.AplicadaEm = DateTime.UtcNow;
        importacao.Aplicacoes++;
        importacao.DataInicio = dados.Inicio;
        importacao.DataFim = dados.Fim;
        importacao.NumOperadores = aImportar.Select(l => l.Excel.Nif).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        importacao.NumParagens = partes.HasFlag(PartesPlano.Paragens) ? dados.Paragens.Count : 0;
        importacao.NumCirculacoes = tocadas.Count;
        importacao.NumDias = totalDias;
        await db.SaveChangesAsync(ct);
        await geracao.ConcluirImportacaoAsync(importadas, ct);
        await ConcluirParciaisAsync(parciais, trocas, comCalendario, ct);
        // Outras circulações das mesmas declarações (de outros lotes) ficam com a versão atual.
        foreach (var d in declaracoes.Values) await numeracao.SincronizarCodigoAsync(d, ct);

        // 5) Circulações desta importação que já não constam do ficheiro
        var removidas = 0;
        if (removerAusentes && criar)
        {
            removidas = await Ausentes(importacao.Id, anos, tocadas.Select(c => c.Id).ToList()).ExecuteDeleteAsync(ct);
        }
        await tx.CommitAsync(ct);

        var r = new ExcelImportResultado(operadoresNovos, paragensNovas, paragensAtualizadas, novas, tocadas.Count - novas,
            plano.Linhas.Count(l => l.Conflito is not null), removidas, totalDias, plano.Linhas.Sum(l => l.SemCirculacao));
        await log.LogAsync(CategoriaRegisto.Importacao, "Importação Excel",
            $"Importação #{importacao.Id} \"{importacao.Nome}\" ({importacao.NomeFicheiro}) aplicada"
            + (partes == PartesPlano.Todas ? "" : $" (só {partes.Descrever()})")
            + (planosPorTitular.Count > 0 ? $" nos planos {string.Join(", ", planosPorTitular.Values.Select(p => p.Codigo))}" : "") + $": operadores {r.OperadoresNovos} novos; "
            + $"paragens {r.ParagensNovas} novas / {r.ParagensAtualizadas} atualizadas; circulações {r.CirculacoesNovas} novas / "
            + $"{r.CirculacoesAtualizadas} atualizadas / {r.Ignoradas} ignoradas (conflito) / {r.Removidas} removidas"
            + (r.SemCirculacao > 0 ? $" / {r.SemCirculacao} sem circulação no plano" : "") + $"; {r.Dias} dias de calendário"
            + (dados.Inicio is { } i ? $" ({i:dd/MM/yyyy}–{dados.Fim:dd/MM/yyyy})." : "."),
            r.Ignoradas > 0 ? NivelRegisto.Aviso : NivelRegisto.Info, ownerId: owner);
        return r;
    }

    /// <summary>
    /// Importação parcial de uma circulação existente: muda só as horas, o percurso ou os dias (os que constam de
    /// <paramref name="partes"/>) dentro do período da folha. Os horários editados à mão não se alteram.
    /// </summary>
    /// <param name="folha">Horas da folha, já com a que faltava preenchida.</param>
    /// <param name="percurso">Percurso novo (null = mantém).</param>
    /// <param name="atuais">Dias que a circulação tinha, com o horário de cada um.</param>
    /// <returns>Dias de calendário gravados.</returns>
    private static int AtualizarParcial(Circulacao c, (TimeOnly? Chegada, TimeOnly? Partida, HoraCalculada Calculada) folha, PartesPlano partes, List<int>? percurso, SortedSet<DateOnly> diasFolha,
        List<(DateOnly Data, int HorarioId)> atuais, DateOnly de, DateOnly ate, List<Troca> trocas)
    {
        var (horas, comDias) = (partes.HasFlag(PartesPlano.Horarios), partes.HasFlag(PartesPlano.Calendarios));
        bool NoPeriodo(DateOnly d) => d >= de && d <= ate;
        var usos = atuais.ToLookup(d => d.HorarioId, d => d.Data);
        List<Horario> PorUso(bool manuais) => c.Horarios.Where(h => h.Origem == OrigemHorario.Manual == manuais)
            .OrderByDescending(h => usos[h.Id].Count(NoPeriodo)).ThenByDescending(h => usos[h.Id].Count()).ThenBy(h => h.Id).ToList();
        var (automaticos, manuais) = (PorUso(false), PorUso(true));

        // Horário dos dias que ainda não estavam marcados.
        var principal = automaticos.FirstOrDefault();
        if (principal is null && horas && (comDias || manuais.Count == 0))
            principal = HorarioRegras.Obter(c, folha.Chegada, folha.Partida, c.TripIds.Count == 1 ? c.TripIds[0] : null,
                percurso ?? (manuais.Count > 0 ? HorarioRegras.Paragens(manuais[0]) : []), OrigemHorario.Excel, qualquerTripId: true, folha.Calculada);
        principal ??= manuais.FirstOrDefault();

        var novos = new Dictionary<Horario, Horario>();
        foreach (var h in horas || percurso is not null ? automaticos : [])
        {
            var emUso = usos[h.Id].ToList();
            if (emUso.Count > 0 && !emUso.Any(NoPeriodo) && !(comDias && h == principal)) continue;
            var (chegada, partida, calculada) = horas ? folha : (h.Chegada, h.Partida, h.Calculada);
            var paragens = percurso ?? HorarioRegras.Paragens(h);
            if (h.Calculada == calculada && HorarioRegras.Igual(h, chegada, partida, h.TripId, paragens)) continue;
            var destino = c.Horarios.FirstOrDefault(o => o != h && o.Origem != OrigemHorario.Manual && o.Calculada == calculada && HorarioRegras.Igual(o, chegada, partida, h.TripId, paragens)
                && o.VigenciaInicio == h.VigenciaInicio && o.VigenciaFim == h.VigenciaFim);
            if (destino is null && emUso.All(NoPeriodo))
            {
                // Só se usa neste período: corrige-se o próprio horário (mantém o código, o trip_id e os calendários).
                (h.Chegada, h.Partida, h.Calculada, h.Origem) = (chegada, partida, calculada, OrigemHorario.Excel);
                HorarioRegras.DefinirPercurso(h, paragens);
                continue;
            }
            if (destino is null)
            {
                destino = new Horario
                {
                    Codigo = HorarioRegras.ProximoCodigo(c.Horarios), Designacao = h.Designacao, Chegada = chegada, Partida = partida, Calculada = calculada, TripId = h.TripId,
                    VigenciaInicio = h.VigenciaInicio, VigenciaFim = h.VigenciaFim, Origem = OrigemHorario.Excel, Percurso = HorarioRegras.Percurso(paragens)
                };
                c.Horarios.Add(destino);
            }
            novos[h] = destino;
            trocas.Add(new Troca(h, destino, de, ate));
        }
        if (!comDias) return 0;

        var porId = c.Horarios.Where(h => h.Id != 0).ToDictionary(h => h.Id);
        var horarioDoDia = atuais.ToDictionary(d => d.Data, d => porId[d.HorarioId]);
        c.Dias = diasFolha.Select(d => (Data: d, Horario: horarioDoDia.GetValueOrDefault(d, principal!)))
            .Select(d => new CirculacaoDia { Data = d.Data, Horario = novos.GetValueOrDefault(d.Horario, d.Horario) })
            .Where(d => d.Horario!.Vigente(d.Data)).ToList();
        return c.Dias.Count;
    }

    /// <summary>Depois de gravar: passa os dias e os calendários do período para os horários novos e retira os que ficaram sem uso.</summary>
    private async Task ConcluirParciaisAsync(List<Circulacao> parciais, List<Troca> trocas, bool comCalendario, CancellationToken ct)
    {
        if (parciais.Count == 0) return;
        foreach (var t in trocas)
            await db.CirculacaoDias.Where(d => d.CirculacaoId == t.Antigo.CirculacaoId && d.HorarioId == t.Antigo.Id && d.Data >= t.De && d.Data <= t.Ate)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.HorarioId, t.Novo.Id), ct);
        var porAntigo = trocas.ToDictionary(t => t.Antigo.Id);
        var antigos = porAntigo.Keys.ToList();
        foreach (var l in await db.CalendarioHorarios.Include(l => l.Calendario).Where(l => antigos.Contains(l.HorarioId)).ToListAsync(ct))
        {
            var t = porAntigo[l.HorarioId];
            if ((l.De ?? l.Calendario!.DataInicio) <= t.Ate && (l.Ate ?? l.Calendario!.DataFim) >= t.De)
                db.CalendarioHorarios.AddRange(GeracaoPlanoService.DividirLigacao(l, t.Novo.Id, t.De, t.Ate));
        }
        await db.SaveChangesAsync(ct);
        await geracao.LimparHorariosAsync(comCalendario
            ? parciais.SelectMany(c => c.Horarios).Where(h => h.Origem != OrigemHorario.Manual).Select(h => h.Id).ToList() : antigos, ct);
        await geracao.AtualizarVigenteAsync(parciais.Select(c => c.Id).ToList(), ct);
    }

    /// <param name="planosAno">Planos existentes de destino (Id → ano).</param>
    private async Task<Plano> PlanearAsync(string ownerId, ExcelDados dados, IReadOnlyList<int> anos, Dictionary<int, int> planosAno, PartesPlano partes, bool seguir, CancellationToken ct)
    {
        var criar = partes.HasFlag(PartesPlano.Circulacoes);
        var servico = partes & PartesPlano.Servico;
        var nifs = dados.Circulacoes.Select(c => c.Nif).Where(n => n.Length > 0).Distinct().ToList();
        var operadores = (await Seguir(db.Operadores.Where(o => o.OwnerId == ownerId && nifs.Contains(o.Nif!)), seguir).ToListAsync(ct))
            .ToDictionary(o => o.Nif!, StringComparer.OrdinalIgnoreCase);

        var codigos = dados.Paragens.Keys
            .Concat(dados.Circulacoes.SelectMany(c => c.Percurso.Append(c.OrigemCodigo).Append(c.DestinoCodigo)).Where(p => p is not null).Select(p => p!))
            .Distinct().ToList();
        var paragens = await Seguir(db.Paragens.Where(p => p.OwnerId == ownerId && codigos.Contains(p.Codigo)), seguir).ToDictionaryAsync(p => p.Codigo, ct);

        var ids = dados.Circulacoes.Select(c => c.ViagemId).Distinct().ToList();
        var consulta = db.Circulacoes.Where(c => c.OwnerId == ownerId && ids.Contains(c.ViagemId));
        // Só as circulações dos planos de destino (e, ao importar circulações, as antigas sem plano, que passam para o plano do seu operador).
        var planoIds = planosAno.Keys.ToList();
        var candidatas = (await (seguir ? (IQueryable<Circulacao>)consulta.Include(c => c.Horarios).ThenInclude(h => h.Percurso) : consulta.AsNoTracking().Include(c => c.Horarios))
            .Where(c => (criar && c.PlanoOperacaoId == null) || planoIds.Contains(c.PlanoOperacaoId!.Value)).ToListAsync(ct)).ToLookup(c => c.ViagemId);

        var linhas = new List<Linha>(dados.Circulacoes.Count);
        foreach (var x in partes == PartesPlano.Paragens ? [] : dados.Circulacoes)
        {
            var anosLinha = AnosDaCirculacao(x, anos);
            var existentes = new Dictionary<int, Circulacao>();
            foreach (var c in candidatas[x.ViagemId])
                if (c.PlanoOperacaoId is { } p && (!criar || anosLinha.Contains(planosAno[p]))) existentes[planosAno[p]] = c;
            var semCirculacao = 0;
            if (!criar)
            {
                // Só as que já existem, também nos anos da folha em que a circulação deixou de ter dias.
                semCirculacao = anosLinha.Count(a => !existentes.ContainsKey(a));
                anosLinha = existentes.Keys.Order().ToList();
            }
            var conflito = x.Erro;
            // A antiga sem plano passa para o primeiro ano que ainda não tem circulação.
            if (candidatas[x.ViagemId].FirstOrDefault(c => c.PlanoOperacaoId is null) is { } semPlano
                && anosLinha.Where(a => !existentes.ContainsKey(a)).Select(a => (int?)a).FirstOrDefault() is { } livre)
            {
                if (servico == PartesPlano.Servico) existentes[livre] = semPlano;
                else conflito ??= "a circulação existe sem plano de operação: gere primeiro o plano ou importe também horários, percursos e calendários";
            }
            if (anosLinha.Count == 0) conflito = null;
            if (conflito is null && anosLinha.Count > 0)
            {
                // Paragens de que a importação precisa: as do percurso e, ao gravar a circulação, a origem e o destino.
                var comParagens = partes.HasFlag(PartesPlano.Paragens);
                var usadas = (partes.HasFlag(PartesPlano.Percursos) || anosLinha.Any(a => !existentes.ContainsKey(a)) ? x.Percurso : Enumerable.Empty<string?>())
                    .Concat(criar ? [x.OrigemCodigo, x.DestinoCodigo] : []);
                var emFalta = usadas.Where(p => p is not null && !(comParagens && dados.Paragens.ContainsKey(p)) && !paragens.ContainsKey(p)).Distinct().ToList();
                if (emFalta.Count > 0)
                    conflito = comParagens ? $"paragem(ns) {string.Join(", ", emFalta)} não existe(m) na folha \"paragens\""
                        : $"paragem(ns) {string.Join(", ", emFalta)} ainda não existe(m): importe também as paragens";
                else if (servico != PartesPlano.Nenhuma && !partes.HasFlag(PartesPlano.Horarios) && existentes.Values.Any(e => e.Horarios.Count == 0))
                    conflito = "a circulação não tem horário: importe também os horários";
                else if (existentes.Values.Any(e => !operadores.TryGetValue(x.Nif, out var o) || o.Id != e.OperadorId))
                    conflito = "já existe uma circulação com este ID de viagem noutro operador";
            }
            linhas.Add(new Linha(x, anosLinha, conflito is null ? existentes : [], conflito, semCirculacao));
        }
        return new Plano(operadores, paragens, linhas);
    }

    private static IQueryable<T> Seguir<T>(IQueryable<T> q, bool seguir) where T : class => seguir ? q : q.AsNoTracking();

    /// <summary>stop_id(s) do TIC para o operador (os do operador ou, se vazio, os da configuração).</summary>
    private IReadOnlyList<string> ParagensTic(Operador operador)
    {
        var proprias = Operador.SplitStopIds(operador.GtfsParagensTic);
        return proprias.Count > 0 ? proprias : options.Value.ParagensTicPorOmissao;
    }

    private static bool Difere(Paragem e, ExcelParagem x) =>
        e.Nome != x.Nome || e.Latitude != x.Latitude || e.Longitude != x.Longitude;
}
