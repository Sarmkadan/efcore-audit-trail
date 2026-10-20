using Microsoft.EntityFrameworkCore;

namespace EfCoreAuditTrail;

/// <summary>
/// Registration helpers for wiring the audit trail into a <see cref="DbContext"/>.
/// </summary>
public static class DbContextOptionsBuilderExtensions
{
    /// <summary>
    /// Adds the <see cref="AuditTrailInterceptor"/> to the context.
    /// </summary>
    /// <param name="builder">Options builder.</param>
    /// <param name="userProvider">Resolves the current user.</param>
    /// <param name="store">Destination for audit entries.</param>
    /// <param name="configure">Optional configuration callback.</param>
    /// <returns>The same builder for chaining.</returns>
    public static DbContextOptionsBuilder UseAuditTrail(
        this DbContextOptionsBuilder builder,
        IAuditUserProvider userProvider,
        IAuditStore store,
        Action<AuditTrailOptions>? configure = null)
    {
        var options = new AuditTrailOptions();
        configure?.Invoke(options);
        builder.AddInterceptors(new AuditTrailInterceptor(options, userProvider, store));
        return builder;
    }
}
