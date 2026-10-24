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
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/>, <paramref name="userProvider"/> or <paramref name="store"/> is <c>null</c>.
    /// </exception>
    public static DbContextOptionsBuilder UseAuditTrail(
        this DbContextOptionsBuilder builder,
        IAuditUserProvider userProvider,
        IAuditStore store,
        Action<AuditTrailOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(userProvider);
        ArgumentNullException.ThrowIfNull(store);

        var options = new AuditTrailOptions();
        configure?.Invoke(options);
        builder.AddInterceptors(new AuditTrailInterceptor(options, userProvider, store));
        return builder;
    }

    /// <summary>
    /// Adds the <see cref="AuditTrailInterceptor"/> to the context, keeping the typed builder for chaining.
    /// </summary>
    /// <typeparam name="TContext">The <see cref="DbContext"/> type being configured.</typeparam>
    /// <param name="builder">Typed options builder.</param>
    /// <param name="userProvider">Resolves the current user.</param>
    /// <param name="store">Destination for audit entries.</param>
    /// <param name="configure">Optional configuration callback.</param>
    /// <returns>The same typed builder for chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/>, <paramref name="userProvider"/> or <paramref name="store"/> is <c>null</c>.
    /// </exception>
    public static DbContextOptionsBuilder<TContext> UseAuditTrail<TContext>(
        this DbContextOptionsBuilder<TContext> builder,
        IAuditUserProvider userProvider,
        IAuditStore store,
        Action<AuditTrailOptions>? configure = null)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(userProvider);
        ArgumentNullException.ThrowIfNull(store);

        // Explicit non-generic call: an extension call on `builder` here would resolve back to this overload.
        DbContextOptionsBuilderExtensions.UseAuditTrail((DbContextOptionsBuilder)builder, userProvider, store, configure);
        return builder;
    }
}
