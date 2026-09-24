namespace EfCoreAuditTrail;

/// <summary>
/// Persists audit entries. Implementations may write to the same <c>DbContext</c>,
/// a separate database, a message queue or a file.
/// </summary>
public interface IAuditStore
{
    /// <summary>
    /// Persists a batch of audit entries produced by a single <c>SaveChanges</c> call.
    /// </summary>
    /// <param name="entries">Entries to persist. Never empty.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default);
}
