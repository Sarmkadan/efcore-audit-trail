namespace EfCoreAuditTrail;

/// <summary>
/// Configuration for the audit trail interceptor.
/// </summary>
public sealed class AuditTrailOptions
{
    /// <summary>Name of the table audit entries are written to by the default store. Default: <c>AuditLog</c>.</summary>
    public string TableName { get; set; } = "AuditLog";

    /// <summary>Whether to capture per-property old/new values. Default: <c>true</c>.</summary>
    public bool StoreDiff { get; set; } = true;

    /// <summary>Property names that are never recorded (e.g. password hashes).</summary>
    public ISet<string> ExcludedProperties { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Entity CLR types that are never audited.</summary>
    public ISet<Type> ExcludedEntityTypes { get; } = new HashSet<Type>();

    /// <summary>Fallback user id used when <see cref="IAuditUserProvider"/> returns <c>null</c>.</summary>
    public string? AnonymousUserId { get; set; }
}
