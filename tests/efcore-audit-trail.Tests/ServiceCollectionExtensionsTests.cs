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
