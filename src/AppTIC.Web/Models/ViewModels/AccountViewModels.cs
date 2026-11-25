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
}

/// <summary>Escolha do plano de operação numa importação: substituir o plano do ano ou importar para o plano selecionado.</summary>
public class DestinoPlanoVm
{
    public AppTIC.Web.Models.Domain.ModoPlano Modo { get; set; }
    public int Ano { get; set; }
    public int? PlanoId { get; set; }
    /// <summary>Planos em vigor (um por ano).</summary>
    public List<AppTIC.Web.Models.Domain.PlanoOperacao> EmVigor { get; set; } = [];
    /// <summary>A importação GTFS já foi aplicada a este plano: fica nele (não há escolha).</summary>
    public AppTIC.Web.Models.Domain.PlanoOperacao? Fixo { get; set; }
    /// <summary>A importação Excel já foi aplicada aos planos deste ano: volta aos planos em vigor desse ano.</summary>
    public int? AnoFixo { get; set; }
    /// <summary>Excel: vários operadores/grupos, cada um no seu plano (não se escolhe um plano).</summary>
    public bool VariosTitulares { get; set; }
    /// <summary>Substituir: planos em vigor que serão substituídos. Importar: planos que recebem as circulações.</summary>
    public List<AppTIC.Web.Models.Domain.PlanoOperacao> Afetados { get; set; } = [];
    /// <summary>Quantos planos novos vão ser criados.</summary>
    public int Novos { get; set; }
    /// <summary>Código do plano novo (um só operador/grupo).</summary>
    public string? NovoCodigo { get; set; }

    public AppTIC.Web.Models.Domain.DestinoPlano Destino => new(Modo, Ano, PlanoId);

    /// <summary>Texto curto do destino (botão de aplicar).</summary>
    public string Resumo => Fixo is not null ? $"plano {Fixo.Codigo}"
        : Modo == AppTIC.Web.Models.Domain.ModoPlano.Substituir
            ? (NovoCodigo is not null ? $"novo plano {NovoCodigo}" : $"{Novos} plano(s) novo(s) de {Ano}")
            : PlanoId is not null ? $"plano {Afetados.FirstOrDefault()?.Codigo}"
            : NovoCodigo is not null && Novos > 0 ? $"novo plano {NovoCodigo}"
            : $"planos em vigor de {Ano}" + (Novos > 0 ? $" + {Novos} novo(s)" : "");

    /// <summary>Mensagem de confirmação quando há planos a substituir (null = sem confirmação).</summary>
    public string? Confirmacao => Modo == AppTIC.Web.Models.Domain.ModoPlano.Substituir && Fixo is null && Afetados.Count > 0
        ? $"Substituir {Afetados.Count} plano(s) em vigor de {Ano} ({string.Join(", ", Afetados.Select(p => p.Codigo))})? As circulações desses planos deixam de estar em vigor."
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
    /// <summary>O ficheiro guardado não pôde ser lido.</summary>
    public string? Erro { get; set; }

    public List<AppTIC.Web.Infrastructure.LookupItem> Feeds { get; set; } = [];
    public int? FeedId { get; set; }
    public AppTIC.Web.Services.ComparacaoGtfs? Comparacao { get; set; }
    public string? ErroComparacao { get; set; }
    /// <summary>Circulações já existentes com o trip_id das viagens correspondidas, por lote de importação.</summary>
    public List<(int? Lote, int Total)> Duplicadas { get; set; } = [];
}
