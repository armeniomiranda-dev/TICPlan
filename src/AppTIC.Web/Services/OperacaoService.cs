using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.Terminal;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>
/// Serviço (circulação num dia) visto do terminal. Horas em minutos desde a meia-noite do dia.
/// Inicio: entrada prevista no terminal (chegada, ou partida − tempo de embarque num serviço que começa no TIC).
/// Chega && !Parte: termina no TIC · Parte && !Chega: inicia no TIC · ambos: passagem.
/// </summary>
public record ServicoDia(
    int CirculacaoId, string ViagemId, string? IdTic, string? Linha, int OperadorId, string Operador, string? Cor,
    string? Origem, string? Destino, int? Chegada, int? Partida, int Inicio, int Fim, bool Chega, bool Parte, string Zona)
{
    public string Tipo => Chega && Parte ? "Passagem" : Chega ? "Termina" : "Inicia";
    public bool TerminaNoTic => Chega && !Parte;
    public bool IniciaNoTic => Parte && !Chega;
}

/// <summary>Probabilidade (0–100, soma 100 entre os candidatos) e Motivo: porque é que este serviço é provável.</summary>
public record ServicoCandidato(
    int CirculacaoId, string ViagemId, string? Linha, string Operador, string? Origem, string? Destino, string Tipo,
    int HoraPrevista, int? Chegada, int? Partida, IReadOnlyList<string> Matriculas, int DesvioMinutos,
    bool MesmoOperador, bool PlaneadoParaMatricula, int Probabilidade = 0, string? Motivo = null);

/// <summary>Verificação do dispositivo da barreira à entrada. Estado: "ok", "aviso" ou "erro".</summary>
public record Verificacao(string Estado, string Texto);

public record InfoMatricula(string Matricula, IReadOnlyList<string> OperadoresFrota, bool? Autorizada);

public record EstadiaServicoDto(
    int? CirculacaoId, string? ViagemId, string? Operador, string? Origem, string? Destino, string? Tipo, string Modo,
    string? MatriculaPlaneada, string MatriculaReal, bool Coincide, int? HoraPrevista, int? Atraso, int? AtrasoPartida);

public record EstadiaDto(
    int Id, string Matricula, string? OperadorFrota, bool? Autorizada, int Entrada, int? Saida, int SaidaPrevista,
    int? Cais, string? CaisNome, int? CaisPlaneado, string? CaisPlaneadoNome, bool Reatribuido,
    string? CategoriaTarifa, decimal? Tarifa, string? Observacoes, IReadOnlyList<EstadiaServicoDto> Servicos);

/// <summary>Resultado: "entrou" (com estadia), "escolher" (lista de candidatos) ou "erro".</summary>
/// <summary>Verificacoes: o que o dispositivo da barreira confirmou; Recalculo: cais de outros serviços que mudaram.</summary>
public record ResultadoEntrada(
    string Resultado, string? Mensagem, InfoMatricula? Matricula, EstadiaDto? Estadia,
    IReadOnlyList<ServicoCandidato> Candidatos, IReadOnlyList<ServicoCandidato> Continuacoes,
    IReadOnlyList<Verificacao>? Verificacoes = null, IReadOnlyList<string>? Recalculo = null);

/// <summary>
/// CaisPlaneados/CaisPlaneadosNomes: o plano de cais em vigor, um por viatura planeada (desdobramento), pela ordem das
/// matrículas. CaisOriginaisNomes: o plano inicial do dia, quando o recálculo durante a operação o mudou.
/// </summary>
public record ServicoPlano(ServicoDia Servico, IReadOnlyList<string> Matriculas, int? CaisPlaneado, string? CaisPlaneadoNome,
    int Realizados, string Estado, IReadOnlyList<int> CaisPlaneados, IReadOnlyList<string> CaisPlaneadosNomes, bool? LadoALado,
    IReadOnlyList<string>? CaisOriginaisNomes = null);

public record EstadoOperacao(
    DateOnly Data, IReadOnlyList<ServicoPlano> Servicos, IReadOnlyList<EstadiaDto> Estadias,
    IReadOnlyDictionary<int, IReadOnlyList<string>> FrotaPorOperador, bool PlanoCaisOtimo, int SemCais,
    IReadOnlyList<CaisInfo> CaisTerminal, IReadOnlyList<int> CaisForaServico);

/// <summary>Cais operacional do terminal (número interno, nome a mostrar e zona).</summary>
public record CaisInfo(int Numero, string Nome, string Zona);

/// <summary>Resultado de uma contingência: o que aconteceu às viaturas (reatribuições, esperas, entradas).</summary>
public record ResultadoContingencia(string Mensagem, IReadOnlyList<string> Detalhes, string? ProximaMatricula = null);

public record ResultadoGeracao(int Servicos, int Atribuicoes, int Viaturas, int Encadeamentos, int Desdobramentos, int Ficticias);

/// <summary>Tarifário do TIC (o mesmo do STCP_ANALYZER), com IVA.</summary>
public static class TarifarioTic
{
    public const decimal Periodo15Min = 4.92m;
    public const decimal NaoPlaneadoBase = 55m;
    public const string Planeado = "PLANEADO";
    public const string NaoPlaneado = "SERVIÇOS NÃO PLANEADOS";

    public static int Periodos(int minutos) => Math.Max(1, (int)Math.Ceiling(minutos / 15.0));

    public static (string Categoria, decimal Valor) Calcular(bool planeado, int minutos)
    {
        var periodos = Periodos(minutos);
        return planeado
            ? (Planeado, periodos * Periodo15Min)
            : (NaoPlaneado, NaoPlaneadoBase + (periodos - 1) * Periodo15Min);
    }
}

/// <summary>Correspondência entre o nome do operador na lista da frota do TIC e os operadores da aplicação.</summary>
public static class FrotaOperadores
{
    private static readonly Dictionary<string, string[]> Alias = new(StringComparer.Ordinal)
    {
        ["REDE EXPRESSOS"] = ["RNE", "REDE NACIONAL DE EXPRESSOS"],
        ["BLABLACAR (OFELIA)"] = ["BLABLACAR", "OFELIA"],
        ["SOCINTARBUS"] = ["SOCINTAR"],
    };

    public static string Normalizar(string? texto)
    {
        var decomposto = (texto ?? "").Trim().ToUpperInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in decomposto)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(char.IsWhiteSpace(c) ? ' ' : c);
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static bool Corresponde(string nomeFrota, Operador operador)
    {
        var nome = Normalizar(nomeFrota);
        var nomes = Alias.TryGetValue(nome, out var outros) ? [nome, .. outros] : new[] { nome };
        var candidatos = new[] { Normalizar(operador.Designacao), Normalizar(operador.Abreviatura) }.Where(c => c.Length > 0);
        return nomes.Any(n => candidatos.Any(c => c == n || c.StartsWith(n + " ", StringComparison.Ordinal)));
    }
}

/// <summary>
/// Simulação real de operação: plano de viaturas do dia (matrículas por serviço), entrada no terminal com
/// identificação automática pela matrícula ou escolha do serviço, encadeamento de serviços sem sair (20 min),
/// saída com tarifa, e registo da matrícula planeada e da real. Os cais vêm do plano do dia (Algoritmo de
/// Otimização) e são reatribuídos à entrada se o planeado estiver ocupado.
/// </summary>
public class OperacaoService(ApplicationDbContext db, IConfiguration config, ICaisService solver,
    ITerminalConfigProvider terminal, ICurrentUser utilizador)
{
    /// <summary>Janela para reconhecer o serviço pela matrícula: até 4 h de atraso e 1,5 h de avanço.</summary>
    public const int JanelaAtrasoMinutos = 240;
    public const int JanelaAvancoMinutos = 90;
    /// <summary>Encadear outro serviço sem sair do terminal: partida até 20 min depois de terminar.</summary>
    public const int JanelaContinuacaoMinutos = 20;
    /// <summary>Um serviço atrasado mantém o cais reservado no plano até este atraso; depois perde a reserva.</summary>
    public const int ToleranciaReservaMinutos = 30;

    private static readonly ConcurrentDictionary<string, (Dictionary<int, List<int>> Cais, bool Otimo, int SemCais)> CacheCais = new();

    /// <summary>
    /// Contingência da simulação: cais fora de serviço por dia. Fica em memória (a simulação é só para testes);
    /// perde-se ao reiniciar a aplicação e limpa-se com "Reiniciar o dia".
    /// </summary>
    private static readonly ConcurrentDictionary<DateOnly, HashSet<int>> ForaServico = new();

    public static IReadOnlyList<int> CaisForaServico(DateOnly dia)
    {
        if (!ForaServico.TryGetValue(dia, out var set)) return [];
        lock (set) return [.. set.Order()];
    }

    /// <summary>
    /// Plano de cais recalculado durante a operação (por dia): substitui, para os serviços por servir, o plano inicial.
    /// Lista vazia = ficou sem cais. Em memória, como as contingências; limpa-se com "Reiniciar o dia" ou ao gerar o plano.
    /// </summary>
    private static readonly ConcurrentDictionary<DateOnly, Dictionary<int, List<int>>> CaisRecalculados = new();

    /// <summary>Plano de cais em vigor: o inicial com as alterações do recálculo.</summary>
    public static Dictionary<int, List<int>> CaisEmVigor(DateOnly dia, Dictionary<int, List<int>> inicial)
    {
        if (!CaisRecalculados.TryGetValue(dia, out var r)) return inicial;
        var vigor = new Dictionary<int, List<int>>(inicial);
        lock (r) foreach (var (k, v) in r) vigor[k] = v;
        return vigor;
    }

    // ───────────────────────────── Serviços do dia ─────────────────────────────

    public async Task<IReadOnlyList<ServicoDia>> ServicosAsync(DateOnly dia, CancellationToken ct = default)
    {
        var permanenciaPorOmissao = config.GetValue("Terminal:PermanenciaPorOmissaoMinutos", 10);
        var dias = await db.CirculacaoDias.AsNoTracking().Where(d => d.Data == dia)
            .Select(d => new
            {
                d.CirculacaoId,
                d.Circulacao!.ViagemId,
                d.Circulacao.IdTic,
                Linha = d.Circulacao.LinhaId,
                d.Circulacao.OperadorId,
                Operador = d.Circulacao.Operador!.Abreviatura == null || d.Circulacao.Operador.Abreviatura == ""
                    ? d.Circulacao.Operador.Designacao : d.Circulacao.Operador.Abreviatura,
                d.Circulacao.Operador.Cor,
                Origem = d.Circulacao.Origem == null ? null : d.Circulacao.Origem.Nome,
                Destino = d.Circulacao.Destino == null ? null : d.Circulacao.Destino.Nome,
                d.Horario!.Chegada,
                d.Horario.Partida,
                d.Horario.Calculada,
                d.Circulacao.TempoEmbarqueMinutos,
                d.Circulacao.Categoria
            }).ToListAsync(ct);

        var meiaNoite = dia.ToDateTime(TimeOnly.MinValue);
        var lista = new List<ServicoDia>();
        foreach (var d in dias)
        {
            var permanencia = OcupacaoTerminal.Permanencia(dia, d.Chegada, d.Partida, d.TempoEmbarqueMinutos ?? permanenciaPorOmissao, d.Calculada);
            if (permanencia is null) continue;
            int Min(DateTime t) => (int)Math.Round((t - meiaNoite).TotalMinutes);
            var inicio = Min(permanencia.Inicio);
            var fim = Math.Max(inicio + 1, Min(permanencia.Fim));
            lista.Add(new ServicoDia(d.CirculacaoId, d.ViagemId, d.IdTic, d.Linha, d.OperadorId, d.Operador, d.Cor,
                d.Origem, d.Destino,
                permanencia.Chega ? inicio : null, permanencia.Parte ? fim : null,
                inicio, fim, permanencia.Chega, permanencia.Parte, (d.Categoria ?? ZonaCais.Comum).ToString()));
        }
        return lista.OrderBy(s => s.Inicio).ThenBy(s => s.Operador).ThenBy(s => s.ViagemId).ToList();
    }

    public async Task<Dictionary<int, List<string>>> PlanoAsync(DateOnly dia, CancellationToken ct = default) =>
        (await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia)
            .Select(p => new { p.CirculacaoId, p.Matricula, p.Desdobramento, p.Id }).ToListAsync(ct))
        .GroupBy(p => p.CirculacaoId)
        .ToDictionary(g => g.Key, g => g.OrderBy(p => p.Desdobramento).ThenBy(p => p.Id).Select(p => p.Matricula).ToList());

    // ───────────────────────────── Frota ─────────────────────────────

    /// <summary>Matrículas autorizadas de cada operador da aplicação (pela correspondência de nomes).</summary>
    public async Task<Dictionary<int, List<string>>> FrotaPorOperadorAsync(bool soAutorizadas = true, CancellationToken ct = default)
    {
        var operadores = await db.Operadores.AsNoTracking().ToListAsync(ct);
        var viaturas = await db.Viaturas.AsNoTracking().Where(v => !soAutorizadas || v.Autorizada).ToListAsync(ct);
        var porNome = viaturas.GroupBy(v => v.OperadorNome).ToList();
        var resultado = new Dictionary<int, List<string>>();
        foreach (var operador in operadores)
        {
            var matriculas = porNome.Where(g => FrotaOperadores.Corresponde(g.Key, operador))
                .SelectMany(g => g.Select(v => v.Matricula)).Distinct().Order().ToList();
            if (matriculas.Count > 0) resultado[operador.Id] = matriculas;
        }
        return resultado;
    }

    public async Task<InfoMatricula> InfoMatriculaAsync(string matricula, CancellationToken ct = default)
    {
        var registos = await db.Viaturas.AsNoTracking().Where(v => v.Matricula == matricula).ToListAsync(ct);
        return new InfoMatricula(matricula, registos.Select(v => v.OperadorNome).Distinct().ToList(),
            registos.Count == 0 ? null : registos.Any(v => v.Autorizada));
    }

    /// <summary>Carrega linhas "Operador ⇥ Matrícula ⇥ SIM/NÃO" (com ou sem cabeçalho). Devolve (novas, atualizadas, ignoradas).</summary>
    public async Task<(int Novas, int Atualizadas, int Ignoradas)> ImportarFrotaAsync(string texto, bool substituir, CancellationToken ct = default)
    {
        var linhas = texto.Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var lidas = new Dictionary<(string, string), bool>();
        var ignoradas = 0;
        foreach (var linha in linhas)
        {
            var campos = linha.Split(linha.Contains('\t') ? '\t' : ';');
            if (campos.Length < 2) { ignoradas++; continue; }
            var operador = FrotaOperadores.Normalizar(campos[0]);
            var matricula = Matriculas.Normalizar(campos[1]);
            if (operador.Length == 0 || matricula.Length is 0 or > 15 || operador == "OPERADOR") { ignoradas++; continue; }
            var autorizada = campos.Length < 3 || FrotaOperadores.Normalizar(campos[2]) is "SIM" or "S" or "TRUE" or "1";
            lidas[(matricula, operador)] = autorizada;
        }

        if (substituir) await db.Viaturas.ExecuteDeleteAsync(ct);
        var existentes = await db.Viaturas.ToDictionaryAsync(v => (v.Matricula, v.OperadorNome), ct);
        int novas = 0, atualizadas = 0;
        foreach (var ((matricula, operador), autorizada) in lidas)
        {
            if (existentes.TryGetValue((matricula, operador), out var v))
            {
                if (v.Autorizada != autorizada) { v.Autorizada = autorizada; atualizadas++; }
            }
            else
            {
                db.Viaturas.Add(new Viatura { Matricula = matricula, OperadorNome = operador, Autorizada = autorizada });
                novas++;
            }
        }
        await db.SaveChangesAsync(ct);
        return (novas, atualizadas, ignoradas);
    }

    public static string FrotaReferencia()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AppTIC.Web.frota-tic.tsv")
            ?? throw new InvalidOperationException("Lista de referência da frota não encontrada.");
        using var leitor = new StreamReader(stream, Encoding.UTF8);
        return leitor.ReadToEnd();
    }

    // ───────────────────────────── Plano de viaturas ─────────────────────────────

    public async Task<string?> AdicionarMatriculaAsync(DateOnly dia, int circulacaoId, string matricula, CancellationToken ct = default)
    {
        var m = Matriculas.Normalizar(matricula);
        if (m.Length is < 2 or > 15) return "Matrícula inválida.";
        if (!await db.CirculacaoDias.AnyAsync(d => d.Data == dia && d.CirculacaoId == circulacaoId, ct))
            return "A circulação não se realiza neste dia.";
        if (await db.PlanoViaturas.AnyAsync(p => p.Data == dia && p.CirculacaoId == circulacaoId && p.Matricula == m, ct))
            return null;
        var desdobramento = await db.PlanoViaturas.AnyAsync(p => p.Data == dia && p.CirculacaoId == circulacaoId, ct);
        db.PlanoViaturas.Add(new PlanoViatura { Data = dia, CirculacaoId = circulacaoId, Matricula = m, Desdobramento = desdobramento,
            Origem = OrigemMatricula.Simulacao, CriadoPor = utilizador.UserName });
        await db.SaveChangesAsync(ct);
        return null;
    }

    public Task<int> RemoverMatriculaAsync(DateOnly dia, int circulacaoId, string matricula, CancellationToken ct = default)
    {
        var m = Matriculas.Normalizar(matricula);
        return ApagarAsync(db.PlanoViaturas.Where(p => p.Data == dia && p.CirculacaoId == circulacaoId && p.Matricula == m), ct);
    }

    public Task<int> LimparPlanoAsync(DateOnly dia, CancellationToken ct = default)
    {
        CaisRecalculados.TryRemove(dia, out _);
        return ApagarAsync(db.PlanoViaturas.Where(p => p.Data == dia), ct);
    }

    /// <summary>Apaga matrículas a partir da simulação; as que foram indicadas pelos operadores ficam no registo.</summary>
    private async Task<int> ApagarAsync(IQueryable<PlanoViatura> viaturas, CancellationToken ct)
    {
        var lista = await viaturas.Include(p => p.Circulacao).IgnoreQueryFilters().ToListAsync(ct);
        foreach (var p in lista.Where(p => p.Origem != OrigemMatricula.Simulacao))
            db.MatriculaRegistos.Add(new MatriculaRegisto
            {
                Data = p.Data, CirculacaoId = p.CirculacaoId, ViagemId = p.Circulacao!.ViagemId, OperadorId = p.Circulacao.OperadorId,
                Acao = AcaoMatricula.Removida, Matricula = p.Matricula, Desdobramento = p.Desdobramento, Origem = OrigemMatricula.Simulacao,
                Utilizador = utilizador.UserName, EnderecoIp = utilizador.IpAddress
            });
        db.PlanoViaturas.RemoveRange(lista);
        await db.SaveChangesAsync(ct);
        return lista.Count;
    }

    /// <summary>
    /// Gera um plano de viaturas plausível: por operador e por hora, cada serviço recebe uma viatura da frota autorizada.
    /// Uma viatura que termina no TIC pode iniciar a seguir um serviço do mesmo operador (encadeamento, como no
    /// terreno); uma que parte do TIC só volta a estar disponível horas depois. Sem frota registada, usa matrículas
    /// fictícias (prefixo do operador). Cerca de 3 % dos serviços com chegada levam uma 2.ª viatura (desdobramento).
    /// </summary>
    public async Task<ResultadoGeracao> GerarPlanoAsync(DateOnly dia, bool substituir, CancellationToken ct = default)
    {
        var servicos = await ServicosAsync(dia, ct);
        if (substituir) await LimparPlanoAsync(dia, ct);
        CaisRecalculados.TryRemove(dia, out _); // plano de viaturas novo: o plano de cais volta a ser o inicial
        var plano = await PlanoAsync(dia, ct);
        var frota = await FrotaPorOperadorAsync(true, ct);
        var operadores = await db.Operadores.AsNoTracking().ToDictionaryAsync(o => o.Id, ct);
        var aleatorio = new Random(dia.DayNumber);

        int atribuicoes = 0, encadeamentos = 0, desdobramentos = 0, ficticias = 0;
        var usadas = new HashSet<string>();
        // Estado de cada viatura, partilhado entre operadores (RNE e o grupo REDE EXPRESSOS usam a mesma frota):
        // no TIC livre desde (terminou cá) ou fora até (partiu do TIC). Percorre-se o dia por ordem cronológica.
        var noTic = new Dictionary<string, int>();
        var foraAte = new Dictionary<string, int>();
        var ultimoUso = new Dictionary<string, int>();
        var chegouAs = new Dictionary<string, int>();
        var pools = new Dictionary<int, List<string>>();
        var ficticiasPorOperador = new Dictionary<int, int>();

        List<string> Pool(int operadorId)
        {
            if (!pools.TryGetValue(operadorId, out var pool))
                pools[operadorId] = pool = frota.TryGetValue(operadorId, out var f) ? [.. f.OrderBy(_ => aleatorio.Next())] : [];
            return pool;
        }

        string NovaViatura(int operadorId, int inicio)
        {
            // A disponível (fora do TIC) há mais tempo; se não houver, uma nova (fictícia quando a frota se esgota).
            var pool = Pool(operadorId);
            var livre = pool.Where(m => !noTic.ContainsKey(m) && foraAte.GetValueOrDefault(m, int.MinValue) <= inicio)
                .OrderBy(m => ultimoUso.GetValueOrDefault(m, int.MinValue)).FirstOrDefault();
            if (livre is not null) return livre;
            var n = ficticiasPorOperador[operadorId] = ficticiasPorOperador.GetValueOrDefault(operadorId) + 1;
            var nova = $"{Prefixo(operadores.GetValueOrDefault(operadorId))}{n:000}";
            pool.Add(nova);
            ficticias++;
            return nova;
        }

        foreach (var s in servicos.OrderBy(s => s.Inicio))
        {
            // Viaturas paradas no TIC há mais de 2 h saem para o parque (ficam disponíveis como as de fora).
            foreach (var (m, desde) in noTic.Where(p => s.Inicio - p.Value > 120).ToList())
            {
                noTic.Remove(m);
                foraAte[m] = desde + 30;
            }

            var existentes = plano.GetValueOrDefault(s.CirculacaoId);
            if (existentes is { Count: > 0 })
            {
                foreach (var m in existentes) Registar(m, s);
                continue;
            }

            string matricula;
            var pool = Pool(s.OperadorId);
            // Uma viatura do operador que terminou no TIC pode fazer o serviço se chegou pelo menos 5 min antes da partida.
            if (s.IniciaNoTic && s.Partida is { } partida &&
                noTic.Keys.Where(m => chegouAs[m] <= partida - 5 && pool.Contains(m)).OrderBy(m => chegouAs[m]).FirstOrDefault() is { } local)
            {
                matricula = local;
                if (partida - chegouAs[local] <= JanelaContinuacaoMinutos) encadeamentos++;
            }
            else matricula = NovaViatura(s.OperadorId, s.Inicio);

            Adicionar(s, matricula, false);
            if (s.Chega && aleatorio.NextDouble() < 0.03)
            {
                var segunda = NovaViatura(s.OperadorId, s.Inicio);
                if (segunda != matricula) { Adicionar(s, segunda, true); desdobramentos++; }
            }
        }

        void Adicionar(ServicoDia s, string matricula, bool desdobramento)
        {
            db.PlanoViaturas.Add(new PlanoViatura { Data = dia, CirculacaoId = s.CirculacaoId, Matricula = matricula, Desdobramento = desdobramento,
                Origem = OrigemMatricula.Simulacao, CriadoPor = utilizador.UserName });
            atribuicoes++;
            Registar(matricula, s);
        }

        void Registar(string matricula, ServicoDia s)
        {
            usadas.Add(matricula);
            ultimoUso[matricula] = s.Inicio;
            noTic.Remove(matricula);
            if (s.TerminaNoTic) { noTic[matricula] = s.Fim; chegouAs[matricula] = s.Inicio; }
            else foraAte[matricula] = s.Fim + (s.IniciaNoTic ? 180 : 240);
        }
        await db.SaveChangesAsync(ct);
        return new ResultadoGeracao(servicos.Count, atribuicoes, usadas.Count, encadeamentos, desdobramentos, ficticias);
    }

    private static string Prefixo(Operador? operador)
    {
        var nome = FrotaOperadores.Normalizar(string.IsNullOrWhiteSpace(operador?.Abreviatura) ? operador?.Designacao : operador.Abreviatura);
        var letras = new string(nome.Where(char.IsLetter).Take(3).ToArray());
        // O id do operador evita que dois operadores com as mesmas iniciais partilhem matrículas fictícias.
        // Sem hífen: à entrada as matrículas são normalizadas só com letras e algarismos (p.ex. "ROD08001").
        return (letras.Length > 0 ? letras : "OP").PadRight(3, 'X') + (operador?.Id ?? 0).ToString("00", CultureInfo.InvariantCulture);
    }

    // ───────────────────────────── Cais planeados ─────────────────────────────

    /// <summary>
    /// Plano de cais do dia (Algoritmo de Otimização, zonamento por região), em cache por dia, configuração e plano de
    /// viaturas. Num desdobramento (2+ viaturas planeadas no mesmo serviço) cada viatura reserva o seu cais: a lista de
    /// cada serviço segue a ordem das matrículas do plano (a 1.ª é a principal). Depois do resolvedor, as viaturas
    /// extra passam para o cais livre (durante toda a permanência) mais perto do da principal — lado a lado quando há espaço.
    /// SemCais conta viaturas (não serviços) sem cais.
    /// </summary>
    public (Dictionary<int, List<int>> Cais, bool Otimo, int SemCais) CaisPlaneados(DateOnly dia, IReadOnlyList<ServicoDia> servicos,
        Dictionary<int, List<string>> plano)
    {
        var cfg = terminal.Atual;
        var viaturas = servicos.ToDictionary(s => s.CirculacaoId, s => Math.Max(1, plano.GetValueOrDefault(s.CirculacaoId)?.Count ?? 0));
        var chave = $"{dia:yyyyMMdd}|{string.Join(',', cfg.Operacionais)}|{servicos.Count}|{servicos.Sum(s => (long)s.Inicio * 7 + s.Fim + s.CirculacaoId)}" +
                    $"|{string.Join(',', viaturas.Where(v => v.Value > 1).Select(v => $"{v.Key}x{v.Value}"))}";
        if (CacheCais.TryGetValue(chave, out var guardado)) return guardado;

        var categorias = cfg.CategoriasRegionais.Select(c => c.Id).ToHashSet();
        // Id do autocarro no resolvedor: "circulação" para a viatura principal, "circulação#k" para a k-ésima extra.
        var autocarros = servicos.SelectMany(s => Enumerable.Range(0, viaturas[s.CirculacaoId]).Select(k => new AutocarroPlanoDto(
            k == 0 ? s.CirculacaoId.ToString(CultureInfo.InvariantCulture) : $"{s.CirculacaoId}#{k}",
            categorias.Contains(s.Zona) ? s.Zona : nameof(ZonaCais.Comum),
            s.Inicio, Math.Max(s.Fim, s.Inicio + 1)))).ToList();
        var resultado = (new Dictionary<int, List<int>>(), true, 0);
        if (autocarros.Count > 0)
        {
            // 1.º os serviços (uma viatura cada), como sempre: as viaturas extra nunca tiram cais a um serviço.
            var principais = autocarros.Where(a => !a.AutocarroId.Contains('#')).ToList();
            var solucao = solver.PlanearDia(new PlaneamentoPedido(cfg.CategoriasRegionais, principais, UltimoRecurso: true), 4);
            // 2.º as viaturas extra dos desdobramentos, no espaço que sobra (os principais ficam com o cais fixo).
            var extras = autocarros.Where(a => a.AutocarroId.Contains('#')).ToList();
            if (solucao is not null && extras.Count > 0)
            {
                var fixos = solucao.Alocacoes.ToDictionary(a => a.AutocarroId, a => a.Cais, StringComparer.Ordinal);
                var pedido = principais.Where(a => fixos.ContainsKey(a.AutocarroId)).Select(a => a with { CaisFixo = fixos[a.AutocarroId] })
                    .Concat(extras).ToList();
                var comExtras = solver.PlanearDia(new PlaneamentoPedido(cfg.CategoriasRegionais, pedido, UltimoRecurso: true), 4);
                if (comExtras is not null)
                    solucao = comExtras with { Otimo = solucao.Otimo && comExtras.Otimo };
            }
            if (solucao is not null)
            {
                var porId = solucao.Alocacoes.ToDictionary(a => a.AutocarroId, a => a.Cais, StringComparer.Ordinal);
                JuntarDesdobramentos(autocarros, porId, cfg);
                var porServico = new Dictionary<int, List<int>>();
                foreach (var s in servicos)
                {
                    var lista = Enumerable.Range(0, viaturas[s.CirculacaoId])
                        .Select(k => porId.TryGetValue(k == 0 ? s.CirculacaoId.ToString(CultureInfo.InvariantCulture) : $"{s.CirculacaoId}#{k}", out var c) ? c : 0)
                        .Where(c => c > 0).ToList();
                    if (lista.Count > 0) porServico[s.CirculacaoId] = lista;
                }
                resultado = (porServico, solucao.Otimo, autocarros.Count - porId.Count);
            }
        }
        if (CacheCais.Count > 50) CacheCais.Clear();
        CacheCais[chave] = resultado;
        return resultado;
    }

    /// <summary>
    /// Refina o plano do resolvedor: cada viatura extra de um desdobramento passa para o cais livre em toda a sua
    /// permanência mais perto do cais da principal (mesmo tipo de lugar primeiro, depois a distância na planta);
    /// uma extra sem cais ganha um se houver algum livre. Não tira cais a ninguém.
    /// </summary>
    private static void JuntarDesdobramentos(IReadOnlyList<AutocarroPlanoDto> autocarros, Dictionary<string, int> porId, ConfigTerminal cfg)
    {
        var porAutocarro = autocarros.ToDictionary(a => a.AutocarroId, StringComparer.Ordinal);
        // Cais livre para o autocarro durante toda a permanência, ignorando as viaturas do próprio serviço (que se movem juntas).
        bool Livre(int cais, AutocarroPlanoDto a, string servico) => porId
            .Where(p => p.Value == cais && Servico(p.Key) != servico)
            .All(p => porAutocarro[p.Key].PartidaMinutos <= a.ChegadaMinutos || a.PartidaMinutos <= porAutocarro[p.Key].ChegadaMinutos);
        static string Servico(string id) => id.Contains('#') ? id[..id.IndexOf('#')] : id;
        var zonaDoCais = cfg.CategoriasRegionais.SelectMany(c => c.Cais.Select(n => (n, c.Id))).GroupBy(x => x.n).ToDictionary(g => g.Key, g => g.First().Id);

        // Colocação das viaturas extra à volta de um cais principal: cada uma no livre mais perto (mesmo tipo primeiro).
        // Pontuação (menor é melhor): extras sem cais, extras que não ficam lado a lado, mudança de zona, distância total.
        (int SemCais, int Afastadas, int MudaZona, double Distancia, Dictionary<string, int> Colocacao) Avaliar(
            string servico, AutocarroPlanoDto principal, int caisPrincipal, IReadOnlyList<AutocarroPlanoDto> extras, int? caisOriginal)
        {
            var tipo = PlantaTerminal.Lugar(caisPrincipal).Tipo;
            var usados = new HashSet<int> { caisPrincipal };
            var colocacao = new Dictionary<string, int>(StringComparer.Ordinal) { [principal.AutocarroId] = caisPrincipal };
            int semCais = 0, afastadas = 0;
            double distancia = 0;
            foreach (var extra in extras)
            {
                var melhor = cfg.Operacionais.Where(c => !usados.Contains(c) && Livre(c, extra, servico))
                    .OrderBy(c => PlantaTerminal.Lugar(c).Tipo == tipo ? 0 : 1).ThenBy(c => DistanciaCais(c, caisPrincipal))
                    .Select(c => (int?)c).FirstOrDefault();
                if (melhor is not { } m) { semCais++; continue; }
                usados.Add(m);
                colocacao[extra.AutocarroId] = m;
                if (!LadoALado(m, caisPrincipal, cfg)) afastadas++;
                distancia += DistanciaCais(m, caisPrincipal);
            }
            var mudaZona = caisOriginal is { } o && zonaDoCais.GetValueOrDefault(o) != zonaDoCais.GetValueOrDefault(caisPrincipal) ? 1 : 0;
            return (semCais, afastadas, mudaZona, distancia, colocacao);
        }

        var desdobramentos = autocarros.Where(a => a.AutocarroId.Contains('#')).GroupBy(a => Servico(a.AutocarroId))
            .OrderBy(g => porAutocarro[g.Key].ChegadaMinutos);
        foreach (var grupo in desdobramentos)
        {
            var principal = porAutocarro[grupo.Key];
            if (!porId.TryGetValue(grupo.Key, out var caisAtual)) continue; // serviço sem cais: as extras também não
            var extras = grupo.ToList();
            var atual = (SemCais: extras.Count(e => !porId.ContainsKey(e.AutocarroId)),
                Afastadas: extras.Count(e => porId.TryGetValue(e.AutocarroId, out var c) && !LadoALado(c, caisAtual, cfg)),
                MudaZona: 0,
                Distancia: extras.Where(e => porId.ContainsKey(e.AutocarroId)).Sum(e => DistanciaCais(porId[e.AutocarroId], caisAtual)));

            // Mantendo o cais da principal, ou mudando o par inteiro para outro cais livre (de preferência na mesma zona).
            var melhor = cfg.Operacionais.Where(c => c == caisAtual || Livre(c, principal, grupo.Key))
                .Select(c => Avaliar(grupo.Key, principal, c, extras, caisAtual))
                .MinBy(r => (r.SemCais, r.Afastadas, r.MudaZona, r.Distancia));
            if ((melhor.SemCais, melhor.Afastadas, melhor.MudaZona, melhor.Distancia).CompareTo(atual) >= 0) continue;
            foreach (var e in extras) porId.Remove(e.AutocarroId);
            foreach (var (id, cais) in melhor.Colocacao) porId[id] = cais;
        }
    }

    /// <summary>
    /// Recalcula o plano de cais a partir da hora dada, com o terminal como está: as viaturas dentro ficam no seu cais
    /// até à saída prevista (uma continuação sem sair prolonga-a até à nova partida), os cais fora de serviço ficam
    /// bloqueados. Reparação mínima: cada viatura por servir mantém o cais em vigor se continuar livre; só as que ficam
    /// em conflito mudam (para o melhor cais livre da zona; num desdobramento, o mais perto da outra viatura).
    /// Devolve as alterações ("viagem hh:mm: C3 → C5").
    /// </summary>
    public async Task<List<string>> RecalcularCaisAsync(DateOnly dia, int hora, CancellationToken ct = default)
    {
        var cfg = terminal.Atual;
        var servicos = await ServicosAsync(dia, ct);
        var plano = await PlanoAsync(dia, ct);
        var vigor = CaisEmVigor(dia, CaisPlaneados(dia, servicos, plano).Cais);
        var estadias = await CarregarEstadiasAsync(dia, ct);

        // Ocupação já certa: cais fora de serviço e viaturas dentro do terminal (até à saída prevista).
        var ocupacao = cfg.Operacionais.ToDictionary(c => c, _ => new List<(int I, int F)>());
        foreach (var c in CaisForaServico(dia)) if (ocupacao.TryGetValue(c, out var l)) l.Add((int.MinValue / 2, int.MaxValue / 2));
        // (Só as que entraram até esta hora: numa simulação pode voltar-se atrás no relógio.)
        foreach (var e in estadias.Where(e => e.NoTerminal && e.EntradaMinutos <= hora && e.Cais is { } c && ocupacao.ContainsKey(c)))
            ocupacao[e.Cais!.Value].Add((e.EntradaMinutos, Math.Max(e.SaidaPrevistaMinutos, hora + 1)));
        bool Livre(int c, int i, int f) => ocupacao.TryGetValue(c, out var l) && !l.Any(o => o.I < f && i < o.F);

        // Cais real das viaturas dentro, por serviço (para pôr a viatura que falta de um desdobramento ao lado).
        var caisDentro = estadias.Where(e => e.NoTerminal && e.EntradaMinutos <= hora && e.Cais is not null)
            .SelectMany(e => e.Servicos.Where(s => s.CirculacaoId != null).Select(s => (Circ: s.CirculacaoId!.Value, Cais: e.Cais!.Value)))
            .GroupBy(x => x.Circ).ToDictionary(g => g.Key, g => g.First().Cais);
        var feitos = estadias.SelectMany(e => e.Servicos).Where(s => s.CirculacaoId != null)
            .GroupBy(s => s.CirculacaoId!.Value).ToDictionary(g => g.Key, g => g.Count());

        // Viaturas ainda por servir. As atrasadas até ToleranciaReservaMinutos contam como a chegar agora e guardam a
        // reserva; mais atrasadas perdem-na (recebem cais quando chegarem, como as não planeadas).
        var itens = new List<(ServicoDia S, int K, int I, int F)>();
        foreach (var s in servicos)
        {
            var n = Math.Max(1, plano.GetValueOrDefault(s.CirculacaoId)?.Count ?? 0);
            var feitosS = feitos.GetValueOrDefault(s.CirculacaoId);
            if (feitosS >= n || hora - s.Inicio > ToleranciaReservaMinutos) continue;
            var ini = Math.Max(s.Inicio, hora);
            var fim = s.Inicio >= hora ? Math.Max(s.Fim, s.Inicio + 1) : s.Parte ? Math.Max(s.Fim, ini + 3) : ini + Math.Max(5, s.Fim - s.Inicio);
            for (var k = feitosS; k < n; k++) itens.Add((s, k, ini, fim));
        }

        var opcoes = CaisService.OpcoesPorCategoria(cfg.CategoriasRegionais, ultimoRecurso: true, null, cfg);
        var novo = new Dictionary<int, List<int>>();
        var alteracoes = new List<string>();
        foreach (var (s, k, i, f) in itens.OrderBy(x => x.I).ThenBy(x => x.K))
        {
            var atual = vigor.GetValueOrDefault(s.CirculacaoId) ?? [];
            if (!novo.TryGetValue(s.CirculacaoId, out var lista)) novo[s.CirculacaoId] = lista = [.. atual];
            while (lista.Count <= k) lista.Add(0);
            var antes = k < atual.Count ? atual[k] : 0;

            // Outra viatura do serviço já está no terminal: a que falta passa para o cais ao lado dela, se estiver livre.
            var aoLado = caisDentro.TryGetValue(s.CirculacaoId, out var irmao) && !(antes > 0 && Livre(antes, i, f) && LadoALado(antes, irmao, cfg))
                ? cfg.Operacionais.FirstOrDefault(c => c != irmao && Livre(c, i, f) && LadoALado(c, irmao, cfg) && !lista.Take(k).Contains(c)) : 0;

            int escolhido;
            if (aoLado > 0) escolhido = aoLado;
            else if (antes > 0 && Livre(antes, i, f)) escolhido = antes;
            else
            {
                // Referência de um desdobramento: o cais de uma viatura já dentro ou o da principal (já atribuído agora).
                int? referencia = irmao > 0 ? irmao : k > 0 && lista[0] > 0 ? lista[0] : null;
                var possiveis = (opcoes.TryGetValue(s.Zona, out var o) ? o : opcoes[nameof(ZonaCais.Comum)]).Where(x => Livre(x.Cais, i, f));
                escolhido = (referencia is { } r
                        ? possiveis.OrderBy(x => PlantaTerminal.Lugar(x.Cais).Tipo == PlantaTerminal.Lugar(r).Tipo ? 0 : 1).ThenBy(x => DistanciaCais(x.Cais, r))
                        : possiveis.OrderBy(x => x.Custo).ThenBy(x => cfg.PenalizacaoTempo(x.Cais)))
                    .Select(x => x.Cais).FirstOrDefault();
            }
            lista[k] = escolhido;
            if (escolhido > 0) ocupacao[escolhido].Add((i, f));
            if (escolhido != antes)
                alteracoes.Add($"{s.Operador} {s.ViagemId} ({Hora(s.Inicio)}): " +
                    $"{(antes > 0 ? cfg.Nome(antes) : "sem cais")} → {(escolhido > 0 ? cfg.Nome(escolhido) : "sem cais livre")}");
        }

        // Guarda o plano em vigor (sem os zeros: uma lista vazia quer dizer sem cais).
        var guardado = CaisRecalculados.GetOrAdd(dia, _ => []);
        lock (guardado)
            foreach (var (circ, lista) in novo)
                guardado[circ] = lista.Where(c => c > 0).ToList();
        return alteracoes;
    }

    /// <summary>Distância (m) entre dois lugares na planta do piso 0.</summary>
    public static double DistanciaCais(int a, int b)
    {
        var (la, lb) = (PlantaTerminal.Lugar(a), PlantaTerminal.Lugar(b));
        return Math.Sqrt(Math.Pow(la.X - lb.X, 2) + Math.Pow(la.Y - lb.Y, 2));
    }

    /// <summary>Lado a lado: nenhum outro cais operacional do mesmo tipo está mais perto de <paramref name="referencia"/>.</summary>
    public static bool LadoALado(int cais, int referencia, ConfigTerminal cfg)
    {
        var tipo = PlantaTerminal.Lugar(referencia).Tipo;
        if (PlantaTerminal.Lugar(cais).Tipo != tipo) return false;
        var vizinho = cfg.Operacionais.Where(c => c != referencia && PlantaTerminal.Lugar(c).Tipo == tipo)
            .Select(c => DistanciaCais(c, referencia)).DefaultIfEmpty(double.MaxValue).Min();
        // Folga de 0,5 m: as coordenadas da planta são arredondadas (lugares em espinha a 3,96 ou 4,08 m).
        return DistanciaCais(cais, referencia) <= vizinho + 0.5;
    }

    // ───────────────────────────── Estado do dia ─────────────────────────────

    public async Task<EstadoOperacao> EstadoAsync(DateOnly dia, CancellationToken ct = default)
    {
        var servicos = await ServicosAsync(dia, ct);
        var plano = await PlanoAsync(dia, ct);
        var (inicial, otimo, semCais) = CaisPlaneados(dia, servicos, plano);
        var cais = CaisEmVigor(dia, inicial);
        var estadias = await CarregarEstadiasAsync(dia, ct);
        var realizados = estadias.SelectMany(e => e.Servicos.Where(s => s.CirculacaoId != null).Select(s => (s.CirculacaoId!.Value, e.NoTerminal)))
            .GroupBy(x => x.Value).ToDictionary(g => g.Key, g => (Total: g.Count(), NoTerminal: g.Any(x => x.NoTerminal)));
        var cfg = terminal.Atual;
        var frota = await FrotaPorOperadorAsync(true, ct);

        var lista = servicos.Select(s =>
        {
            var mats = plano.GetValueOrDefault(s.CirculacaoId) ?? [];
            var r = realizados.GetValueOrDefault(s.CirculacaoId);
            var estado = r.Total == 0 ? "Pendente" : r.NoTerminal ? "No terminal" : r.Total < Math.Max(1, mats.Count) ? "Parcial" : "Realizado";
            var lista = cais.GetValueOrDefault(s.CirculacaoId) ?? [];
            int? c = lista.Count > 0 ? lista[0] : null;
            // Desdobramento: todos os cais planeados, e se as viaturas extra ficam lado a lado com a principal.
            bool? ladoALado = lista.Count > 1 ? lista.Skip(1).All(x => LadoALado(x, lista[0], cfg)) : null;
            var original = inicial.GetValueOrDefault(s.CirculacaoId) ?? [];
            return new ServicoPlano(s, mats, c, c is null ? null : cfg.Nome(c.Value), r.Total, estado,
                lista, lista.Select(cfg.Nome).ToList(), ladoALado,
                original.SequenceEqual(lista) ? null : original.Select(cfg.Nome).ToList());
        }).ToList();

        var zonas = cfg.CategoriasRegionais.SelectMany(c => c.Cais.Select(n => (n, c.Id))).GroupBy(x => x.n).ToDictionary(g => g.Key, g => g.First().Id);
        var caisTerminal = cfg.Operacionais.Select(n => new CaisInfo(n, cfg.Nome(n), zonas.GetValueOrDefault(n) ?? nameof(ZonaCais.Comum))).ToList();

        return new EstadoOperacao(dia, lista, estadias.Select(e => ParaDto(e, servicos)).ToList(),
            frota.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value), otimo, semCais,
            caisTerminal, CaisForaServico(dia));
    }

    private Task<List<EstadiaTerminal>> CarregarEstadiasAsync(DateOnly dia, CancellationToken ct) =>
        db.EstadiasTerminal.AsNoTracking().Include(e => e.Servicos).Where(e => e.Data == dia)
            .OrderBy(e => e.EntradaMinutos).ThenBy(e => e.Id).ToListAsync(ct);

    public EstadiaDto ParaDto(EstadiaTerminal e, IReadOnlyList<ServicoDia> servicos)
    {
        var cfg = terminal.Atual;
        var porId = servicos.ToDictionary(s => s.CirculacaoId);
        return new EstadiaDto(e.Id, e.Matricula, e.OperadorFrota, e.MatriculaAutorizada, e.EntradaMinutos, e.SaidaMinutos,
            e.SaidaPrevistaMinutos, e.Cais, e.Cais is { } c ? cfg.Nome(c) : null,
            e.CaisPlaneado, e.CaisPlaneado is { } p ? cfg.Nome(p) : null, e.CaisReatribuido, e.CategoriaTarifa, e.Tarifa, e.Observacoes,
            e.Servicos.OrderBy(s => s.Ordem).Select(s =>
            {
                var sd = s.CirculacaoId is { } id ? porId.GetValueOrDefault(id) : null;
                return new EstadiaServicoDto(s.CirculacaoId, sd?.ViagemId, sd?.Operador, sd?.Origem, sd?.Destino, sd?.Tipo,
                    s.Modo.ToString(), s.MatriculaPlaneada, s.MatriculaReal, s.MatriculaCoincide, s.HoraPrevistaMinutos,
                    s.AtrasoMinutos, s.AtrasoPartidaMinutos);
            }).ToList());
    }

    // ───────────────────────────── Entrada ─────────────────────────────

    /// <summary>
    /// Leitura da matrícula à entrada. Se estiver planeada para um serviço por realizar (até 4 h de atraso), entra
    /// automaticamente e o cais é confirmado ou reatribuído; senão devolve a lista de serviços possíveis.
    /// </summary>
    public async Task<ResultadoEntrada> RegistarEntradaAsync(DateOnly dia, int hora, string matriculaLida, CancellationToken ct = default)
    {
        var matricula = Matriculas.Normalizar(matriculaLida);
        if (matricula.Length < 2) return Erro("Indique a matrícula lida à entrada.");
        if (await db.EstadiasTerminal.AnyAsync(e => e.Data == dia && e.Matricula == matricula && e.SaidaMinutos == null, ct))
            return Erro($"A viatura {matricula} já está dentro do terminal. Registe primeiro a saída.");

        var info = await InfoMatriculaAsync(matricula, ct);
        var servicos = await ServicosAsync(dia, ct);
        var plano = await PlanoAsync(dia, ct);
        var pendentes = await PendentesAsync(dia, servicos, plano, ct);

        // A viatura faz os seus serviços por ordem: o primeiro por realizar dentro da janela (p.ex. o que termina no
        // TIC antes do que inicia a seguir com a mesma matrícula).
        var automatico = pendentes
            .Where(s => plano.GetValueOrDefault(s.CirculacaoId)?.Contains(matricula) == true && NaJanela(s, hora))
            .OrderBy(s => s.Inicio).FirstOrDefault();
        if (automatico is not null)
            return await CriarEstadiaAsync(dia, hora, matricula, info, automatico, ModoIdentificacao.Automatica, servicos, plano, ct);

        var (operadores, nomes, exatos) = await OperadoresDaMatriculaAsync(matricula, info, servicos, plano, ct);
        var hoje = await db.EstadiasTerminal.AsNoTracking().Where(e => e.Data == dia)
            .Select(e => new { e.Matricula, Dentro = e.SaidaMinutos == null }).ToListAsync(ct);
        var candidatos = Candidatos(pendentes, plano, operadores, exatos, matricula, hora,
            hoje.Select(e => e.Matricula).ToHashSet(), hoje.Where(e => e.Dentro).Select(e => e.Matricula).ToHashSet());
        var motivo = plano.Values.Any(l => l.Contains(matricula))
            ? $"A matrícula {matricula} está planeada, mas não para um serviço por realizar nesta hora."
            : info.OperadoresFrota.Count == 0
                ? $"A matrícula {matricula} não consta da frota nem do plano do dia."
                : $"A matrícula {matricula} ({string.Join(", ", info.OperadoresFrota)}) não está planeada para nenhum serviço nesta hora.";
        var filtro = operadores.Count == 0
            ? " Operador desconhecido: mostram-se os serviços de todos os operadores."
            : $" Só serviços de {string.Join(", ", nomes)} (as matrículas não são partilhadas entre operadores, só dentro do grupo)" +
              (candidatos.Count == 0 ? ": nenhum por realizar nesta janela horária." : ".");
        return new ResultadoEntrada("escolher", motivo + filtro + " Indique o serviço que vai fazer.", info, null, candidatos, []);
    }

    /// <summary>
    /// Operadores a que a matrícula pode pertencer: os da frota registada e os dos serviços para que está planeada,
    /// alargados ao grupo (o grupo e todos os seus membros). Vazio se não se souber.
    /// </summary>
    private async Task<(HashSet<int> Ids, List<string> Nomes, HashSet<int> Exatos)> OperadoresDaMatriculaAsync(string matricula, InfoMatricula info,
        IReadOnlyList<ServicoDia> servicos, Dictionary<int, List<string>> plano, CancellationToken ct)
    {
        var operadores = await db.Operadores.AsNoTracking().ToListAsync(ct);
        var base_ = operadores.Where(o => info.OperadoresFrota.Any(n => FrotaOperadores.Corresponde(n, o))).Select(o => o.Id).ToHashSet();
        base_.UnionWith(servicos.Where(s => plano.GetValueOrDefault(s.CirculacaoId)?.Contains(matricula) == true).Select(s => s.OperadorId));
        var ids = ComGrupo(base_, operadores);
        var nomes = operadores.Where(o => ids.Contains(o.Id)).OrderBy(o => o.EGrupo ? 1 : 0)
            .ThenBy(o => string.IsNullOrWhiteSpace(o.Abreviatura) ? o.Designacao : o.Abreviatura)
            .Select(o => (o.EGrupo ? "grupo " : "") + (string.IsNullOrWhiteSpace(o.Abreviatura) ? o.Designacao : o.Abreviatura!)).ToList();
        return (ids, nomes, base_);
    }

    /// <summary>Os operadores dados mais os do mesmo grupo (o grupo e os seus membros).</summary>
    public static HashSet<int> ComGrupo(IEnumerable<int> ids, IReadOnlyList<Operador> operadores)
    {
        var porId = operadores.ToDictionary(o => o.Id);
        var resultado = ids.ToHashSet();
        var grupos = resultado.Select(id => porId.GetValueOrDefault(id)).Where(o => o is not null)
            .Select(o => o!.EGrupo ? o.Id : o.GrupoId).Where(g => g is not null).Select(g => g!.Value).ToHashSet();
        resultado.UnionWith(operadores.Where(o => grupos.Contains(o.Id) || (o.GrupoId is { } g && grupos.Contains(g))).Select(o => o.Id));
        return resultado;
    }

    /// <summary>
    /// O serviço foi escolhido no ecrã da entrada (ou nenhum: não planeado). Viaturas: quantas vão fazer o serviço
    /// (desdobramento simulado à mão), para a primeira ficar num cais com outro livre ao lado.
    /// </summary>
    public async Task<ResultadoEntrada> ConfirmarEntradaAsync(DateOnly dia, int hora, string matriculaLida, int? circulacaoId, CancellationToken ct = default,
        int viaturas = 1)
    {
        var matricula = Matriculas.Normalizar(matriculaLida);
        if (matricula.Length < 2) return Erro("Indique a matrícula lida à entrada.");
        if (await db.EstadiasTerminal.AnyAsync(e => e.Data == dia && e.Matricula == matricula && e.SaidaMinutos == null, ct))
            return Erro($"A viatura {matricula} já está dentro do terminal.");
        var info = await InfoMatriculaAsync(matricula, ct);
        var servicos = await ServicosAsync(dia, ct);
        var plano = await PlanoAsync(dia, ct);
        ServicoDia? servico = null;
        if (circulacaoId is { } id && (servico = servicos.FirstOrDefault(s => s.CirculacaoId == id)) is null)
            return Erro("O serviço escolhido não se realiza neste dia.");
        var modo = servico is null ? ModoIdentificacao.NaoPlaneado
            : plano.GetValueOrDefault(servico.CirculacaoId)?.Contains(matricula) == true ? ModoIdentificacao.Automatica : ModoIdentificacao.Manual;
        return await CriarEstadiaAsync(dia, hora, matricula, info, servico, modo, servicos, plano, ct, viaturas: viaturas);
    }

    /// <summary>
    /// A viatura termina o serviço no TIC e inicia outro sem sair (encadeamento): os dois serviços ficam no mesmo cais
    /// (o da viatura, reservado até à nova partida) e os outros serviços são recalculados à volta disso.
    /// </summary>
    public async Task<ResultadoEntrada> ContinuarAsync(int estadiaId, int circulacaoId, CancellationToken ct = default, int? hora = null)
    {
        var estadia = await db.EstadiasTerminal.Include(e => e.Servicos).FirstOrDefaultAsync(e => e.Id == estadiaId, ct);
        if (estadia is null) return Erro("Estadia não encontrada.");
        if (!estadia.NoTerminal) return Erro("A viatura já saiu do terminal.");
        var servicos = await ServicosAsync(estadia.Data, ct);
        var plano = await PlanoAsync(estadia.Data, ct);
        var servico = servicos.FirstOrDefault(s => s.CirculacaoId == circulacaoId);
        if (servico is null) return Erro("O serviço escolhido não se realiza neste dia.");
        if (estadia.Servicos.Any(s => s.CirculacaoId == circulacaoId)) return Erro("Esse serviço já está nesta estadia.");

        var planeadas = plano.GetValueOrDefault(circulacaoId);
        estadia.Servicos.Add(new EstadiaServico
        {
            CirculacaoId = circulacaoId, Data = estadia.Data, Ordem = estadia.Servicos.Count + 1,
            Modo = ModoIdentificacao.Continuacao, MatriculaReal = estadia.Matricula,
            MatriculaPlaneada = planeadas is { Count: > 0 } ? string.Join(",", planeadas) : null,
            HoraPrevistaMinutos = servico.Partida ?? servico.Inicio
        });
        estadia.SaidaPrevistaMinutos = Math.Max(estadia.SaidaPrevistaMinutos, servico.Partida ?? servico.Fim);

        // O cais passa a ficar reservado até à nova partida; se a viatura não tem cais, tenta outra vez.
        var vigor = CaisEmVigor(estadia.Data, CaisPlaneados(estadia.Data, servicos, plano).Cais);
        var caisDoSeguinte = vigor.GetValueOrDefault(circulacaoId)?.FirstOrDefault();
        if (estadia.Cais is null)
        {
            estadia.CaisPlaneado ??= await CaisPlaneadoDaViaturaAsync(estadia.Data, circulacaoId, estadia.Matricula, vigor, plano, ct);
            var (novo, reatribuido, notaDesd) = await EscolherCaisAsync(estadia.Data, estadia.CaisPlaneado, servico.Zona, estadia.Id, estadia.EntradaMinutos, circulacaoId, ct);
            estadia.Cais = novo;
            estadia.CaisReatribuido = reatribuido;
            if (notaDesd is not null) Nota(estadia, notaDesd);
        }
        var cfg = terminal.Atual;
        var mesmoCais = estadia.Cais is { } c ? cfg.Nome(c) : null;
        Nota(estadia, $"Continuação sem sair: {servico.ViagemId}" + (planeadas?.Contains(estadia.Matricula) == true ? "" : " (matrícula não planeada)") +
            (mesmoCais is null ? "." : $"; fica no cais {mesmoCais}" + (caisDoSeguinte is > 0 && caisDoSeguinte != estadia.Cais ? $" (planeado {cfg.Nome(caisDoSeguinte.Value)})." : ".")));
        await db.SaveChangesAsync(ct);

        // Os dois serviços ficam no mesmo cais até à nova partida: recalcula os outros à volta disso.
        var recalculo = await RecalcularCaisAsync(estadia.Data, hora ?? estadia.EntradaMinutos, ct);
        var dto = ParaDto(estadia, servicos);
        return new ResultadoEntrada("entrou",
            $"{estadia.Matricula} inicia {servico.ViagemId} sem sair do terminal" +
            (mesmoCais is null ? " (ainda sem cais)." : $": os dois serviços ficam no cais {mesmoCais} até à partida das {Hora(estadia.SaidaPrevistaMinutos)}" +
                (caisDoSeguinte is > 0 && caisDoSeguinte != estadia.Cais ? $" (o plano tinha {cfg.Nome(caisDoSeguinte.Value)})." : ".")),
            await InfoMatriculaAsync(estadia.Matricula, ct), dto, [], [], null, recalculo);
    }

    /// <summary>
    /// Cais planeado desta viatura no serviço: num desdobramento, o da posição da matrícula no plano; uma matrícula
    /// não planeada fica com o primeiro cais do serviço que nenhuma viatura do mesmo serviço já tenha usado.
    /// </summary>
    private async Task<int?> CaisPlaneadoDaViaturaAsync(DateOnly dia, int circulacaoId, string matricula,
        Dictionary<int, List<int>> caisPlaneados, Dictionary<int, List<string>> plano, CancellationToken ct)
    {
        var lista = caisPlaneados.GetValueOrDefault(circulacaoId);
        if (lista is not { Count: > 0 }) return null;
        var posicao = plano.GetValueOrDefault(circulacaoId)?.IndexOf(matricula) ?? -1;
        if (posicao >= 0 && posicao < lista.Count) return lista[posicao];
        if (lista.Count == 1) return lista[0];
        var usados = await db.EstadiaServicos.AsNoTracking()
            .Where(s => s.Data == dia && s.CirculacaoId == circulacaoId && s.Estadia!.CaisPlaneado != null)
            .Select(s => s.Estadia!.CaisPlaneado!.Value).ToListAsync(ct);
        return lista.FirstOrDefault(c => !usados.Contains(c), lista[0]);
    }

    /// <summary>
    /// Cais reservados no plano em vigor para outros serviços por servir que chegam durante [hora, saída prevista):
    /// ao reatribuir, evitam-se (para não estragar o plano dos que vêm a seguir).
    /// </summary>
    private async Task<HashSet<int>> CaisReservadosAsync(DateOnly dia, int hora, int saidaPrevista, int? excluirCirculacao,
        IReadOnlyList<ServicoDia> servicos, Dictionary<int, List<string>> plano, Dictionary<int, List<int>> vigor, CancellationToken ct)
    {
        var pendentes = await PendentesAsync(dia, servicos, plano, ct);
        return pendentes.Where(s => s.CirculacaoId != excluirCirculacao && s.Inicio < saidaPrevista && Math.Max(s.Fim, s.Inicio + 1) > hora && hora - s.Inicio <= ToleranciaReservaMinutos)
            .SelectMany(s => vigor.GetValueOrDefault(s.CirculacaoId) ?? []).ToHashSet();
    }

    private async Task<ResultadoEntrada> CriarEstadiaAsync(DateOnly dia, int hora, string matricula, InfoMatricula info,
        ServicoDia? servico, ModoIdentificacao modo, IReadOnlyList<ServicoDia> servicos, Dictionary<int, List<string>> plano, CancellationToken ct,
        bool recalcular = true, int viaturas = 1)
    {
        var saidaPrevista = servico switch
        {
            null => hora + 15,
            { Parte: true } => Math.Max(servico.Partida ?? servico.Fim, hora + 3),
            _ => hora + Math.Max(5, servico.Fim - servico.Inicio)
        };
        var vigor = CaisEmVigor(dia, CaisPlaneados(dia, servicos, plano).Cais);
        int? caisPlaneado = servico is null ? null : await CaisPlaneadoDaViaturaAsync(dia, servico.CirculacaoId, matricula, vigor, plano, ct);
        var reservados = await CaisReservadosAsync(dia, hora, saidaPrevista, servico?.CirculacaoId, servicos, plano, vigor, ct);
        // Desdobramento com mais viaturas por entrar (pelo plano ou porque a simulação o indicou).
        var comPar = servico is not null &&
            Math.Max(viaturas, plano.GetValueOrDefault(servico.CirculacaoId)?.Count ?? 0) -
            await db.EstadiaServicos.CountAsync(s => s.Data == dia && s.CirculacaoId == servico.CirculacaoId, ct) > 1;
        var (cais, reatribuido, notaDesdobramento) = await EscolherCaisAsync(dia, caisPlaneado, servico?.Zona ?? nameof(ZonaCais.Comum), null, hora,
            servico?.CirculacaoId, ct, reservados, comPar);

        var planeadas = servico is null ? null : plano.GetValueOrDefault(servico.CirculacaoId);
        var estadia = new EstadiaTerminal
        {
            Data = dia, Matricula = matricula, OperadorFrota = info.OperadoresFrota.Count > 0 ? string.Join(", ", info.OperadoresFrota) : null,
            MatriculaAutorizada = info.Autorizada, EntradaMinutos = hora, SaidaPrevistaMinutos = saidaPrevista,
            CaisPlaneado = caisPlaneado, Cais = cais, CaisReatribuido = reatribuido, RegistadoPor = utilizador.UserName
        };
        estadia.Servicos.Add(new EstadiaServico
        {
            CirculacaoId = servico?.CirculacaoId, Data = dia, Ordem = 1, Modo = modo, MatriculaReal = matricula,
            MatriculaPlaneada = planeadas is { Count: > 0 } ? string.Join(",", planeadas) : null,
            HoraPrevistaMinutos = servico?.Inicio, AtrasoMinutos = servico is null ? null : hora - servico.Inicio
        });
        if (info.Autorizada == false) Nota(estadia, "Matrícula não autorizada na frota do operador.");
        if (info.Autorizada is null) Nota(estadia, "Matrícula fora da frota registada.");
        if (cais is null) Nota(estadia, "Sem cais livre à entrada: aguarda.");
        else if (notaDesdobramento is not null) Nota(estadia, notaDesdobramento);
        else if (reatribuido) Nota(estadia, $"Cais reatribuído: {terminal.Atual.Nome(caisPlaneado!.Value)} → {terminal.Atual.Nome(cais.Value)}.");
        db.EstadiasTerminal.Add(estadia);
        await db.SaveChangesAsync(ct);

        var atraso = servico is null ? 0 : hora - servico.Inicio;
        var mensagem = servico is null
            ? $"{matricula} entrou como serviço não planeado" + (cais is null ? "; sem cais livre." : $" · cais {terminal.Atual.Nome(cais.Value)}.")
            : $"{matricula} entrou {(modo == ModoIdentificacao.Automatica ? "automaticamente" : "por escolha manual")} no serviço {servico.ViagemId}" +
              (atraso > 0 ? $" com {atraso} min de atraso" : atraso < 0 ? $" {-atraso} min adiantado" : " à hora") +
              (cais is null ? "; sem cais livre (aguarda)." :
                  notaDesdobramento is not null ? $" · {notaDesdobramento}" :
                  reatribuido ? $" · cais reatribuído {terminal.Atual.Nome(caisPlaneado!.Value)} → {terminal.Atual.Nome(cais.Value)}." :
                  $" · cais {terminal.Atual.Nome(cais.Value)}.");

        var continuacoes = servico is { TerminaNoTic: true }
            ? await ContinuacoesAsync(dia, hora, matricula, servico, servicos, plano, ct)
            : [];
        var verificacoes = await VerificarAsync(matricula, info, servico, modo, hora, cais, reatribuido, caisPlaneado, servicos, plano, ct);
        var recalculo = recalcular ? await RecalcularCaisAsync(dia, hora, ct) : [];
        return new ResultadoEntrada("entrou", mensagem, info, ParaDto(estadia, servicos), [], continuacoes, verificacoes, recalculo);
    }

    /// <summary>
    /// O que o dispositivo da barreira confirma ao ler a matrícula: frota, autorização, serviço associado, operador
    /// coerente com o serviço, horário e cais.
    /// </summary>
    private async Task<List<Verificacao>> VerificarAsync(string matricula, InfoMatricula info, ServicoDia? servico, ModoIdentificacao modo,
        int hora, int? cais, bool reatribuido, int? caisPlaneado, IReadOnlyList<ServicoDia> servicos, Dictionary<int, List<string>> plano, CancellationToken ct)
    {
        var cfg = terminal.Atual;
        var v = new List<Verificacao>
        {
            info.OperadoresFrota.Count > 0
                ? new("ok", $"Matrícula reconhecida · frota {string.Join(", ", info.OperadoresFrota)}")
                : new("aviso", "Matrícula fora da frota registada")
        };
        if (info.Autorizada == true) v.Add(new("ok", "Autorizada a entrar"));
        else if (info.Autorizada == false) v.Add(new("erro", "NÃO autorizada na frota do operador"));

        if (servico is null) v.Add(new("aviso", "Sem serviço associado (entrada não planeada)"));
        else
        {
            var planeadas = plano.GetValueOrDefault(servico.CirculacaoId) ?? [];
            v.Add(modo switch
            {
                ModoIdentificacao.Automatica => new("ok", $"Serviço coerente: planeada para {servico.ViagemId}"),
                _ => new("aviso", $"Serviço {servico.ViagemId} escolhido à mão" + (planeadas.Count > 0 ? $" (planeada {string.Join(", ", planeadas)})" : " (sem matrícula indicada)"))
            });
            var (ids, _, _) = await OperadoresDaMatriculaAsync(matricula, info, servicos, plano, ct);
            v.Add(ids.Count == 0 ? new("aviso", $"Operador da matrícula desconhecido; serviço de {servico.Operador}")
                : ids.Contains(servico.OperadorId) ? new("ok", $"Operador coerente ({servico.Operador})")
                : new("erro", $"Operador incoerente: matrícula de {string.Join(", ", info.OperadoresFrota)}, serviço de {servico.Operador}"));
            var d = hora - servico.Inicio;
            v.Add(Math.Abs(d) <= 15 ? new("ok", d == 0 ? "No horário" : $"No horário ({(d > 0 ? "+" : "")}{d} min)")
                : new("aviso", d > 0 ? $"Atrasado {d} min" : $"Adiantado {-d} min"));
        }
        v.Add(cais is null ? new("erro", "Sem cais livre: fica em espera")
            : reatribuido && caisPlaneado is { } p ? new("aviso", $"Cais reatribuído {cfg.Nome(p)} → {cfg.Nome(cais.Value)}")
            : new("ok", $"Cais {cfg.Nome(cais.Value)}" + (caisPlaneado == cais ? " (o planeado)" : "")));
        return v;
    }

    /// <summary>
    /// Serviço de saída de uma viatura que já está no terminal (terminou cá e vai partir sem sair): serviços por
    /// realizar que começam no TIC, do operador (ou grupo) da viatura, com partida de 30 min antes a 2 h depois da
    /// hora dada. Primeiro os planeados para esta matrícula, depois pela partida mais próxima. Com probabilidade.
    /// </summary>
    public async Task<IReadOnlyList<ServicoCandidato>> ServicosSaidaAsync(int estadiaId, int hora, CancellationToken ct = default)
    {
        var estadia = await db.EstadiasTerminal.AsNoTracking().Include(e => e.Servicos).FirstOrDefaultAsync(e => e.Id == estadiaId, ct);
        if (estadia is null || !estadia.NoTerminal) return [];
        var servicos = await ServicosAsync(estadia.Data, ct);
        var plano = await PlanoAsync(estadia.Data, ct);
        var pendentes = await PendentesAsync(estadia.Data, servicos, plano, ct);
        var jaFeitos = estadia.Servicos.Where(s => s.CirculacaoId != null).Select(s => s.CirculacaoId!.Value).ToHashSet();

        // Operador: o dos serviços que a viatura já fez; sem nenhum (entrada não planeada), o da frota da matrícula.
        var operadores = await db.Operadores.AsNoTracking().ToListAsync(ct);
        var porId = servicos.ToDictionary(s => s.CirculacaoId);
        var base_ = jaFeitos.Where(porId.ContainsKey).Select(id => porId[id].OperadorId).ToHashSet();
        if (base_.Count == 0)
            base_ = (await OperadoresDaMatriculaAsync(estadia.Matricula, await InfoMatriculaAsync(estadia.Matricula, ct), servicos, plano, ct)).Exatos;
        var grupo = ComGrupo(base_, operadores);

        var lista = pendentes
            .Where(s => s.IniciaNoTic && s.Partida is { } p && p >= hora - 30 && p <= hora + 120 && !jaFeitos.Contains(s.CirculacaoId)
                && (grupo.Count == 0 || grupo.Contains(s.OperadorId)))
            .Select(s =>
            {
                var planeado = plano.GetValueOrDefault(s.CirculacaoId)?.Contains(estadia.Matricula) == true;
                var d = s.Partida!.Value - hora;
                var peso = (planeado ? 6 : 1) * (d >= 0 ? Math.Exp(-d / 45.0) : Math.Exp(d / 10.0));
                var motivo = (planeado ? "planeado para esta viatura · " : "") + (d >= 0 ? $"parte daqui a {d} min" : $"devia ter partido há {-d} min");
                return (Servico: s, Peso: peso, Motivo: motivo);
            })
            .OrderByDescending(x => x.Peso).Take(30).ToList();
        var total = lista.Sum(x => x.Peso);
        return lista.Select(x => Candidato(x.Servico, plano, estadia.Matricula, hora, x.Servico.Partida!.Value, true) with
        {
            Probabilidade = total > 0 ? (int)Math.Round(100 * x.Peso / total) : 0,
            Motivo = x.Motivo
        }).ToList();
    }

    /// <summary>
    /// Serviços do mesmo operador que começam no TIC com partida até 20 min depois de esta viatura terminar,
    /// e ainda os planeados para esta matrícula que já deviam ter partido (a viatura chegou atrasada).
    /// </summary>
    private async Task<IReadOnlyList<ServicoCandidato>> ContinuacoesAsync(DateOnly dia, int hora, string matricula, ServicoDia terminado,
        IReadOnlyList<ServicoDia> servicos, Dictionary<int, List<string>> plano, CancellationToken ct)
    {
        var pendentes = await PendentesAsync(dia, servicos, plano, ct);
        // Mesmo operador ou outro do mesmo grupo (a viatura pode servir qualquer operador do grupo).
        var doGrupo = ComGrupo([terminado.OperadorId], await db.Operadores.AsNoTracking().ToListAsync(ct));
        return pendentes
            .Where(s => doGrupo.Contains(s.OperadorId) && s.IniciaNoTic && s.Partida is { } p &&
                ((p >= hora && p <= hora + JanelaContinuacaoMinutos) ||
                 (plano.GetValueOrDefault(s.CirculacaoId)?.Contains(matricula) == true && p >= hora - 60 && p <= hora + JanelaContinuacaoMinutos)))
            .Select(s => Candidato(s, plano, matricula, hora, s.Partida!.Value, true))
            .OrderByDescending(c => c.PlaneadoParaMatricula).ThenBy(c => c.HoraPrevista)
            .ToList();
    }

    /// <summary>
    /// Serviços prováveis para uma matrícula que não está associada a nenhum serviço nesta hora: os por realizar na
    /// janela (com operador conhecido, só os desse operador ou do seu grupo), ordenados por probabilidade em função
    /// da hora (um atraso é mais provável do que um adiantamento) e do que já entrou hoje: um serviço cuja viatura
    /// planeada ainda não apareceu é provável (veio outra viatura); um cuja viatura planeada já está no terminal, pouco.
    /// </summary>
    private static IReadOnlyList<ServicoCandidato> Candidatos(IReadOnlyList<ServicoDia> pendentes, Dictionary<int, List<string>> plano,
        HashSet<int> operadores, HashSet<int> exatos, string matricula, int hora, HashSet<string> entraramHoje, HashSet<string> dentroAgora)
    {
        var lista = pendentes.Where(s => NaJanela(s, hora) && (operadores.Count == 0 || operadores.Contains(s.OperadorId)))
            .Select(s =>
            {
                var d = hora - s.Inicio;
                var peso = d >= 0 ? Math.Exp(-d / 40.0) : Math.Exp(d / 15.0);
                var motivos = new List<string> { d > 0 ? $"{d} min de atraso" : d < 0 ? $"{-d} min adiantado" : "à hora" };
                var mats = plano.GetValueOrDefault(s.CirculacaoId) ?? [];
                if (mats.Contains(matricula)) { peso *= 3; motivos.Add("planeado para esta matrícula"); }
                else if (mats.Count == 0) motivos.Add("sem matrícula indicada");
                else if (mats.All(dentroAgora.Contains)) { peso *= 0.15; motivos.Add($"a viatura planeada ({string.Join(", ", mats)}) já está no terminal"); }
                else if (mats.Where(m => !entraramHoje.Contains(m)).ToList() is { Count: > 0 } porVir)
                {
                    if (d >= 0) { peso *= 1.8; motivos.Add($"a viatura planeada ({string.Join(", ", porVir)}) ainda não chegou"); }
                    else motivos.Add($"planeada {string.Join(", ", porVir)}, ainda a tempo de chegar");
                }
                else { peso *= 0.5; motivos.Add("as viaturas planeadas já entraram hoje noutros serviços"); }
                if (exatos.Count > 0 && !exatos.Contains(s.OperadorId)) { peso *= 0.7; motivos.Add("outro operador do grupo"); }
                return (Servico: s, Peso: peso, Motivo: string.Join(" · ", motivos));
            })
            .OrderByDescending(x => x.Peso).Take(60).ToList();
        var total = lista.Sum(x => x.Peso);
        return lista.Select(x => Candidato(x.Servico, plano, matricula, hora, x.Servico.Inicio, operadores.Contains(x.Servico.OperadorId)) with
        {
            Probabilidade = total > 0 ? (int)Math.Round(100 * x.Peso / total) : 0,
            Motivo = x.Motivo
        }).ToList();
    }

    private static ServicoCandidato Candidato(ServicoDia s, Dictionary<int, List<string>> plano, string matricula, int hora, int prevista, bool mesmoOperador)
    {
        var mats = plano.GetValueOrDefault(s.CirculacaoId) ?? [];
        return new ServicoCandidato(s.CirculacaoId, s.ViagemId, s.Linha, s.Operador, s.Origem, s.Destino, s.Tipo, prevista,
            s.Chegada, s.Partida, mats, hora - prevista, mesmoOperador, mats.Contains(matricula));
    }

    private static bool NaJanela(ServicoDia s, int hora) => hora - s.Inicio <= JanelaAtrasoMinutos && s.Inicio - hora <= JanelaAvancoMinutos;

    /// <summary>Serviços ainda por realizar: menos estadias do que viaturas planeadas (pelo menos uma).</summary>
    private async Task<List<ServicoDia>> PendentesAsync(DateOnly dia, IReadOnlyList<ServicoDia> servicos, Dictionary<int, List<string>> plano, CancellationToken ct)
    {
        var feitos = (await db.EstadiaServicos.AsNoTracking().Where(s => s.Data == dia && s.CirculacaoId != null)
                .Select(s => s.CirculacaoId!.Value).ToListAsync(ct))
            .GroupBy(id => id).ToDictionary(g => g.Key, g => g.Count());
        return servicos.Where(s => feitos.GetValueOrDefault(s.CirculacaoId) < Math.Max(1, plano.GetValueOrDefault(s.CirculacaoId)?.Count ?? 0)).ToList();
    }

    /// <summary>
    /// Cais à entrada: o planeado se estiver livre; senão o melhor cais livre da zona (reserva e, em último recurso,
    /// outra zona), por custo e tempo de circulação da matriz de tempos. Null se não houver nenhum livre.
    /// Os cais fora de serviço (contingência) nunca são escolhidos.
    /// Desdobramento: se outra viatura do mesmo serviço já está num cais, fica ao lado dela (mesmo tipo de lugar e o
    /// mais perto na planta); Nota explica a escolha. ComPar: ainda falta entrar outra viatura do mesmo serviço.
    /// </summary>
    private async Task<(int? Cais, bool Reatribuido, string? Nota)> EscolherCaisAsync(DateOnly dia, int? planeado, string zona, int? excluirEstadiaId,
        int hora, int? circulacaoId, CancellationToken ct, HashSet<int>? reservados = null, bool comPar = false)
    {
        var cfg = terminal.Atual;
        // Reservado no plano em vigor para outro serviço que chega enquanto esta viatura cá estiver: só em último caso.
        int Reservado(int c) => reservados?.Contains(c) == true ? 1 : 0;
        var dentro = await db.EstadiasTerminal.AsNoTracking()
            .Where(e => e.Data == dia && e.SaidaMinutos == null && e.Cais != null && e.Id != (excluirEstadiaId ?? 0) && e.EntradaMinutos <= hora)
            .Select(e => new { Cais = e.Cais!.Value, e.Matricula, MesmoServico = circulacaoId != null && e.Servicos.Any(s => s.CirculacaoId == circulacaoId) })
            .ToListAsync(ct);
        var ocupados = dentro.Select(e => e.Cais).ToHashSet();
        ocupados.UnionWith(CaisForaServico(dia));
        var livres = cfg.Operacionais.Where(c => !ocupados.Contains(c)).ToList();
        if (livres.Count == 0) return (null, false, null);

        if (dentro.FirstOrDefault(e => e.MesmoServico) is { } irmao)
        {
            // Ao lado da outra viatura, onde ela está de facto (pode ter sido reatribuída). Um cais ao lado livre ganha ao
            // planeado e às reservas de outros serviços, que são recalculados a seguir; sem ele, o livre mais perto.
            var tipo = PlantaTerminal.Lugar(irmao.Cais).Tipo;
            var junto = livres.OrderBy(c => PlantaTerminal.Lugar(c).Tipo == tipo ? 0 : 1).ThenBy(c => LadoALado(c, irmao.Cais, cfg) ? 0 : 1)
                .ThenBy(Reservado).ThenBy(c => DistanciaCais(c, irmao.Cais)).First();
            return (junto, planeado is not null && junto != planeado,
                $"Desdobramento com {irmao.Matricula} (cais {cfg.Nome(irmao.Cais)}): " +
                (LadoALado(junto, irmao.Cais, cfg) ? $"lado a lado no cais {cfg.Nome(junto)}." : $"cais {cfg.Nome(junto)}, o livre mais perto ({DistanciaCais(junto, irmao.Cais):0} m)."));
        }

        // 1.ª viatura de um desdobramento: um cais só serve bem se houver outro livre ao lado para a 2.ª.
        List<int> Vizinhos(int c) => [.. livres.Where(v => v != c && LadoALado(v, c, cfg))];
        var planeadoLivre = planeado is { } p && livres.Contains(p);
        if (planeadoLivre && (!comPar || Vizinhos(planeado!.Value).Count > 0)) return (planeado, false, null);

        var opcoes = CaisService.OpcoesPorCategoria(cfg.CategoriasRegionais, ultimoRecurso: true, null, cfg);
        var lista = opcoes.TryGetValue(zona, out var l) ? l : opcoes[nameof(ZonaCais.Comum)];
        var candidatos = lista.Where(o => !ocupados.Contains(o.Cais))
            .Select(o => (o.Cais, o.Custo, Vizinhos: comPar ? Vizinhos(o.Cais) : [])).ToList();
        if (comPar && candidatos.Any(o => o.Vizinhos.Count > 0)) candidatos.RemoveAll(o => o.Vizinhos.Count == 0);
        else if (planeadoLivre) return (planeado, false, null); // não há dois cais livres lado a lado
        var escolhido = candidatos
            .OrderBy(o => Reservado(o.Cais) + (o.Vizinhos.Count > 0 ? o.Vizinhos.Min(Reservado) : 0))
            .ThenBy(o => o.Custo).ThenBy(o => cfg.PenalizacaoTempo(o.Cais)).Select(o => (int?)o.Cais).FirstOrDefault();
        return (escolhido, escolhido is not null && planeado is not null, planeadoLivre
            ? $"Desdobramento: cais {cfg.Nome(escolhido!.Value)} em vez de {cfg.Nome(planeado!.Value)}, para a outra viatura ficar ao lado." : null);
    }

    // ───────────────────────────── Contingências ─────────────────────────────

    /// <summary>
    /// Põe um cais fora de serviço (ou de volta ao serviço) à hora dada. Fora de serviço: a viatura que lá está é
    /// reatribuída (ou fica em espera se não houver cais). De volta: as viaturas em espera recebem cais.
    /// </summary>
    public async Task<ResultadoContingencia> DefinirCaisForaServicoAsync(DateOnly dia, int cais, bool fora, int hora, CancellationToken ct = default)
    {
        var cfg = terminal.Atual;
        if (!cfg.Operacional(cais)) return new ResultadoContingencia("Esse cais não é operacional.", []);
        var set = ForaServico.GetOrAdd(dia, _ => []);
        lock (set) { if (fora) set.Add(cais); else set.Remove(cais); }

        var detalhes = new List<string>();
        if (fora)
        {
            var servicos = await ServicosAsync(dia, ct);
            var afetadas = await db.EstadiasTerminal.Include(e => e.Servicos)
                .Where(e => e.Data == dia && e.SaidaMinutos == null && e.Cais == cais).ToListAsync(ct);
            foreach (var e in afetadas)
            {
                var (zona, circ) = ZonaDe(e, servicos);
                var (novo, _, notaDesd) = await EscolherCaisAsync(dia, null, zona, e.Id, hora, circ, ct);
                e.Cais = novo;
                e.CaisReatribuido = true;
                var texto = novo is null
                    ? $"{e.Matricula}: cais {cfg.Nome(cais)} fora de serviço às {Hora(hora)}; sem cais livre, fica em espera."
                    : $"{e.Matricula}: cais {cfg.Nome(cais)} fora de serviço às {Hora(hora)}; reatribuído → {cfg.Nome(novo.Value)}." + (notaDesd is null ? "" : " " + notaDesd);
                Nota(e, texto);
                detalhes.Add(texto);
                await db.SaveChangesAsync(ct); // o cais escolhido conta logo como ocupado para a viatura seguinte
            }
        }
        else detalhes.AddRange(await AtribuirEmEsperaAsync(dia, hora, ct));
        var nViaturas = detalhes.Count;
        // Os serviços que tinham este cais no plano (ou que ficam em conflito) são recalculados.
        detalhes.AddRange((await RecalcularCaisAsync(dia, hora, ct)).Select(a => "Plano recalculado: " + a));

        var mensagem = fora
            ? $"Cais {cfg.Nome(cais)} fora de serviço a partir das {Hora(hora)}." + (nViaturas == 0 ? " Estava livre; as próximas entradas evitam-no." : "") +
              (detalhes.Count > nViaturas ? $" {detalhes.Count - nViaturas} serviço(s) com novo cais no plano." : "")
            : $"Cais {cfg.Nome(cais)} de novo em serviço às {Hora(hora)}." + (nViaturas == 0 ? "" : $" {nViaturas} viatura(s) em espera receberam cais.") +
              (detalhes.Count > nViaturas ? $" {detalhes.Count - nViaturas} serviço(s) com novo cais no plano." : "");
        return new ResultadoContingencia(mensagem, detalhes);
    }

    /// <summary>
    /// Terminal cheio: à hora dada, entram as viaturas planeadas dos serviços mais próximos dessa hora até não haver
    /// cais livre. Devolve a matrícula seguinte, que ao entrar fica em espera.
    /// </summary>
    public async Task<ResultadoContingencia> EncherTerminalAsync(DateOnly dia, int hora, int? de = null, int? ate = null, CancellationToken ct = default)
    {
        var cfg = terminal.Atual;
        var servicos = await ServicosAsync(dia, ct);
        var plano = await PlanoAsync(dia, ct);
        var pendentes = await PendentesAsync(dia, servicos, plano, ct);
        var dentro = (await db.EstadiasTerminal.AsNoTracking().Where(e => e.Data == dia && e.SaidaMinutos == null)
            .Select(e => new { e.Matricula, e.Cais }).ToListAsync(ct));
        var usadas = dentro.Select(e => e.Matricula).ToHashSet();
        var fora = CaisForaServico(dia);
        var livres = cfg.Operacionais.Count(c => !fora.Contains(c) && !dentro.Any(e => e.Cais == c));

        // Viaturas planeadas (ainda fora) para serviços com entrada perto desta hora; as que já deviam ter entrado primeiro.
        var fila = pendentes.Where(s => s.Chega && NaJanela(s, hora) && s.Inicio >= (de ?? int.MinValue) && s.Inicio < (ate ?? int.MaxValue))
            .OrderBy(s => Math.Abs(s.Inicio - hora)).ThenBy(s => s.Inicio)
            .SelectMany(s => (plano.GetValueOrDefault(s.CirculacaoId) ?? []).Select(m => (Servico: s, Matricula: m)))
            .Where(x => usadas.Add(x.Matricula))
            .ToList();

        var detalhes = new List<string>();
        foreach (var (s, m) in fila.Take(livres))
        {
            var r = await CriarEstadiaAsync(dia, hora, m, await InfoMatriculaAsync(m, ct), s, ModoIdentificacao.Automatica, servicos, plano, ct, recalcular: false);
            if (r.Estadia is { } e) detalhes.Add($"{m} · {s.ViagemId} · cais {e.CaisNome ?? "—"}");
        }
        detalhes.AddRange((await RecalcularCaisAsync(dia, hora, ct)).Select(a => "Plano recalculado: " + a));
        var proxima = fila.Skip(livres).FirstOrDefault();
        var mensagem = livres == 0
            ? "O terminal já estava cheio: não há cais livres."
            : $"Terminal cheio às {Hora(hora)}: entraram {detalhes.Count} viatura(s) e ocuparam os {livres} cais livres" + (fora.Count > 0 ? $" ({fora.Count} fora de serviço)." : ".");
        if (detalhes.Count < livres) mensagem += $" Só havia {detalhes.Count} viatura(s) planeada(s) nesta janela; alguns cais ficaram livres.";
        return new ResultadoContingencia(mensagem, detalhes, proxima.Matricula);
    }

    /// <summary>Viaturas dentro do terminal sem cais (em espera), por ordem de chegada, recebem um cais livre.</summary>
    private async Task<List<string>> AtribuirEmEsperaAsync(DateOnly dia, int hora, CancellationToken ct)
    {
        var cfg = terminal.Atual;
        var espera = await db.EstadiasTerminal.Include(e => e.Servicos)
            .Where(e => e.Data == dia && e.SaidaMinutos == null && e.Cais == null).OrderBy(e => e.EntradaMinutos).ThenBy(e => e.Id).ToListAsync(ct);
        if (espera.Count == 0) return [];
        var servicos = await ServicosAsync(dia, ct);
        var detalhes = new List<string>();
        foreach (var e in espera)
        {
            var (zona, circ) = ZonaDe(e, servicos);
            var (novo, reatribuido, notaDesd) = await EscolherCaisAsync(dia, e.CaisPlaneado, zona, e.Id, Math.Max(hora, e.EntradaMinutos), circ, ct);
            if (novo is null) break; // sem mais cais livres: as restantes continuam à espera
            e.Cais = novo;
            e.CaisReatribuido = reatribuido;
            var texto = $"{e.Matricula}: cais {cfg.Nome(novo.Value)} atribuído às {Hora(Math.Max(hora, e.EntradaMinutos))} depois de {Math.Max(0, hora - e.EntradaMinutos)} min em espera."
                + (notaDesd is null ? "" : " " + notaDesd);
            Nota(e, texto);
            detalhes.Add(texto);
            await db.SaveChangesAsync(ct);
        }
        return detalhes;
    }

    private static (string Zona, int? CirculacaoId) ZonaDe(EstadiaTerminal e, IReadOnlyList<ServicoDia> servicos)
    {
        var circ = e.Servicos.OrderBy(s => s.Ordem).Select(s => s.CirculacaoId).FirstOrDefault(c => c != null);
        var zona = circ is { } id ? servicos.FirstOrDefault(s => s.CirculacaoId == id)?.Zona : null;
        return (zona ?? nameof(ZonaCais.Comum), circ);
    }

    /// <summary>Minutos desde a meia-noite → "HH:mm"; a véspera (negativos) como "23:30 (v)", depois da meia-noite "24:10".</summary>
    public static string Hora(int minutos) => minutos < 0
        ? $"{(minutos + 1440) / 60:00}:{(minutos + 1440) % 60:00} (v)"
        : $"{minutos / 60:00}:{minutos % 60:00}";

    // ───────────────────────────── Saída ─────────────────────────────

    /// <summary>Regista a saída e a tarifa; o cais libertado vai para a primeira viatura em espera (Atribuidos).</summary>
    public async Task<(EstadiaDto? Estadia, string? Erro, IReadOnlyList<string> Atribuidos)> RegistarSaidaAsync(int estadiaId, int hora, CancellationToken ct = default)
    {
        var estadia = await db.EstadiasTerminal.Include(e => e.Servicos).FirstOrDefaultAsync(e => e.Id == estadiaId, ct);
        if (estadia is null) return (null, "Estadia não encontrada.", []);
        if (!estadia.NoTerminal) return (null, "A viatura já saiu.", []);
        if (hora < estadia.EntradaMinutos) return (null, "A hora de saída é anterior à entrada.", []);

        var servicos = await ServicosAsync(estadia.Data, ct);
        var porId = servicos.ToDictionary(s => s.CirculacaoId);
        estadia.SaidaMinutos = hora;
        foreach (var s in estadia.Servicos)
            if (s.CirculacaoId is { } id && porId.TryGetValue(id, out var sd) && sd.Parte && sd.Partida is { } partida &&
                s == estadia.Servicos.OrderBy(x => x.Ordem).Last())
                s.AtrasoPartidaMinutos = hora - partida;
        var planeado = estadia.Servicos.Any(s => s.Modo != ModoIdentificacao.NaoPlaneado);
        (estadia.CategoriaTarifa, var valor) = TarifarioTic.Calcular(planeado, hora - estadia.EntradaMinutos);
        estadia.Tarifa = valor;
        await db.SaveChangesAsync(ct);
        var atribuidos = await AtribuirEmEsperaAsync(estadia.Data, hora, ct);
        // O cais libertado pode servir quem tinha ficado sem cais no plano.
        atribuidos.AddRange((await RecalcularCaisAsync(estadia.Data, hora, ct)).Select(a => "Plano recalculado: " + a));
        return (ParaDto(estadia, servicos), null, atribuidos);
    }

    /// <summary>Apaga as entradas e saídas simuladas do dia e repõe os cais fora de serviço e o plano de cais inicial.</summary>
    public Task<int> ReiniciarDiaAsync(DateOnly dia, CancellationToken ct = default)
    {
        ForaServico.TryRemove(dia, out _);
        CaisRecalculados.TryRemove(dia, out _);
        return db.EstadiasTerminal.Where(e => e.Data == dia).ExecuteDeleteAsync(ct);
    }

    public async Task<List<EstadiaTerminal>> RegistoAsync(DateOnly dia, CancellationToken ct = default) =>
        await CarregarEstadiasAsync(dia, ct);

    private static void Nota(EstadiaTerminal estadia, string texto)
    {
        var atual = string.IsNullOrEmpty(estadia.Observacoes) ? texto : estadia.Observacoes + " " + texto;
        estadia.Observacoes = atual.Length > 500 ? atual[..500] : atual;
    }

    private static ResultadoEntrada Erro(string mensagem) => new("erro", mensagem, null, null, [], []);
}
