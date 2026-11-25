using AppTIC.Web.Data;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace AppTIC.Web.Services;

/// <summary>
/// Planos de operação anuais por operador/grupo (TIC-Ano-Operador-Numero): escolha do plano numa importação
/// (substituir o plano do ano ou importar para o plano em vigor/selecionado), caixote de lixo e eliminação definitiva.
/// O plano geral de um ano é a soma dos planos em vigor desse ano.
/// Os planos são globais (não dependem do login): a gestão das circulações de planos fora de vigor ignora os filtros.
/// </summary>
public class PlanoOperacaoService(ApplicationDbContext db, ImportacaoService importacoes, ICurrentUser currentUser, IActivityLog log)
{
    /// <summary>Planos em vigor (opcionalmente de um ano e/ou de alguns titulares), do ano mais recente para o mais antigo.</summary>
    public Task<List<PlanoOperacao>> EmVigorAsync(int? ano = null, IReadOnlyCollection<int>? titulares = null, CancellationToken ct = default) =>
        db.PlanosOperacao.Include(p => p.Operador).IgnoreQueryFilters()
            .Where(p => p.Estado == EstadoPlano.EmVigor && (ano == null || p.Ano == ano) && (titulares == null || titulares.Contains(p.OperadorId)))
            .OrderByDescending(p => p.Ano).ThenBy(p => p.OperadorId).ToListAsync(ct);

    public Task<PlanoOperacao?> EmVigorDoTitularAsync(int ano, int titular, CancellationToken ct = default) =>
        db.PlanosOperacao.FirstOrDefaultAsync(p => p.Ano == ano && p.OperadorId == titular && p.Estado == EstadoPlano.EmVigor, ct);

    /// <summary>Titular do plano de um operador (o grupo ou o próprio operador).</summary>
    public async Task<int> TitularAsync(int operadorId, CancellationToken ct = default) =>
        await db.Operadores.IgnoreQueryFilters().Where(o => o.Id == operadorId).Select(o => o.GrupoId ?? o.Id).FirstAsync(ct);

    /// <summary>
    /// Planos já existentes onde a importação vai cair (para saber o que é novo/atualizado): vazio na substituição
    /// (são criados planos novos). Lança InvalidDataException se o plano escolhido não estiver em vigor.
    /// </summary>
    public async Task<List<int>> PlanosExistentesAsync(DestinoPlano destino, IReadOnlyCollection<int> titulares, CancellationToken ct = default)
    {
        if (destino.Modo == ModoPlano.Substituir) return [];
        if (destino.PlanoId is { } id) return [(await PlanoSelecionadoAsync(id, null, ct)).Id];
        return (await EmVigorAsync(destino.Ano, titulares, ct)).Select(p => p.Id).ToList();
    }

    /// <summary>
    /// Plano de destino de um titular. Substituir: cria o plano TIC-Ano-Operador-(n+1) e passa o plano em vigor desse
    /// titular e ano a "Substituído". Importar: o plano selecionado ou, sem seleção, o plano em vigor do titular no ano
    /// (criado se ainda não existir). Grava (SaveChanges) na transação do chamador.
    /// </summary>
    public async Task<PlanoOperacao> ResolverAsync(DestinoPlano destino, int titular, string motivo, CancellationToken ct = default)
    {
        if (destino.Modo == ModoPlano.ImportarNoSelecionado)
        {
            if (destino.PlanoId is { } id) return await PlanoSelecionadoAsync(id, titular, ct);
            if (await EmVigorDoTitularAsync(destino.Ano, titular, ct) is { } emVigor) return emVigor;
        }
        return await NovoAsync(destino.Ano, titular, motivo, ct);
    }

    private async Task<PlanoOperacao> PlanoSelecionadoAsync(int id, int? titular, CancellationToken ct)
    {
        var plano = await db.PlanosOperacao.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new InvalidDataException("Escolha o plano de operação para onde importar.");
        if (plano.Estado != EstadoPlano.EmVigor)
            throw new InvalidDataException($"O plano {plano.Codigo} não está em vigor ({plano.Estado}).");
        if (titular is not null && plano.OperadorId != titular)
            throw new InvalidDataException($"O plano {plano.Codigo} é de outro operador/grupo.");
        return plano;
    }

    private async Task<PlanoOperacao> NovoAsync(int ano, int titular, string motivo, CancellationToken ct)
    {
        if (ano is < 2000 or > 2100) throw new InvalidDataException($"Ano inválido: {ano}.");
        var anterior = await EmVigorDoTitularAsync(ano, titular, ct);
        var ultimo = await db.PlanosOperacao.Where(p => p.Ano == ano && p.OperadorId == titular).MaxAsync(p => (int?)p.Numero, ct) ?? 0;
        var plano = new PlanoOperacao
        {
            Ano = ano, OperadorId = titular, Numero = ultimo + 1, Estado = EstadoPlano.EmVigor, Anterior = anterior,
            CriadoPor = currentUser.UserName, Descricao = Truncar(motivo, 500)
        };
        if (anterior is not null)
        {
            anterior.Estado = EstadoPlano.Substituido;
            anterior.SubstituidoEm = DateTime.UtcNow;
            // O índice "um em vigor por ano e titular" exige gravar a substituição antes de inserir o novo plano.
            await db.SaveChangesAsync(ct);
        }
        db.PlanosOperacao.Add(plano);
        await db.SaveChangesAsync(ct);
        await log.LogAsync(CategoriaRegisto.Plano, "Novo plano",
            $"Plano {plano.Codigo} criado ({motivo})" + (anterior is null ? "." : $"; substitui o plano {anterior.Codigo}."));
        return plano;
    }

    /// <summary>
    /// Escolha do plano para o formulário de importação. <paramref name="titulares"/>: o operador/grupo do feed GTFS
    /// (um) ou os da folha Excel (vários: cada um vai para o seu plano). Por omissão importa para os planos em vigor do
    /// ano sugerido (criados se não existirem).
    /// </summary>
    public async Task<DestinoPlanoVm> EscolhaAsync(ModoPlano? modo, int? ano, int? planoId, PlanoOperacao? fixo, int? anoFixo,
        int anoSugerido, IReadOnlyCollection<int> titulares, bool variosTitulares, CancellationToken ct = default)
    {
        var vm = new DestinoPlanoVm { VariosTitulares = variosTitulares, AnoFixo = fixo?.Ano ?? anoFixo };
        if (fixo is not null)
        {
            (vm.Fixo, vm.Modo, vm.PlanoId, vm.Ano) = (fixo, ModoPlano.ImportarNoSelecionado, fixo.Id, fixo.Ano);
            return vm;
        }
        vm.EmVigor = await EmVigorAsync(null, titulares, ct);
        var escolhido = planoId is null || variosTitulares ? null : vm.EmVigor.FirstOrDefault(p => p.Id == planoId);
        vm.Ano = anoFixo ?? escolhido?.Ano ?? ano ?? anoSugerido;
        vm.Modo = anoFixo is not null ? ModoPlano.ImportarNoSelecionado : modo ?? ModoPlano.ImportarNoSelecionado;
        var doAno = vm.EmVigor.Where(p => p.Ano == vm.Ano).ToList();
        if (vm.Modo == ModoPlano.ImportarNoSelecionado && !variosTitulares)
        {
            // Um só titular: o plano escolhido (de qualquer ano) ou o em vigor do ano; sem nenhum, cria-se.
            var plano = escolhido ?? doAno.FirstOrDefault()
                ?? (modo == ModoPlano.ImportarNoSelecionado && anoFixo is null ? vm.EmVigor.FirstOrDefault() : null);
            vm.PlanoId = plano?.Id;
            if (plano is not null) vm.Ano = plano.Ano;
        }
        vm.Afetados = vm.Modo == ModoPlano.Substituir ? doAno : vm.PlanoId is null ? doAno : vm.EmVigor.Where(p => p.Id == vm.PlanoId).ToList();
        vm.Novos = vm.Modo == ModoPlano.Substituir ? titulares.Count
            : vm.PlanoId is not null ? 0 : titulares.Count(t => doAno.All(p => p.OperadorId != t));
        if (titulares.Count == 1)
        {
            var t = titulares.First();
            var ultimo = await db.PlanosOperacao.Where(p => p.Ano == vm.Ano && p.OperadorId == t).MaxAsync(p => (int?)p.Numero, ct) ?? 0;
            vm.NovoCodigo = PlanoOperacao.Formatar(vm.Ano, t, ultimo + 1);
        }
        return vm;
    }

    /// <summary>Circulações candidatas a serem atualizadas numa importação: as dos planos indicados e as antigas sem plano (que passam para o plano).</summary>
    public static async Task<Dictionary<string, Circulacao>> CirculacoesDoPlanoAsync(IQueryable<Circulacao> origem,
        IReadOnlyCollection<int> planoIds, CancellationToken ct = default)
    {
        var lista = await origem.Where(c => c.PlanoOperacaoId == null || planoIds.Contains(c.PlanoOperacaoId.Value)).ToListAsync(ct);
        // Se existir a mesma viagem num plano e sem plano, fica a do plano.
        return lista.GroupBy(c => c.ViagemId).ToDictionary(g => g.Key, g => g.OrderBy(c => c.PlanoOperacaoId is null ? 1 : 0).First());
    }

    /// <summary>Limita um intervalo de datas ao ano do plano (1 jan – 31 dez).</summary>
    public static (DateOnly Inicio, DateOnly Fim) LimitarAoAno(int ano, DateOnly? inicio, DateOnly? fim)
    {
        var (i, f) = (PlanoOperacao.InicioAno(ano), PlanoOperacao.FimAno(ano));
        return (inicio is { } a && a > i ? a : i, fim is { } b && b < f ? b : f);
    }

    /// <summary>
    /// Plano em vigor para uma circulação criada à mão: o do operador/grupo no ano do primeiro dia de circulação
    /// (ou no ano atual), se existir. Sem plano em vigor, a circulação fica sem plano.
    /// </summary>
    public async Task<int?> PlanoParaCirculacaoManualAsync(int operadorId, DateOnly? primeiroDia, CancellationToken ct = default)
    {
        var titular = await TitularAsync(operadorId, ct);
        var ano = (primeiroDia ?? DateOnly.FromDateTime(DateTime.Today)).Year;
        return (await EmVigorDoTitularAsync(ano, titular, ct))?.Id;
    }

    // ---- Caixote de lixo ----

    /// <summary>Move o plano para o lixo: as suas circulações deixam de ser visíveis, mas nada é apagado.</summary>
    public async Task MoverParaLixoAsync(PlanoOperacao plano, CancellationToken ct = default)
    {
        if (plano.Estado == EstadoPlano.Lixo) return;
        plano.EstadoAntesLixo = plano.Estado;
        plano.Estado = EstadoPlano.Lixo;
        plano.ApagadoEm = DateTime.UtcNow;
        plano.ApagadoPor = currentUser.UserName;
        await db.SaveChangesAsync(ct);
        var n = await ContarCirculacoesAsync(plano.Id, ct);
        await log.LogAsync(CategoriaRegisto.Plano, "Apagar (lixo)",
            $"Plano {plano.Codigo} movido para o lixo ({n} circulação(ões) deixam de estar visíveis). Pode ser restaurado.", NivelRegisto.Aviso);
    }

    /// <summary>Restaura do lixo: volta a estar em vigor se o titular não tiver outro plano em vigor nesse ano; senão fica "Substituído".</summary>
    public async Task<EstadoPlano> RestaurarAsync(PlanoOperacao plano, CancellationToken ct = default)
    {
        if (plano.Estado != EstadoPlano.Lixo) return plano.Estado;
        var outro = await EmVigorDoTitularAsync(plano.Ano, plano.OperadorId, ct);
        plano.Estado = plano.EstadoAntesLixo == EstadoPlano.EmVigor && outro is null ? EstadoPlano.EmVigor : EstadoPlano.Substituido;
        plano.EstadoAntesLixo = null;
        plano.ApagadoEm = null;
        plano.ApagadoPor = null;
        await db.SaveChangesAsync(ct);
        await log.LogAsync(CategoriaRegisto.Plano, "Restaurar",
            $"Plano {plano.Codigo} restaurado do lixo como \"{plano.Estado}\""
            + (outro is not null ? $" (o operador já tem o plano {outro.Codigo} em vigor em {plano.Ano})." : "."));
        return plano.Estado;
    }

    /// <summary>
    /// Apaga definitivamente um plano do lixo: as suas circulações (com calendário, percurso, horas e pedidos) e as
    /// importações GTFS do plano (com ficheiros). As importações Excel mantêm-se (podem ter circulações de outros planos).
    /// </summary>
    public async Task<int> EliminarDefinitivamenteAsync(PlanoOperacao plano, CancellationToken ct = default)
    {
        if (plano.Estado != EstadoPlano.Lixo)
            throw new InvalidOperationException("Só se apagam definitivamente planos que estão no lixo.");
        var lotes = await db.Importacoes.IgnoreQueryFilters().Where(i => i.PlanoOperacaoId == plano.Id).ToListAsync(ct);
        var ficheiros = lotes.Select(importacoes.CaminhoCompleto).Where(p => p is not null).Select(p => p!).ToList();
        int circulacoes;
        await using (var tx = await db.Database.BeginTransactionAsync(ct))
        {
            circulacoes = await db.Circulacoes.IgnoreQueryFilters().Where(c => c.PlanoOperacaoId == plano.Id).ExecuteDeleteAsync(ct);
            await db.Importacoes.IgnoreQueryFilters().Where(i => i.PlanoOperacaoId == plano.Id).ExecuteDeleteAsync(ct);
            await db.PlanosOperacao.Where(p => p.AnteriorId == plano.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.AnteriorId, (int?)null), ct);
            db.PlanosOperacao.Remove(plano);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        }
        foreach (var f in ficheiros.Where(File.Exists)) File.Delete(f);
        await log.LogAsync(CategoriaRegisto.Plano, "Apagar definitivamente",
            $"Plano {plano.Codigo} apagado definitivamente: {circulacoes} circulação(ões) e {lotes.Count} importação(ões) GTFS. As paragens e os operadores mantêm-se.",
            NivelRegisto.Aviso);
        return circulacoes;
    }

    public Task<int> ContarCirculacoesAsync(int planoId, CancellationToken ct = default) =>
        db.Circulacoes.IgnoreQueryFilters().CountAsync(c => c.PlanoOperacaoId == planoId, ct);

    private static string? Truncar(string? s, int max) => s is null || s.Length <= max ? s : s[..max];
}
