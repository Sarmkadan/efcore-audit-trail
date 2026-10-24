using Microsoft.EntityFrameworkCore;

namespace EfCoreAuditTrail;

/// <summary>
/// <see cref="IAuditStore"/> that persists audit entries as <see cref="AuditLogRecord"/> rows through
/// a <typeparamref name="TContext"/> created from an <see cref="IDbContextFactory{TContext}"/>.
/// </summary>
/// <remarks>
/// <para>
/// Each <see cref="SaveAsync"/> call uses a fresh context instance, so the audit write does not run on the
/// context whose <c>SaveChanges</c> is being audited and does not modify its change tracker.
/// </para>
/// <para>
/// The <typeparamref name="TContext"/> model must include <see cref="AuditLogRecord"/>, for example by
/// calling <c>modelBuilder.ApplyAuditLog(...)</c> in <c>OnModelCreating</c>.
/// </para>
/// <para>
/// Add <c>typeof(AuditLogRecord)</c> to <see cref="AuditTrailOptions.ExcludedEntityTypes"/>. The audit
/// context is normally configured with the same options as the audited context, so the
/// <see cref="AuditTrailInterceptor"/> also runs on it. Without the exclusion, each audit write would be
/// audited again and the store would recurse without end.
/// </para>
/// </remarks>
/// <typeparam name="TContext">The context type that contains the audit log table.</typeparam>
public sealed class DbContextAuditStore<TContext> : IAuditStore where TContext : DbContext
{
    private readonly IDbContextFactory<TContext> _factory;

    /// <summary>
    /// Creates a new store.
    /// </summary>
    /// <param name="factory">Factory that creates <typeparamref name="TContext"/> instances for audit writes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is <c>null</c>.</exception>
    public DbContextAuditStore(IDbContextFactory<TContext> factory)
    {
        _factory = factory ?? throw new ArgumentNullException(nameof(factory));
    }

    /// <summary>
    /// Writes the batch as <see cref="AuditLogRecord"/> rows. An empty batch is a no-op: no context is created.
    /// </summary>
    /// <param name="entries">Entries to persist. An empty list is a no-op.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the rows have been saved.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <c>null</c>.</exception>
    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (entries.Count == 0)
        {
            return Task.CompletedTask;
        }

        return WriteRecordsAsync(entries, cancellationToken);
    }

    private async Task WriteRecordsAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        var records = entries.Select(AuditLogRecord.FromEntry).ToList();

        await using var context = await _factory.CreateDbContextAsync(cancellationToken);
        context.Set<AuditLogRecord>().AddRange(records);
        await context.SaveChangesAsync(cancellationToken);
    }
}
