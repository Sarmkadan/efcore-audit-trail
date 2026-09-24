namespace EfCoreAuditTrail;

/// <summary>
/// Resolves the identity of the user performing the current unit of work.
/// </summary>
public interface IAuditUserProvider
{
    /// <summary>
    /// Returns the current user's identifier, or <c>null</c> when no user is associated
    /// with the current operation (background jobs, migrations, etc.).
    /// </summary>
    string? GetCurrentUserId();
}
