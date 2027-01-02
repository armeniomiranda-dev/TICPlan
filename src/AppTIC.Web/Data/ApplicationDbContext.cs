using System.Reflection;
using AppTIC.Web.Models.Domain;
using AppTIC.Web.Services;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AppTIC.Web.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    private readonly ICurrentUser _currentUser;

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, ICurrentUser currentUser)
        : base(options)
    {
        _currentUser = currentUser;
    }

    // Lidos pelos filtros globais em cada query. São propriedades (e não campos preenchidos no construtor)
    // porque o contexto pode ser criado pelo Identity antes de a autenticação do pedido estar concluída.
    private string? _userId => _currentUser.UserId;
    private bool _isAdmin => _currentUser.IsAdmin;
    private int? _operadorId => _currentUser.OperadorId;

    public DbSet<Operador> Operadores => Set<Operador>();
    public DbSet<Paragem> Paragens => Set<Paragem>();
    public DbSet<Circulacao> Circulacoes => Set<Circulacao>();
    public DbSet<CirculacaoDia> CirculacaoDias => Set<CirculacaoDia>();
    public DbSet<PercursoParagem> Percursos => Set<PercursoParagem>();
    public DbSet<Horario> Horarios => Set<Horario>();
    public DbSet<FeriadoTipo> FeriadoTipos => Set<FeriadoTipo>();
    public DbSet<Feriado> Feriados => Set<Feriado>();
    public DbSet<Calendario> Calendarios => Set<Calendario>();
    public DbSet<CalendarioHorario> CalendarioHorarios => Set<CalendarioHorario>();
    public DbSet<GtfsFeed> GtfsFeeds => Set<GtfsFeed>();
    public DbSet<Importacao> Importacoes => Set<Importacao>();
    public DbSet<ImportacaoRelatorio> ImportacaoRelatorios => Set<ImportacaoRelatorio>();
    public DbSet<PlanoOperacao> PlanosOperacao => Set<PlanoOperacao>();
    public DbSet<PlanoParteLixo> PlanoPartesLixo => Set<PlanoParteLixo>();
    public DbSet<ConfiguracaoTerminal> ConfiguracoesTerminal => Set<ConfiguracaoTerminal>();
    public DbSet<RegistoAtividade> Registos => Set<RegistoAtividade>();
    public DbSet<PedidoAlteracao> PedidosAlteracao => Set<PedidoAlteracao>();
    public DbSet<Declaracao> Declaracoes => Set<Declaracao>();
    public DbSet<DeclaracaoVersao> DeclaracaoVersoes => Set<DeclaracaoVersao>();
    public DbSet<DeclaracaoCirculacao> DeclaracaoCirculacoes => Set<DeclaracaoCirculacao>();
    public DbSet<Viatura> Viaturas => Set<Viatura>();
    public DbSet<PlanoViatura> PlanoViaturas => Set<PlanoViatura>();
    public DbSet<MatriculaD1> MatriculasD1 => Set<MatriculaD1>();
    public DbSet<MatriculaRegisto> MatriculaRegistos => Set<MatriculaRegisto>();
    public DbSet<ApiCliente> ApiClientes => Set<ApiCliente>();
    public DbSet<Alerta> Alertas => Set<Alerta>();
    public DbSet<EstadiaTerminal> EstadiasTerminal => Set<EstadiaTerminal>();
    public DbSet<EstadiaServico> EstadiaServicos => Set<EstadiaServico>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.UseOpenIddict(); // clientes OAuth 2 da API dos operadores

        // Tabelas do Identity e do OpenIddict também em snake_case (asp_net_users, ...), como as restantes.
        foreach (var entity in b.Model.GetEntityTypes())
            if (entity.GetTableName() is { } table && (table.StartsWith("AspNet") || table.StartsWith("OpenIddict")))
                entity.SetTableName(string.Concat(table.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString())));

        b.Entity<ApplicationUser>()
            .HasOne(x => x.Operador).WithMany().HasForeignKey(x => x.OperadorId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<Operador>(e =>
        {
            e.HasIndex(x => new { x.OwnerId, x.Nif }).IsUnique();
            e.Property(x => x.Ambito).HasConversion<string>().HasMaxLength(30);
            e.HasOne(x => x.Grupo).WithMany(g => g.Membros).HasForeignKey(x => x.GrupoId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Declaracao>(e =>
        {
            e.ToTable("declaracoes");
            e.HasIndex(x => new { x.Ano, x.Numero }).IsUnique();
            e.Ignore(x => x.Codigo);
            e.HasOne(x => x.Operador).WithMany().HasForeignKey(x => x.OperadorId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Anterior).WithOne(x => x.Renovacao).HasForeignKey<Declaracao>(x => x.AnteriorId).OnDelete(DeleteBehavior.SetNull);
            // Visível ao utilizador do operador quando tem (ou tinha, num ano encerrado) circulações suas, ou é o declarante.
            e.HasQueryFilter(x => _isAdmin || x.OperadorId == _operadorId || Set<Circulacao>().Any(c => c.DeclaracaoId == x.Id)
                || Set<DeclaracaoCirculacao>().Any(h => h.DeclaracaoId == x.Id));
        });

        b.Entity<DeclaracaoCirculacao>(e =>
        {
            e.ToTable("declaracao_circulacoes");
            e.HasKey(x => new { x.DeclaracaoId, x.CirculacaoId });
            e.HasOne(x => x.Declaracao).WithMany(d => d.Historico).HasForeignKey(x => x.DeclaracaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Circulacao).WithMany().HasForeignKey(x => x.CirculacaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => _isAdmin || x.Circulacao!.OperadorId == _operadorId || x.Circulacao.Operador!.GrupoId == _operadorId);
        });

        b.Entity<DeclaracaoVersao>(e =>
        {
            e.ToTable("declaracao_versoes");
            e.HasIndex(x => new { x.DeclaracaoId, x.Versao });
            e.HasOne(x => x.Declaracao).WithMany(d => d.Versoes).HasForeignKey(x => x.DeclaracaoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Paragem>(e =>
        {
            e.HasIndex(x => new { x.OwnerId, x.Codigo }).IsUnique();
            e.Property(x => x.Latitude).HasPrecision(9, 6);
            e.Property(x => x.Longitude).HasPrecision(9, 6);
        });

        b.Entity<Circulacao>(e =>
        {
            // O mesmo ID de viagem pode existir em planos de anos diferentes (e uma vez sem plano).
            e.HasIndex(x => new { x.OwnerId, x.PlanoOperacaoId, x.ViagemId }).IsUnique().AreNullsDistinct(false);
            e.HasOne(x => x.PlanoOperacao).WithMany(p => p.Circulacoes).HasForeignKey(x => x.PlanoOperacaoId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Ambito).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Categoria).HasConversion<string>().HasMaxLength(30);
            e.HasOne(x => x.Operador).WithMany(o => o.Circulacoes).HasForeignKey(x => x.OperadorId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Origem).WithMany().HasForeignKey(x => x.OrigemId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Destino).WithMany().HasForeignKey(x => x.DestinoId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.GtfsFeed).WithMany().HasForeignKey(x => x.GtfsFeedId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Importacao).WithMany(i => i.Circulacoes).HasForeignKey(x => x.ImportacaoId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Declaracao).WithMany(d => d.Circulacoes).HasForeignKey(x => x.DeclaracaoId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.IdTic);
            // Pesquisa por trip_id (tempo real): trip_ids @> ARRAY['...'].
            e.HasIndex(x => x.TripIds).HasMethod("gin");
        });

        b.Entity<Importacao>(e =>
        {
            e.ToTable("importacoes");
            e.Ignore(x => x.AnosPlano);
            e.Property(x => x.Origem).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.GtfsFeed).WithMany().HasForeignKey(x => x.GtfsFeedId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.PlanoOperacao).WithMany(p => p.Importacoes).HasForeignKey(x => x.PlanoOperacaoId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ImportacaoRelatorio>(e =>
        {
            e.ToTable("importacao_relatorios");
            e.Property(x => x.Modo).HasConversion<string>().HasMaxLength(30);
            e.HasOne(x => x.Importacao).WithMany().HasForeignKey(x => x.ImportacaoId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<PlanoOperacao>(e =>
        {
            e.ToTable("planos_operacao");
            e.HasIndex(x => new { x.Ano, x.OperadorId, x.Numero }).IsUnique();
            // No máximo um plano em vigor por ano e operador/grupo.
            e.HasIndex(x => new { x.Ano, x.OperadorId }).IsUnique().HasFilter("estado = 'EmVigor'").HasDatabaseName("ix_planos_operacao_ano_operador_em_vigor");
            e.HasOne(x => x.Operador).WithMany().HasForeignKey(x => x.OperadorId).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.Codigo);
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.EstadoAntesLixo).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Anterior).WithMany().HasForeignKey(x => x.AnteriorId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<PlanoParteLixo>(e =>
        {
            e.ToTable("plano_partes_lixo");
            e.HasOne(x => x.PlanoOperacao).WithMany().HasForeignKey(x => x.PlanoOperacaoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<CirculacaoDia>(e =>
        {
            e.HasKey(x => new { x.CirculacaoId, x.Data });
            e.HasIndex(x => x.Data);
            e.HasOne(x => x.Circulacao).WithMany(c => c.Dias).HasForeignKey(x => x.CirculacaoId).OnDelete(DeleteBehavior.Cascade);
            // Chave composta: o horário do dia tem de ser da própria circulação.
            e.HasOne(x => x.Horario).WithMany(h => h.Dias).HasForeignKey(x => new { x.HorarioId, x.CirculacaoId })
                .HasPrincipalKey(h => new { h.Id, h.CirculacaoId }).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => (_isAdmin || x.Circulacao!.OperadorId == _operadorId || x.Circulacao.Operador!.GrupoId == _operadorId)
                && (x.Circulacao!.PlanoOperacaoId == null || x.Circulacao.PlanoOperacao!.Estado == EstadoPlano.EmVigor));
        });

        b.Entity<Horario>(e =>
        {
            e.ToTable("horarios", t => t.HasCheckConstraint("ck_horarios_vigencia", "vigencia_fim >= vigencia_inicio"));
            e.HasIndex(x => new { x.CirculacaoId, x.Codigo }).IsUnique();
            e.HasIndex(x => x.TripId);
            e.Property(x => x.Calculada).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Origem).HasConversion<string>().HasMaxLength(10);
            e.HasOne(x => x.Circulacao).WithMany(c => c.Horarios).HasForeignKey(x => x.CirculacaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => (_isAdmin || x.Circulacao!.OperadorId == _operadorId || x.Circulacao.Operador!.GrupoId == _operadorId)
                && (x.Circulacao!.PlanoOperacaoId == null || x.Circulacao.PlanoOperacao!.Estado == EstadoPlano.EmVigor));
        });

        b.Entity<PercursoParagem>(e =>
        {
            e.HasKey(x => new { x.HorarioId, x.Sequencia });
            e.HasOne(x => x.Horario).WithMany(h => h.Percurso).HasForeignKey(x => x.HorarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Paragem).WithMany().HasForeignKey(x => x.ParagemId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => (_isAdmin || x.Horario!.Circulacao!.OperadorId == _operadorId || x.Horario.Circulacao.Operador!.GrupoId == _operadorId)
                && (x.Horario!.Circulacao!.PlanoOperacaoId == null || x.Horario.Circulacao.PlanoOperacao!.Estado == EstadoPlano.EmVigor));
        });

        b.Entity<FeriadoTipo>(e =>
        {
            e.ToTable("feriado_tipos");
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
            e.HasData(FeriadosRegras.Todas.Select(r => new FeriadoTipo { Id = r.Id, Descricao = r.Descricao, Tipo = r.Tipo, Municipio = r.Municipio, Dico = r.Dico }));
        });

        b.Entity<Feriado>(e =>
        {
            e.ToTable("feriados");
            e.HasIndex(x => new { x.Data, x.FeriadoTipoId }).IsUnique();
            e.HasOne(x => x.FeriadoTipo).WithMany().HasForeignKey(x => x.FeriadoTipoId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Calendario>(e =>
        {
            e.ToTable("calendarios", t => t.HasCheckConstraint("ck_calendarios_periodo", "data_fim >= data_inicio"));
            e.Property(x => x.Recorrencia).HasConversion<string>().HasMaxLength(20);
            e.HasOne(x => x.Operador).WithMany().HasForeignKey(x => x.OperadorId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<CalendarioFeriado>(e =>
        {
            e.ToTable("calendario_feriados");
            e.HasKey(x => new { x.CalendarioId, x.FeriadoTipoId });
            e.HasOne(x => x.Calendario).WithMany(c => c.Feriados).HasForeignKey(x => x.CalendarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.FeriadoTipo).WithMany().HasForeignKey(x => x.FeriadoTipoId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => _isAdmin || (_operadorId != null && (x.Calendario!.OperadorId == _operadorId || x.Calendario.Operador!.GrupoId == _operadorId)));
        });

        b.Entity<CalendarioExcecao>(e =>
        {
            e.ToTable("calendario_excecoes");
            e.HasKey(x => new { x.CalendarioId, x.Data });
            e.HasOne(x => x.Calendario).WithMany(c => c.Excecoes).HasForeignKey(x => x.CalendarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => _isAdmin || (_operadorId != null && (x.Calendario!.OperadorId == _operadorId || x.Calendario.Operador!.GrupoId == _operadorId)));
        });

        b.Entity<CalendarioHorario>(e =>
        {
            e.ToTable("calendario_horarios", t => t.HasCheckConstraint("ck_calendario_horarios_periodo", "ate >= de"));
            e.HasIndex(x => new { x.CalendarioId, x.HorarioId });
            e.HasOne(x => x.Calendario).WithMany(c => c.Horarios).HasForeignKey(x => x.CalendarioId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Horario).WithMany().HasForeignKey(x => x.HorarioId).OnDelete(DeleteBehavior.Cascade);
            // Como as circulações: as de planos substituídos ou no lixo não contam.
            e.HasQueryFilter(x => (_isAdmin || (_operadorId != null && (x.Calendario!.OperadorId == _operadorId || x.Calendario.Operador!.GrupoId == _operadorId)))
                && (x.Horario!.Circulacao!.PlanoOperacaoId == null || x.Horario.Circulacao.PlanoOperacao!.Estado == EstadoPlano.EmVigor));
        });

        b.Entity<GtfsFeed>(e =>
        {
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(30);
            e.HasIndex(x => x.Sha256);
            e.HasOne(x => x.Operador).WithMany(o => o.GtfsFeeds).HasForeignKey(x => x.OperadorId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<RegistoAtividade>(e =>
        {
            e.Property(x => x.Nivel).HasConversion<string>().HasMaxLength(10);
            e.HasIndex(x => new { x.OwnerId, x.Data });
            e.HasOne(x => x.GtfsFeed).WithMany(f => f.Registos).HasForeignKey(x => x.GtfsFeedId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<PedidoAlteracao>(e =>
        {
            e.ToTable("pedidos_alteracao");
            e.Property(x => x.Estado).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Tipo).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.Estado, x.CriadoEm });
            e.HasOne(x => x.Operador).WithMany().HasForeignKey(x => x.OperadorId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Circulacao).WithMany().HasForeignKey(x => x.CirculacaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Origem).WithMany().HasForeignKey(x => x.OrigemId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Destino).WithMany().HasForeignKey(x => x.DestinoId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Horario).WithMany().HasForeignKey(x => x.HorarioId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.PedidoPor).WithMany().HasForeignKey(x => x.PedidoPorId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => _isAdmin || x.OperadorId == _operadorId || x.Operador!.GrupoId == _operadorId);
        });

        b.Entity<PedidoDia>(e =>
        {
            e.ToTable("pedido_dias");
            e.HasKey(x => new { x.PedidoId, x.Data });
            e.HasOne(x => x.Pedido).WithMany(p => p.Dias).HasForeignKey(x => x.PedidoId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => _isAdmin || x.Pedido!.OperadorId == _operadorId || x.Pedido.Operador!.GrupoId == _operadorId);
        });

        // Simulação de operação (só Admin): frota, plano de viaturas do dia e registo das entradas no terminal.
        b.Entity<Viatura>(e =>
        {
            e.ToTable("viaturas");
            e.HasIndex(x => new { x.Matricula, x.OperadorNome }).IsUnique();
        });

        b.Entity<PlanoViatura>(e =>
        {
            e.ToTable("plano_viaturas");
            e.HasIndex(x => new { x.Data, x.CirculacaoId, x.Matricula }).IsUnique();
            e.HasIndex(x => new { x.Data, x.Matricula });
            e.Property(x => x.Origem).HasConversion<string>().HasMaxLength(10);
            e.HasOne(x => x.Circulacao).WithMany().HasForeignKey(x => x.CirculacaoId).OnDelete(DeleteBehavior.Cascade);
        });

        // Histórico das matrículas: as chaves incluem a data para se poderem converter em hypertables do TimescaleDB.
        b.Entity<MatriculaD1>(e =>
        {
            e.ToTable("matriculas_d1");
            e.HasKey(x => new { x.Data, x.CirculacaoId });
            e.HasIndex(x => new { x.OperadorId, x.Data });
            e.Property(x => x.Entrada).HasColumnType("timestamp without time zone");
            e.Property(x => x.Saida).HasColumnType("timestamp without time zone");
            e.HasQueryFilter(x => _isAdmin || Set<Operador>().Any(o => o.Id == x.OperadorId && (o.Id == _operadorId || o.GrupoId == _operadorId)));
        });

        b.Entity<MatriculaRegisto>(e =>
        {
            e.ToTable("matricula_registos");
            e.HasKey(x => new { x.Data, x.Id });
            e.Property(x => x.Acao).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Origem).HasConversion<string>().HasMaxLength(10);
            e.HasQueryFilter(x => _isAdmin || Set<Operador>().Any(o => o.Id == x.OperadorId && (o.Id == _operadorId || o.GrupoId == _operadorId)));
        });

        b.Entity<ApiCliente>(e =>
        {
            e.ToTable("api_clientes");
            e.HasIndex(x => x.ClientId).IsUnique();
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Alerta>(e =>
        {
            e.ToTable("alertas");
            e.HasIndex(x => x.CriadoEm);
        });

        b.Entity<EstadiaTerminal>(e =>
        {
            e.ToTable("estadias_terminal");
            e.HasIndex(x => new { x.Data, x.Matricula });
            e.Property(x => x.Tarifa).HasPrecision(10, 2);
            e.Ignore(x => x.NoTerminal);
        });

        b.Entity<EstadiaServico>(e =>
        {
            e.ToTable("estadia_servicos");
            e.HasIndex(x => new { x.Data, x.CirculacaoId });
            e.Property(x => x.Modo).HasConversion<string>().HasMaxLength(20);
            e.Ignore(x => x.MatriculaCoincide);
            e.HasOne(x => x.Estadia).WithMany(s => s.Servicos).HasForeignKey(x => x.EstadiaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Circulacao).WithMany().HasForeignKey(x => x.CirculacaoId).OnDelete(DeleteBehavior.SetNull);
        });

        // Segmentação por login: cada entidade com dono só é visível ao próprio dono, ou a um Admin.
        var apply = typeof(ApplicationDbContext).GetMethod(nameof(ApplyOwnerRules), BindingFlags.NonPublic | BindingFlags.Instance)!;
        foreach (var type in b.Model.GetEntityTypes().Select(t => t.ClrType).Where(t => typeof(IOwnedEntity).IsAssignableFrom(t)).ToList())
            apply.MakeGenericMethod(type).Invoke(this, [b]);

        // Os utilizadores (não Admin) veem a informação do seu operador, seja qual for o login que a criou:
        // estes filtros substituem o filtro por dono acima. Os registos de atividade continuam por login.
        b.Entity<Operador>().HasQueryFilter(x => _isAdmin || x.Id == _operadorId || x.GrupoId == _operadorId);
        // Circulações de planos substituídos ou no lixo deixam de ser visíveis (também para o Admin); a gestão dos
        // planos usa IgnoreQueryFilters.
        b.Entity<Circulacao>().HasQueryFilter(x => (_isAdmin || x.OperadorId == _operadorId || x.Operador!.GrupoId == _operadorId)
            && (x.PlanoOperacaoId == null || x.PlanoOperacao!.Estado == EstadoPlano.EmVigor));
        b.Entity<Calendario>().HasQueryFilter(x => _isAdmin || (_operadorId != null && (x.OperadorId == _operadorId || x.Operador!.GrupoId == _operadorId)));
        b.Entity<GtfsFeed>().HasQueryFilter(x => _isAdmin || x.OperadorId == _operadorId || x.Operador!.GrupoId == _operadorId);
        // Paragens: as usadas nas circulações do operador (origem, destino ou percurso).
        b.Entity<Paragem>().HasQueryFilter(x => _isAdmin
            || Set<Circulacao>().Any(c => c.OrigemId == x.Id || c.DestinoId == x.Id)
            || Set<PercursoParagem>().Any(p => p.ParagemId == x.Id));
    }

    private void ApplyOwnerRules<T>(ModelBuilder b) where T : class, IOwnedEntity
    {
        b.Entity<T>().HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<T>().HasQueryFilter(x => _isAdmin || x.OwnerId == _userId);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ApplyOwnership();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ApplyOwnership();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    private void ApplyOwnership()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<IOwnedEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                if (string.IsNullOrEmpty(entry.Entity.OwnerId))
                    entry.Entity.OwnerId = _userId ?? throw new InvalidOperationException("Não é possível criar registos sem sessão iniciada.");
                else if (!_isAdmin && _userId is not null && entry.Entity.OwnerId != _userId)
                    throw new UnauthorizedAccessException("Não pode criar registos para outro utilizador.");
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                var original = (string?)entry.OriginalValues[nameof(IOwnedEntity.OwnerId)];
                if (!_isAdmin && original != _userId)
                    throw new UnauthorizedAccessException("Não pode alterar registos de outro utilizador.");
                if (!_isAdmin && entry.Entity.OwnerId != original)
                    throw new UnauthorizedAccessException("Não pode transferir registos para outro utilizador.");
            }

            if (entry.Entity is OwnedEntity owned)
            {
                if (entry.State == EntityState.Added) owned.CriadoEm = now;
                if (entry.State is EntityState.Added or EntityState.Modified) owned.AtualizadoEm = now;
            }
        }
    }
}
