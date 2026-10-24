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
    public AuditTrailInterceptor(AuditTrailOptions options, IAuditUserProvider userProvider, IAuditStore store)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _userProvider = userProvider ?? throw new ArgumentNullException(nameof(userProvider));
        _store = store ?? throw new ArgumentNullException(nameof(store));
    }

    private List<(AuditEntry Entry, EntityEntry? Tracked)> _pending = [];

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Capture(eventData);
        return ValueTask.FromResult(result);
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData);
        return result;
    }

    private void Capture(DbContextEventData eventData)
    {
        if (eventData.Context is not null)
        {
            _pending = CaptureChanges(eventData.Context);
        }
    }

    /// <inheritdoc />
    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var entries = ResolveEntries();
            if (entries.Count > 0)
            {
                await _store.SaveAsync(entries, cancellationToken);
            }
        }
        finally
        {
            _pending = [];
        }

        return result;
    }

    /// <inheritdoc />
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        try
        {
            var entries = ResolveEntries();
            if (entries.Count > 0)
            {
                _store.SaveAsync(entries).GetAwaiter().GetResult();
            }
        }
        finally
        {
            _pending = [];
        }

        return result;
    }

    /// <inheritdoc />
    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        _pending = [];
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        _pending = [];
    }

    /// <summary>
    /// Turns the captured entries into final audit entries. Keys of inserted entities are only known
    /// after the save, so they are re-read from the tracked <see cref="EntityEntry"/>.
    /// </summary>
    private List<AuditEntry> ResolveEntries()
    {
        var entries = new List<AuditEntry>(_pending.Count);
        foreach (var (entry, tracked) in _pending)
        {
            entries.Add(entry.Operation == AuditOperation.Insert && tracked is not null
                ? WithResolvedKey(entry, tracked)
                : entry);
        }

        return entries;
    }

    private static AuditEntry WithResolvedKey(AuditEntry entry, EntityEntry tracked)
    {
        var keyProps = tracked.Metadata.FindPrimaryKey()?.Properties;
        if (keyProps is not { Count: > 0 })
            return entry;

        return new AuditEntry
        {
            Id = entry.Id,
            EntityType = entry.EntityType,
            EntityKey = BuildKey(tracked, keyProps),
            Operation = entry.Operation,
            UserId = entry.UserId,
            TimestampUtc = entry.TimestampUtc,
            Changes = entry.Changes
        };
    }

    private static string BuildKey(EntityEntry entry, IReadOnlyList<IProperty> keyProps) =>
        string.Join("|", keyProps.Select(p => entry.Property(p.Name).CurrentValue?.ToString() ?? ""));

    /// <summary>
    /// Builds audit entries for all tracked entities in Added, Modified or Deleted state.
    /// </summary>
    /// <param name="context">The context being saved.</param>
    /// <returns>
    /// Entries for auditable changes, each paired with its tracked <see cref="EntityEntry"/> for Added
    /// entities (so generated keys can be resolved after save); empty if nothing is auditable.
    /// </returns>
    internal List<(AuditEntry Entry, EntityEntry? Tracked)> CaptureChanges(DbContext context)
    {
        var entries = new List<(AuditEntry Entry, EntityEntry? Tracked)>();
        var userId = _userProvider.GetCurrentUserId() ?? _options.AnonymousUserId;

        foreach (var entityEntry in context.ChangeTracker.Entries())
        {
            if (entityEntry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            var entityType = entityEntry.Entity.GetType();
            if (_options.ExcludedEntityTypes.Contains(entityType))
                continue;

            var operation = entityEntry.State switch
            {
                EntityState.Added => AuditOperation.Insert,
                EntityState.Modified => AuditOperation.Update,
                EntityState.Deleted => AuditOperation.Delete,
                _ => throw new InvalidOperationException()
            };

            var changes = new Dictionary<string, PropertyChange>();
            if (_options.StoreDiff)
            {
                foreach (var prop in entityEntry.Properties)
                {
                    if (_options.ExcludedProperties.Contains(prop.Metadata.Name))
                        continue;

                    switch (entityEntry.State)
                    {
                        case EntityState.Added:
                            changes[prop.Metadata.Name] = new PropertyChange(null, prop.CurrentValue);
                            break;
                        case EntityState.Deleted:
                            changes[prop.Metadata.Name] = new PropertyChange(prop.OriginalValue, null);
                            break;
                        case EntityState.Modified when prop.IsModified
                            && !Equals(prop.OriginalValue, prop.CurrentValue):
                            changes[prop.Metadata.Name] = new PropertyChange(prop.OriginalValue, prop.CurrentValue);
                            break;
                    }
                }
            }

            // Entries without a primary key cannot be identified in the log, so they are not audited.
            var keyProps = entityEntry.Metadata.FindPrimaryKey()?.Properties;
            if (keyProps is not { Count: > 0 })
                continue;

            var entityKey = BuildKey(entityEntry, keyProps);

            var audit = new AuditEntry
            {
                EntityType = entityType.FullName ?? entityType.Name,
                EntityKey = entityKey,
                Operation = operation,
                UserId = userId,
                Changes = changes
            };
            entries.Add((audit, operation == AuditOperation.Insert ? entityEntry : null));
        }

        return entries;
    }
}
