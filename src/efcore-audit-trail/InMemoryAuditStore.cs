namespace EfCoreAuditTrail;

/// <summary>
/// An <see cref="IAuditStore"/> that keeps every received <see cref="AuditEntry"/> in memory.
/// Intended for tests and demos only; entries are lost when the process exits and the
/// collection is unbounded.
/// </summary>
public sealed class InMemoryAuditStore : IAuditStore
{
    private readonly object _lock = new();
    private readonly List<AuditEntry> _entries = [];

    /// <summary>
    /// Snapshot of all audit entries received so far, in arrival order.
    /// </summary>
    public IReadOnlyList<AuditEntry> Entries
    {
        get
        {
            lock (_lock)
            {
                return _entries.ToArray();
            }
        }
    }

    /// <summary>
    /// Removes all stored audit entries.
    /// </summary>
    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
        }
    }

    /// <summary>
    /// Appends the batch to <see cref="Entries"/>. An empty batch is a no-op.
    /// </summary>
    /// <param name="entries">Entries to persist. An empty list returns without changing the store.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A completed task.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is canceled.</exception>
    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (entries.Count == 0)
        {
            return Task.CompletedTask;
        }

        cancellationToken.ThrowIfCancellationRequested();

        lock (_lock)
        {
            _entries.AddRange(entries);
        }

        return Task.CompletedTask;
    }
}
