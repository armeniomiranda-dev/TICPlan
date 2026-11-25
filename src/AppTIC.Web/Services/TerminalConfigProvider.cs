using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.Terminal;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>Configuração do terminal em vigor (cais operacionais e matriz de tempos) para os modelos de simulação.</summary>
public interface ITerminalConfigProvider
{
    ConfigTerminal Atual { get; }

    /// <summary>A configuração foi alterada no backoffice: volta a ser lida da base de dados no próximo pedido.</summary>
    void Invalidar();
}

/// <summary>Lê a configuração da base de dados uma vez e guarda-a em memória até ser alterada no backoffice.</summary>
public class TerminalConfigProvider(IServiceScopeFactory scopes, ILogger<TerminalConfigProvider> logger) : ITerminalConfigProvider
{
    private readonly Lock _lock = new();
    private ConfigTerminal? _atual;

    public ConfigTerminal Atual
    {
        get
        {
            if (_atual is { } atual) return atual;
            lock (_lock)
                return _atual ??= Ler();
        }
    }

    public void Invalidar()
    {
        lock (_lock) _atual = null;
    }

    private ConfigTerminal Ler()
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var linha = db.ConfiguracoesTerminal.AsNoTracking().FirstOrDefault(c => c.Id == ConfiguracaoTerminal.IdUnico);
            return linha is null ? ConfigTerminal.Omissao : DeLinha(linha);
        }
        catch (Exception erro)
        {
            // Base de dados indisponível ou ainda sem a tabela: a simulação continua com os valores por omissão.
            logger.LogWarning(erro, "Não foi possível ler a configuração do terminal; usam-se os valores por omissão.");
            return ConfigTerminal.Omissao;
        }
    }

    public static ConfigTerminal DeLinha(ConfiguracaoTerminal linha) => new(
        ConfigTerminal.LerLista(linha.CaisOperacionais),
        new ParametrosTerminal(linha.VelocidadeFrenteKmH, linha.VelocidadeMarchaAtrasKmH, linha.TempoFixoMarchaAtrasSegundos,
            linha.PercursoMarchaAtrasMetros, linha.DistanciaEntradaCanalMetros),
        PlantaTerminal.AliasDeJson(linha.AliasCais));
}
