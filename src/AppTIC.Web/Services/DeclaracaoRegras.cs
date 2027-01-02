using AppTIC.Web.Models.Domain;

namespace AppTIC.Web.Services;

/// <summary>
/// O que uma declaração abrange: pode valer para vários anos, e em cada ano o mesmo serviço é uma circulação diferente
/// (uma por plano de operação).
/// </summary>
public static class DeclaracaoRegras
{
    /// <summary>Identifica o serviço nos planos dos vários anos: o operador e o ID TIC (sem ID TIC, o ID de viagem).</summary>
    public static (int OperadorId, bool Tic, string Codigo) Servico(int operadorId, string? idTic, string viagemId) =>
        string.IsNullOrEmpty(idTic) ? (operadorId, false, viagemId) : (operadorId, true, idTic);

    /// <summary>
    /// Dias que contam: desde o ano da declaração, sem fim enquanto estiver em vigor (a validade ainda não está definida);
    /// numa declaração encerrada, só o seu ano.
    /// </summary>
    public static (DateOnly De, DateOnly Ate) Janela(int ano, bool encerrada) =>
        (PlanoOperacao.InicioAno(ano), encerrada ? PlanoOperacao.FimAno(ano) : DateOnly.MaxValue);

    /// <summary>
    /// Períodos de cada horário de uma circulação. Há um período novo quando o horário esteve mais de duas semanas
    /// substituído por outro, ou mais de cinco semanas sem se realizar (não se parte entre ocorrências mensais).
    /// </summary>
    public static Dictionary<int, List<(DateOnly De, DateOnly Ate)>> Periodos(IEnumerable<(DateOnly Data, int HorarioId)> dias)
    {
        var lista = dias.OrderBy(d => d.Data).ToList();
        var r = new Dictionary<int, List<(DateOnly De, DateOnly Ate)>>();
        var posicao = new Dictionary<int, int>();
        for (var i = 0; i < lista.Count; i++)
        {
            var (data, h) = lista[i];
            if (!r.TryGetValue(h, out var periodos)) r[h] = periodos = [];
            var intervalo = periodos.Count == 0 ? int.MaxValue : data.DayNumber - periodos[^1].Ate.DayNumber;
            // Só há um horário por dia: se este não é o dia seguinte da lista, houve outros pelo meio.
            var substituido = posicao.TryGetValue(h, out var p) && p != i - 1;
            if (intervalo > 35 || (intervalo > 14 && substituido)) periodos.Add((data, data));
            else periodos[^1] = (periodos[^1].De, data);
            posicao[h] = i;
        }
        return r;
    }
}
