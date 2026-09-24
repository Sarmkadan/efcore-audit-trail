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

    /// <inheritdoc />
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException("Capture pending changes from eventData.Context.ChangeTracker.");
    }

    /// <inheritdoc />
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException("Resolve generated keys and persist captured entries via IAuditStore.");
    }

    /// <summary>
    /// Builds audit entries for all tracked entities in Added, Modified or Deleted state.
    /// </summary>
    /// <param name="context">The context being saved.</param>
    /// <returns>Entries for auditable changes; empty if nothing is auditable.</returns>
    internal IReadOnlyList<AuditEntry> CaptureChanges(DbContext context)
    {
        throw new NotImplementedException();
    }
}
