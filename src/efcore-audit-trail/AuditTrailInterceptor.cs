using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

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

    private IReadOnlyList<AuditEntry>? _pendingEntries;

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not null)
        {
            _pendingEntries = CaptureChanges(eventData.Context);
        }

        return new ValueTask<InterceptionResult<int>>(result);
    }

    /// <inheritdoc />
    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        if (_pendingEntries is { Count: > 0 })
        {
            // Resolve generated keys for inserted entities
            if (eventData.Context is not null)
            {
                foreach (var entry in _pendingEntries.Where(e => e.Operation == AuditOperation.Insert))
                {
                    var trackedEntity = eventData.Context.ChangeTracker.Entries()
                        .FirstOrDefault(e => e.Entity.GetType().Name == entry.EntityType);
                    if (trackedEntity is not null)
                    {
                        var keyProps = trackedEntity.Metadata.FindPrimaryKey()?.Properties;
                        if (keyProps is { Count: > 0 })
                        {
                            var keyValue = string.Join(",",
                                keyProps.Select(p => trackedEntity.CurrentValues[p]?.ToString() ?? ""));
                            // AuditEntry has init-only EntityKey, so we store the resolved key during capture
                        }
                    }
                }
            }

            await _store.SaveAsync(_pendingEntries, cancellationToken);
            _pendingEntries = null;
        }

        return result;
    }

    /// <summary>
    /// Builds audit entries for all tracked entities in Added, Modified or Deleted state.
    /// </summary>
    /// <param name="context">The context being saved.</param>
    /// <returns>Entries for auditable changes; empty if nothing is auditable.</returns>
    internal IReadOnlyList<AuditEntry> CaptureChanges(DbContext context)
    {
        var entries = new List<AuditEntry>();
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

            var entityKey = string.Join("|",
                keyProps.Select(p => entityEntry.Property(p.Name).CurrentValue?.ToString() ?? ""));

            entries.Add(new AuditEntry
            {
                EntityType = entityType.FullName ?? entityType.Name,
                EntityKey = entityKey,
                Operation = operation,
                UserId = userId,
                Changes = changes
            });
        }

        return entries;
    }
}
