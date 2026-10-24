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

    /// <inheritdoc />
    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_lock)
        {
            _entries.AddRange(entries);
        }

        return Task.CompletedTask;
    }
}
