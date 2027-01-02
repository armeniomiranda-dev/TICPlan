using AppTIC.Web.Models.Terminal;
using AppTIC.Web.Services;
using Xunit;

namespace AppTIC.Web.Tests;

/// <summary>
/// Verificação de encaixe de um autocarro no planeamento otimizado. Configuração por omissão (17 cais):
/// Lisboa C1–C4, Internacional C5–C8, Norte P1–P2 e Comum (reserva) P3–P9.
/// </summary>
public class EncaixeHorarioTests
{
    private static readonly ConfigTerminal Config = ConfigTerminal.Omissao;
    private static readonly CaisService Cais = new();
    private static readonly DateOnly Dia = new(2026, 12, 1);

    /// <summary>n autocarros da zona a ocupar todos os cais entre inicio e fim.</summary>
    private static IEnumerable<OcupacaoEncaixe> Ocupar(ZonaCais zona, int n, int inicio, int fim, string prefixo = "X") =>
        Enumerable.Range(0, n).Select(i => new OcupacaoEncaixe($"{prefixo}{i}", $"OP {prefixo}{i}", zona, inicio, fim));

    /// <summary>Lisboa (4 cais) e Comum (7 cais de reserva) lotados entre inicio e fim.</summary>
    private static List<OcupacaoEncaixe> LisboaLotada(int inicio, int fim, string prefixo = "L") =>
        [.. Ocupar(ZonaCais.Lisboa, 4, inicio, fim, prefixo), .. Ocupar(ZonaCais.Comum, 7, inicio, fim, prefixo + "C")];

    private static NovoAutocarroEncaixe Novo(int chegada, int partida, ZonaCais zona = ZonaCais.Lisboa, int janela = 60,
        CriterioEncaixe criterio = CriterioEncaixe.MaisProximo, int capacidade = 0) =>
        new(chegada, partida, 10, zona, janela, Criterio: criterio, CapacidadePorta: capacidade);

    [Fact]
    public void TerminalVazioCabeAHoraPedida()
    {
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, [])], Novo(600, 620), Cais, Config);

        Assert.Equal(VeredictoEncaixe.CabeComoPedido, r.Veredicto);
        Assert.NotNull(r.Pedido);
        Assert.True(r.Pedido.CabeTodos);
        Assert.Equal(0, r.Sugestoes[0].DeslocamentoMinutos);
        Assert.Empty(r.Bloqueios);
    }

    [Fact]
    public void ZonaEReservaLotadasSugereOPrimeiroHorarioLivre()
    {
        // 10:00–10:30 sem cais para Lisboa: de 15 em 15 min, 09:45–10:05 ainda apanha a lotação; serve 09:30–09:50 (−30).
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, LisboaLotada(600, 630))], Novo(600, 620), Cais, Config);

        Assert.Equal(VeredictoEncaixe.CabeNoutraHora, r.Veredicto);
        Assert.False(r.Pedido!.CabeTodos);
        var melhor = r.Sugestoes[0];
        Assert.True(melhor.CabeTodos);
        Assert.Equal(-30, melhor.DeslocamentoMinutos);
        Assert.Equal("09:30", melhor.Chegada);
        Assert.Equal("09:50", melhor.Partida);
        Assert.Contains(r.Sugestoes, x => x.DeslocamentoMinutos == 30);
        Assert.Single(r.Bloqueios);
        Assert.Contains("ocupados", r.Bloqueios[0].Motivo);
    }

    [Fact]
    public void MaisCedoProcuraAntesDaHoraPedida()
    {
        // Lotado 10:00–10:30; o mais cedo na janela de ±60 é 09:00.
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, LisboaLotada(600, 630))],
            Novo(600, 620, criterio: CriterioEncaixe.MaisCedo), Cais, Config);

        Assert.Equal(-60, r.Sugestoes[0].DeslocamentoMinutos);
        Assert.All(r.Sugestoes, s => Assert.True(s.CabeTodos));
    }

    [Fact]
    public void SugestoesFicamAfastadasEntreSi()
    {
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, [])], Novo(600, 620), Cais, Config);

        var deslocamentos = r.Sugestoes.Select(s => s.DeslocamentoMinutos).Order().ToList();
        Assert.True(deslocamentos.Zip(deslocamentos.Skip(1)).All(p => p.Second - p.First >= 15));
    }

    [Theory]
    [InlineData(607, 627, CriterioEncaixe.MaisProximo)]
    [InlineData(607, 627, CriterioEncaixe.MaisCedo)]
    [InlineData(607, null, CriterioEncaixe.MaisProximo)]
    [InlineData(null, 607, CriterioEncaixe.MaisProximo)]
    [InlineData(7, 27, CriterioEncaixe.MaisProximo)]
    public void SugestoesSaoEmMultiplosDe15Minutos(int? chegada, int? partida, CriterioEncaixe criterio)
    {
        // Pedido a uma hora "quebrada" e lotada: as alternativas são às :00, :15, :30 ou :45, dentro da janela.
        var hora = (chegada ?? partida)!.Value;
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, LisboaLotada(hora - 5, hora + 5))],
            new NovoAutocarroEncaixe(chegada, partida, 10, ZonaCais.Lisboa, 60, Criterio: criterio, CapacidadePorta: 0), Cais, Config);

        Assert.Equal(VeredictoEncaixe.CabeNoutraHora, r.Veredicto);
        Assert.NotEmpty(r.Sugestoes);
        Assert.All(r.Sugestoes, s =>
        {
            Assert.Equal(0, (s.ChegadaMinutos ?? s.PartidaMinutos)!.Value % 15);
            Assert.True(s.CabeTodos);
            Assert.InRange(s.DeslocamentoMinutos, -60, 60);
            if (chegada is not null && partida is not null) Assert.Equal(20, s.PartidaMinutos - s.ChegadaMinutos);
        });
    }

    [Fact]
    public void AHoraTemDeServirTodosOsDias()
    {
        // Segunda livre; terça lotada das 10:00 às 10:30 → 10:00 não serve; 09:30 serve os dois dias.
        var segunda = new DiaEncaixe(Dia, []);
        var terca = new DiaEncaixe(Dia.AddDays(1), LisboaLotada(600, 630));
        var r = EncaixeHorario.Avaliar([segunda, terca], Novo(600, 620), Cais, Config);

        Assert.Equal(VeredictoEncaixe.CabeNoutraHora, r.Veredicto);
        Assert.Equal(1, r.Pedido!.DiasQueCabem);
        Assert.Equal([terca.Data], r.Pedido.DiasSemLugar);
        Assert.Equal(-30, r.Sugestoes[0].DeslocamentoMinutos);
        Assert.Equal(2, r.Sugestoes[0].DiasQueCabem);
    }

    [Fact]
    public void DiasIguaisSaoPlaneadosUmaSoVez()
    {
        var dias = Enumerable.Range(0, 30).Select(i => new DiaEncaixe(Dia.AddDays(i), LisboaLotada(600, 630))).ToList();
        var r = EncaixeHorario.Avaliar(dias, Novo(600, 620), Cais, Config);

        Assert.Equal(1, r.Padroes);
        Assert.Equal(30, r.DiasAvaliados);
        Assert.Equal(30, r.Sugestoes[0].DiasQueCabem);
    }

    /// <summary>Plano congelado imposto (para simular um plano que não é o único possível).</summary>
    private sealed class PlanoFixo(Dictionary<string, int> cais) : ICaisService
    {
        public IReadOnlyList<AlocacaoResposta>? AlocarCais(IReadOnlyList<AutocarroDto> autocarros) => throw new NotSupportedException();
        public PlaneamentoDia? PlanearDia(PlaneamentoPedido pedido) =>
            new([.. pedido.Autocarros.Select((a, i) => new AlocacaoResposta(a.AutocarroId, cais[$"{a.Categoria}{i}"]))], [], true);
        public PlaneamentoDia? PlanearDia(IReadOnlyList<AutocarroDto> autocarros) => throw new NotSupportedException();
    }

    [Fact]
    public void SoCabeSeOutroAutocarroMudarDeCais()
    {
        // P3–P8 (11–16) com Comuns; um Lisboa está no P9 (17), embora o C1 esteja livre. Um Comum novo só pode ir para
        // P3–P9: com o plano congelado não cabe; se o Lisboa passar para um C1–C4 (mesmas horas), cabe no P9.
        var ocupacoes = Ocupar(ZonaCais.Comum, 6, 540, 700, "C").Append(new OcupacaoEncaixe("L", "OP L", ZonaCais.Lisboa, 540, 700)).ToList();
        var porOrdem = ocupacoes.OrderBy(o => o.Inicio).ThenBy(o => o.Fim).ThenBy(o => o.Zona.ToString(), StringComparer.Ordinal).ThenBy(o => o.Id, StringComparer.Ordinal).ToList();
        var mapa = porOrdem.Select((o, i) => (o, i)).ToDictionary(x => $"{x.o.Zona}{x.i}", x => x.o.Zona == ZonaCais.Lisboa ? 17 : 11 + x.i);

        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, ocupacoes)], Novo(600, 620, ZonaCais.Comum, janela: 0), new PlanoFixo(mapa), Config);

        Assert.Equal(VeredictoEncaixe.CabeReorganizandoCais, r.Veredicto);
        var s = r.Sugestoes[0];
        Assert.True(s.ReorganizaCais);
        Assert.Equal(1, s.MudancasCais);
        Assert.Equal(["P9"], s.Cais);
    }

    [Fact]
    public void ReservaLotadaPorQuemSoLaPodeEstarNaoCabe()
    {
        // P1–P2 (Norte) e P3–P9 (reserva) ocupados por Nortes e Comuns: um Norte novo não cabe, nem reorganizando.
        var ocupacoes = Ocupar(ZonaCais.Comum, 7, 540, 700, "C").Concat(Ocupar(ZonaCais.Norte, 2, 540, 630, "N")).ToList();
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, ocupacoes)], Novo(600, 620, ZonaCais.Norte, janela: 0), Cais, Config);

        Assert.Equal(VeredictoEncaixe.NaoCabe, r.Veredicto);
        Assert.NotEmpty(r.Bloqueios);
        Assert.Contains("Norte", r.Bloqueios[0].Motivo);
    }

    [Fact]
    public void PortaSemCapacidadeBloqueiaAEntrada()
    {
        // Três autocarros entram às 10:00 noutras zonas; com 3 por minuto, o novo não pode entrar às 10:00.
        var ocupacoes = Ocupar(ZonaCais.Internacional, 3, 600, 610, "I").ToList();
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, ocupacoes)], Novo(600, 620, capacidade: 3), Cais, Config);

        Assert.False(r.Pedido!.CabeTodos);
        Assert.Contains("Entrada", r.Bloqueios[0].Motivo);
        Assert.NotEqual(0, r.Sugestoes[0].DeslocamentoMinutos);
    }

    [Fact]
    public void SemHorasNaoAvalia()
    {
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, [])], new NovoAutocarroEncaixe(null, null, 10, ZonaCais.Lisboa), Cais, Config);
        Assert.Equal(VeredictoEncaixe.SemDados, r.Veredicto);
    }

    [Fact]
    public void SoPartidaUsaAPermanencia()
    {
        var (inicio, fim) = EncaixeHorario.Intervalo(new NovoAutocarroEncaixe(null, 600, 15, ZonaCais.Lisboa));
        Assert.Equal((585, 600), (inicio, fim));
        var (i2, f2) = EncaixeHorario.Intervalo(new NovoAutocarroEncaixe(1430, 10, 15, ZonaCais.Lisboa));
        Assert.Equal((1430, 1450), (i2, f2));
    }

    [Fact]
    public void ModoLivreUsaQualquerCais()
    {
        // Lisboa e reserva lotadas: por região não cabe às 10:00, mas no modo livre há C5–C8 e P1–P2 livres.
        var dia = new DiaEncaixe(Dia, LisboaLotada(600, 630));
        var regiao = EncaixeHorario.Avaliar([dia], Novo(600, 620, janela: 0), Cais, Config, EsquemaEncaixe.Para(ModoEncaixe.Regiao, Config));
        var livre = EncaixeHorario.Avaliar([dia], Novo(600, 620, janela: 0), Cais, Config, EsquemaEncaixe.Para(ModoEncaixe.Livre, Config));

        Assert.NotEqual(VeredictoEncaixe.CabeComoPedido, regiao.Veredicto);
        Assert.Equal(VeredictoEncaixe.CabeComoPedido, livre.Veredicto);
        Assert.Equal("Livre", livre.Categoria);
    }

    [Fact]
    public void ModoLivreLotadoQuandoTodosOsCaisEstaoOcupados()
    {
        var todos = Ocupar(ZonaCais.Comum, Config.Operacionais.Count, 600, 630).ToList();
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, todos)], Novo(600, 620, janela: 30), Cais, Config,
            EsquemaEncaixe.Para(ModoEncaixe.Livre, Config));

        Assert.Equal(VeredictoEncaixe.CabeNoutraHora, r.Veredicto);
        Assert.All(r.Sugestoes, s => Assert.True(s.ChegadaMinutos + 20 <= 600 || s.ChegadaMinutos >= 630));
    }

    [Fact]
    public void ModoPermanenciaEscolheACategoriaPeloTempoNoCais()
    {
        var esquema = EsquemaEncaixe.Para(ModoEncaixe.Permanencia, Config);
        Assert.Equal("Rapida", esquema.CategoriaDe(ZonaCais.Lisboa, 5));
        Assert.Equal("Intermedia", esquema.CategoriaDe(ZonaCais.Lisboa, 10));
        Assert.Equal("Espera", esquema.CategoriaDe(ZonaCais.Lisboa, 11));
        // 6 + 5 + 6 cais com os 17 por omissão; as rápidas junto à saída.
        Assert.Equal([6, 5, 6], esquema.Categorias.Select(c => c.Cais.Count));
        Assert.Equal(Config.OrdemSaida[0], esquema.Categorias[0].Cais[0]);

        // Uma paragem de 3 min é "rápida": cabe num cais junto à saída.
        var r = EncaixeHorario.Avaliar([new DiaEncaixe(Dia, [])], new NovoAutocarroEncaixe(600, 603, 10, ZonaCais.Lisboa), Cais, Config, esquema);
        Assert.Equal(VeredictoEncaixe.CabeComoPedido, r.Veredicto);
        Assert.Equal("Rapida", r.Categoria);
    }
}
