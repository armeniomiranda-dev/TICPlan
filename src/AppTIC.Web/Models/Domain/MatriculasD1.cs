using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

/// <summary>De onde veio a matrícula de um serviço.</summary>
public enum OrigemMatricula
{
    /// <summary>Página Matrículas do dia seguinte.</summary>
    [Display(Name = "Página")] Ecra,
    [Display(Name = "API")] Api,
    /// <summary>Simulação de operação: nunca vai para a exportação nem para o histórico.</summary>
    [Display(Name = "Simulação")] Simulacao
}

public enum AcaoMatricula
{
    [Display(Name = "Adicionada")] Adicionada,
    [Display(Name = "Removida")] Removida,
    /// <summary>A mesma matrícula passou de principal a desdobramento, ou o contrário.</summary>
    [Display(Name = "Alterada")] Alterada
}

/// <summary>
/// Plano MatriculasD1: um registo por serviço e dia, criado na véspera pelo job diário e fechado no dia seguinte.
/// É uma cópia, sem chaves estrangeiras, para se manter quando o plano de operação é substituído ou apagado. A chave
/// inclui a data, como o TimescaleDB exige para converter a tabela em hypertable.
/// </summary>
public class MatriculaD1
{
    public DateOnly Data { get; set; }
    public int CirculacaoId { get; set; }

    [StringLength(50)]
    public string ViagemId { get; set; } = string.Empty;
    [StringLength(50)]
    public string? IdTic { get; set; }
    [StringLength(50)]
    public string? Linha { get; set; }
    public int OperadorId { get; set; }
    [StringLength(200)]
    public string Operador { get; set; } = string.Empty;
    public string? Origem { get; set; }
    public string? Destino { get; set; }

    /// <summary>Entrada e saída planeadas no terminal (hora local).</summary>
    public DateTime Entrada { get; set; }
    public DateTime Saida { get; set; }

    [StringLength(15)]
    public string? Matricula { get; set; }
    /// <summary>Matrículas das viaturas de desdobramento.</summary>
    public List<string> Desdobramentos { get; set; } = [];

    public DateTime GeradoEm { get; set; }
    public DateTime AtualizadoEm { get; set; }
    /// <summary>O serviço deixou de se realizar neste dia depois de o plano ter sido gerado.</summary>
    public DateTime? RetiradoEm { get; set; }
    /// <summary>Dia terminado: o registo já não acompanha o plano de operação.</summary>
    public DateTime? FechadoEm { get; set; }
}

/// <summary>Registo (log) de cada alteração de matrículas. Só se acrescenta; sem chaves estrangeiras, como <see cref="MatriculaD1"/>.</summary>
public class MatriculaRegisto
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime RegistadoEm { get; set; } = DateTime.UtcNow;

    /// <summary>Dia do serviço.</summary>
    public DateOnly Data { get; set; }
    public int CirculacaoId { get; set; }
    [StringLength(50)]
    public string ViagemId { get; set; } = string.Empty;
    public int OperadorId { get; set; }

    public AcaoMatricula Acao { get; set; }
    [StringLength(15)]
    public string Matricula { get; set; } = string.Empty;
    public bool Desdobramento { get; set; }

    public OrigemMatricula Origem { get; set; }
    [StringLength(256)]
    public string? Utilizador { get; set; }
    /// <summary>client_id, quando a alteração veio da API.</summary>
    [StringLength(100)]
    public string? ApiCliente { get; set; }
    [StringLength(64)]
    public string? EnderecoIp { get; set; }
}
