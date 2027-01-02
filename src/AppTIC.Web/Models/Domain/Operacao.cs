using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

/// <summary>
/// Frota declarada pelos operadores: matrícula, operador (nome como vem na lista do TIC, p.ex. "REDE EXPRESSOS")
/// e se está autorizada a entrar no terminal. A mesma matrícula pode aparecer em mais do que um operador.
/// </summary>
public class Viatura
{
    public int Id { get; set; }

    /// <summary>Normalizada: maiúsculas, sem espaços nem hífenes (ver <see cref="Matriculas.Normalizar"/>).</summary>
    [Required, StringLength(15)]
    public string Matricula { get; set; } = string.Empty;

    [Required, StringLength(100)]
    public string OperadorNome { get; set; } = string.Empty;

    public bool Autorizada { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Planeamento de viaturas de um dia: a matrícula que o operador diz que vai usar num serviço (circulação nesse dia).
/// Uma viatura pode fazer vários serviços e um serviço pode ter mais do que uma viatura (desdobramento).
/// </summary>
public class PlanoViatura
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public int CirculacaoId { get; set; }
    public Circulacao? Circulacao { get; set; }

    [Required, StringLength(15)]
    public string Matricula { get; set; } = string.Empty;

    /// <summary>Viatura de desdobramento: reforço da viatura principal do serviço.</summary>
    public bool Desdobramento { get; set; }

    public OrigemMatricula Origem { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;

    [StringLength(256)]
    public string? CriadoPor { get; set; }
}

public enum ModoIdentificacao
{
    /// <summary>A matrícula lida estava planeada para o serviço: entrou sem intervenção.</summary>
    [Display(Name = "Automática")] Automatica,
    /// <summary>Matrícula diferente da planeada: o serviço foi escolhido no ecrã da entrada.</summary>
    [Display(Name = "Escolha manual")] Manual,
    /// <summary>Iniciou outro serviço sem sair do terminal (encadeamento até 20 min).</summary>
    [Display(Name = "Continuação")] Continuacao,
    /// <summary>Entrou sem serviço identificado.</summary>
    [Display(Name = "Não planeado")] NaoPlaneado
}

/// <summary>
/// Uma passagem física de uma viatura pelo terminal (entrada → saída), com o cais e a tarifa.
/// As horas são minutos desde a meia-noite do dia da simulação (podem passar de 1440).
/// </summary>
public class EstadiaTerminal
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }

    /// <summary>Matrícula lida à entrada (a que realmente usou).</summary>
    [Required, StringLength(15)]
    public string Matricula { get; set; } = string.Empty;

    [StringLength(100)]
    public string? OperadorFrota { get; set; }

    /// <summary>Null quando a matrícula não consta da frota.</summary>
    public bool? MatriculaAutorizada { get; set; }

    public int EntradaMinutos { get; set; }
    public int? SaidaMinutos { get; set; }

    /// <summary>Hora prevista de saída (para reservar o cais); sobe ao encadear outro serviço.</summary>
    public int SaidaPrevistaMinutos { get; set; }

    public int? CaisPlaneado { get; set; }
    public int? Cais { get; set; }
    public bool CaisReatribuido { get; set; }

    [StringLength(40)]
    public string? CategoriaTarifa { get; set; }

    public decimal? Tarifa { get; set; }

    [StringLength(500)]
    public string? Observacoes { get; set; }

    public DateTime RegistadoEm { get; set; } = DateTime.UtcNow;

    [StringLength(256)]
    public string? RegistadoPor { get; set; }

    public List<EstadiaServico> Servicos { get; set; } = [];

    public bool NoTerminal => SaidaMinutos is null;
}

/// <summary>Serviço (circulação nesse dia) feito numa estadia, com a matrícula planeada e a real.</summary>
public class EstadiaServico
{
    public int Id { get; set; }
    public int EstadiaId { get; set; }
    public EstadiaTerminal? Estadia { get; set; }

    /// <summary>Null num serviço não planeado.</summary>
    public int? CirculacaoId { get; set; }
    public Circulacao? Circulacao { get; set; }
    public DateOnly Data { get; set; }

    public int Ordem { get; set; }
    public ModoIdentificacao Modo { get; set; }

    /// <summary>Matrícula(s) que o operador indicou no planeamento (separadas por vírgula), null se nenhuma.</summary>
    [StringLength(100)]
    public string? MatriculaPlaneada { get; set; }

    /// <summary>Matrícula que realmente fez o serviço.</summary>
    [Required, StringLength(15)]
    public string MatriculaReal { get; set; } = string.Empty;

    /// <summary>Hora prevista do serviço no TIC: entrada prevista (chegada) ou, num serviço que começa no TIC, a partida.</summary>
    public int? HoraPrevistaMinutos { get; set; }

    /// <summary>Atraso face à hora prevista (minutos; negativo = adiantado).</summary>
    public int? AtrasoMinutos { get; set; }

    /// <summary>Atraso à partida face à hora publicada (só nos serviços que partem do TIC; preenchido à saída).</summary>
    public int? AtrasoPartidaMinutos { get; set; }

    public bool MatriculaCoincide => MatriculaPlaneada is not null &&
        MatriculaPlaneada.Split(',', StringSplitOptions.TrimEntries).Contains(MatriculaReal, StringComparer.OrdinalIgnoreCase);
}

public static class Matriculas
{
    /// <summary>Maiúsculas, sem espaços, hífenes nem pontos ("aa-00-bb" → "AA00BB").</summary>
    public static string Normalizar(string? matricula) =>
        new((matricula ?? "").Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
}
