using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.Terminal;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>
/// Parâmetros da verificação de encaixe (pedido de nova circulação ou de alteração de horas).
/// Modo: esquema de zonamento da simulação (por omissão, livre). Zona: só conta no esquema por região; quando falta,
/// a da circulação (alteração) ou Comum. Permanencia: quando falta, a permanência por omissão (10 min).
/// </summary>
public record PedidoEncaixeForm(
    TipoPedido Tipo,
    int? CirculacaoId,
    TimeOnly? NovaChegada,
    TimeOnly? NovaPartida,
    DateOnly? DataInicio,
    DateOnly? DataFim,
    IReadOnlyList<DateOnly> Dias,
    ZonaCais? Zona = null,
    int? PermanenciaMinutos = null,
    int JanelaMinutos = 120,
    CriterioEncaixe Criterio = CriterioEncaixe.MaisProximo,
    ModoEncaixe Modo = ModoEncaixe.Livre);

/// <summary>Painel de verificação de encaixe de um pedido pendente (Admin). Zona: a da circulação, na alteração.</summary>
public record EncaixePainel(int PedidoId, ZonaCais? Zona = null);

/// <summary>Resultado da verificação com o que foi usado (para a vista).</summary>
public record EncaixeVista(ResultadoEncaixe Resultado, ModoEncaixe Modo, ZonaCais Zona, int PermanenciaMinutos, int JanelaMinutos, CriterioEncaixe Criterio,
    DateOnly? Primeiro, DateOnly? Ultimo, string? Erro = null);

/// <summary>
/// Carrega da base de dados o planeamento dos dias pedidos (todas as circulações em vigor, de todos os operadores,
/// sem a circulação que se quer alterar) e avalia o encaixe com <see cref="EncaixeHorario"/>.
/// Só para o Admin (identifica nos bloqueios as circulações de todos os operadores).
/// </summary>
public class EncaixeService(ApplicationDbContext db, ICaisService cais, ITerminalConfigProvider terminal, IConfiguration config, TimeProvider relogio)
{
    public const int MaxDias = 400;

    private int PermanenciaPorOmissao => config.GetValue("Terminal:PermanenciaPorOmissaoMinutos", 10);
    private int CapacidadePorta => config.GetValue("Terminal:Encaixe:CapacidadePortaPorMinuto", 3);
    private int Margem => config.GetValue("Terminal:Encaixe:MargemMinutos", 0);
    private DateOnly Hoje => DateOnly.FromDateTime(relogio.GetLocalNow().DateTime);

    /// <summary>Encaixe de um pedido já feito: o calendário pedido (ou, nos antigos, o período e os dias da semana).</summary>
    public Task<EncaixeVista> AvaliarPedidoAsync(PedidoAlteracao p, ModoEncaixe modo, ZonaCais? zona, int? permanencia, int janela,
        CriterioEncaixe criterio, CancellationToken ct = default)
    {
        var semana = p.DiasSemanaLista();
        var dias = p.Dias.Count > 0 ? p.Dias.Select(d => d.Data).ToList()
            : p is { Tipo: TipoPedido.NovaCirculacao, DataInicio: { } i, DataFim: { } f } && f >= i && f.DayNumber - i.DayNumber <= 731
                ? Enumerable.Range(0, f.DayNumber - i.DayNumber + 1).Select(n => i.AddDays(n))
                    .Where(d => semana.Count == 0 || semana.Contains((int)d.DayOfWeek)).ToList()
                : [];
        return AvaliarAsync(new PedidoEncaixeForm(p.Tipo, p.CirculacaoId, p.NovaChegada, p.NovaPartida, p.DataInicio, p.DataFim,
            dias, zona, permanencia, janela, criterio, modo), detalhes: true, ct);
    }

    public async Task<EncaixeVista> AvaliarAsync(PedidoEncaixeForm f, bool detalhes, CancellationToken ct = default)
    {
        var janela = Math.Clamp(f.JanelaMinutos, 0, 360);
        var zona = f.Zona ?? ZonaCais.Comum;
        var permanencia = f.PermanenciaMinutos ?? PermanenciaPorOmissao;
        EncaixeVista Erro(string m) => new(new ResultadoEncaixe(VeredictoEncaixe.SemDados, m, null, [], [], 0, 0),
            f.Modo, zona, permanencia, janela, f.Criterio, null, null, m);

        var chegada = f.NovaChegada;
        var partida = f.NovaPartida;
        List<DateOnly> dias;
        if (f.Tipo == TipoPedido.NovaCirculacao)
            dias = f.Dias.Where(d => d >= Hoje).Distinct().Order().ToList();
        else if (f.Tipo == TipoPedido.Alteracao && f.CirculacaoId is { } id)
        {
            // A circulação tem de ser visível ao utilizador (filtro global); os dias são os do calendário dela no período.
            var c = await db.Circulacoes.AsNoTracking().Where(x => x.Id == id)
                .Select(x => new { x.Categoria, x.TempoEmbarqueMinutos, x.Chegada, x.Partida }).FirstOrDefaultAsync(ct);
            if (c is null) return Erro("A circulação não existe.");
            zona = f.Zona ?? c.Categoria ?? ZonaCais.Comum;
            permanencia = f.PermanenciaMinutos ?? PermanenciaPorOmissao;
            if (chegada is null && partida is null) (chegada, partida) = (c.Chegada, c.Partida);
            var de = f.DataInicio is { } i && i > Hoje ? i : Hoje;
            var ate = f.DataFim;
            dias = await db.CirculacaoDias.AsNoTracking()
                .Where(d => d.CirculacaoId == id && d.Data >= de && (ate == null || d.Data <= ate))
                .OrderBy(d => d.Data).Select(d => d.Data).Take(MaxDias + 1).ToListAsync(ct);
        }
        else return Erro("Só os pedidos de nova circulação e de alteração de horas têm verificação de encaixe.");

        if (chegada is null && partida is null) return Erro("Indique a chegada e/ou a partida no TIC.");
        if (dias.Count == 0) return Erro("Não há dias futuros a avaliar no período pedido.");
        if (dias.Count > MaxDias) return Erro($"No máximo {MaxDias} dias por verificação.");

        var novo = new NovoAutocarroEncaixe(Minutos(chegada), Minutos(partida), Math.Max(1, permanencia), zona, janela,
            Criterio: f.Criterio, MargemMinutos: Margem, CapacidadePorta: CapacidadePorta);
        var diasEncaixe = await OcupacoesAsync(dias, novo, f.Tipo == TipoPedido.Alteracao ? f.CirculacaoId : null, ct);
        var config = terminal.Atual;
        var resultado = EncaixeHorario.Avaliar(diasEncaixe, novo, cais, config, EsquemaEncaixe.Para(f.Modo, config), detalhes);
        return new EncaixeVista(resultado, f.Modo, zona, permanencia, janela, f.Criterio, dias[0], dias[^1]);
    }

    private static int? Minutos(TimeOnly? t) => t is { } h ? h.Hour * 60 + h.Minute : null;

    /// <summary>
    /// Para cada dia, as circulações (de todos os operadores, nos planos em vigor) que ocupam o terminal entre o início
    /// da janela e o fim da janela, incluindo as que vêm do dia anterior ou passam para o seguinte.
    /// </summary>
    private async Task<List<DiaEncaixe>> OcupacoesAsync(List<DateOnly> dias, NovoAutocarroEncaixe novo, int? ignorar, CancellationToken ct)
    {
        var datas = dias.SelectMany(d => new[] { d.AddDays(-1), d, d.AddDays(1) }).Distinct().ToList();
        var linhas = await db.CirculacaoDias.IgnoreQueryFilters().AsNoTracking()
            .Where(d => datas.Contains(d.Data) && d.CirculacaoId != ignorar
                && (d.Circulacao!.PlanoOperacaoId == null || d.Circulacao.PlanoOperacao!.Estado == EstadoPlano.EmVigor))
            .Select(d => new
            {
                d.CirculacaoId,
                d.Data,
                d.Circulacao!.ViagemId,
                Operador = d.Circulacao.Operador!.Abreviatura == null || d.Circulacao.Operador.Abreviatura == ""
                    ? d.Circulacao.Operador.Designacao : d.Circulacao.Operador.Abreviatura,
                d.Circulacao.Chegada,
                d.Circulacao.Partida,
                d.Circulacao.TempoEmbarqueMinutos,
                d.Circulacao.Categoria
            }).ToListAsync(ct);

        var ids = linhas.Select(l => l.CirculacaoId).Distinct().ToList();
        var (min, max) = (datas.Min(), datas.Max());
        var periodos = (await db.CirculacaoHorariosTic.IgnoreQueryFilters().AsNoTracking()
                .Where(h => ids.Contains(h.CirculacaoId) && h.DataInicio <= max && h.DataFim >= min)
                .Select(h => new { h.CirculacaoId, h.DataInicio, h.DataFim, h.Chegada, h.Partida }).ToListAsync(ct))
            .ToLookup(h => h.CirculacaoId);

        // Ocupações em minutos absolutos (desde a meia-noite do primeiro dia).
        var origem = min.ToDateTime(TimeOnly.MinValue);
        var ocupacoes = new List<(int Inicio, int Fim, OcupacaoEncaixe O)>();
        foreach (var l in linhas)
        {
            var p = periodos[l.CirculacaoId].FirstOrDefault(h => h.DataInicio <= l.Data && l.Data <= h.DataFim);
            var (ch, pt) = p is not null ? (p.Chegada, p.Partida) : (l.Chegada, l.Partida);
            if (OcupacaoTerminal.Permanencia(l.Data, ch, pt, l.TempoEmbarqueMinutos ?? PermanenciaPorOmissao) is not { } perm) continue;
            var inicio = (int)Math.Floor((perm.Inicio - origem).TotalMinutes);
            var fim = (int)Math.Ceiling((perm.Fim - origem).TotalMinutes);
            if (fim <= inicio) fim = inicio + 1;
            ocupacoes.Add((inicio, fim, new OcupacaoEncaixe($"{l.CirculacaoId}-{l.Data:yyyyMMdd}", $"{l.Operador} {l.ViagemId}",
                l.Categoria ?? ZonaCais.Comum, 0, 0, perm.Chega, perm.Parte)));
        }
        ocupacoes.Sort((a, b) => a.Inicio.CompareTo(b.Inicio));

        var (de, ate) = EncaixeHorario.Intervalo(novo);
        var antes = Math.Min(0, de - novo.JanelaMinutos - novo.MargemMinutos);
        var depois = Math.Max(1440, ate + novo.JanelaMinutos + novo.MargemMinutos);
        return dias.Select(d =>
        {
            var base0 = (d.DayNumber - min.DayNumber) * 1440;
            var lista = ocupacoes.Where(o => o.Inicio < base0 + depois && o.Fim > base0 + antes)
                .Select(o => o.O with { Inicio = o.Inicio - base0, Fim = o.Fim - base0 }).ToList();
            return new DiaEncaixe(d, lista);
        }).ToList();
    }
}
