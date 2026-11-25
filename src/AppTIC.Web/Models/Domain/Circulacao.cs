using System.ComponentModel.DataAnnotations;
using AppTIC.Web.Models.Terminal;

namespace AppTIC.Web.Models.Domain;

/// <summary>Folha "circulações": uma viagem/circulação que passa no TIC.</summary>
public class Circulacao : OwnedEntity
{
    [Required, Display(Name = "Operador")]
    public int OperadorId { get; set; }
    public Operador? Operador { get; set; }

    [StringLength(50), Display(Name = "Linha comercial/bus")]
    public string? LinhaId { get; set; }

    [StringLength(200), Display(Name = "Designação da linha")]
    public string? DesignacaoLinha { get; set; }

    [Display(Name = "Âmbito")]
    public Ambito? Ambito { get; set; }

    /// <summary>Categoria usada na atribuição de cais (Lisboa/Internacional/Norte/Comum).</summary>
    [Display(Name = "Categoria (atribuição de cais)")]
    public ZonaCais? Categoria { get; set; }

    [StringLength(100), Display(Name = "Nº autorização do serviço")]
    public string? Autorizacao { get; set; }

    [Display(Name = "Validade da autorização")]
    public DateOnly? AutorizacaoValidade { get; set; }

    [Display(Name = "Declaração de capacidade")]
    public bool DeclaracaoCapacidade { get; set; }

    /// <summary>Código Ano.Numero.Versao da declaração (cópia de Declaracao.Codigo; texto livre quando não há declaração).</summary>
    [StringLength(50), Display(Name = "ID DCP")]
    public string? IdDcp { get; set; }

    /// <summary>Declaração de capacidade (DCP) que agrega esta circulação.</summary>
    [Display(Name = "Declaração (DCP)")]
    public int? DeclaracaoId { get; set; }
    public Declaracao? Declaracao { get; set; }

    [Required, StringLength(50), Display(Name = "ID de viagem / código de circulação")]
    public string ViagemId { get; set; } = string.Empty;

    [StringLength(50), Display(Name = "ID TIC")]
    public string? IdTic { get; set; }

    [Display(Name = "Paragem de origem")]
    public int? OrigemId { get; set; }
    public Paragem? Origem { get; set; }

    [Display(Name = "Paragem de destino")]
    public int? DestinoId { get; set; }
    public Paragem? Destino { get; set; }

    /// <summary>Hora de chegada ao TIC em vigor (copiada do período de HorariosTic que se aplica hoje).</summary>
    [Display(Name = "Chegada ao TIC")]
    public TimeOnly? Chegada { get; set; }

    /// <summary>Hora de partida do TIC em vigor (copiada do período de HorariosTic que se aplica hoje).</summary>
    [Display(Name = "Partida do TIC")]
    public TimeOnly? Partida { get; set; }

    /// <summary>Histórico das horas no TIC, por período.</summary>
    public List<CirculacaoHorarioTic> HorariosTic { get; set; } = [];

    [Range(0, 1440), Display(Name = "Tempo embarque/desembarque (min)")]
    public int? TempoEmbarqueMinutos { get; set; }

    [Display(Name = "Comentários")]
    public string? Comentarios { get; set; }

    /// <summary>Feed GTFS de onde foi importada (o trip_id é o ViagemId); dá os horários em gtfs.stop_times.</summary>
    public int? GtfsFeedId { get; set; }
    public GtfsFeed? GtfsFeed { get; set; }

    /// <summary>Importação em bloco (GTFS ou Excel) que criou ou atualizou por último esta circulação.</summary>
    public int? ImportacaoId { get; set; }
    public Importacao? Importacao { get; set; }

    /// <summary>Plano de operação (ano) a que pertence. Null = circulação manual ou anterior aos planos (sempre visível).</summary>
    [Display(Name = "Plano de operação")]
    public int? PlanoOperacaoId { get; set; }
    public PlanoOperacao? PlanoOperacao { get; set; }

    /// <summary>Folha "calendário": dias em que a circulação se realiza.</summary>
    public List<CirculacaoDia> Dias { get; set; } = [];

    /// <summary>Folha "percursos": sequência de paragens.</summary>
    public List<PercursoParagem> Percurso { get; set; } = [];
}

/// <summary>Dia em que a circulação se realiza (realiza-se = 1). A ausência de registo significa "não".</summary>
public class CirculacaoDia
{
    public int CirculacaoId { get; set; }
    public Circulacao? Circulacao { get; set; }
    public DateOnly Data { get; set; }
}

public class PercursoParagem
{
    public int CirculacaoId { get; set; }
    public Circulacao? Circulacao { get; set; }
    public int Sequencia { get; set; }
    public int ParagemId { get; set; }
    public Paragem? Paragem { get; set; }
}

public enum OrigemHorario
{
    [Display(Name = "GTFS")] Gtfs,
    [Display(Name = "Excel")] Excel,
    [Display(Name = "Manual")] Manual
}

/// <summary>
/// Histórico das horas no TIC: período [DataInicio, DataFim] em que a circulação chega/parte a estas horas.
/// Os períodos de uma circulação não se sobrepõem.
/// </summary>
public class CirculacaoHorarioTic
{
    public int Id { get; set; }
    public int CirculacaoId { get; set; }
    public Circulacao? Circulacao { get; set; }

    [Display(Name = "Data de início")]
    public DateOnly DataInicio { get; set; }

    [Display(Name = "Data de fim")]
    public DateOnly DataFim { get; set; }

    [Display(Name = "Chegada ao TIC")]
    public TimeOnly? Chegada { get; set; }

    [Display(Name = "Partida do TIC")]
    public TimeOnly? Partida { get; set; }

    public OrigemHorario Origem { get; set; }
    public DateTime RegistadoEm { get; set; } = DateTime.UtcNow;
}
