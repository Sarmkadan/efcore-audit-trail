using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorGuardTests
{
    [Fact]
    public void Constructor_NullOptions_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            new AuditTrailInterceptor(null!, new NullUserProvider(), new DiscardingStore()));

        Assert.Equal("options", ex.ParamName);
    }

    [Fact]
    public void Constructor_NullUserProvider_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            new AuditTrailInterceptor(new AuditTrailOptions(), null!, new DiscardingStore()));

        Assert.Equal("userProvider", ex.ParamName);
    }

    [Fact]
    public void Constructor_NullStore_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() =>
            new AuditTrailInterceptor(new AuditTrailOptions(), new NullUserProvider(), null!));

        Assert.Equal("store", ex.ParamName);
    }

    [Fact]
    public void CaptureChanges_NullContext_ThrowsArgumentNullException()
    {
        var interceptor = new AuditTrailInterceptor(new AuditTrailOptions(), new NullUserProvider(), new DiscardingStore());

        var ex = Assert.Throws<ArgumentNullException>(() => interceptor.CaptureChanges(null!));

        Assert.Equal("context", ex.ParamName);
    }

    private sealed class DiscardingStore : IAuditStore
    {
        public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class NullUserProvider : IAuditUserProvider
    {
        public string? GetCurrentUserId() => null;
    }
}
