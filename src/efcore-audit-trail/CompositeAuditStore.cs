namespace EfCoreAuditTrail;

/// <summary>
/// An <see cref="IAuditStore"/> that fans each batch out to several inner stores.
/// </summary>
/// <remarks>
/// Inner stores are invoked sequentially, in registration order, never in parallel. This keeps
/// stores that share a <c>DbContext</c> safe to use together.
/// A failure in one store propagates to the caller and stops the remaining stores; stores that
/// already completed are not rolled back.
/// </remarks>
public sealed class CompositeAuditStore : IAuditStore
{
    private readonly IAuditStore[] _stores;

    /// <summary>
    /// Creates a composite store that forwards to <paramref name="stores"/> in the given order.
    /// </summary>
    /// <param name="stores">Inner stores. Materialized once at construction time.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> contains a <c>null</c> element.</exception>
    public CompositeAuditStore(IEnumerable<IAuditStore> stores)
    {
        ArgumentNullException.ThrowIfNull(stores);

        _stores = stores.ToArray();

        if (Array.IndexOf(_stores, null) >= 0)
        {
            throw new ArgumentException("Inner stores must not contain null elements.", nameof(stores));
        }
    }

    /// <summary>
    /// Creates a composite store that forwards to <paramref name="stores"/> in the given order.
    /// </summary>
    /// <param name="stores">Inner stores.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stores"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stores"/> contains a <c>null</c> element.</exception>
    public CompositeAuditStore(params IAuditStore[] stores)
        : this((IEnumerable<IAuditStore>)stores)
    {
    }

    /// <summary>
    /// The inner stores, in the order they are invoked.
    /// </summary>
    public IReadOnlyList<IAuditStore> Stores => _stores;

    /// <summary>
    /// Passes the batch to each inner store in turn, awaiting each before starting the next.
    /// </summary>
    /// <remarks>
    /// If an inner store throws, the exception propagates and the remaining stores are not called.
    /// An empty batch returns without calling any inner store.
    /// </remarks>
    /// <param name="entries">Entries to persist. An empty list is a no-op.</param>
    /// <param name="cancellationToken">Cancellation token, passed unchanged to every inner store.</param>
    /// <returns>A task that completes when every inner store has completed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <c>null</c>.</exception>
    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (entries.Count == 0)
        {
            return Task.CompletedTask;
        }

        return SaveToStoresAsync(entries, cancellationToken);
    }

    private async Task SaveToStoresAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        foreach (var store in _stores)
        {
            await store.SaveAsync(entries, cancellationToken).ConfigureAwait(false);
        }
    }
}
