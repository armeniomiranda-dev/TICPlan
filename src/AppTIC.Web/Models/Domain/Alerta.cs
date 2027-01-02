using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

/// <summary>Alerta para os Admin: aparece no sino do menu e segue por email (enviado em segundo plano).</summary>
public class Alerta
{
    public int Id { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    [StringLength(200)]
    public string Titulo { get; set; } = string.Empty;
    public string Mensagem { get; set; } = string.Empty;
    /// <summary>Página da aplicação, relativa à raiz (ex.: "Pedidos/Details/12").</summary>
    [StringLength(200)]
    public string? Caminho { get; set; }

    public DateTime? LidoEm { get; set; }
    [StringLength(256)]
    public string? LidoPor { get; set; }

    public DateTime? EmailEnviadoEm { get; set; }
    public int EmailTentativas { get; set; }
    /// <summary>Não tentar antes desta hora (também reserva o alerta enquanto está a ser enviado).</summary>
    public DateTime? EmailProximaTentativa { get; set; }
    [StringLength(500)]
    public string? EmailErro { get; set; }
}
