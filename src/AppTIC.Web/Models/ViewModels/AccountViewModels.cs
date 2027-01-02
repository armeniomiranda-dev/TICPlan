using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.ViewModels;

public class LoginViewModel
{
    [Required(ErrorMessage = "Indique o email."), EmailAddress, Display(Name = "Email")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Indique a palavra-passe."), DataType(DataType.Password), Display(Name = "Palavra-passe")]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Manter sessão iniciada")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

/// <summary>Segundo passo do login: código enviado por email.</summary>
public class CodigoViewModel
{
    [Required(ErrorMessage = "Indique o código."), Display(Name = "Código de verificação")]
    public string Codigo { get; set; } = string.Empty;

    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
}

public class AlterarPasswordViewModel
{
    [Required, DataType(DataType.Password), Display(Name = "Palavra-passe atual")]
    public string Atual { get; set; } = string.Empty;

    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password), Display(Name = "Nova palavra-passe")]
    public string Nova { get; set; } = string.Empty;

    [Compare(nameof(Nova), ErrorMessage = "As palavras-passe não coincidem."), DataType(DataType.Password), Display(Name = "Confirmar nova palavra-passe")]
    public string Confirmar { get; set; } = string.Empty;
}

public class UtilizadorViewModel
{
    public string? Id { get; set; }

    [Required, EmailAddress, Display(Name = "Email (login)")]
    public string Email { get; set; } = string.Empty;

    [StringLength(200), Display(Name = "Nome")]
    public string? NomeCompleto { get; set; }

    [StringLength(200), Display(Name = "Entidade")]
    public string? Entidade { get; set; }

    /// <summary>Obrigatório no perfil Utilizador: só vê a informação deste operador (ou, num grupo, dos operadores do grupo).</summary>
    [Display(Name = "Operador ou grupo")]
    public int? OperadorId { get; set; }

    [Required, Display(Name = "Perfil")]
    public string Perfil { get; set; } = Services.Roles.Utilizador;

    [Display(Name = "Ativo")]
    public bool Ativo { get; set; } = true;

    [StringLength(100, MinimumLength = 8), DataType(DataType.Password), Display(Name = "Palavra-passe")]
    public string? Password { get; set; }
}

public class GtfsUploadViewModel
{
    [Required(ErrorMessage = "Indique um nome para o feed."), StringLength(200), Display(Name = "Nome")]
    public string Nome { get; set; } = string.Empty;

    [Display(Name = "Descrição")]
    public string? Descricao { get; set; }

    [Required(ErrorMessage = "Escolha o operador do feed."), Display(Name = "Operador")]
    public int? OperadorId { get; set; }

    [Required(ErrorMessage = "Escolha o ficheiro .zip."), Display(Name = "Ficheiro GTFS (.zip)")]
    public IFormFile? Ficheiro { get; set; }
}

public class ExcelUploadViewModel
{
    /// <summary>Lote a atualizar com um ficheiro novo; null = lote novo.</summary>
    public int? Id { get; set; }

    [Required(ErrorMessage = "Indique um nome para a importação."), StringLength(200), Display(Name = "Nome")]
    public string Nome { get; set; } = string.Empty;

    [Required(ErrorMessage = "Escolha o ficheiro .xlsx."), Display(Name = "Ficheiro Excel (.xlsx)")]
    public IFormFile? Ficheiro { get; set; }

    /// <summary>Partes do ficheiro a importar (pode mudar-se na revisão, antes de aplicar).</summary>
    public AppTIC.Web.Models.Domain.PartesPlano[] Partes { get; set; } = [];
}

/// <summary>
/// Planos de operação onde uma importação vai cair: os dos anos com dias no calendário importado (criados se não
/// existirem). Só se escolhe se os planos em vigor são completados ou substituídos.
/// </summary>
public class DestinoPlanoVm
{
    public AppTIC.Web.Models.Domain.ModoPlano Modo { get; set; }
    /// <summary>Anos com dias a importar.</summary>
    public List<int> Anos { get; set; } = [];
    /// <summary>A importação GTFS já foi aplicada a este plano: fica nele (não há escolha).</summary>
    public AppTIC.Web.Models.Domain.PlanoOperacao? Fixo { get; set; }
    /// <summary>A importação Excel já foi aplicada: volta aos planos em vigor, sem os substituir.</summary>
    public bool JaAplicada { get; set; }
    /// <summary>Excel sem importar circulações: só corrige as que já estão nos planos em vigor.</summary>
    public bool SoAtualiza { get; set; }
    /// <summary>Excel: vários operadores/grupos, cada um no seu plano (não se escolhe um plano).</summary>
    public bool VariosTitulares { get; set; }
    /// <summary>Substituir: planos em vigor que serão substituídos. Importar: planos que recebem as circulações.</summary>
    public List<AppTIC.Web.Models.Domain.PlanoOperacao> Afetados { get; set; } = [];
    /// <summary>Códigos dos planos que vão ser criados.</summary>
    public List<string> CodigosNovos { get; set; } = [];

    public string AnosTexto => string.Join(" e ", Anos);

    /// <summary>Texto curto do destino (botão de aplicar).</summary>
    public string Resumo => Fixo is not null ? $"plano {Fixo.Codigo}"
        : $"planos de {AnosTexto}" + (CodigosNovos.Count > 0 ? $", {CodigosNovos.Count} novo(s)" : "");

    /// <summary>Mensagem de confirmação quando há planos a substituir (null = sem confirmação).</summary>
    public string? Confirmacao => Modo == AppTIC.Web.Models.Domain.ModoPlano.Substituir && Fixo is null && Afetados.Count > 0
        ? $"Substituir {Afetados.Count} plano(s) em vigor de {AnosTexto} ({string.Join(", ", Afetados.Select(p => p.Codigo))})? As circulações desses planos deixam de estar em vigor."
        : null;
}

/// <summary>Página de detalhe de um lote de importação.</summary>
public class ImportacaoDetalhe
{
    public required AppTIC.Web.Models.Domain.Importacao Importacao { get; init; }
    /// <summary>Circulações que pertencem atualmente ao lote.</summary>
    public int NumCirculacoes { get; init; }
    public List<RegistoRow> Registos { get; init; } = [];

    // ---- Excel ----
    public AppTIC.Web.Services.ExcelImportPreview? Preview { get; set; }
    public DestinoPlanoVm? Destino { get; set; }
    /// <summary>Partes do ficheiro a importar.</summary>
    public AppTIC.Web.Models.Domain.PartesPlano Partes { get; set; } = AppTIC.Web.Models.Domain.PartesPlano.Todas;
    /// <summary>Relatório de alterações: o ficheiro comparado com os planos em vigor (antes de aplicar).</summary>
    public AppTIC.Web.Services.RelatorioAlteracoes? Alteracoes { get; set; }
    /// <summary>Relatórios guardados nas aplicações anteriores deste lote.</summary>
    public List<RelatorioResumo> Relatorios { get; init; } = [];
    /// <summary>Operadores da folha (NIF e nome) que não existem na aplicação.</summary>
    public List<(string Nif, string Nome)> OperadoresDesconhecidos { get; set; } = [];
    public bool CriarOperadores { get; init; }
    /// <summary>O ficheiro guardado não pôde ser lido.</summary>
    public string? Erro { get; set; }

    public List<AppTIC.Web.Infrastructure.LookupItem> Feeds { get; set; } = [];
    public int? FeedId { get; set; }
    public AppTIC.Web.Services.ComparacaoGtfs? Comparacao { get; set; }
    public string? ErroComparacao { get; set; }
    /// <summary>Circulações já existentes com o trip_id das viagens correspondidas, por lote de importação.</summary>
    public List<(int? Lote, int Total)> Duplicadas { get; set; } = [];
}

/// <summary>Relatório de alterações guardado, sem o conteúdo.</summary>
public record RelatorioResumo(int Id, DateTime CriadoEm, string? Utilizador, AppTIC.Web.Models.Domain.ModoPlano Modo, string? PlanosAntes, string? PlanosDepois,
    int Novas, int Removidas, int Alteradas, int Iguais, int Conflitos);

/// <summary>Página de um relatório de alterações guardado.</summary>
public record RelatorioGuardado(AppTIC.Web.Models.Domain.ImportacaoRelatorio Registo, AppTIC.Web.Services.RelatorioAlteracoes Dados);
