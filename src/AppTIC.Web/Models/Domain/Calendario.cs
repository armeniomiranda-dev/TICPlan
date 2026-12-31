using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

public enum Recorrencia
{
    [Display(Name = "Todas as semanas")] Semanal = 0,
    [Display(Name = "A cada N semanas")] CadaNSemanas = 1,
    [Display(Name = "Ocorrências no mês")] OcorrenciasMes = 2
}

/// <summary>
/// Regra que define em que dias se realizam os horários associados: período, dias da semana, feriados, recorrência e
/// exceções. Ao gravar, os dias calculados passam para CirculacaoDia, que continua a ser o que o resto da aplicação lê.
/// </summary>
public class Calendario : OwnedEntity
{
    [Required, StringLength(200), Display(Name = "Descrição")]
    public string Descricao { get; set; } = string.Empty;

    /// <summary>
    /// Operador das circulações do calendário (o grupo, se forem de vários operadores do mesmo grupo; null se forem de
    /// grupos diferentes). Determina quem vê o calendário.
    /// </summary>
    public int? OperadorId { get; set; }
    public Operador? Operador { get; set; }

    [Display(Name = "De")] public DateOnly DataInicio { get; set; }
    [Display(Name = "Até")] public DateOnly DataFim { get; set; }

    /// <summary>0 = domingo … 6 = sábado (DayOfWeek).</summary>
    public List<int> DiasSemana { get; set; } = [];

    public Recorrencia Recorrencia { get; set; }

    /// <summary>CadaNSemanas: semanas entre circulações (2 = quinzenal).</summary>
    public int? Intervalo { get; set; }

    /// <summary>CadaNSemanas: data numa semana em que se realiza; as outras contam-se a partir dela.</summary>
    public DateOnly? DataReferencia { get; set; }

    /// <summary>OcorrenciasMes: 1 a 5, ou -1 para a última do mês.</summary>
    public List<int> Ocorrencias { get; set; } = [];

    public List<CalendarioFeriado> Feriados { get; set; } = [];
    public List<CalendarioExcecao> Excecoes { get; set; } = [];
    public List<CalendarioHorario> Horarios { get; set; } = [];
}

/// <summary>O que fazer num feriado. Sem registo, o feriado é tratado como um dia normal.</summary>
public class CalendarioFeriado
{
    public int CalendarioId { get; set; }
    public Calendario? Calendario { get; set; }
    public int FeriadoTipoId { get; set; }
    public FeriadoTipo? FeriadoTipo { get; set; }
    public bool Circula { get; set; }
}

/// <summary>Dia definido à mão, que prevalece sobre a regra.</summary>
public class CalendarioExcecao
{
    public int CalendarioId { get; set; }
    public Calendario? Calendario { get; set; }
    public DateOnly Data { get; set; }
    public bool Circula { get; set; }
}

/// <summary>
/// Horário que se realiza nos dias do calendário. Quando as horas mudam a meio do calendário, De/Ate limitam a parte de
/// cada horário (null = desde o início / até ao fim do calendário).
/// </summary>
public class CalendarioHorario
{
    public int Id { get; set; }
    public int CalendarioId { get; set; }
    public Calendario? Calendario { get; set; }
    public int HorarioId { get; set; }
    public Horario? Horario { get; set; }
    public DateOnly? De { get; set; }
    public DateOnly? Ate { get; set; }

    /// <summary>O dia está na parte do calendário deste horário e na vigência do horário (que tem de estar carregado).</summary>
    public bool Abrange(DateOnly d) => (De is null || d >= De) && (Ate is null || d <= Ate) && Horario!.Vigente(d);
}
