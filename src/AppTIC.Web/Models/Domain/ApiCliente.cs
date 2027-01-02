using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

/// <summary>
/// Cliente OAuth 2 (client credentials) de um operador. Age em nome de um utilizador do operador: tem as permissões dele
/// e deixa de funcionar se o utilizador for desativado. O segredo só existe, cifrado, nas tabelas do OpenIddict.
/// </summary>
public class ApiCliente
{
    public int Id { get; set; }
    [StringLength(100)]
    public string ClientId { get; set; } = string.Empty;
    [StringLength(100)]
    public string Nome { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }
    public bool Ativo { get; set; } = true;
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    [StringLength(256)]
    public string? CriadoPor { get; set; }
}
