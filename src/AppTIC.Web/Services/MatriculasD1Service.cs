using System.Globalization;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Um serviço do dia com as matrículas indicadas pelo operador e os avisos de validação.</summary>
public record LinhaD1(ServicoDia Servico, IReadOnlyList<string> Matriculas, IReadOnlyList<string> Avisos, string? AlteradoPor, DateTime? AlteradoEm,
    DateTime Limite, bool Editavel);

/// <summary>Vista do dia: antecedência mínima, se ainda há algo a alterar, as linhas e a frota autorizada (sugestões) por operador.</summary>
public record VistaD1(DateOnly Dia, int AntecedenciaMinutos, bool Editavel, string? Bloqueio, IReadOnlyList<LinhaD1> Linhas,
    IReadOnlyList<(int Id, string Nome)> Operadores, IReadOnlyDictionary<int, List<string>> Frota);

/// <summary>Resultado de uma gravação/importação: o que mudou, avisos e linhas ignoradas.</summary>
public record ResultadoD1(int Servicos, int Matriculas, IReadOnlyList<string> Avisos, IReadOnlyList<string> Ignoradas);

/// <summary>Um serviço enviado pela API: identifica-se pela viagem ou pelo ID TIC.</summary>
public record ServicoApi(string? Viagem, string? IdTic, string? Matricula, List<string>? Desdobramentos);

/// <summary>Resultado por serviço. Estado: "Aplicado", "SemAlteracao" ou "Rejeitado" (com o motivo).</summary>
public record ResultadoServicoApi(string? Viagem, string? IdTic, string Estado, string? Motivo, DateTime? AlteravelAte,
    string? Matricula, IReadOnlyList<string> Desdobramentos, IReadOnlyList<string> Avisos);

/// <summary>Serviço do dia, com as matrículas atuais e até quando se podem alterar pela API (hora local).</summary>
public record ServicoDiaApi(string Viagem, string? IdTic, string Operador, string? Origem, string? Destino, DateTime Entrada, DateTime Saida,
    DateTime AlteravelAte, bool Alteravel, string? Matricula, IReadOnlyList<string> Desdobramentos);

/// <summary>Estado do envio das matrículas de um dia por operador (para a simulação do Admin). ForaDePrazo: sem matrícula e já sem poder indicá-la.</summary>
public record EnvioOperador(int OperadorId, string Operador, int Servicos, int ComMatricula, int PeloOperador, DateTime? Ultima, int ForaDePrazo);

/// <summary>
/// Matrículas do dia seguinte (D-1): cada operador indica, até 30 minutos antes da entrada planeada, a viatura (ou viaturas, num
/// desdobramento) que vai fazer cada serviço no TIC. Os dados ficam no plano de viaturas do dia (<see cref="PlanoViatura"/>),
/// o mesmo que a simulação de operação usa. Os filtros da base de dados limitam o utilizador ao seu operador (ou grupo).
/// As matrículas não são partilhadas entre operadores, só dentro do grupo: as que pertencem à frota de outro operador
/// ou que já estão indicadas por outro operador nesse dia geram aviso (não bloqueiam).
/// </summary>
public class MatriculasD1Service(ApplicationDbContext db, OperacaoService operacao, IConfiguration config, ICurrentUser utilizador,
    PlanoDiarioMatriculas planoDiario, TimeProvider relogio)
{
    private DateTime Agora => relogio.GetLocalNow().DateTime;

    /// <summary>Último dia que a API aceita (o que o job diário já abriu).</summary>
    public DateOnly UltimoDiaAberto => planoDiario.UltimoDiaAberto;

    public int AntecedenciaMinutos => config.GetValue("Operacao:AntecedenciaMatriculasMinutos", 30);

    /// <summary>Na página e na API, cada serviço altera-se até N minutos antes da entrada planeada no terminal.</summary>
    public DateTime Limite(DateOnly dia, ServicoDia s) => dia.ToDateTime(TimeOnly.MinValue).AddMinutes(s.Inicio - AntecedenciaMinutos);

    /// <summary>O Admin altera sempre; o operador, na página, até ao limite do serviço.</summary>
    private bool PodeAlterar(DateOnly dia, ServicoDia s) => utilizador.IsAdmin || utilizador.OperadorId is not null && Agora <= Limite(dia, s);

    private string? SemOperador => utilizador.IsAdmin || utilizador.OperadorId is not null ? null
        : "O seu utilizador não está associado a um operador. Peça ao Admin.";

    public async Task<VistaD1> VistaAsync(DateOnly dia, int? operadorId, CancellationToken ct = default)
    {
        var servicos = (await operacao.ServicosAsync(dia, ct)).Where(s => operadorId is null || s.OperadorId == operadorId).ToList();
        var ids = servicos.Select(s => s.CirculacaoId).ToHashSet();
        var registos = await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia && ids.Contains(p.CirculacaoId))
            .OrderBy(p => p.Desdobramento).ThenBy(p => p.Id).ToListAsync(ct);
        var porServico = registos.GroupBy(p => p.CirculacaoId).ToDictionary(g => g.Key, g => g.ToList());
        var avisos = await AvisosAsync(dia, registos.Select(r => (r.CirculacaoId, r.Matricula)).ToList(), servicos, ct);

        var linhas = servicos.Select(s =>
        {
            var r = porServico.GetValueOrDefault(s.CirculacaoId) ?? [];
            var ultimo = r.MaxBy(x => x.CriadoEm);
            return new LinhaD1(s, r.Select(x => x.Matricula).ToList(), avisos.GetValueOrDefault(s.CirculacaoId) ?? [], ultimo?.CriadoPor, ultimo?.CriadoEm,
                Limite(dia, s), PodeAlterar(dia, s));
        }).ToList();

        var operadores = (await operacao.ServicosAsync(dia, ct)).Select(s => (s.OperadorId, s.Operador)).Distinct().OrderBy(o => o.Operador).ToList();
        var frota = await operacao.FrotaPorOperadorAsync(true, ct);
        var editavel = linhas.Any(l => l.Editavel);
        var bloqueio = SemOperador ?? (editavel || linhas.Count == 0 ? null
            : $"O prazo para indicar as matrículas de {dia:dd/MM/yyyy} terminou em todos os serviços. Contacte o TIC para alterações.");
        return new VistaD1(dia, AntecedenciaMinutos, editavel, bloqueio, linhas, operadores, frota);
    }

    /// <summary>
    /// Grava as matrículas indicadas por serviço (texto "AA00BB, 11CC22"): substitui a lista de cada serviço enviado.
    /// Só toca nos serviços que o utilizador vê nesse dia.
    /// </summary>
    public async Task<ResultadoD1> GuardarAsync(DateOnly dia, IReadOnlyDictionary<int, string?> porServico, CancellationToken ct = default)
    {
        if (SemOperador is { } erro) return new ResultadoD1(0, 0, [], [erro]);
        var servicos = (await operacao.ServicosAsync(dia, ct)).ToDictionary(s => s.CirculacaoId);
        var pedido = porServico.Where(p => servicos.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => Separar(p.Value));
        return await AplicarAsync(dia, pedido, substituir: true, servicos, [], ct);
    }

    /// <summary>
    /// Importa linhas "viagem ou ID TIC ⇥ matrícula[, matrícula…]" (Excel colado, CSV com ; ou ,). Uma viagem pode
    /// repetir-se em várias linhas (desdobramento). Substituir: a lista de cada serviço do ficheiro passa a ser a do
    /// ficheiro; senão acrescenta.
    /// </summary>
    public async Task<ResultadoD1> ImportarAsync(DateOnly dia, string texto, bool substituir, CancellationToken ct = default)
    {
        if (SemOperador is { } erro) return new ResultadoD1(0, 0, [], [erro]);
        var servicos = (await operacao.ServicosAsync(dia, ct)).ToDictionary(s => s.CirculacaoId);
        var porChave = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in servicos.Values)
        {
            porChave.TryAdd(s.ViagemId.Trim(), s.CirculacaoId);
            if (!string.IsNullOrWhiteSpace(s.IdTic)) porChave.TryAdd(s.IdTic.Trim(), s.CirculacaoId);
        }

        var pedido = new Dictionary<int, List<string>>();
        var ignoradas = new List<string>();
        var n = 0;
        foreach (var bruta in texto.Replace("\r", "").Split('\n'))
        {
            n++;
            var linha = bruta.Trim();
            if (linha.Length == 0) continue;
            var campos = linha.Split(linha.Contains('\t') ? '\t' : linha.Contains(';') ? ';' : ',', StringSplitOptions.TrimEntries);
            var chave = campos[0];
            if (n == 1 && chave.ToUpperInvariant() is "VIAGEM" or "ID TIC" or "IDTIC" or "SERVIÇO" or "SERVICO") continue; // cabeçalho
            if (!porChave.TryGetValue(chave, out var circ)) { ignoradas.Add($"Linha {n}: serviço \"{chave}\" não existe neste dia (ou não é seu)."); continue; }
            var mats = campos.Skip(1).SelectMany(Separar).ToList();
            if (mats.Count == 0) { ignoradas.Add($"Linha {n}: sem matrícula."); continue; }
            if (!pedido.TryGetValue(circ, out var lista)) pedido[circ] = lista = [];
            lista.AddRange(mats.Where(m => !lista.Contains(m)));
        }
        return await AplicarAsync(dia, pedido, substituir, servicos, ignoradas, ct);
    }

    /// <summary>Copia as matrículas do mesmo serviço noutro dia (p.ex. o mesmo dia da semana anterior) para os serviços ainda sem matrícula.</summary>
    public async Task<ResultadoD1> CopiarAsync(DateOnly dia, DateOnly origem, CancellationToken ct = default)
    {
        if (SemOperador is { } erro) return new ResultadoD1(0, 0, [], [erro]);
        // Os serviços fora de prazo não se copiam.
        var servicos = (await operacao.ServicosAsync(dia, ct)).Where(s => PodeAlterar(dia, s)).ToDictionary(s => s.CirculacaoId);
        var ids = servicos.Keys.ToHashSet();
        var jaTem = (await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia && ids.Contains(p.CirculacaoId))
            .Select(p => p.CirculacaoId).Distinct().ToListAsync(ct)).ToHashSet();
        var anteriores = await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == origem && ids.Contains(p.CirculacaoId) && p.Origem != OrigemMatricula.Simulacao)
            .OrderBy(p => p.Desdobramento).ThenBy(p => p.Id).ToListAsync(ct);
        var pedido = anteriores.Where(p => !jaTem.Contains(p.CirculacaoId)).GroupBy(p => p.CirculacaoId)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Matricula).Distinct().ToList());
        return await AplicarAsync(dia, pedido, substituir: false, servicos, [], ct);
    }

    /// <summary>Serviços do dia visíveis ao cliente da API. As matrículas da simulação não contam.</summary>
    public async Task<IReadOnlyList<ServicoDiaApi>> ServicosApiAsync(DateOnly dia, CancellationToken ct = default)
    {
        var servicos = await operacao.ServicosAsync(dia, ct);
        var matriculas = await MatriculasReaisAsync(dia, servicos.Select(s => s.CirculacaoId).ToList(), ct);
        var meiaNoite = dia.ToDateTime(TimeOnly.MinValue);
        return servicos.Select(s =>
        {
            var m = matriculas.GetValueOrDefault(s.CirculacaoId) ?? [];
            var limite = Limite(dia, s);
            return new ServicoDiaApi(s.ViagemId, s.IdTic, s.Operador, s.Origem, s.Destino, meiaNoite.AddMinutes(s.Inicio), meiaNoite.AddMinutes(s.Fim),
                limite, dia <= UltimoDiaAberto && Agora <= limite, m.FirstOrDefault(), m.Skip(1).ToList());
        }).ToList();
    }

    /// <summary>
    /// Matrículas enviadas pela API: cada serviço é aceite ou rejeitado por si, e o que se envia substitui o que lá estava.
    /// Com desdobramentos, o serviço sai na exportação uma vez por viatura.
    /// </summary>
    public async Task<IReadOnlyList<ResultadoServicoApi>> AplicarApiAsync(DateOnly dia, IReadOnlyList<ServicoApi> pedidos, CancellationToken ct = default)
    {
        var servicos = (await operacao.ServicosAsync(dia, ct)).ToDictionary(s => s.CirculacaoId);
        var resultados = new ResultadoServicoApi[pedidos.Count];
        var aceites = new Dictionary<int, (int Indice, List<string> Matriculas)>();
        for (var i = 0; i < pedidos.Count; i++)
        {
            var p = pedidos[i];
            var (servico, motivo) = Validar(p);
            var matriculas = (p?.Desdobramentos ?? []).Prepend(p?.Matricula).Select(Matriculas.Normalizar).ToList();
            if (motivo is null && matriculas.FirstOrDefault(m => m.Length is < 4 or > 15) is { } invalida)
                motivo = invalida == "" ? "Falta a matrícula." : $"Matrícula {invalida} inválida.";
            if (motivo is null && matriculas.Distinct().Count() != matriculas.Count) motivo = "A mesma matrícula está indicada mais do que uma vez no serviço.";
            if (motivo is null && !aceites.TryAdd(servico!.CirculacaoId, (i, matriculas))) motivo = "Serviço repetido no mesmo pedido.";
            if (motivo is not null)
                resultados[i] = new(p?.Viagem ?? servico?.ViagemId, p?.IdTic ?? servico?.IdTic, "Rejeitado", motivo, servico is null ? null : Limite(dia, servico), null, [], []);
        }

        var (alterados, _, avisos) = await GravarAsync(dia, aceites.ToDictionary(a => a.Key, a => a.Value.Matriculas), true, servicos, ct);
        foreach (var (circ, (i, matriculas)) in aceites)
        {
            var s = servicos[circ];
            resultados[i] = new(s.ViagemId, s.IdTic, alterados.Contains(circ) ? "Aplicado" : "SemAlteracao", null, Limite(dia, s),
                matriculas[0], matriculas.Skip(1).ToList(), avisos.GetValueOrDefault(circ) ?? []);
        }
        return resultados;

        (ServicoDia?, string?) Validar(ServicoApi? p)
        {
            var (viagem, idTic) = (p?.Viagem?.Trim(), p?.IdTic?.Trim());
            if (string.IsNullOrEmpty(viagem) && string.IsNullOrEmpty(idTic)) return (null, "Indique a Viagem ou o IdTic.");
            var encontrados = servicos.Values.Where(s => (string.IsNullOrEmpty(viagem) || string.Equals(s.ViagemId, viagem, StringComparison.OrdinalIgnoreCase))
                && (string.IsNullOrEmpty(idTic) || string.Equals(s.IdTic, idTic, StringComparison.OrdinalIgnoreCase))).ToList();
            if (encontrados.Count == 0) return (null, "O serviço não se realiza neste dia ou não é deste operador.");
            if (encontrados.Count > 1) return (null, "Há mais do que um serviço com este identificador: indique a Viagem e o IdTic.");
            var limite = Limite(dia, encontrados[0]);
            return (encontrados[0], Agora <= limite ? null : $"O prazo para alterar este serviço terminou a {limite:dd/MM/yyyy} às {limite:HH:mm}.");
        }
    }

    private async Task<Dictionary<int, List<string>>> MatriculasReaisAsync(DateOnly dia, IReadOnlyCollection<int> ids, CancellationToken ct) =>
        (await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia && ids.Contains(p.CirculacaoId) && p.Origem != OrigemMatricula.Simulacao)
            .OrderBy(p => p.Desdobramento).ThenBy(p => p.Id).Select(p => new { p.CirculacaoId, p.Matricula }).ToListAsync(ct))
        .GroupBy(p => p.CirculacaoId).ToDictionary(g => g.Key, g => g.Select(p => p.Matricula).ToList());

    private async Task<ResultadoD1> AplicarAsync(DateOnly dia, Dictionary<int, List<string>> pedido, bool substituir,
        Dictionary<int, ServicoDia> servicos, List<string> ignoradas, CancellationToken ct)
    {
        var validas = new Dictionary<int, List<string>>();
        var fechados = pedido.Keys.Where(c => !PodeAlterar(dia, servicos[c])).ToHashSet();
        var atuais = fechados.Count == 0 ? [] : await MatriculasReaisAsync(dia, fechados, ct);
        foreach (var (circ, mats) in pedido)
        {
            if (fechados.Contains(circ))
            {
                // Só avisa se havia alguma coisa a mudar.
                var atual = atuais.GetValueOrDefault(circ) ?? [];
                if (substituir ? !mats.SequenceEqual(atual) : mats.Except(atual).Any())
                    ignoradas.Add($"{servicos[circ].ViagemId}: o prazo terminou a {Limite(dia, servicos[circ]):dd/MM/yyyy 'às' HH:mm}. Contacte o TIC para alterações.");
                continue;
            }
            var invalidas = mats.Where(m => m.Length is < 4 or > 15).ToList();
            foreach (var m in invalidas) ignoradas.Add($"{servicos[circ].ViagemId}: matrícula \"{m}\" inválida.");
            validas[circ] = mats.Except(invalidas).Distinct().ToList();
        }
        var (alterados, novas, avisos) = await GravarAsync(dia, validas, substituir, servicos, ct);
        return new ResultadoD1(alterados.Count, novas, avisos.SelectMany(a => a.Value.Select(t => $"{servicos[a.Key].ViagemId}: {t}")).ToList(), ignoradas);
    }

    /// <summary>
    /// Grava as matrículas (já validadas) e regista cada alteração. A primeira de cada serviço é a principal e as outras são
    /// desdobramentos; ao acrescentar, mantém-se a principal que já lá estava.
    /// </summary>
    private async Task<(HashSet<int> Alterados, int Novas, Dictionary<int, List<string>> Avisos)> GravarAsync(DateOnly dia,
        Dictionary<int, List<string>> pedido, bool substituir, Dictionary<int, ServicoDia> servicos, CancellationToken ct)
    {
        var ids = pedido.Keys.ToHashSet();
        var atuais = await db.PlanoViaturas.Where(p => p.Data == dia && ids.Contains(p.CirculacaoId)).ToListAsync(ct);
        var origem = utilizador.ApiCliente is null ? OrigemMatricula.Ecra : OrigemMatricula.Api;
        var agora = DateTime.UtcNow;
        var alterados = new HashSet<int>();
        var novas = 0;
        foreach (var (circ, mats) in pedido)
        {
            void Registar(AcaoMatricula acao, string matricula, bool desdobramento)
            {
                alterados.Add(circ);
                db.MatriculaRegistos.Add(new MatriculaRegisto
                {
                    RegistadoEm = agora, Data = dia, CirculacaoId = circ, ViagemId = servicos[circ].ViagemId, OperadorId = servicos[circ].OperadorId,
                    Acao = acao, Matricula = matricula, Desdobramento = desdobramento, Origem = origem,
                    Utilizador = utilizador.UserName, ApiCliente = utilizador.ApiCliente, EnderecoIp = utilizador.IpAddress
                });
            }

            var existentes = atuais.Where(p => p.CirculacaoId == circ).ToList();
            if (substituir)
                foreach (var p in existentes.Where(p => !mats.Contains(p.Matricula)))
                {
                    db.PlanoViaturas.Remove(p);
                    if (p.Origem == OrigemMatricula.Simulacao) alterados.Add(circ);
                    else Registar(AcaoMatricula.Removida, p.Matricula, p.Desdobramento);
                }
            var principal = substituir ? mats.FirstOrDefault()
                : existentes.Where(p => p.Origem != OrigemMatricula.Simulacao).OrderBy(p => p.Desdobramento).ThenBy(p => p.Id).FirstOrDefault()?.Matricula ?? mats.FirstOrDefault();
            foreach (var m in mats)
            {
                var desdobramento = m != principal;
                var p = existentes.FirstOrDefault(x => x.Matricula == m);
                if (p is not null && p.Origem != OrigemMatricula.Simulacao && p.Desdobramento == desdobramento) continue;
                if (p is null)
                {
                    db.PlanoViaturas.Add(p = new PlanoViatura { Data = dia, CirculacaoId = circ, Matricula = m });
                    novas++;
                    Registar(AcaoMatricula.Adicionada, m, desdobramento);
                }
                else Registar(p.Origem == OrigemMatricula.Simulacao ? AcaoMatricula.Adicionada : AcaoMatricula.Alterada, m, desdobramento);
                (p.Desdobramento, p.Origem, p.CriadoPor, p.CriadoEm) = (desdobramento, origem, utilizador.UserName, agora);
            }
        }
        await db.SaveChangesAsync(ct);
        await planoDiario.AtualizarAsync(dia, alterados, ct);

        var gravadas = pedido.SelectMany(p => p.Value.Select(m => (p.Key, m))).ToList();
        return (alterados, novas, await AvisosAsync(dia, gravadas, [.. servicos.Values], ct));
    }

    /// <summary>
    /// Avisos por serviço: matrícula fora da frota registada, não autorizada, da frota de um operador fora do grupo do
    /// serviço, ou já indicada nesse dia por um operador fora do grupo (as matrículas não se partilham entre operadores).
    /// </summary>
    private async Task<Dictionary<int, List<string>>> AvisosAsync(DateOnly dia, IReadOnlyList<(int Circ, string Matricula)> pares,
        IReadOnlyList<ServicoDia> servicos, CancellationToken ct)
    {
        var resultado = new Dictionary<int, List<string>>();
        if (pares.Count == 0) return resultado;
        var mats = pares.Select(p => p.Matricula).Distinct().ToList();
        // Sem filtros: a validação tem de ver a frota e os planos de todos os operadores (só se mostra "outro operador").
        var operadores = await db.Operadores.IgnoreQueryFilters().AsNoTracking().ToListAsync(ct);
        var frota = await db.Viaturas.AsNoTracking().Where(v => mats.Contains(v.Matricula)).ToListAsync(ct);
        var outrosPlanos = await db.PlanoViaturas.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Data == dia && mats.Contains(p.Matricula))
            .Select(p => new { p.Matricula, p.CirculacaoId, p.Circulacao!.OperadorId }).ToListAsync(ct);
        var porId = servicos.ToDictionary(s => s.CirculacaoId);

        foreach (var (circ, m) in pares.Distinct())
        {
            if (!porId.TryGetValue(circ, out var s)) continue;
            var grupo = OperacaoService.ComGrupo([s.OperadorId], operadores);
            var avisos = new List<string>();
            var registos = frota.Where(v => v.Matricula == m).ToList();
            if (registos.Count == 0) avisos.Add($"{m} não consta da frota registada no TIC");
            else
            {
                var donos = operadores.Where(o => registos.Any(v => FrotaOperadores.Corresponde(v.OperadorNome, o))).Select(o => o.Id).ToHashSet();
                var doGrupo = registos.Where(v => operadores.Any(o => grupo.Contains(o.Id) && FrotaOperadores.Corresponde(v.OperadorNome, o))).ToList();
                if (donos.Count > 0 && !donos.Overlaps(grupo)) avisos.Add($"{m} pertence à frota de outro operador");
                else if (doGrupo.Count > 0 && !doGrupo.Any(v => v.Autorizada)) avisos.Add($"{m} não está autorizada a entrar");
            }
            if (outrosPlanos.Any(p => p.Matricula == m && p.CirculacaoId != circ && !grupo.Contains(p.OperadorId)))
                avisos.Add($"{m} já está indicada nesse dia por outro operador");
            if (avisos.Count > 0)
            {
                if (!resultado.TryGetValue(circ, out var l)) resultado[circ] = l = [];
                l.AddRange(avisos);
            }
        }
        return resultado;
    }

    private static List<string> Separar(string? texto) =>
        (texto ?? "").Split([',', ';', ' ', '\t', '/', '+'], StringSplitOptions.RemoveEmptyEntries)
            .Select(Matriculas.Normalizar).Where(m => m.Length > 0).Distinct().ToList();

    /// <summary>Estado do envio das matrículas de um dia, por operador (o que vê o Admin na simulação).</summary>
    public async Task<IReadOnlyList<EnvioOperador>> EnvioAsync(DateOnly dia, CancellationToken ct = default)
    {
        var servicos = await operacao.ServicosAsync(dia, ct);
        var registos = await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia)
            .Select(p => new { p.CirculacaoId, p.CriadoPor, p.CriadoEm }).ToListAsync(ct);
        // Enviado pelo operador = gravado por um utilizador associado a um operador (não pelo Admin nem pela simulação).
        var deOperadores = (await db.Users.AsNoTracking().Where(u => u.OperadorId != null).Select(u => u.UserName).ToListAsync(ct))
            .Where(n => n is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var porServico = registos.GroupBy(r => r.CirculacaoId).ToDictionary(g => g.Key, g => g.ToList());
        return servicos.GroupBy(s => (s.OperadorId, s.Operador)).Select(g =>
        {
            var regs = g.SelectMany(s => porServico.GetValueOrDefault(s.CirculacaoId) ?? []).ToList();
            return new EnvioOperador(g.Key.OperadorId, g.Key.Operador, g.Count(),
                g.Count(s => porServico.ContainsKey(s.CirculacaoId)),
                g.Count(s => (porServico.GetValueOrDefault(s.CirculacaoId) ?? []).Any(r => r.CriadoPor is not null && deOperadores.Contains(r.CriadoPor))),
                regs.Count == 0 ? null : regs.Max(r => r.CriadoEm),
                g.Count(s => !porServico.ContainsKey(s.CirculacaoId) && Agora > Limite(dia, s)));
        }).OrderBy(e => e.Operador).ToList();
    }
}
