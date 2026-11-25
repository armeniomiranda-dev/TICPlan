using AppTIC.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Viagem que termina (só chegada) ou começa (só partida) no TIC num dia concreto.</summary>
public record ExtremoViagem(int CirculacaoId, string ViagemId, int OperadorId, DateTime Hora, int? TempoEmbarqueMinutos);

/// <summary>
/// Rotação no TIC: o autocarro chega a terminar uma circulação e parte a iniciar outra do mesmo operador
/// sem sair do terminal. Intervalo = minutos entre a chegada e a partida.
/// </summary>
public record RotacaoTic(ExtremoViagem Chegada, ExtremoViagem Partida)
{
    public int IntervaloMinutos => (int)(Partida.Hora - Chegada.Hora).TotalMinutes;
}

/// <summary>Padrão de rotação (mesmo par chegada → partida) agregado pelos dias do período.</summary>
public record RotacaoPadrao(
    int OperadorId, string Operador,
    int ChegadaId, string ChegadaViagem, string? ChegadaLinha, string? ChegadaOrigem, string HoraChegada,
    int PartidaId, string PartidaViagem, string? PartidaLinha, string? PartidaDestino, string HoraPartida,
    int IntervaloMinutos, int MinutosNaoPrevistos, int Dias, DateTime PrimeiroDia, DateTime UltimoDia);

/// <summary>Resumo por operador das Desdobramentos no TIC.</summary>
public record RotacaoOperador(string Operador, int Rotacoes, int Padroes, double IntervaloMedio, int IntervaloMaximo,
    int MinutosNaoPrevistos);

public record AnaliseRotacoes(DateOnly De, DateOnly Ate, int JanelaMinutos,
    List<RotacaoPadrao> Padroes, List<RotacaoOperador> Operadores, int TotalRotacoes);

/// <summary>
/// Deteta circulações do mesmo operador que começam no TIC pouco depois de outra terminar lá: o autocarro
/// fica no terminal entre as duas. O planeamento só conta o tempo de desembarque/embarque de cada uma
/// (Terminal:PermanenciaPorOmissaoMinutos), por isso a permanência real fica subestimada.
/// </summary>
public class RotacoesTerminal(ApplicationDbContext db, IConfiguration config)
{
    private int PermanenciaPorOmissao => config.GetValue("Terminal:PermanenciaPorOmissaoMinutos", 10);

    public async Task<AnaliseRotacoes> AnalisarAsync(DateOnly de, DateOnly ate, int janelaMinutos,
        int? operadorId = null, CancellationToken ct = default)
    {
        // Um dia antes para as Desdobramentos que atravessam a meia-noite (chega às 23:50, parte às 00:20).
        var q = db.CirculacaoDias.Where(d => d.Data >= de.AddDays(-1) && d.Data <= ate);
        if (operadorId is not null) q = q.Where(d => d.Circulacao!.OperadorId == operadorId);
        var dias = await q.Select(d => new
        {
            d.Data, d.CirculacaoId, d.Circulacao!.ViagemId, d.Circulacao.OperadorId, d.Circulacao.TempoEmbarqueMinutos,
            Periodo = d.Circulacao.HorariosTic.Where(h => h.DataInicio <= d.Data && d.Data <= h.DataFim)
                .Select(h => new { h.Chegada, h.Partida }).FirstOrDefault(),
            d.Circulacao.Chegada, d.Circulacao.Partida
        }).ToListAsync(ct);

        var chegadas = new List<ExtremoViagem>();
        var partidas = new List<ExtremoViagem>();
        foreach (var d in dias)
        {
            var (chegada, partida) = d.Periodo is { } p ? (p.Chegada, p.Partida) : (d.Chegada, d.Partida);
            // Só interessam as que terminam no TIC (só chegada) ou começam no TIC (só partida).
            if (chegada is { } c && partida is null)
                chegadas.Add(new ExtremoViagem(d.CirculacaoId, d.ViagemId, d.OperadorId, d.Data.ToDateTime(c), d.TempoEmbarqueMinutos));
            else if (partida is { } pt && chegada is null)
                partidas.Add(new ExtremoViagem(d.CirculacaoId, d.ViagemId, d.OperadorId, d.Data.ToDateTime(pt), d.TempoEmbarqueMinutos));
        }

        var inicio = de.ToDateTime(TimeOnly.MinValue);
        var rotacoes = Emparelhar(chegadas, partidas, janelaMinutos)
            .Where(r => r.Partida.Hora >= inicio) // a partida tem de cair no período
            .ToList();

        var ids = rotacoes.SelectMany(r => new[] { r.Chegada.CirculacaoId, r.Partida.CirculacaoId }).Distinct().ToList();
        var info = await db.Circulacoes.Where(c => ids.Contains(c.Id)).Select(c => new
        {
            c.Id, c.LinhaId, c.DesignacaoLinha, Origem = c.Origem!.Nome, Destino = c.Destino!.Nome,
            Operador = c.Operador!.Abreviatura ?? c.Operador.Designacao
        }).ToDictionaryAsync(c => c.Id, ct);

        string? Linha(int id) => info.TryGetValue(id, out var i) ? i.LinhaId ?? i.DesignacaoLinha : null;
        var padroes = rotacoes
            .GroupBy(r => (r.Chegada.CirculacaoId, r.Partida.CirculacaoId, r.IntervaloMinutos,
                HC: TimeOnly.FromDateTime(r.Chegada.Hora), HP: TimeOnly.FromDateTime(r.Partida.Hora)))
            .Select(g =>
            {
                var r = g.First();
                var naoPrevistos = MinutosNaoPrevistos(r, PermanenciaPorOmissao);
                return new RotacaoPadrao(r.Chegada.OperadorId, info.GetValueOrDefault(r.Chegada.CirculacaoId)?.Operador ?? "",
                    r.Chegada.CirculacaoId, r.Chegada.ViagemId, Linha(r.Chegada.CirculacaoId), info.GetValueOrDefault(r.Chegada.CirculacaoId)?.Origem,
                    g.Key.HC.ToString("HH:mm"),
                    r.Partida.CirculacaoId, r.Partida.ViagemId, Linha(r.Partida.CirculacaoId), info.GetValueOrDefault(r.Partida.CirculacaoId)?.Destino,
                    g.Key.HP.ToString("HH:mm"),
                    g.Key.IntervaloMinutos, naoPrevistos, g.Count(),
                    g.Min(x => x.Partida.Hora.Date), g.Max(x => x.Partida.Hora.Date));
            })
            .OrderByDescending(p => p.IntervaloMinutos).ThenByDescending(p => p.Dias).ToList();

        var operadores = rotacoes.GroupBy(r => r.Chegada.OperadorId)
            .Select(g => new RotacaoOperador(
                info.GetValueOrDefault(g.First().Chegada.CirculacaoId)?.Operador ?? "",
                g.Count(), padroes.Count(p => p.OperadorId == g.Key),
                Math.Round(g.Average(r => r.IntervaloMinutos), 1), g.Max(r => r.IntervaloMinutos),
                g.Sum(r => MinutosNaoPrevistos(r, PermanenciaPorOmissao))))
            .OrderByDescending(o => o.Rotacoes).ToList();

        return new AnaliseRotacoes(de, ate, janelaMinutos, padroes, operadores, rotacoes.Count);
    }

    /// <summary>
    /// Emparelha, por operador, cada partida com a chegada ainda livre mais recente antes dela (até janelaMinutos):
    /// é o autocarro que ficou no terminal à espera. Cada chegada e cada partida entram em, no máximo, uma rotação.
    /// </summary>
    public static List<RotacaoTic> Emparelhar(IEnumerable<ExtremoViagem> chegadas, IEnumerable<ExtremoViagem> partidas, int janelaMinutos)
    {
        var resultado = new List<RotacaoTic>();
        var chegadasPorOperador = chegadas.GroupBy(c => c.OperadorId).ToDictionary(g => g.Key, g => g.OrderBy(c => c.Hora).ToList());
        foreach (var grupo in partidas.GroupBy(p => p.OperadorId))
        {
            if (!chegadasPorOperador.TryGetValue(grupo.Key, out var livres)) continue;
            foreach (var partida in grupo.OrderBy(p => p.Hora))
            {
                var limite = partida.Hora.AddMinutes(-janelaMinutos);
                var i = livres.FindLastIndex(c => c.Hora <= partida.Hora && c.Hora >= limite && c.CirculacaoId != partida.CirculacaoId);
                if (i < 0) continue;
                resultado.Add(new RotacaoTic(livres[i], partida));
                livres.RemoveAt(i);
            }
        }
        return resultado;
    }

    /// <summary>Minutos no TIC que o planeamento não conta: intervalo menos o desembarque da chegada e o embarque da partida.</summary>
    public static int MinutosNaoPrevistos(RotacaoTic r, int permanenciaPorOmissao) =>
        Math.Max(0, r.IntervaloMinutos - (r.Chegada.TempoEmbarqueMinutos ?? permanenciaPorOmissao)
                                       - (r.Partida.TempoEmbarqueMinutos ?? permanenciaPorOmissao));}
