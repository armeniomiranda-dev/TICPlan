using System.ComponentModel.DataAnnotations;

namespace AppTIC.Web.Models.Domain;

public enum EstadoPlano
{
    [Display(Name = "Em vigor")] EmVigor = 0,
    [Display(Name = "Substituído")] Substituido = 1,
    /// <summary>No caixote de lixo: as circulações deixam de ser visíveis; pode ser restaurado ou apagado definitivamente.</summary>
    [Display(Name = "No lixo")] Lixo = 2
}

/// <summary>Como uma importação (GTFS ou Excel) se liga ao plano de operação.</summary>
public enum ModoPlano
{
    /// <summary>Cria um plano novo para o ano (número seguinte) que substitui o plano em vigor desse ano.</summary>
    [Display(Name = "Substituir o plano do ano")] Substituir = 0,
    /// <summary>Importa para o plano em vigor escolhido (acrescenta/atualiza circulações).</summary>
    [Display(Name = "Importar para o plano selecionado")] ImportarNoSelecionado = 1
}

/// <summary>Partes de um plano que se podem apagar ou importar do Excel em separado.</summary>
[Flags]
public enum PartesPlano
{
    Nenhuma = 0,
    /// <summary>Operadores em falta, circulações novas e dados gerais das existentes (só na importação).</summary>
    [Display(Name = "Operadores e circulações")] Circulacoes = 1,
    /// <summary>Só na importação: as paragens são comuns a todos os planos.</summary>
    [Display(Name = "Paragens")] Paragens = 2,
    [Display(Name = "Horários")] Horarios = 4,
    [Display(Name = "Percursos")] Percursos = 8,
    [Display(Name = "Calendários")] Calendarios = 16,
    Servico = Horarios | Percursos | Calendarios,
    Todas = Circulacoes | Paragens | Servico
}

/// <summary>
/// Plano de operação de um operador (ou do seu grupo) para um ano civil (1 jan – 31 dez). Agrupa as circulações
/// importadas (GTFS/Excel) ou criadas à mão desse titular. Código TIC-Ano-Operador-Numero: o número é sequencial por
/// ano e titular e sobe sempre que o plano é substituído. Cada titular tem no máximo um plano em vigor por ano;
/// o plano geral do ano é a soma dos planos em vigor. Só as circulações sem plano ou de planos em vigor são visíveis.
/// </summary>
public class PlanoOperacao
{
    public int Id { get; set; }

    [Display(Name = "Ano")]
    public int Ano { get; set; }

    /// <summary>Titular do plano: o grupo do operador ou, se não tiver grupo, o próprio operador.</summary>
    [Display(Name = "Operador / grupo")]
    public int OperadorId { get; set; }
    public Operador? Operador { get; set; }

    /// <summary>Sequencial dentro do ano e do titular.</summary>
    [Display(Name = "Número")]
    public int Numero { get; set; }

    [Display(Name = "Código")]
    public string Codigo => Formatar(Ano, OperadorId, Numero);

    public static string Formatar(int ano, int operadorId, int numero) => $"TIC-{ano}-{operadorId}-{numero:000}";

    /// <summary>Titular do plano de um operador: o seu grupo ou, sem grupo, ele próprio (como nas DCP).</summary>
    public static int Titular(Operador operador) => operador.GrupoId ?? operador.Id;

    [Display(Name = "Estado")]
    public EstadoPlano Estado { get; set; }

    /// <summary>Estado antes de ir para o lixo (para restaurar).</summary>
    public EstadoPlano? EstadoAntesLixo { get; set; }

    [StringLength(500), Display(Name = "Descrição")]
    public string? Descricao { get; set; }

    /// <summary>Plano que este substituiu.</summary>
    public int? AnteriorId { get; set; }
    public PlanoOperacao? Anterior { get; set; }

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    [StringLength(256)] public string? CriadoPor { get; set; }

    public DateTime? SubstituidoEm { get; set; }

    public DateTime? ApagadoEm { get; set; }
    [StringLength(256)] public string? ApagadoPor { get; set; }

    public List<Importacao> Importacoes { get; set; } = [];
    public List<Circulacao> Circulacoes { get; set; } = [];

    public static DateOnly InicioAno(int ano) => new(ano, 1, 1);
    public static DateOnly FimAno(int ano) => new(ano, 12, 31);
}

/// <summary>
/// Horários, percursos e/ou calendários apagados de um plano, no caixote de lixo: cópia do que foi apagado, para restaurar.
/// </summary>
public class PlanoParteLixo
{
    public int Id { get; set; }
    public int PlanoOperacaoId { get; set; }
    public PlanoOperacao? PlanoOperacao { get; set; }
    public PartesPlano Partes { get; set; }

    public int Horarios { get; set; }
    public int Percursos { get; set; }
    public int Dias { get; set; }

    /// <summary>PartesLixoConteudo em JSON comprimido (gzip).</summary>
    public byte[] Conteudo { get; set; } = [];

    public DateTime ApagadoEm { get; set; } = DateTime.UtcNow;
    [StringLength(256)] public string? ApagadoPor { get; set; }
}

/// <summary>Plano de destino escolhido numa importação.</summary>
public record DestinoPlano(ModoPlano Modo, int Ano, int? PlanoId);
