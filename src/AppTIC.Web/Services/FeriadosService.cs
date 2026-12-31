using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Feriado conhecido e a sua data em cada ano. O Id é o do FeriadoTipo: não mudar.</summary>
public record FeriadoRegra(int Id, string Descricao, TipoFeriado Tipo, Func<int, DateOnly> Data, string? Municipio = null, string? Dico = null);

/// <summary>Feriados nacionais e dos 17 municípios da Área Metropolitana do Porto, com as datas fixas e móveis.</summary>
public static class FeriadosRegras
{
    private const string Municipal = "Feriado Municipal";

    public static readonly IReadOnlyList<FeriadoRegra> Todas =
    [
        new(1, "Ano Novo", TipoFeriado.Nacional, Fixo(1, 1)),
        new(2, "Carnaval", TipoFeriado.Opcional, a => Pascoa(a).AddDays(-47)),
        new(3, "Sexta-Feira Santa", TipoFeriado.Nacional, a => Pascoa(a).AddDays(-2)),
        new(4, "Páscoa", TipoFeriado.Religioso, Pascoa),
        new(5, "Dia da Liberdade", TipoFeriado.Nacional, Fixo(4, 25)),
        new(6, "Dia do Trabalhador", TipoFeriado.Nacional, Fixo(5, 1)),
        new(7, "Corpo de Deus", TipoFeriado.Nacional, a => Pascoa(a).AddDays(60)),
        new(8, "Dia de Portugal, de Camões e das Comunidades Portuguesas", TipoFeriado.Nacional, Fixo(6, 10)),
        new(9, "Assunção de Nossa Senhora", TipoFeriado.Nacional, Fixo(8, 15)),
        new(10, "Implantação da República", TipoFeriado.Nacional, Fixo(10, 5)),
        new(11, "Dia de Todos os Santos", TipoFeriado.Nacional, Fixo(11, 1)),
        new(12, "Restauração da Independência", TipoFeriado.Nacional, Fixo(12, 1)),
        new(13, "Imaculada Conceição", TipoFeriado.Nacional, Fixo(12, 8)),
        new(14, "Natal", TipoFeriado.Nacional, Fixo(12, 25)),

        // As regras municipais móveis coincidem com o OpenHolidays e o SAPO de 2022 a 2028.
        new(101, Municipal, TipoFeriado.Municipal, Fixo(5, 2), "Arouca", "0104"),
        new(102, Municipal, TipoFeriado.Municipal, Fixo(6, 16), "Espinho", "0107"),
        new(103, Municipal, TipoFeriado.Municipal, a => SegundaDepoisDoDomingo(a, 10, 1), "Gondomar", "1304"),
        new(104, Municipal, TipoFeriado.Municipal, a => SegundaDepoisDoDomingo(a, 7, 2), "Maia", "1306"),
        new(105, Municipal, TipoFeriado.Municipal, a => Pascoa(a).AddDays(51), "Matosinhos", "1308"),
        new(106, Municipal, TipoFeriado.Municipal, a => Nesimo(a, 8, DayOfWeek.Monday, 2), "Oliveira de Azeméis", "0113"),
        new(107, Municipal, TipoFeriado.Municipal, a => SegundaDepoisDoDomingo(a, 7, 3), "Paredes", "1310"),
        new(108, Municipal, TipoFeriado.Municipal, Fixo(6, 24), "Porto", "1312"),
        new(109, Municipal, TipoFeriado.Municipal, Fixo(6, 29), "Póvoa de Varzim", "1313"),
        new(110, Municipal, TipoFeriado.Municipal, Fixo(1, 20), "Santa Maria da Feira", "0109"),
        new(111, Municipal, TipoFeriado.Municipal, Fixo(7, 11), "Santo Tirso", "1314"),
        new(112, Municipal, TipoFeriado.Municipal, Fixo(10, 11), "São João da Madeira", "0116"),
        new(113, Municipal, TipoFeriado.Municipal, Fixo(11, 19), "Trofa", "1318"),
        new(114, Municipal, TipoFeriado.Municipal, Fixo(6, 13), "Vale de Cambra", "0119"),
        new(115, Municipal, TipoFeriado.Municipal, Fixo(6, 24), "Valongo", "1315"),
        new(116, Municipal, TipoFeriado.Municipal, Fixo(6, 24), "Vila do Conde", "1316"),
        new(117, Municipal, TipoFeriado.Municipal, Fixo(6, 24), "Vila Nova de Gaia", "1317")
    ];

    private static Func<int, DateOnly> Fixo(int mes, int dia) => ano => new DateOnly(ano, mes, dia);

    private static DateOnly Nesimo(int ano, int mes, DayOfWeek dia, int n)
    {
        var primeiro = new DateOnly(ano, mes, 1);
        return primeiro.AddDays(((int)dia - (int)primeiro.DayOfWeek + 7) % 7 + 7 * (n - 1));
    }

    private static DateOnly SegundaDepoisDoDomingo(int ano, int mes, int n) => Nesimo(ano, mes, DayOfWeek.Sunday, n).AddDays(1);

    /// <summary>Domingo de Páscoa (calendário gregoriano, algoritmo de Meeus/Jones/Butcher).</summary>
    public static DateOnly Pascoa(int ano)
    {
        int a = ano % 19, b = ano / 100, c = ano % 100, d = b / 4, e = b % 4;
        int f = (b + 8) / 25, g = (b - f + 1) / 3, h = (19 * a + b - d - g + 15) % 30;
        int i = c / 4, k = c % 4, l = (32 + 2 * e + 2 * i - h - k) % 7, m = (a + 11 * h + 22 * l) / 451;
        var x = h + l - 7 * m + 114;
        return new DateOnly(ano, x / 31, x % 31 + 1);
    }
}

public enum FonteMunicipais { Nenhuma, Calculo, OpenHolidays, Sapo }

/// <summary>Feriado proposto na importação de um ano. Estado: Novo, Já existe ou Outra data (o mesmo feriado noutro dia do ano).</summary>
public record FeriadoProposto(int TipoId, DateOnly Data, string Descricao, string Tipo, string? Municipio, string Fonte, string Estado, string? Observacao)
{
    public const string Novo = "Novo", Existe = "Já existe", OutraData = "Outra data";
}

/// <summary>
/// Gestão dos feriados. Os nacionais são calculados; os municipais também, ou vêm do OpenHolidays ou do SAPO, sempre com
/// pré-visualização antes de gravar. Portado do backoffice CIMLT DARP (Períodos > Feriados).
/// </summary>
public class FeriadosService(ApplicationDbContext db, HttpClient http)
{
    public const int AnoMin = 2016, AnoMax = 2100;

    public static void ValidarAno(int ano)
    {
        if (ano is < AnoMin or > AnoMax) throw new InvalidDataException($"Ano inválido: indique um ano entre {AnoMin} e {AnoMax}.");
    }

    public async Task<Feriado> GuardarAsync(int id, int tipoId, DateOnly data, string? descricao, CancellationToken ct = default)
    {
        ValidarAno(data.Year);
        var tipo = await db.FeriadoTipos.FindAsync([tipoId], ct) ?? throw new InvalidDataException("Escolha o feriado (ou o município, nos municipais).");
        if (await db.Feriados.AnyAsync(f => f.Id != id && f.FeriadoTipoId == tipoId && f.Data == data, ct))
            throw new InvalidDataException($"Já existe o feriado {tipo.Nome} a {data:dd/MM/yyyy}.");
        var f = id == 0 ? new Feriado() : await db.Feriados.FindAsync([id], ct) ?? throw new InvalidDataException("O feriado já não existe.");
        if (id == 0) db.Feriados.Add(f);
        (f.Data, f.FeriadoTipoId) = (data, tipoId);
        f.Descricao = string.IsNullOrWhiteSpace(descricao) ? tipo.Descricao : descricao.Trim();
        await db.SaveChangesAsync(ct);
        return f;
    }

    public async Task<List<FeriadoProposto>> PreverAsync(int ano, bool nacionais, FonteMunicipais fonte, CancellationToken ct = default)
    {
        ValidarAno(ano);
        var tipos = await db.FeriadoTipos.AsNoTracking().ToDictionaryAsync(t => t.Id, ct);
        var propostas = new List<(int TipoId, DateOnly Data, string? Descricao, string Fonte)>();
        if (nacionais) propostas.AddRange(Calcular(ano, municipais: false));
        propostas.AddRange(fonte switch
        {
            FonteMunicipais.Calculo => Calcular(ano, municipais: true),
            FonteMunicipais.OpenHolidays => LerOpenHolidays(
                await http.GetStringAsync("https://openholidaysapi.org/Subdivisions?countryIsoCode=PT&languageIsoCode=PT", ct),
                await http.GetStringAsync($"https://openholidaysapi.org/PublicHolidays?countryIsoCode=PT&languageIsoCode=PT&validFrom={ano}-01-01&validTo={ano}-12-31", ct),
                tipos.Values),
            FonteMunicipais.Sapo => LerSapo(await http.GetStringAsync($"http://services.sapo.pt/Holiday/GetLocalHolidays?year={ano}", ct), tipos.Values),
            _ => []
        });

        var gravados = (await db.Feriados.AsNoTracking().Where(f => f.Data >= new DateOnly(ano, 1, 1) && f.Data <= new DateOnly(ano, 12, 31))
            .ToListAsync(ct)).ToLookup(f => f.FeriadoTipoId, f => f.Data);
        return propostas.DistinctBy(p => (p.TipoId, p.Data)).Where(p => tipos.ContainsKey(p.TipoId)).Select(p =>
        {
            var t = tipos[p.TipoId];
            var datas = gravados[p.TipoId].Order().ToList();
            var estado = datas.Contains(p.Data) ? FeriadoProposto.Existe : datas.Count > 0 ? FeriadoProposto.OutraData : FeriadoProposto.Novo;
            return new FeriadoProposto(t.Id, p.Data, string.IsNullOrWhiteSpace(p.Descricao) ? t.Descricao : p.Descricao, t.Tipo.ToString(), t.Municipio, p.Fonte, estado,
                estado == FeriadoProposto.OutraData ? "substitui " + string.Join(", ", datas.Select(d => d.ToString("dd/MM"))) : null);
        }).OrderBy(p => p.Data).ThenBy(p => p.Municipio).ToList();
    }

    /// <summary>
    /// Grava os feriados escolhidos na pré-visualização, um por tipo e ano. Os que já existem nessa data são ignorados; se o
    /// feriado estiver gravado noutra data do ano, a nova substitui-a.
    /// </summary>
    /// <returns>Feriados gravados e datas afetadas, incluindo as substituídas.</returns>
    public async Task<(int Total, List<DateOnly> Datas)> ImportarAsync(IEnumerable<(int TipoId, DateOnly Data, string? Descricao)> itens, CancellationToken ct = default)
    {
        var total = 0;
        var datas = new HashSet<DateOnly>();
        var tipos = await db.FeriadoTipos.ToDictionaryAsync(t => t.Id, ct);
        foreach (var i in itens.DistinctBy(i => (i.TipoId, i.Data.Year)))
        {
            ValidarAno(i.Data.Year);
            if (!tipos.TryGetValue(i.TipoId, out var t)) throw new InvalidDataException("Feriado desconhecido na lista a importar.");
            var gravados = await db.Feriados.Where(f => f.FeriadoTipoId == i.TipoId && f.Data.Year == i.Data.Year).OrderBy(f => f.Data).ToListAsync(ct);
            if (gravados.Any(f => f.Data == i.Data)) continue;

            total++;
            datas.UnionWith(gravados.Select(g => g.Data).Append(i.Data));
            var f = gravados.FirstOrDefault();
            if (f is null) db.Feriados.Add(f = new Feriado { FeriadoTipoId = t.Id });
            db.Feriados.RemoveRange(gravados.Skip(1));
            var descricao = string.IsNullOrWhiteSpace(i.Descricao) ? t.Descricao : i.Descricao.Trim();
            (f.Data, f.Descricao) = (i.Data, descricao.Length > 150 ? descricao[..150] : descricao);
        }
        await db.SaveChangesAsync(ct);
        return (total, datas.Order().ToList());
    }

    private static IEnumerable<(int, DateOnly, string?, string)> Calcular(int ano, bool municipais) =>
        FeriadosRegras.Todas.Where(r => r.Tipo == TipoFeriado.Municipal == municipais).Select(r => (r.Id, r.Data(ano), (string?)r.Descricao, "Cálculo"));

    /// <summary>OpenHolidays (API aberta): feriados por subdivisão; só interessam as que são municípios configurados.</summary>
    public static List<(int TipoId, DateOnly Data, string? Descricao, string Fonte)> LerOpenHolidays(string subdivisoes, string feriados, IEnumerable<FeriadoTipo> tipos)
    {
        var porMunicipio = tipos.Where(t => t.Municipio is not null).ToDictionary(t => Normalizar(t.Municipio), t => t.Id);
        var tipoPorCodigo = new Dictionary<string, int>();
        using var sub = JsonDocument.Parse(subdivisoes);
        Percorrer(sub.RootElement);

        var lista = new List<(int, DateOnly, string?, string)>();
        using var doc = JsonDocument.Parse(feriados);
        foreach (var f in doc.RootElement.EnumerateArray())
        {
            if (!f.TryGetProperty("subdivisions", out var subs)) continue;
            var inicio = DateOnly.Parse(f.GetProperty("startDate").GetString()!, CultureInfo.InvariantCulture);
            var fim = f.TryGetProperty("endDate", out var e) ? DateOnly.Parse(e.GetString()!, CultureInfo.InvariantCulture) : inicio;
            foreach (var s in subs.EnumerateArray())
                if (tipoPorCodigo.TryGetValue(s.GetProperty("code").GetString() ?? "", out var tipo))
                    for (var d = inicio; d <= fim; d = d.AddDays(1)) lista.Add((tipo, d, Texto(f), "OpenHolidays"));
        }
        return lista;

        void Percorrer(JsonElement nos)
        {
            foreach (var n in nos.EnumerateArray())
            {
                if (porMunicipio.TryGetValue(Normalizar(Texto(n)), out var id)) tipoPorCodigo[n.GetProperty("code").GetString()!] = id;
                if (n.TryGetProperty("children", out var filhos)) Percorrer(filhos);
            }
        }
        static string? Texto(JsonElement e) => e.GetProperty("name").EnumerateArray().Select(x => x.GetProperty("text").GetString()).FirstOrDefault();
    }

    /// <summary>API de feriados do SAPO: o município vem identificado pelo DICO.</summary>
    public static List<(int TipoId, DateOnly Data, string? Descricao, string Fonte)> LerSapo(string xml, IEnumerable<FeriadoTipo> tipos)
    {
        XNamespace ns = "http://services.sapo.pt/Metadata/Holiday";
        var porDico = tipos.Where(t => t.Dico is not null).ToDictionary(t => t.Dico!, t => t.Id);
        return XDocument.Parse(xml).Descendants(ns + "Holiday")
            .Where(f => porDico.ContainsKey((string?)f.Element(ns + "Municipality")?.Element(ns + "Id") ?? ""))
            .Select(f => (porDico[(string)f.Element(ns + "Municipality")!.Element(ns + "Id")!],
                DateOnly.FromDateTime(DateTime.Parse((string)f.Element(ns + "Date")!, CultureInfo.InvariantCulture)), (string?)f.Element(ns + "Name"), "SAPO"))
            .ToList();
    }

    /// <summary>Sem acentos e em minúsculas, para comparar nomes de municípios entre fontes.</summary>
    private static string Normalizar(string? texto) => string.Concat((texto ?? "").Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).Trim().ToLowerInvariant();
}
