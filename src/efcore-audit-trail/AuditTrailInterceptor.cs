using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace EfCoreAuditTrail;

/// <summary>
/// EF Core <see cref="SaveChangesInterceptor"/> that inspects the change tracker before
/// <c>SaveChanges</c>, builds <see cref="AuditEntry"/> records with user and diff information,
/// and hands them to an <see cref="IAuditStore"/> after the save succeeds.
/// </summary>
public sealed class AuditTrailInterceptor : SaveChangesInterceptor
{
    private readonly AuditTrailOptions _options;
    private readonly IAuditUserProvider _userProvider;
    private readonly IAuditStore _store;

    /// <summary>
    /// Creates a new interceptor.
    /// </summary>
    /// <param name="options">Audit configuration.</param>
    /// <param name="userProvider">Resolves the current user.</param>
    /// <param name="store">Destination for audit entries.</param>
    /// <exception cref="ArgumentNullException">
    /// Any of <paramref name="options"/>, <paramref name="userProvider"/> or <paramref name="store"/> is <c>null</c>.
    /// </exception>
    public AuditTrailInterceptor(AuditTrailOptions options, IAuditUserProvider userProvider, IAuditStore store)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _userProvider = userProvider ?? throw new ArgumentNullException(nameof(userProvider));
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    // One batch per saving context, so interceptors shared between contexts (pooled or singleton
    // options) and nested saves on other contexts do not overwrite each other's captured changes.
    private readonly ConditionalWeakTable<DbContext, List<(AuditEntry Entry, EntityEntry? Tracked)>> _pending = new();

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="eventData"/> is <c>null</c>.</exception>
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Capture(eventData);
        return ValueTask.FromResult(result);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="eventData"/> is <c>null</c>.</exception>
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        Capture(eventData);
        return result;
    }

    private void Capture(DbContextEventData eventData)
    {
        // A null context means there is nothing to audit for this save.
        if (eventData.Context is null)
        {
            return;
        }

        _pending.AddOrUpdate(eventData.Context, CaptureChanges(eventData.Context));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="eventData"/> is <c>null</c>.</exception>
    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        var context = eventData.Context;
        if (context is null)
        {
            return result;
        }

        try
        {
            if (_pending.TryGetValue(context, out var pending))
            {
                var entries = ResolveEntries(pending);
                if (entries.Count > 0)
                {
                    await _store.SaveAsync(entries, cancellationToken);
                }
            }
        }
        finally
        {
            _pending.Remove(context);
        }

        return result;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="eventData"/> is <c>null</c>.</exception>
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        ArgumentNullException.ThrowIfNull(eventData);
        var context = eventData.Context;
        if (context is null)
        {
            return result;
        }

        try
        {
            if (_pending.TryGetValue(context, out var pending))
            {
                var entries = ResolveEntries(pending);
                if (entries.Count > 0)
                {
                    _store.SaveAsync(entries).GetAwaiter().GetResult();
                }
            }
        }
        finally
        {
            _pending.Remove(context);
        }

        return result;
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            _pending.Remove(eventData.Context);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context is not null)
        {
            _pending.Remove(eventData.Context);
        }
    }

    /// <summary>
    /// Turns the captured entries into final audit entries. Keys of inserted entities are only known
    /// after the save, so they are re-read from the tracked <see cref="EntityEntry"/>.
    /// </summary>
    private static List<AuditEntry> ResolveEntries(List<(AuditEntry Entry, EntityEntry? Tracked)> pending)
    {
        var entries = new List<AuditEntry>(pending.Count);
        foreach (var (entry, tracked) in pending)
        {
            entries.Add(entry.Operation == AuditOperation.Insert && tracked is not null
                ? WithResolvedKey(entry, tracked)
                : entry);
        }

        return entries;
    }

    private static AuditEntry WithResolvedKey(AuditEntry entry, EntityEntry tracked)
    {
        if (tracked.Metadata.FindPrimaryKey() is null)
            return entry;

        return new AuditEntry
        {
            Id = entry.Id,
            EntityType = entry.EntityType,
            EntityKey = EntityKeySerializer.Serialize(tracked),
            Operation = entry.Operation,
            UserId = entry.UserId,
            TimestampUtc = entry.TimestampUtc,
            Changes = ResolveInsertChanges(entry.Changes, tracked)
        };
    }

    /// <summary>
    /// Replaces the captured insert values with the values present after the save, so database-generated
    /// keys, defaults, computed columns and row versions are recorded instead of EF's temporary values.
    /// </summary>
    private static IReadOnlyDictionary<string, PropertyChange> ResolveInsertChanges(
        IReadOnlyDictionary<string, PropertyChange> captured,
        EntityEntry tracked)
    {
        var resolved = new Dictionary<string, PropertyChange>(captured.Count, StringComparer.Ordinal);
        foreach (var (name, change) in captured)
        {
            resolved[name] = new PropertyChange(change.OldValue, ReadCurrentValue(tracked, name));
        }

        return resolved;
    }

    // Complex members are captured under dotted paths ("Address.City"), which EntityEntry.Property cannot resolve.
    private static object? ReadCurrentValue(EntityEntry tracked, string name)
    {
        var segments = name.Split('.');
        if (segments.Length == 1)
            return tracked.Property(name).CurrentValue;

        var complex = tracked.ComplexProperty(segments[0]);
        for (var i = 1; i < segments.Length - 1; i++)
        {
            complex = complex.ComplexProperty(segments[i]);
        }

        return complex.Property(segments[^1]).CurrentValue;
    }

    /// <summary>
    /// Builds audit entries for all tracked entities in Added, Modified or Deleted state.
    /// </summary>
    /// <param name="context">The context being saved.</param>
    /// <returns>
    /// Entries for auditable changes, each paired with its tracked <see cref="EntityEntry"/> for Added
    /// entities (so generated keys can be resolved after save); empty if nothing is auditable.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <c>null</c>.</exception>
    internal List<(AuditEntry Entry, EntityEntry? Tracked)> CaptureChanges(DbContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var entries = new List<(AuditEntry Entry, EntityEntry? Tracked)>();
        var userId = _userProvider.GetCurrentUserId() ?? _options.AnonymousUserId;

        foreach (var entityEntry in context.ChangeTracker.Entries())
        {
            if (entityEntry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            // Audit records are never audited, whatever the options say; otherwise every audit write
            // would produce another audit row.
            var clrType = entityEntry.Metadata.ClrType;
            if (clrType == typeof(AuditLogRecord))
                continue;

            // Metadata.ClrType is the mapped type, so change-tracking and lazy-loading proxies match their base type.
            if (_options.ExcludedEntityTypes.Contains(clrType))
                continue;

            var operation = entityEntry.State switch
            {
                EntityState.Added => AuditOperation.Insert,
                EntityState.Modified => AuditOperation.Update,
                EntityState.Deleted => AuditOperation.Delete,
                _ => throw new InvalidOperationException()
            };

            var changes = PropertyDiffBuilder.Build(entityEntry, operation, _options);

            // Entries without a primary key cannot be identified in the log, so they are not audited.
            if (entityEntry.Metadata.FindPrimaryKey() is null)
                continue;

            var audit = new AuditEntry
            {
                // The EF model name: the CLR full name for regular types, a distinct name for shared-type entities.
                EntityType = entityEntry.Metadata.Name,
                EntityKey = EntityKeySerializer.Serialize(entityEntry),
                Operation = operation,
                UserId = userId,
                Changes = changes
            };
            entries.Add((audit, operation == AuditOperation.Insert ? entityEntry : null));
        }

        return entries;
    }
}
