namespace EfCoreAuditTrail;

/// <summary>
/// An <see cref="IAuditUserProvider"/> that always reports the same user id.
/// Useful for background jobs and other work that runs without an authenticated user,
/// for example <c>new StaticAuditUserProvider("system")</c>.
/// </summary>
/// <param name="userId">The user id recorded for every audited change. May be <c>null</c>.</param>
public sealed class StaticAuditUserProvider(string? userId) : IAuditUserProvider
{
    /// <summary>
    /// Returns the user id supplied to the constructor.
    /// </summary>
    /// <returns>The configured user id, or <c>null</c> if none was supplied.</returns>
    public string? GetCurrentUserId() => userId;
}

/// <summary>
/// An <see cref="IAuditUserProvider"/> that never resolves a user.
/// Every change is attributed to <see cref="AuditTrailOptions.AnonymousUserId"/>.
/// </summary>
public sealed class NullAuditUserProvider : IAuditUserProvider
{
    /// <summary>
    /// Shared instance. The provider is stateless, so a single instance can be reused.
    /// </summary>
    public static NullAuditUserProvider Instance { get; } = new();

    private NullAuditUserProvider()
    {
    }

    /// <summary>
    /// Always returns <c>null</c>.
    /// </summary>
    /// <returns><c>null</c>, which makes the audit trail fall back to <see cref="AuditTrailOptions.AnonymousUserId"/>.</returns>
    public string? GetCurrentUserId() => null;
}
