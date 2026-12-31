using AppTIC.Web.Models.Domain;

namespace AppTIC.Web.Services;

/// <summary>Regras dos horários de uma circulação (horas no TIC, trip_id e percurso).</summary>
public static class HorarioRegras
{
    public static List<int> Paragens(Horario h) => h.Percurso.OrderBy(p => p.Sequencia).Select(p => p.ParagemId).ToList();

    public static List<PercursoParagem> Percurso(IEnumerable<int> paragens) =>
        paragens.Select((p, i) => new PercursoParagem { Sequencia = i + 1, ParagemId = p }).ToList();

    /// <summary>Muda o percurso de um horário já gravado (o EF não aceita apagar e inserir a mesma sequência).</summary>
    public static void DefinirPercurso(Horario h, IReadOnlyList<int> paragens)
    {
        if (Paragens(h).SequenceEqual(paragens)) return;
        h.Percurso.RemoveAll(p => p.Sequencia < 1 || p.Sequencia > paragens.Count);
        var atuais = h.Percurso.ToDictionary(p => p.Sequencia);
        for (var i = 1; i <= paragens.Count; i++)
            if (atuais.TryGetValue(i, out var p)) p.ParagemId = paragens[i - 1];
            else h.Percurso.Add(new PercursoParagem { Sequencia = i, ParagemId = paragens[i - 1] });
    }

    /// <summary>
    /// Preenche a hora em falta com o tempo de embarque/desembarque: a linha que termina no TIC parte (vazia) depois do
    /// desembarque; a que inicia chega antes do embarque.
    /// </summary>
    public static (TimeOnly? Chegada, TimeOnly? Partida, HoraCalculada Calculada) Preencher(TimeOnly? chegada, TimeOnly? partida, int minutos) =>
        (chegada, partida) switch
        {
            ({ } c, null) => (c, c.AddMinutes(minutos), HoraCalculada.Partida),
            (null, { } p) => (p.AddMinutes(-minutos), p, HoraCalculada.Chegada),
            _ => (chegada, partida, HoraCalculada.Nenhuma)
        };

    /// <summary>
    /// Horas novas para um horário existente. Se uma das que tinha é calculada, a linha continua a iniciar ou a terminar no
    /// TIC: a calculada acompanha a real, com o mesmo intervalo, salvo se também tiver sido mudada.
    /// </summary>
    public static (TimeOnly? Chegada, TimeOnly? Partida, HoraCalculada Calculada) Ajustar(Horario h, TimeOnly? chegada, TimeOnly? partida)
    {
        if (h is not { Chegada: { } c0, Partida: { } p0 } || h.Calculada == HoraCalculada.Nenhuma) return (chegada, partida, HoraCalculada.Nenhuma);
        var minutos = (int)(p0 - c0).TotalMinutes; // TimeOnly: dá a volta à meia-noite
        if (h.Calculada == HoraCalculada.Partida)
            return chegada is null ? (null, partida, HoraCalculada.Nenhuma)
                : partida is null || partida == p0 && chegada != c0 ? Preencher(chegada, null, minutos) : (chegada, partida, HoraCalculada.Partida);
        return partida is null ? (chegada, null, HoraCalculada.Nenhuma)
            : chegada is null || chegada == c0 && partida != p0 ? Preencher(null, partida, minutos) : (chegada, partida, HoraCalculada.Chegada);
    }

    /// <summary>Mesmas horas, trip_id e percurso (com <paramref name="qualquerTripId"/>, o trip_id não conta).</summary>
    public static bool Igual(Horario h, TimeOnly? chegada, TimeOnly? partida, string? tripId, IReadOnlyList<int> paragens, bool qualquerTripId = false) =>
        h.Chegada == chegada && h.Partida == partida && (qualquerTripId || h.TripId == tripId) && Paragens(h).SequenceEqual(paragens);

    /// <summary>Código seguinte da circulação: H1, H2, …</summary>
    public static string ProximoCodigo(IEnumerable<Horario> horarios) =>
        $"H{horarios.Select(h => int.TryParse(h.Codigo.AsSpan(Math.Min(1, h.Codigo.Length)), out var n) ? n : 0).DefaultIfEmpty(0).Max() + 1}";

    /// <summary>
    /// Horário da circulação com estas horas, trip_id e percurso; é acrescentado se não existir. A circulação tem de ter
    /// os horários e os percursos carregados.
    /// </summary>
    public static Horario Obter(Circulacao c, TimeOnly? chegada, TimeOnly? partida, string? tripId, IReadOnlyList<int> paragens,
        OrigemHorario origem, bool qualquerTripId = false, HoraCalculada calculada = HoraCalculada.Nenhuma)
    {
        if (c.Horarios.OrderBy(h => h.Origem == origem ? 0 : 1).FirstOrDefault(h => h.Calculada == calculada && Igual(h, chegada, partida, tripId, paragens, qualquerTripId)) is { } existente)
            return existente;
        var novo = new Horario
        {
            Codigo = ProximoCodigo(c.Horarios), Chegada = chegada, Partida = partida, Calculada = calculada, TripId = tripId, Origem = origem, Percurso = Percurso(paragens)
        };
        c.Horarios.Add(novo);
        return novo;
    }

    /// <summary>Horário usado no dia de hoje; senão o do próximo dia; senão o do último; sem dias, o primeiro.</summary>
    public static T? EmVigor<T>(IEnumerable<T> horarios, Func<T, DateOnly?> proximo, Func<T, DateOnly?> ultimo, Func<T, int> id) where T : class =>
        horarios.OrderBy(h => proximo(h) ?? DateOnly.MaxValue).ThenByDescending(h => ultimo(h) ?? DateOnly.MinValue).ThenBy(id).FirstOrDefault();

    public static string DescreverVigencia(DateOnly? inicio, DateOnly? fim) => (inicio, fim) switch
    {
        (null, null) => "sem limite",
        ({ } i, null) => $"desde {i:dd/MM/yyyy}",
        (null, { } f) => $"até {f:dd/MM/yyyy}",
        ({ } i, { } f) => $"{i:dd/MM/yyyy} a {f:dd/MM/yyyy}"
    };

    public static string Descrever(Horario h) =>
        $"{h.Codigo}{(string.IsNullOrWhiteSpace(h.Designacao) ? "" : $" – {h.Designacao}")} ({h.Chegada?.ToString("HH:mm") ?? "–"} / {h.Partida?.ToString("HH:mm") ?? "–"})";
}
