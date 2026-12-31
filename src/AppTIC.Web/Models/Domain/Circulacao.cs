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

    /// <summary>Hora de chegada ao TIC em vigor (copiada do horário do próximo dia em que se realiza).</summary>
    [Display(Name = "Chegada ao TIC")]
    public TimeOnly? Chegada { get; set; }

    /// <summary>Hora de partida do TIC em vigor (copiada do horário do próximo dia em que se realiza).</summary>
    [Display(Name = "Partida do TIC")]
    public TimeOnly? Partida { get; set; }

    /// <summary>Horários da circulação: horas no TIC e percurso. Cada dia em que se realiza indica o seu horário.</summary>
    public List<Horario> Horarios { get; set; } = [];

    /// <summary>trip_id dos horários da circulação (cópia, para pesquisar por trip_id).</summary>
    [Display(Name = "trip_id")]
    public List<string> TripIds { get; set; } = [];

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
}

/// <summary>
/// Dia em que a circulação se realiza e com que horário. A ausência de registo significa "não". Só há um horário por
/// circulação e dia.
/// </summary>
public class CirculacaoDia
{
    public int CirculacaoId { get; set; }
    public Circulacao? Circulacao { get; set; }
    public DateOnly Data { get; set; }
    public int HorarioId { get; set; }
    public Horario? Horario { get; set; }
}

public enum OrigemHorario
{
    [Display(Name = "GTFS")] Gtfs,
    [Display(Name = "Excel")] Excel,
    [Display(Name = "Manual")] Manual
}

/// <summary>Hora no TIC que não é real: foi preenchida na importação com o tempo de embarque/desembarque.</summary>
public enum HoraCalculada
{
    /// <summary>As horas indicadas são reais (sem chegada, a linha inicia no TIC; sem partida, termina).</summary>
    Nenhuma = 0,
    /// <summary>A linha inicia no TIC: só a partida é real.</summary>
    Chegada = 1,
    /// <summary>A linha termina no TIC: só a chegada é real.</summary>
    Partida = 2
}

/// <summary>
/// Horário de uma circulação: horas no TIC e percurso (folha "percursos"). Uma circulação pode ter vários (ex.: dias
/// úteis e sábados); os calendários ligam-se aos horários.
/// </summary>
public class Horario
{
    public int Id { get; set; }
    public int CirculacaoId { get; set; }
    public Circulacao? Circulacao { get; set; }

    /// <summary>H1, H2, … único na circulação.</summary>
    [StringLength(10), Display(Name = "Código")]
    public string Codigo { get; set; } = string.Empty;

    [StringLength(100), Display(Name = "Designação")]
    public string? Designacao { get; set; }

    [Display(Name = "Chegada ao TIC")]
    public TimeOnly? Chegada { get; set; }

    [Display(Name = "Partida do TIC")]
    public TimeOnly? Partida { get; set; }

    /// <summary>Qual das horas foi calculada: diz se a linha inicia ou termina no TIC, mesmo com as duas horas preenchidas.</summary>
    public HoraCalculada Calculada { get; set; }

    /// <summary>trip_id da viagem com este horário (GTFS / tempo real). Por agora só é guardado.</summary>
    [StringLength(100), Display(Name = "trip_id")]
    public string? TripId { get; set; }

    /// <summary>Vigência: o horário só se realiza entre estas datas (null = sem limite), mesmo que o calendário seja mais longo.</summary>
    [Display(Name = "Início de vigência")]
    public DateOnly? VigenciaInicio { get; set; }

    [Display(Name = "Fim de vigência")]
    public DateOnly? VigenciaFim { get; set; }

    public bool Vigente(DateOnly d) => (VigenciaInicio is null || d >= VigenciaInicio) && (VigenciaFim is null || d <= VigenciaFim);

    public OrigemHorario Origem { get; set; }
    public DateTime RegistadoEm { get; set; } = DateTime.UtcNow;

    /// <summary>Sequência de paragens deste horário.</summary>
    public List<PercursoParagem> Percurso { get; set; } = [];
    public List<CirculacaoDia> Dias { get; set; } = [];
}

public class PercursoParagem
{
    public int HorarioId { get; set; }
    public Horario? Horario { get; set; }
    public int Sequencia { get; set; }
    public int ParagemId { get; set; }
    public Paragem? Paragem { get; set; }
}
