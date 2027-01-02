namespace AppTIC.Web.Models.ViewModels;

// Linhas planas para as grelhas Syncfusion (sem navegações, para serializar sem ciclos).

public record OperadorRow(int Id, string Nif, string Designacao, string? Abreviatura, string? Alvara,
    DateTime? AlvaraValidade, string? Ambito, int NumCirculacoes, string? Dono, string? Grupo = null, string? NumeracaoIdTic = null, string? Cor = null);

public record ParagemRow(int Id, string Codigo, string Nome, decimal? Latitude, decimal? Longitude, string? Comentarios, string? Dono);

public record CirculacaoRow(int Id, string ViagemId, string Operador, string? LinhaId, string? DesignacaoLinha,
    string? Ambito, string? Origem, string? Destino, string? Chegada, string? Partida, int NumDias,
    DateTime? Primeiro, DateTime? Ultimo, DateTime? AutorizacaoValidade, string? Dono, int? Importacao = null, string? TripIds = null);

/// <summary>Linha da lista de calendários (colunas como as das Frequências).</summary>

/// <summary>Horário que se pode escolher num calendário. Servico = da circulação aberta (nos planos de todos os anos).</summary>
public record CalendarioHorarioItem(int Id, string ViagemId, string Operador, string Linha, string Horario, string Horas, int? Ano, bool Servico, string? Vigencia);

/// <summary>Horário no detalhe da circulação.</summary>
public record HorarioItem(int Id, string Codigo, string? Designacao, string? Chegada, string? Partida, string? TripId, string Origem, string Cor,
    bool EmVigor, int Dias, string? Primeiro, string? Ultimo, IReadOnlyList<HorarioParagem> Percurso, int Ocultas, IReadOnlyList<HorarioCalendario> Calendarios,
    string Vigencia, string? VigenciaInicio, string? VigenciaFim, string Calculada);
public record HorarioParagem(int Id, string Text, bool Tic);
public record HorarioCalendario(int Id, string Descricao, string Periodo);

/// <summary>Calendário no detalhe da circulação: período, dias da semana, recorrência e feriados.</summary>
public record CalendarioResumo(int Id, string Descricao, string Periodo, string Dias, string Recorrencia, string Feriados, string Horarios, int OutrasCirculacoes);

public record GtfsFeedRow(int Id, string Nome, string? Operador, string Ficheiro, double TamanhoMb, string Estado,
    DateTime? DataInicio, DateTime? DataFim, int NumRotas, int NumViagens, int NumViagensTic, DateTime CriadoEm, string? Dono);

public record ImportacaoRow(int Id, string Origem, string Nome, string? Fonte, string Estado, DateTime? DataInicio, DateTime? DataFim,
    int Circulacoes, int Aplicacoes, DateTime? AplicadaEm, DateTime CriadoEm, string? Dono, string? Plano = null, int? PlanoId = null, int? AnoPlano = null);

/// <summary>Lote de importação de um feed GTFS (lista na página de importação do feed).</summary>
public record ImportacaoResumo(int Id, DateTime? AplicadaEm, DateOnly? DataInicio, DateOnly? DataFim, int Circulacoes);

public record RegistoRow(long Id, DateTime Data, string Nivel, string Categoria, string Acao, string Mensagem,
    int? GtfsFeedId, string? UserName, string? Dono);

public record UtilizadorRow(string Id, string Email, string? NomeCompleto, string? Entidade, string? Operador, string Perfil,
    bool Ativo, bool Bloqueado, DateTime CriadoEm);

public static class DateOnlyExtensions
{
    public static DateTime? ToDateTime(this DateOnly? d) => d?.ToDateTime(TimeOnly.MinValue);
}

/// <summary>Pedido pendente na análise de encaixe da lista de pedidos (Admin).</summary>
public record PedidoPendenteRow(int Id, string Tipo, string ViagemId, string Operador, string Chegada, string Partida);

public record PedidoRow(int Id, string Tipo, int? CirculacaoId, string ViagemId, string Operador, string Descricao, string Estado,
    string? PedidoPor, DateTime CriadoEm, DateTime? RespondidoEm);

public record DeclaracaoRow(int Id, string Codigo, int Ano, int Numero, int Versao, string? Declarante, string Operadores,
    int NumCirculacoes, DateTime CriadoEm, DateTime AtualizadoEm, string Estado = "Em vigor", string? Anterior = null);

public record DeclaracaoCirculacaoRow(int Id, string ViagemId, string? IdTic, string Operador, string? LinhaId, string? DesignacaoLinha,
    TimeOnly? Chegada, TimeOnly? Partida, DateOnly? Primeiro, DateOnly? Ultimo);

/// <summary>Numeração do ID TIC de um operador ou grupo com prefixo.</summary>
public record NumeracaoIdTicRow(int OperadorId, string Operador, bool EGrupo, string? Membros, int Prefixo, string Intervalo,
    int Utilizados, string? Ultimo, string? Proximo, int Livres, int SemIdTic);

/// <summary>Circulação com ID TIC fora da numeração do seu operador, ou repetido.</summary>
public record IdTicProblemaRow(int Id, string ViagemId, string? IdTic, string Operador, string Problema);

/// <summary>Circulação de uma declaração num ano (para consulta e exportação para Excel).</summary>
public record DeclaracaoAnoCirculacaoRow(int DeclaracaoId, string Codigo, int Ano, string? Declarante, string Estado, int CirculacaoId,
    string ViagemId, string? IdTic, string Operador, string? LinhaId, string? DesignacaoLinha, string? Origem, string? Destino,
    string? Chegada, string? Partida, DateTime? Primeiro, DateTime? Ultimo);

/// <summary>Circulação no detalhe de uma declaração: o mesmo serviço nos planos de todos os anos, com os seus horários.</summary>
public record DeclaracaoServico(int CirculacaoId, string ViagemId, string? IdTic, string Operador, string? LinhaId, string? DesignacaoLinha,
    IReadOnlyList<DeclaracaoHorario> Horarios);
public record DeclaracaoHorario(TimeOnly? Chegada, TimeOnly? Partida, AppTIC.Web.Models.Domain.HoraCalculada Calculada, string? TripId,
    IReadOnlyList<string> Percurso, IReadOnlyList<(DateOnly De, DateOnly Ate)> Periodos, int Dias, int? AnoPlano);

/// <summary>Opção da lista de circulações a associar a uma declaração (agrupadas pela declaração atual).</summary>
public record CirculacaoOpcao(int Value, string Text, string Grupo);

/// <summary>Plano de operação com contagens (lista de planos e caixote de lixo).</summary>
/// <summary>Página de apagar um plano (completo ou só algumas partes).</summary>
public record ApagarPlanoVm(AppTIC.Web.Models.Domain.PlanoOperacao Plano, AppTIC.Web.Services.ContagemPartes Partes);

/// <summary>Partes de um plano (horários, percursos, calendários) no caixote de lixo.</summary>
public record PartesLixoRow(int Id, AppTIC.Web.Models.Domain.PlanoOperacao Plano, AppTIC.Web.Models.Domain.PartesPlano Partes,
    AppTIC.Web.Services.ContagemPartes Contagem, DateTime ApagadoEm, string? ApagadoPor);

public record PlanoResumo(AppTIC.Web.Models.Domain.PlanoOperacao Plano, int Circulacoes, int Operadores, int Importacoes);

/// <summary>Importação de um plano de operação.</summary>
public record ImportacaoResumoPlano(int Id, AppTIC.Web.Models.Domain.ImportacaoOrigem Origem, string Nome, string? Fonte,
    DateOnly? DataInicio, DateOnly? DataFim, DateTime? AplicadaEm, int Circulacoes);
