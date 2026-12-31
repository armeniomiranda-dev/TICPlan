using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Dia marcado de um serviço: o código do horário e se é o horário indicado.</summary>
public record DiaDoServico(string Codigo, bool DoHorario);

/// <summary>
/// Pedidos dos operadores sobre os dias e os horários de uma circulação existente: o que muda em relação ao calendário
/// atual e a sua aplicação quando o Admin aceita. Os operadores nunca gravam diretamente.
/// </summary>
public class PedidoDiasService(ApplicationDbContext db, GeracaoPlanoService geracao, NumeracaoService numeracao)
{
    /// <summary>Circulação com os horários e os percursos, visível ao utilizador.</summary>
    public Task<Circulacao?> CirculacaoAsync(int? id, CancellationToken ct = default) =>
        db.Circulacoes.Include(c => c.PlanoOperacao).Include(c => c.Horarios).ThenInclude(h => h.Percurso).AsSplitQuery()
            .FirstOrDefaultAsync(c => c.Id == id, ct);

    /// <summary>
    /// Dias marcados do serviço no período, em todos os planos. O horário tem um registo por plano (ano): contam como o
    /// mesmo os que têm as mesmas horas, trip_id e percurso.
    /// </summary>
    public async Task<Dictionary<DateOnly, DiaDoServico>> DiasAsync(Circulacao c, Horario? horario, DateOnly inicio, DateOnly fim, CancellationToken ct = default)
    {
        var servico = await geracao.MesmoServico(c).AsNoTracking().Include(x => x.Horarios).ThenInclude(h => h.Percurso).ToListAsync(ct);
        var horarios = servico.SelectMany(x => x.Horarios).ToDictionary(h => h.Id);
        var ids = servico.Select(x => x.Id).ToList();
        var paragens = horario is null ? [] : HorarioRegras.Paragens(horario);
        bool DoHorario(Horario h) => horario is not null && (h.Id == horario.Id || HorarioRegras.Igual(h, horario.Chegada, horario.Partida, horario.TripId, paragens));
        var dias = await db.CirculacaoDias.AsNoTracking().Where(d => ids.Contains(d.CirculacaoId) && d.Data >= inicio && d.Data <= fim)
            .Select(d => new { d.Data, d.HorarioId }).ToListAsync(ct);
        return dias.GroupBy(d => d.Data).ToDictionary(g => g.Key, g =>
        {
            var h = g.Select(d => horarios[d.HorarioId]).OrderBy(x => DoHorario(x) ? 0 : 1).First();
            return new DiaDoServico(h.Codigo, DoHorario(h));
        });
    }

    /// <summary>
    /// O que muda para o horário ficar com os dias escolhidos: os que ainda não são dele passam a ser (mesmo que tenham
    /// outro horário) e os dele que não foram escolhidos são retirados.
    /// </summary>
    public static List<PedidoDia> Diferenca(IReadOnlyDictionary<DateOnly, DiaDoServico> atuais, IReadOnlyCollection<DateOnly> escolhidos)
    {
        var marcar = escolhidos.Distinct().Where(d => !(atuais.TryGetValue(d, out var a) && a.DoHorario)).Select(d => new PedidoDia { Data = d });
        var retirar = atuais.Where(a => a.Value.DoHorario && !escolhidos.Contains(a.Key)).Select(a => new PedidoDia { Data = a.Key, Retirar = true });
        return marcar.Concat(retirar).OrderBy(d => d.Data).ToList();
    }

    /// <summary>Horário da circulação com as horas pedidas e o percurso do horário de base (o trip_id não conta).</summary>
    public static Horario? Existente(Circulacao c, TimeOnly? chegada, TimeOnly? partida, Horario? percursoDe) =>
        c.Horarios.FirstOrDefault(h => HorarioRegras.Igual(h, chegada, partida, null, percursoDe is null ? [] : HorarioRegras.Paragens(percursoDe), qualquerTripId: true));

    /// <summary>Cria o horário pedido, com o percurso do horário de base, e marca os dias (nova versão da declaração).</summary>
    public async Task<string> AplicarNovoHorarioAsync(PedidoAlteracao p, CancellationToken ct = default)
    {
        var c = await CirculacaoAsync(p.CirculacaoId, ct) ?? throw new InvalidDataException("A circulação já não existe.");
        if (p.NovaChegada is null && p.NovaPartida is null) throw new InvalidDataException("O pedido não indica a chegada nem a partida do TIC.");
        var dias = p.DiasAMarcar();
        if (dias.Count == 0) throw new InvalidDataException("O pedido não indica os dias do novo horário.");
        var percursoDe = c.Horarios.FirstOrDefault(h => h.Id == p.HorarioId);
        if (percursoDe is null && c.Horarios.Any(h => h.Percurso.Count > 0))
            throw new InvalidDataException("O horário de onde se copiava o percurso já não existe. Aceite sem aplicar e crie o horário na circulação.");

        var horario = Existente(c, p.NovaChegada, p.NovaPartida, percursoDe);
        if (horario is null)
        {
            var (chegada, partida, calculada) = percursoDe is null ? (p.NovaChegada, p.NovaPartida, HoraCalculada.Nenhuma)
                : HorarioRegras.Ajustar(percursoDe, p.NovaChegada, p.NovaPartida);
            horario = HorarioRegras.Obter(c, chegada, partida, null, percursoDe is null ? [] : HorarioRegras.Paragens(percursoDe), OrigemHorario.Manual, calculada: calculada);
            horario.Designacao = p.HorarioDesignacao;
            await db.SaveChangesAsync(ct);
        }
        await MarcarAsync(c, dias, horario, ct);
        var d = await numeracao.NovaVersaoAsync(c, $"Pedido #{p.Id}: horário {HorarioRegras.Descrever(horario)} em {c.ViagemId}.", ct);
        return $"Horário {HorarioRegras.Descrever(horario)} com {dias.Count} dia(s)" + (d is null ? "." : $"; declaração {d.Codigo}.");
    }

    /// <summary>
    /// Marca e retira os dias pedidos. Só se retiram os dias que ainda são do horário do pedido: os que entretanto
    /// passaram para outro ficam como estão.
    /// </summary>
    public async Task<string> AplicarDiasAsync(PedidoAlteracao p, CancellationToken ct = default)
    {
        var c = await CirculacaoAsync(p.CirculacaoId, ct) ?? throw new InvalidDataException("A circulação já não existe.");
        var horario = c.Horarios.FirstOrDefault(h => h.Id == p.HorarioId)
            ?? throw new InvalidDataException("O horário do pedido já não existe. Aceite sem aplicar e altere os dias na circulação.");
        var (marcar, retirar) = (p.DiasAMarcar(), p.DiasARetirar());
        if (retirar.Count > 0)
        {
            var atuais = await DiasAsync(c, horario, retirar[0], retirar[^1], ct);
            retirar = retirar.Where(d => atuais.TryGetValue(d, out var a) && a.DoHorario).ToList();
            await geracao.DesmarcarDiasAsync(c, retirar, ct);
        }
        if (marcar.Count > 0) await MarcarAsync(c, marcar, horario, ct);
        return $"Horário {HorarioRegras.Descrever(horario)}: {marcar.Count} dia(s) marcado(s) e {retirar.Count} retirado(s).";
    }

    private async Task MarcarAsync(Circulacao c, List<DateOnly> dias, Horario horario, CancellationToken ct)
    {
        // Fora da vigência os dias não se marcam: recusa-se, para não aplicar só parte do pedido.
        if (dias.FirstOrDefault(d => !horario.Vigente(d)) is var fora && fora != default)
            throw new InvalidDataException($"{fora:dd/MM/yyyy} está fora da vigência do horário {horario.Codigo} ({HorarioRegras.DescreverVigencia(horario.VigenciaInicio, horario.VigenciaFim)}).");
        await geracao.MarcarDiasAsync(c, dias, horario, ct);
    }
}
