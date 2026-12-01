using System.Globalization;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Um serviço do dia com as matrículas indicadas pelo operador e os avisos de validação.</summary>
public record LinhaD1(ServicoDia Servico, IReadOnlyList<string> Matriculas, IReadOnlyList<string> Avisos, string? AlteradoPor, DateTime? AlteradoEm);

/// <summary>Vista do dia: prazo, se ainda se pode alterar, as linhas e a frota autorizada (sugestões) por operador.</summary>
public record VistaD1(DateOnly Dia, DateTime Prazo, bool Editavel, string? Bloqueio, IReadOnlyList<LinhaD1> Linhas,
    IReadOnlyList<(int Id, string Nome)> Operadores, IReadOnlyDictionary<int, List<string>> Frota);

/// <summary>Resultado de uma gravação/importação: o que mudou, avisos e linhas ignoradas.</summary>
public record ResultadoD1(int Servicos, int Matriculas, IReadOnlyList<string> Avisos, IReadOnlyList<string> Ignoradas);

/// <summary>Estado do envio das matrículas de um dia por operador (para a simulação do Admin).</summary>
public record EnvioOperador(int OperadorId, string Operador, int Servicos, int ComMatricula, int PeloOperador, DateTime? Ultima);

/// <summary>
/// Matrículas do dia seguinte (D-1): cada operador indica, até ao prazo da véspera, a viatura (ou viaturas, num
/// desdobramento) que vai fazer cada serviço no TIC. Os dados ficam no plano de viaturas do dia (<see cref="PlanoViatura"/>),
/// o mesmo que a simulação de operação usa. Os filtros da base de dados limitam o utilizador ao seu operador (ou grupo).
/// As matrículas não são partilhadas entre operadores, só dentro do grupo: as que pertencem à frota de outro operador
/// ou que já estão indicadas por outro operador nesse dia geram aviso (não bloqueiam).
/// </summary>
public class MatriculasD1Service(ApplicationDbContext db, OperacaoService operacao, IConfiguration config, ICurrentUser utilizador)
{
    /// <summary>Hora limite da véspera (Operacao:PrazoMatriculasD1, por omissão 18:00).</summary>
    public DateTime Prazo(DateOnly dia)
    {
        var hora = TimeOnly.TryParse(config["Operacao:PrazoMatriculasD1"], CultureInfo.InvariantCulture, out var h) ? h : new TimeOnly(18, 0);
        return dia.AddDays(-1).ToDateTime(hora);
    }

    /// <summary>O Admin altera sempre; o operador só até ao prazo da véspera.</summary>
    public (bool Editavel, string? Bloqueio) PodeAlterar(DateOnly dia)
    {
        if (utilizador.IsAdmin) return (true, null);
        if (utilizador.OperadorId is null) return (false, "O seu utilizador não está associado a um operador. Peça ao Admin.");
        var prazo = Prazo(dia);
        return DateTime.Now <= prazo ? (true, null)
            : (false, $"O prazo para indicar as matrículas de {dia:dd/MM/yyyy} terminou a {prazo:dd/MM/yyyy} às {prazo:HH:mm}. Contacte o TIC para alterações.");
    }

    public async Task<VistaD1> VistaAsync(DateOnly dia, int? operadorId, CancellationToken ct = default)
    {
        var servicos = (await operacao.ServicosAsync(dia, ct)).Where(s => operadorId is null || s.OperadorId == operadorId).ToList();
        var ids = servicos.Select(s => s.CirculacaoId).ToHashSet();
        var registos = await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia && ids.Contains(p.CirculacaoId))
            .OrderBy(p => p.Id).ToListAsync(ct);
        var porServico = registos.GroupBy(p => p.CirculacaoId).ToDictionary(g => g.Key, g => g.ToList());
        var avisos = await AvisosAsync(dia, registos.Select(r => (r.CirculacaoId, r.Matricula)).ToList(), servicos, ct);

        var linhas = servicos.Select(s =>
        {
            var r = porServico.GetValueOrDefault(s.CirculacaoId) ?? [];
            var ultimo = r.MaxBy(x => x.CriadoEm);
            return new LinhaD1(s, r.Select(x => x.Matricula).ToList(), avisos.GetValueOrDefault(s.CirculacaoId) ?? [], ultimo?.CriadoPor, ultimo?.CriadoEm);
        }).ToList();

        var operadores = (await operacao.ServicosAsync(dia, ct)).Select(s => (s.OperadorId, s.Operador)).Distinct().OrderBy(o => o.Operador).ToList();
        var frota = await operacao.FrotaPorOperadorAsync(true, ct);
        var (editavel, bloqueio) = PodeAlterar(dia);
        return new VistaD1(dia, Prazo(dia), editavel, bloqueio, linhas, operadores, frota);
    }

    /// <summary>
    /// Grava as matrículas indicadas por serviço (texto "AA00BB, 11CC22"): substitui a lista de cada serviço enviado.
    /// Só toca nos serviços que o utilizador vê nesse dia.
    /// </summary>
    public async Task<ResultadoD1> GuardarAsync(DateOnly dia, IReadOnlyDictionary<int, string?> porServico, CancellationToken ct = default)
    {
        var (editavel, bloqueio) = PodeAlterar(dia);
        if (!editavel) return new ResultadoD1(0, 0, [], [bloqueio!]);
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
        var (editavel, bloqueio) = PodeAlterar(dia);
        if (!editavel) return new ResultadoD1(0, 0, [], [bloqueio!]);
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
        var (editavel, bloqueio) = PodeAlterar(dia);
        if (!editavel) return new ResultadoD1(0, 0, [], [bloqueio!]);
        var servicos = (await operacao.ServicosAsync(dia, ct)).ToDictionary(s => s.CirculacaoId);
        var ids = servicos.Keys.ToHashSet();
        var jaTem = (await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == dia && ids.Contains(p.CirculacaoId))
            .Select(p => p.CirculacaoId).Distinct().ToListAsync(ct)).ToHashSet();
        var anteriores = await db.PlanoViaturas.AsNoTracking().Where(p => p.Data == origem && ids.Contains(p.CirculacaoId))
            .OrderBy(p => p.Id).ToListAsync(ct);
        var pedido = anteriores.Where(p => !jaTem.Contains(p.CirculacaoId)).GroupBy(p => p.CirculacaoId)
            .ToDictionary(g => g.Key, g => g.Select(p => p.Matricula).Distinct().ToList());
        return await AplicarAsync(dia, pedido, substituir: false, servicos, [], ct);
    }

    private async Task<ResultadoD1> AplicarAsync(DateOnly dia, Dictionary<int, List<string>> pedido, bool substituir,
        Dictionary<int, ServicoDia> servicos, List<string> ignoradas, CancellationToken ct)
    {
        var ids = pedido.Keys.ToHashSet();
        var atuais = await db.PlanoViaturas.Where(p => p.Data == dia && ids.Contains(p.CirculacaoId)).ToListAsync(ct);
        int alterados = 0, novas = 0;
        foreach (var (circ, mats) in pedido)
        {
            var existentes = atuais.Where(p => p.CirculacaoId == circ).ToList();
            var invalidas = mats.Where(m => m.Length is < 4 or > 15).ToList();
            foreach (var m in invalidas) ignoradas.Add($"{servicos[circ].ViagemId}: matrícula \"{m}\" inválida.");
            var validas = mats.Except(invalidas).Distinct().ToList();
            var remover = substituir ? existentes.Where(p => !validas.Contains(p.Matricula)).ToList() : [];
            var acrescentar = validas.Where(m => existentes.All(p => p.Matricula != m)).ToList();
            if (remover.Count == 0 && acrescentar.Count == 0) continue;
            db.PlanoViaturas.RemoveRange(remover);
            foreach (var m in acrescentar)
                db.PlanoViaturas.Add(new PlanoViatura { Data = dia, CirculacaoId = circ, Matricula = m, CriadoPor = utilizador.UserName, CriadoEm = DateTime.UtcNow });
            alterados++;
            novas += acrescentar.Count;
        }
        await db.SaveChangesAsync(ct);

        var gravadas = pedido.SelectMany(p => p.Value.Where(m => m.Length is >= 4 and <= 15).Select(m => (p.Key, m))).ToList();
        var avisos = (await AvisosAsync(dia, gravadas, [.. servicos.Values], ct))
            .SelectMany(a => a.Value.Select(t => $"{servicos[a.Key].ViagemId}: {t}")).ToList();
        return new ResultadoD1(alterados, novas, avisos, ignoradas);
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
                regs.Count == 0 ? null : regs.Max(r => r.CriadoEm));
        }).OrderBy(e => e.Operador).ToList();
    }
}
