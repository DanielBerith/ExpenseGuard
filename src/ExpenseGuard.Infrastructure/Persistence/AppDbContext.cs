using ExpenseGuard.Application.Abstractions;
using ExpenseGuard.Application.Common;
using ExpenseGuard.Domain.Auditing;
using ExpenseGuard.Domain.Categories;
using ExpenseGuard.Domain.Claims;
using ExpenseGuard.Domain.Common;
using ExpenseGuard.Domain.Employees;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ExpenseGuard.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext, IAppDbContext
{
    private const int SqliteUniqueConstraintFailed = 2067;

    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUser _currentUser;
    private readonly IDomainEventDispatcher _dispatcher;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        TimeProvider timeProvider,
        ICurrentUser currentUser,
        IDomainEventDispatcher dispatcher)
        : base(options)
    {
        _timeProvider = timeProvider;
        _currentUser = currentUser;
        _dispatcher = dispatcher;
    }

    public DbSet<Employee> Employees => Set<Employee>();

    public DbSet<ExpenseCategory> Categories => Set<ExpenseCategory>();

    public DbSet<ExpenseClaim> Claims => Set<ExpenseClaim>();

    public DbSet<ExpenseLine> ExpenseLines => Set<ExpenseLine>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>
    /// Saves the changes, writes an audit entry for every inserted, updated or deleted entity in the
    /// same transaction, and then dispatches the domain events raised by the saved aggregates.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();
        IncrementVersions();
        var pendingAudit = AuditTrail.Capture(ChangeTracker, _currentUser.Name, _timeProvider.GetUtcNow());
        var domainEvents = TakeDomainEvents();

        int written;
        var transaction = Database.CurrentTransaction is null
            ? await Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            written = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            if (pendingAudit.Count > 0)
            {
                AuditEntries.AddRange(pendingAudit.Select(p => p.ToAuditEntry()));
                await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            }

            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new ConcurrencyConflictException(exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteUniqueConstraintFailed })
        {
            throw new ConflictException("A record with the same unique value already exists.", exception);
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }

        await _dispatcher.DispatchAsync(domainEvents, cancellationToken);
        return written;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync so that audit entries and domain events are handled.");

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite cannot compare or order DateTimeOffset values; storing them as ticks keeps both working.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<DateTimeOffsetToBinaryConverter>();
        configurationBuilder.Properties<decimal>().HavePrecision(18, 4);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        var aggregateTypes = modelBuilder.Model.GetEntityTypes()
            .Where(t => typeof(AggregateRoot).IsAssignableFrom(t.ClrType))
            .Select(t => t.ClrType)
            .ToList();
        foreach (var type in aggregateTypes)
        {
            modelBuilder.Entity(type).Ignore(nameof(AggregateRoot.DomainEvents));
            modelBuilder.Entity(type).Property(nameof(AggregateRoot.Version)).IsConcurrencyToken();
        }
    }

    private void IncrementVersions()
    {
        foreach (var entry in ChangeTracker.Entries<AggregateRoot>().Where(e => e.State == EntityState.Modified))
        {
            var version = entry.Property(a => a.Version);
            version.CurrentValue = version.OriginalValue + 1;
        }
    }

    private List<IDomainEvent> TakeDomainEvents()
    {
        var aggregates = ChangeTracker.Entries<AggregateRoot>()
            .Select(e => e.Entity)
            .Where(a => a.DomainEvents.Count > 0)
            .ToList();
        var events = aggregates.SelectMany(a => a.DomainEvents).ToList();
        aggregates.ForEach(a => a.ClearDomainEvents());
        return events;
    }
}
