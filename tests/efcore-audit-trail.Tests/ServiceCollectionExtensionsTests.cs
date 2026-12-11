using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class ServiceCollectionExtensionsTests
{
    [Fact]
    public void AddAuditTrail_Generic_RegistersInterceptor_ResolvableFromScope()
    {
        var services = new ServiceCollection();
        services.AddAuditTrail<FakeUserProvider, FakeStore>(o => o.StoreDiff = false);

        using var root = services.BuildServiceProvider();
        using var scope = root.CreateScope();

        var interceptor = scope.ServiceProvider.GetRequiredService<AuditTrailInterceptor>();
        var options = scope.ServiceProvider.GetRequiredService<AuditTrailOptions>();

        Assert.NotNull(interceptor);
        Assert.False(options.StoreDiff);
    }

    [Fact]
    public void AddAuditTrail_InvalidTableName_ThrowsInvalidOperationExceptionAtRegistration()
    {
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() => services.AddAuditTrail(o => o.TableName = "bad name"));
        Assert.Empty(services);
    }

    [Fact]
    public void AddAuditTrail_WhitespaceAnonymousUserId_Throws()
    {
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() => services.AddAuditTrail(o => o.AnonymousUserId = " "));
    }

    [Fact]
    public void AddAuditTrail_CalledTwice_RegistersSingleInterceptorAndOptions()
    {
        var services = new ServiceCollection();
        services.AddAuditTrail(o => o.StoreDiff = false);
        services.AddAuditTrail(o => o.StoreDiff = true);

        Assert.Single(services, d => d.ServiceType == typeof(AuditTrailInterceptor));
        Assert.Single(services, d => d.ServiceType == typeof(AuditTrailOptions));

        using var root = services.BuildServiceProvider();
        Assert.False(root.GetRequiredService<AuditTrailOptions>().StoreDiff);
    }

    [Fact]
    public void AddAuditTrail_ValidOptions_ResolvedOptionsCarryConfiguredValues()
    {
        var services = new ServiceCollection();
        services.AddAuditTrail(o =>
        {
            o.TableName = "Audit_Log";
            o.StoreDiff = false;
            o.AnonymousUserId = "system";
            o.ExcludedProperties.Add("PasswordHash");
        });

        using var root = services.BuildServiceProvider();
        var options = root.GetRequiredService<AuditTrailOptions>();

        Assert.Equal("Audit_Log", options.TableName);
        Assert.False(options.StoreDiff);
        Assert.Equal("system", options.AnonymousUserId);
        Assert.Contains("PasswordHash", options.ExcludedProperties);
    }
}

public sealed class FakeUserProvider : IAuditUserProvider
{
    public string? GetCurrentUserId() => "fake-user";
}

public sealed class FakeStore : IAuditStore
{
    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;
}
