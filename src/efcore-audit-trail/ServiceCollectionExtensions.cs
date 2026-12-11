using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
    /// <exception cref="InvalidOperationException">
    /// The options produced by <paramref name="configure"/> are invalid. See <see cref="AuditTrailOptionsValidator.Validate"/>.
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
        AuditTrailOptionsValidator.Validate(options);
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

    /// <summary>
    /// Adds the <see cref="AuditTrailInterceptor"/> resolved from <paramref name="serviceProvider"/>.
    /// Intended for use inside an <c>AddDbContext</c> options callback so the interceptor is scoped per request.
    /// </summary>
    /// <param name="builder">Options builder.</param>
    /// <param name="serviceProvider">Provider that supplies <see cref="AuditTrailInterceptor"/>, normally the scoped provider of the context.</param>
    /// <returns>The same builder for chaining.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="builder"/> or <paramref name="serviceProvider"/> is <c>null</c>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="AuditTrailInterceptor"/> is not registered in <paramref name="serviceProvider"/>.
    /// </exception>
    public static DbContextOptionsBuilder UseAuditTrail(
        this DbContextOptionsBuilder builder,
        IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(serviceProvider);

        builder.AddInterceptors(serviceProvider.GetRequiredService<AuditTrailInterceptor>());
        return builder;
    }
}

/// <summary>
/// Dependency injection registration helpers for the audit trail.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="AuditTrailOptions"/> (singleton) and <see cref="AuditTrailInterceptor"/> (scoped).
    /// The caller must register <see cref="IAuditUserProvider"/> and <see cref="IAuditStore"/> separately.
    /// </summary>
    /// <remarks>
    /// Only the first call has an effect. If <see cref="AuditTrailOptions"/> is already registered, later calls return
    /// without running <paramref name="configure"/>.
    /// </remarks>
    /// <param name="services">Service collection to add registrations to.</param>
    /// <param name="configure">Optional callback that configures the <see cref="AuditTrailOptions"/> singleton. It runs once
    /// at registration to validate the result, and again when the singleton is first resolved.</param>
    /// <returns>The same service collection for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The options produced by <paramref name="configure"/> are invalid. Nothing is registered in that case.
    /// See <see cref="AuditTrailOptionsValidator.Validate"/>.
    /// </exception>
    public static IServiceCollection AddAuditTrail(
        this IServiceCollection services,
        Action<AuditTrailOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(d => d.ServiceType == typeof(AuditTrailOptions)))
        {
            return services;
        }

        // Validate eagerly so misconfiguration fails at startup rather than at the first DbContext resolution.
        CreateOptions(configure);

        services.TryAddSingleton(_ => CreateOptions(configure));

        services.TryAddScoped(sp => new AuditTrailInterceptor(
            sp.GetRequiredService<AuditTrailOptions>(),
            sp.GetRequiredService<IAuditUserProvider>(),
            sp.GetRequiredService<IAuditStore>()));

        return services;
    }

    /// <summary>
    /// Registers the audit trail together with its <see cref="IAuditUserProvider"/> and <see cref="IAuditStore"/>
    /// implementations. Existing registrations for those service types are kept (<c>TryAddScoped</c>).
    /// </summary>
    /// <typeparam name="TUserProvider">Implementation of <see cref="IAuditUserProvider"/>.</typeparam>
    /// <typeparam name="TStore">Implementation of <see cref="IAuditStore"/>.</typeparam>
    /// <param name="services">Service collection to add registrations to.</param>
    /// <param name="configure">Optional callback that configures the <see cref="AuditTrailOptions"/> singleton.</param>
    /// <returns>The same service collection for chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="AddAuditTrail(IServiceCollection, Action{AuditTrailOptions}?)"/>.</exception>
    public static IServiceCollection AddAuditTrail<TUserProvider, TStore>(
        this IServiceCollection services,
        Action<AuditTrailOptions>? configure = null)
        where TUserProvider : class, IAuditUserProvider
        where TStore : class, IAuditStore
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IAuditUserProvider, TUserProvider>();
        services.TryAddScoped<IAuditStore, TStore>();
        return services.AddAuditTrail(configure);
    }

    private static AuditTrailOptions CreateOptions(Action<AuditTrailOptions>? configure)
    {
        var options = new AuditTrailOptions();
        configure?.Invoke(options);
        AuditTrailOptionsValidator.Validate(options);
        return options;
    }
}
