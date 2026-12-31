using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

public enum TipoFeriado
{
    [Display(Name = "Nacional")] Nacional,
    /// <summary>Não obrigatório (Carnaval).</summary>
    [Display(Name = "Opcional")] Opcional,
    /// <summary>Domingo de Páscoa.</summary>
    [Display(Name = "Religioso")] Religioso,
    [Display(Name = "Municipal")] Municipal
}

/// <summary>
/// Feriado que se repete todos os anos: um por feriado nacional e um por município da Área Metropolitana do Porto.
/// É por ele que os calendários escolhem em que feriados as circulações se realizam. As linhas vêm de FeriadosRegras.
/// </summary>
public class FeriadoTipo
{
    public int Id { get; set; }

    [StringLength(150)]
    public string Descricao { get; set; } = string.Empty;

    public TipoFeriado Tipo { get; set; }

    [StringLength(100)]
    public string? Municipio { get; set; }

    /// <summary>Código do município (distrito + concelho).</summary>
    [StringLength(4)]
    public string? Dico { get; set; }

    public string Nome => Municipio ?? Descricao;
}

/// <summary>Data em que um feriado calha num ano.</summary>
public class Feriado
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }

    [StringLength(150)]
    public string Descricao { get; set; } = string.Empty;

    public int FeriadoTipoId { get; set; }
    public FeriadoTipo? FeriadoTipo { get; set; }
}
