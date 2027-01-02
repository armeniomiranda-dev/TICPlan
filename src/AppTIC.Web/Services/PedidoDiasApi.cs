using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Dias a adicionar ou a retirar de uma circulação. Horario: código (H1, H2, …), só preciso quando há dúvida.</summary>
public record PedidoDiasApi(string? Viagem, string? IdTic, string? Horario, List<DateOnly>? Datas, string? Motivo);

/// <summary>Pedido criado, ou os motivos por que foi recusado (então nada foi gravado).</summary>
public record ResultadoPedidoDias(PedidoAlteracao? Pedido, string? Horario, IReadOnlyList<string> Erros);

/// <summary>
/// Adicionar e retirar dias pela API. Cria um pedido de alteração de dias, igual aos da página Pedidos: o plano em vigor só
/// muda quando o Admin aceita. Deixa um alerta para o Admin, que segue por email.
/// </summary>
public class PedidoDiasApiService(ApplicationDbContext db, PedidoDiasService pedidoDias, IActivityLog log, ICurrentUser utilizador, TimeProvider relogio)
{
    private const int MaxDias = 366;

    public async Task<ResultadoPedidoDias> CriarAsync(PedidoDiasApi p, bool retirar, CancellationToken ct = default)
    {
        static ResultadoPedidoDias Erro(params IEnumerable<string> erros) => new(null, null, erros.ToList());

        var datas = (p.Datas ?? []).Distinct().Order().ToList();
        if (datas.Count == 0) return Erro("Indique pelo menos uma data.");
        if (datas.Count > MaxDias) return Erro($"No máximo {MaxDias} datas por pedido.");
        var amanha = DateOnly.FromDateTime(relogio.GetLocalNow().DateTime).AddDays(1);
        if (datas[0] < amanha || datas[^1].Year > amanha.Year + 1)
            return Erro($"As datas têm de estar entre {amanha:dd/MM/yyyy} e {PlanoOperacao.FimAno(amanha.Year + 1):dd/MM/yyyy}.");
        if (datas[0].Year != datas[^1].Year) return Erro("As datas são de anos (planos) diferentes: envie um pedido por ano.");
        if (p.Motivo?.Length > 1000) return Erro("O motivo tem no máximo 1000 caracteres.");

        var (viagem, idTic) = (p.Viagem?.Trim().ToUpper(), p.IdTic?.Trim().ToUpper());
        if (string.IsNullOrEmpty(viagem) && string.IsNullOrEmpty(idTic)) return Erro("Indique a Viagem ou o IdTic.");
        var query = db.Circulacoes.AsNoTracking();
        if (!string.IsNullOrEmpty(viagem)) query = query.Where(c => c.ViagemId.ToUpper() == viagem);
        if (!string.IsNullOrEmpty(idTic)) query = query.Where(c => c.IdTic != null && c.IdTic.ToUpper() == idTic);
        var ano = datas[0].Year;
        var encontradas = await query.Select(c => new { c.Id, c.OperadorId, c.ViagemId, Ano = (int?)c.PlanoOperacao!.Ano }).ToListAsync(ct);
        if (encontradas.Count == 0) return Erro("A circulação não existe no plano em vigor ou não é deste operador.");
        if (encontradas.Select(c => (c.OperadorId, c.ViagemId)).Distinct().Count() > 1)
            return Erro("Há mais do que uma circulação com este identificador: indique a Viagem e o IdTic.");
        // O mesmo serviço tem uma circulação por plano: a do ano pedido ou, se ainda não houver, a mais recente.
        var id = encontradas.OrderBy(c => c.Ano == ano ? 0 : 1).ThenByDescending(c => c.Ano).ThenByDescending(c => c.Id).First().Id;
        var circulacao = (await pedidoDias.CirculacaoAsync(id, ct))!;

        var atuais = await pedidoDias.DiasAsync(circulacao, null, datas[0], datas[^1], ct);
        var erros = datas.Where(d => atuais.ContainsKey(d) != retirar)
            .Select(d => retirar ? $"{d:yyyy-MM-dd}: a circulação não se realiza neste dia." : $"{d:yyyy-MM-dd}: a circulação já se realiza neste dia (horário {atuais[d].Codigo}).").ToList();
        var pendentes = await db.PedidosAlteracao.Where(x => x.CirculacaoId == id && x.Estado == EstadoPedido.Pendente)
            .SelectMany(x => x.Dias).Where(d => datas.Contains(d.Data)).Select(d => new { d.PedidoId, d.Data }).ToListAsync(ct);
        erros.AddRange(pendentes.OrderBy(d => d.Data).Select(d => $"{d.Data:yyyy-MM-dd}: já está no pedido pendente n.º {d.PedidoId}."));
        if (erros.Count > 0) return Erro(erros);

        var candidatos = circulacao.Horarios.OrderBy(h => h.Id).ToList();
        if (!string.IsNullOrWhiteSpace(p.Horario))
            candidatos = candidatos.Where(h => string.Equals(h.Codigo, p.Horario.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (candidatos.Count == 0) return Erro("O horário indicado não existe nesta circulação.");
        var servem = new List<Horario>();
        foreach (var h in candidatos)
            if (!retirar ? datas.All(h.Vigente)
                : (await pedidoDias.DiasAsync(circulacao, h, datas[0], datas[^1], ct)) is var dias && datas.All(d => dias.TryGetValue(d, out var x) && x.DoHorario))
                servem.Add(h);
        if (servem.Count == 0)
            return Erro(retirar ? "As datas não são todas do mesmo horário (ou do indicado): envie um pedido por horário." : "Há datas fora da vigência do horário.");
        if (servem.Count > 1 && !retirar)
            return Erro("A circulação tem vários horários: indique o Horario. " + string.Join("; ", servem.Select(HorarioRegras.Descrever)));
        var horario = servem[0];

        var acao = retirar ? "Retirar" : "Adicionar";
        var lista = string.Join(", ", datas.Take(10).Select(d => d.ToString("dd/MM/yyyy"))) + (datas.Count > 10 ? $" e mais {datas.Count - 10}" : "");
        var operador = await db.Operadores.Where(o => o.Id == circulacao.OperadorId).Select(o => o.Abreviatura ?? o.Designacao).FirstAsync(ct);
        var pedido = new PedidoAlteracao
        {
            Tipo = TipoPedido.AlteracaoDias, OperadorId = circulacao.OperadorId, CirculacaoId = id, HorarioId = horario.Id,
            Descricao = string.IsNullOrWhiteSpace(p.Motivo) ? $"{acao} {datas.Count} dia(s) (pedido pela API)." : p.Motivo.Trim(),
            DataInicio = datas[0], DataFim = datas[^1], Estado = EstadoPedido.Pendente, PedidoPorId = utilizador.UserId!, CriadoEm = DateTime.UtcNow,
            Dias = datas.Select(d => new PedidoDia { Data = d, Retirar = retirar }).ToList()
        };
        // Pedido e alerta juntos: nunca fica um pedido sem o Admin ser avisado.
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            db.PedidosAlteracao.Add(pedido);
            await db.SaveChangesAsync(ct);
            db.Alertas.Add(new Alerta
            {
                Titulo = $"{acao} dias à circulação {circulacao.ViagemId}"[..Math.Min(200, $"{acao} dias à circulação {circulacao.ViagemId}".Length)],
                Mensagem = $"{operador} pediu pela API para {acao.ToLowerInvariant()} {datas.Count} dia(s) à circulação {circulacao.ViagemId}, horário {HorarioRegras.Descrever(horario)}: {lista}."
                    + $" Pedido n.º {pedido.Id}, à espera de resposta." + (string.IsNullOrWhiteSpace(p.Motivo) ? "" : $" Motivo: {p.Motivo.Trim()}"),
                Caminho = $"Pedidos/Details/{pedido.Id}"
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        await log.LogAsync(CategoriaRegisto.Dados, "Pedido: alteração de dias",
            $"Circulação {circulacao.ViagemId}: pedido #{pedido.Id} pela API ({utilizador.ApiCliente}), {acao.ToLowerInvariant()} {datas.Count} dia(s).");
        return new(pedido, horario.Codigo, []);
    }
}
