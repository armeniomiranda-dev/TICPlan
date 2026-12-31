using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Operadores com dados em tempo real (lidos pelos workers em segundo plano).</summary>
[Flags]
public enum FontesTempoReal { Nenhuma = 0, Flixbus = 1, Stcp = 2, Cp = 4, Metro = 8, Todas = Flixbus | Stcp | Cp | Metro }

/// <summary>
/// O que o utilizador pode ver em tempo real: o Admin vê todos os operadores; os outros só o seu operador (ou os do seu
/// grupo). Dos restantes ficam apenas as localizações do terminal, das paragens e das estações, para o mapa.
/// </summary>
public class TempoRealAcesso(
    ApplicationDbContext db, ICurrentUser utilizador,
    FlixbusRealtimeStore flixbus, StcpRealtimeStore stcp, CpRealtimeStore cp, MetroRealtimeStore metro, RastoStore rastos)
{
    private FontesTempoReal? _fontes;

    public async Task<FontesTempoReal> FontesAsync(CancellationToken ct = default)
    {
        if (_fontes is { } f) return f;
        if (utilizador.IsAdmin) return (_fontes = FontesTempoReal.Todas).Value;
        if (utilizador.OperadorId is not { } id) return (_fontes = FontesTempoReal.Nenhuma).Value;
        // Sem filtros: o utilizador de um operador não vê o grupo, mas o nome do grupo também o identifica.
        var nomes = await db.Operadores.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.Id == id || o.GrupoId == id || o.Membros.Any(m => m.Id == id))
            .Select(o => new { o.Designacao, o.Abreviatura }).ToListAsync(ct);
        return (_fontes = nomes.Aggregate(FontesTempoReal.Nenhuma, (t, o) => t | FonteDe(o.Designacao, o.Abreviatura))).Value;
    }

    /// <summary>Fonte de tempo real de um operador registado, pelo nome (nenhuma: só há o horário registado).</summary>
    public static FontesTempoReal FonteDe(string? designacao, string? abreviatura)
    {
        var (d, a) = ((designacao ?? "").Trim(), (abreviatura ?? "").Trim());
        bool E(string nome) => d.Equals(nome, StringComparison.OrdinalIgnoreCase) || a.Equals(nome, StringComparison.OrdinalIgnoreCase);
        bool Contem(string nome) => d.Contains(nome, StringComparison.OrdinalIgnoreCase) || a.Contains(nome, StringComparison.OrdinalIgnoreCase);
        if (Contem("flixbus")) return FontesTempoReal.Flixbus;
        if (E("STCP") || Contem("Transportes Colectivos do Porto") || Contem("Transportes Coletivos do Porto")) return FontesTempoReal.Stcp;
        if (E("CP") || Contem("Comboios de Portugal")) return FontesTempoReal.Cp;
        if (Contem("Metro do Porto")) return FontesTempoReal.Metro;
        return FontesTempoReal.Nenhuma;
    }

    public async Task<FlixbusSnapshot> FlixbusAsync(CancellationToken ct = default) => Limitar(flixbus.Atual, await FontesAsync(ct));
    public async Task<StcpSnapshot> StcpAsync(CancellationToken ct = default) => Limitar(stcp.Atual, await FontesAsync(ct));
    public async Task<CpSnapshot> CpAsync(CancellationToken ct = default) => Limitar(cp.Atual, await FontesAsync(ct));
    public async Task<MetroSnapshot> MetroAsync(CancellationToken ct = default) => Limitar(metro.Atual, await FontesAsync(ct));

    public static FlixbusSnapshot Limitar(FlixbusSnapshot s, FontesTempoReal f) =>
        f.HasFlag(FontesTempoReal.Flixbus) ? s : FlixbusSnapshot.Vazio with { Estacao = s.Estacao };

    public static StcpSnapshot Limitar(StcpSnapshot s, FontesTempoReal f) =>
        f.HasFlag(FontesTempoReal.Stcp) ? s : StcpSnapshot.Vazio with { ParagensTic = s.ParagensTic };

    public static CpSnapshot Limitar(CpSnapshot s, FontesTempoReal f) =>
        f.HasFlag(FontesTempoReal.Cp) ? s : CpSnapshot.Vazio with { Estacao = s.Estacao, Latitude = s.Latitude, Longitude = s.Longitude };

    public static MetroSnapshot Limitar(MetroSnapshot s, FontesTempoReal f) =>
        f.HasFlag(FontesTempoReal.Metro) ? s
            : MetroSnapshot.Vazio with { Paragem = s.Paragem, ParagemNome = s.ParagemNome, Latitude = s.Latitude, Longitude = s.Longitude };

    /// <summary>Rastos dos veículos ("flixbus:…", "stcp:…", "cp:…") que o utilizador pode ver.</summary>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<PontoRasto>>> RastosAsync(CancellationToken ct = default)
    {
        var f = await FontesAsync(ct);
        return rastos.Obter().Where(r => PodeVer(r.Key, f)).ToDictionary(r => r.Key, r => r.Value);
    }

    public static bool PodeVer(string chave, FontesTempoReal f) => chave.Split(':')[0] switch
    {
        "flixbus" => f.HasFlag(FontesTempoReal.Flixbus),
        "stcp" => f.HasFlag(FontesTempoReal.Stcp),
        "cp" => f.HasFlag(FontesTempoReal.Cp),
        "metro" => f.HasFlag(FontesTempoReal.Metro),
        _ => false
    };

    /// <summary>
    /// Operadores do utilizador (o seu ou os do seu grupo) sem tempo real: na página aparecem pelo horário registado.
    /// </summary>
    public async Task<IReadOnlyList<Operador>> SoComHorarioAsync(CancellationToken ct = default)
    {
        if (utilizador.IsAdmin || utilizador.OperadorId is not { } id) return [];
        var meus = await db.Operadores.IgnoreQueryFilters().AsNoTracking().Include(o => o.Grupo)
            .Where(o => o.Id == id || o.GrupoId == id).ToListAsync(ct);
        return meus.Where(o => (FonteDe(o.Designacao, o.Abreviatura) | FonteDe(o.Grupo?.Designacao, o.Grupo?.Abreviatura)) == FontesTempoReal.Nenhuma)
            .ToList();
    }
}
