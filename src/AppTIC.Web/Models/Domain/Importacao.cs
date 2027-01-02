using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

public enum ImportacaoOrigem
{
    [Display(Name = "GTFS")] Gtfs = 0,
    [Display(Name = "Excel")] Excel = 1
}

public enum ImportacaoEstado
{
    /// <summary>Ficheiro carregado, ainda não aplicado às circulações.</summary>
    [Display(Name = "Por aplicar")] Pendente = 0,
    [Display(Name = "Aplicada")] Aplicada = 1
}

/// <summary>
/// Importação em bloco de paragens, circulações e calendário (de um feed GTFS ou da folha Excel de planeamento).
/// O Id identifica o lote: as circulações criadas ou atualizadas ficam com <see cref="Circulacao.ImportacaoId"/>,
/// o que permite eliminar, atualizar ou voltar a importar o lote.
/// </summary>
public class Importacao : OwnedEntity
{
    public ImportacaoOrigem Origem { get; set; }
    public ImportacaoEstado Estado { get; set; }

    [Required, StringLength(200), Display(Name = "Nome")]
    public string Nome { get; set; } = string.Empty;

    /// <summary>Plano de operação a que a importação GTFS foi aplicada (um operador; fixo depois da primeira aplicação).
    /// No Excel fica vazio: cada operador/grupo da folha vai para o seu plano.</summary>
    public int? PlanoOperacaoId { get; set; }
    public PlanoOperacao? PlanoOperacao { get; set; }

    /// <summary>Ano dos planos de operação a que foi aplicada; no Excel, o primeiro ano com dias na folha.</summary>
    public int? AnoPlano { get; set; }

    /// <summary>Anos dos planos, para mostrar: "2026" ou "2026–2027".</summary>
    public string? AnosPlano => AnoPlano is not { } a ? null : DataFim?.Year > a ? $"{a}–{DataFim.Value.Year}" : $"{a}";

    /// <summary>Feed de origem (importações GTFS).</summary>
    public int? GtfsFeedId { get; set; }
    public GtfsFeed? GtfsFeed { get; set; }

    /// <summary>route_id(s) escolhidos na importação GTFS (um por linha), para repetir a importação.</summary>
    public string? Rotas { get; set; }

    // ---- Ficheiro Excel ----

    [StringLength(260), Display(Name = "Ficheiro")]
    public string? NomeFicheiro { get; set; }

    /// <summary>Caminho relativo à pasta de armazenamento (Gtfs:StoragePath).</summary>
    [StringLength(500)]
    public string? CaminhoArmazenamento { get; set; }

    public long TamanhoBytes { get; set; }

    [StringLength(64)]
    public string? Sha256 { get; set; }

    // ---- Resultado da última aplicação ----

    /// <summary>Intervalo de dias de calendário importado.</summary>
    public DateOnly? DataInicio { get; set; }
    public DateOnly? DataFim { get; set; }

    public int NumOperadores { get; set; }
    public int NumParagens { get; set; }
    public int NumCirculacoes { get; set; }
    public int NumDias { get; set; }

    /// <summary>Quantas vezes foi aplicada (1 = importação inicial; mais = reimportações/atualizações).</summary>
    public int Aplicacoes { get; set; }
    public DateTime? AplicadaEm { get; set; }

    public List<Circulacao> Circulacoes { get; set; } = [];
}

/// <summary>
/// Relatório de alterações de uma aplicação de um ficheiro Excel: o ficheiro comparado com os planos que estavam em vigor,
/// tal como eram imediatamente antes de a importação os alterar. Fica guardado para auditoria (não muda depois).
/// </summary>
public class ImportacaoRelatorio
{
    public int Id { get; set; }
    /// <summary>Importação aplicada (null se o lote foi eliminado depois: o relatório mantém-se).</summary>
    public int? ImportacaoId { get; set; }
    public Importacao? Importacao { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    [StringLength(256)] public string? Utilizador { get; set; }

    public ModoPlano Modo { get; set; }
    public PartesPlano Partes { get; set; }

    /// <summary>Ficheiro aplicado (o da importação pode ser atualizado depois).</summary>
    [StringLength(260)] public string? NomeFicheiro { get; set; }
    [StringLength(64)] public string? Sha256 { get; set; }

    /// <summary>Códigos dos planos comparados (os que estavam em vigor) e dos que ficaram em vigor.</summary>
    [StringLength(1000)] public string? PlanosAntes { get; set; }
    [StringLength(1000)] public string? PlanosDepois { get; set; }

    public int Novas { get; set; }
    public int Removidas { get; set; }
    public int Alteradas { get; set; }
    public int Iguais { get; set; }
    public int Conflitos { get; set; }

    /// <summary>RelatorioAlteracoes em JSON comprimido (gzip).</summary>
    public byte[] Conteudo { get; set; } = [];
}
