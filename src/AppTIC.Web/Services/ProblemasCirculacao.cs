using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using AppTIC.Web.Models.Domain;

namespace AppTIC.Web.Services;

/// <summary>Dados em falta ou fora de prazo que se podem ver na lista de circulações (linhas de «A tratar» dos planos).</summary>
public enum ProblemaCirculacao
{
    [Display(Name = "Circulações sem dias no calendário")] SemDias = 1,
    [Display(Name = "Horários sem horas no TIC")] SemHoras,
    [Display(Name = "Horários sem percurso")] SemPercurso,
    [Display(Name = "Circulações sem ID TIC")] SemIdTic,
    [Display(Name = "Circulações sem declaração de capacidade")] SemDcp,
    [Display(Name = "Circulações sem nº de autorização")] SemAutorizacao,
    [Display(Name = "Autorizações expiradas")] AutorizacaoExpirada,
    [Display(Name = "Autorizações a expirar em 60 dias")] AutorizacaoAExpirar,
    [Display(Name = "Alvarás expirados")] AlvaraExpirado,
    [Display(Name = "Alvarás a expirar em 60 dias")] AlvaraAExpirar
}

public static class ProblemasCirculacao
{
    /// <summary>Antecedência dos avisos de validade (os nomes do enum indicam-na).</summary>
    public const int DiasAviso = 60;

    /// <summary>Circulações com o problema. É o mesmo filtro na contagem e na lista, para os números coincidirem.</summary>
    public static Expression<Func<Circulacao, bool>> Filtro(ProblemaCirculacao problema, DateOnly hoje)
    {
        var limite = hoje.AddDays(DiasAviso);
        return problema switch
        {
            ProblemaCirculacao.SemDias => c => !c.Dias.Any(),
            ProblemaCirculacao.SemHoras => c => c.Horarios.Any(h => h.Chegada == null && h.Partida == null),
            ProblemaCirculacao.SemPercurso => c => c.Horarios.Any(h => !h.Percurso.Any()),
            ProblemaCirculacao.SemIdTic => c => string.IsNullOrWhiteSpace(c.IdTic),
            ProblemaCirculacao.SemDcp => c => !c.DeclaracaoCapacidade && c.DeclaracaoId == null && string.IsNullOrEmpty(c.IdDcp),
            ProblemaCirculacao.SemAutorizacao => c => string.IsNullOrWhiteSpace(c.Autorizacao),
            ProblemaCirculacao.AutorizacaoExpirada => c => c.AutorizacaoValidade < hoje,
            ProblemaCirculacao.AutorizacaoAExpirar => c => c.AutorizacaoValidade >= hoje && c.AutorizacaoValidade <= limite,
            ProblemaCirculacao.AlvaraExpirado => c => c.Operador!.AlvaraValidade < hoje,
            ProblemaCirculacao.AlvaraAExpirar => c => c.Operador!.AlvaraValidade >= hoje && c.Operador.AlvaraValidade <= limite,
            _ => throw new ArgumentOutOfRangeException(nameof(problema), problema, null)
        };
    }
}
