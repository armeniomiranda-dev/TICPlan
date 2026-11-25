using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AppTIC.Web.Models.Domain;

/// <summary>
/// Configuração do terminal rodoviário (piso 0) usada pela simulação: os cais operacionais e os parâmetros da matriz
/// de tempos. Existe uma única linha (Id = 1); sem ela valem os valores por omissão.
/// </summary>
public class ConfiguracaoTerminal
{
    public const int IdUnico = 1;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = IdUnico;

    /// <summary>Números dos cais operacionais separados por vírgulas (1–8 = C1–C8, 9–38 = P1–P30).</summary>
    [StringLength(200)]
    public string CaisOperacionais { get; set; } = "";

    /// <summary>
    /// Nomes alternativos (alias) dos lugares, em JSON: {"1":"Lisboa 1","9":"Reserva"}. Sem alias, mostra-se o código
    /// da planta (C1–C8, P1–P30).
    /// </summary>
    [StringLength(4000)]
    public string? AliasCais { get; set; }

    [Display(Name = "Velocidade em marcha à frente (km/h)")]
    public double VelocidadeFrenteKmH { get; set; } = 8;

    [Display(Name = "Velocidade em marcha atrás (km/h)")]
    public double VelocidadeMarchaAtrasKmH { get; set; } = 3;

    [Display(Name = "Tempo fixo da manobra de marcha atrás (s)")]
    public double TempoFixoMarchaAtrasSegundos { get; set; } = 10;

    [Display(Name = "Percurso em marcha atrás (m)")]
    public double PercursoMarchaAtrasMetros { get; set; } = 20;

    [Display(Name = "Distância da referência de entrada ao início do canal (m)")]
    public double DistanciaEntradaCanalMetros { get; set; } = 18;

    public DateTime AtualizadoEm { get; set; }

    [StringLength(256)]
    public string? AtualizadoPor { get; set; }
}
