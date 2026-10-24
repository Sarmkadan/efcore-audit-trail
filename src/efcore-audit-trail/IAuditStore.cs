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
    /// <remarks>
    /// Implementations must treat an empty list as a no-op with no side effects.
    /// </remarks>
    /// <param name="entries">Entries to persist. May be empty, in which case nothing is written.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the entries have been persisted.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <c>null</c>.</exception>
    Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default);
}
