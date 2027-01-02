using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace AppTIC.Web.Tests;

public class ProblemasCirculacaoTests
{
    private sealed class Admin : ICurrentUser
    {
        public string? UserId => "admin";
        public string? UserName => "admin";
        public bool IsAdmin => true;
        public int? OperadorId => null;
        public string? IpAddress => null;
    }

    [Fact]
    public async Task CadaProblemaMostraSoAsCirculacoesEmCausa()
    {
        var hoje = new DateOnly(2026, 6, 1);
        await using var conexao = new SqliteConnection("Data Source=:memory:");
        await conexao.OpenAsync();
        await using var db = new ApplicationDbContext(
            new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conexao).UseSnakeCaseNamingConvention().Options, new Admin());
        await db.Database.EnsureCreatedAsync();
        db.Users.Add(new ApplicationUser { Id = "admin", UserName = "admin" });
        var paragem = new Paragem { Codigo = "P", Nome = "P", OwnerId = "admin" };
        Operador Op(string nome, DateOnly alvara) => new() { Designacao = nome, Nif = nome, OwnerId = "admin", AlvaraValidade = alvara };
        var bom = Op("bom", hoje.AddYears(1));

        // Circulação sem nenhum problema; cada uma das outras tem só um.
        Circulacao Nova(string id, Action<Circulacao>? estragar = null)
        {
            var h = new Horario { Codigo = "H1", Partida = new(8, 0), Percurso = [new() { Sequencia = 1, Paragem = paragem }] };
            var c = new Circulacao
            {
                ViagemId = id, OwnerId = "admin", Operador = bom, IdTic = id, DeclaracaoCapacidade = true, Autorizacao = "A",
                AutorizacaoValidade = hoje.AddYears(1), Horarios = [h], Dias = [new() { Data = hoje, Horario = h }]
            };
            estragar?.Invoke(c);
            return c;
        }
        db.Circulacoes.AddRange(
            Nova("Boa"),
            Nova(nameof(ProblemaCirculacao.SemDias), c => c.Dias.Clear()),
            Nova(nameof(ProblemaCirculacao.SemHoras), c => c.Horarios[0].Partida = null),
            Nova(nameof(ProblemaCirculacao.SemPercurso), c => c.Horarios[0].Percurso.Clear()),
            Nova(nameof(ProblemaCirculacao.SemIdTic), c => c.IdTic = null),
            Nova(nameof(ProblemaCirculacao.SemDcp), c => c.DeclaracaoCapacidade = false),
            Nova(nameof(ProblemaCirculacao.SemAutorizacao), c => c.Autorizacao = " "),
            Nova(nameof(ProblemaCirculacao.AutorizacaoExpirada), c => c.AutorizacaoValidade = hoje.AddDays(-1)),
            Nova(nameof(ProblemaCirculacao.AutorizacaoAExpirar), c => c.AutorizacaoValidade = hoje.AddDays(60)),
            Nova(nameof(ProblemaCirculacao.AlvaraExpirado), c => c.Operador = Op("exp", hoje.AddDays(-1))),
            Nova(nameof(ProblemaCirculacao.AlvaraAExpirar), c => c.Operador = Op("aexp", hoje)));
        await db.SaveChangesAsync();

        foreach (var p in Enum.GetValues<ProblemaCirculacao>())
            Assert.Equal([p.ToString()], await db.Circulacoes.Where(ProblemasCirculacao.Filtro(p, hoje)).Select(c => c.ViagemId).ToListAsync());
    }
}
