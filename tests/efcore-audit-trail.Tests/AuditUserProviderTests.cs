using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditUserProviderTests
{
    private static DbContextOptions<TestDbContext> CreateOptions(
        IAuditUserProvider provider,
        IAuditStore store,
        Action<AuditTrailOptions>? configure = null) =>
        new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .UseAuditTrail(provider, store, configure)
            .Options;

    private static async Task SaveAsFlowAsync(
        AsyncLocal<string?> current,
        IAuditUserProvider provider,
        CollectingAuditStore store,
        string userId,
        string customer)
    {
        current.Value = userId;
        await Task.Yield();

        await using var ctx = new TestDbContext(CreateOptions(provider, store));
        ctx.Orders.Add(new Order { Customer = customer, Total = 1m, Status = "New" });
        await Task.Yield();
        await ctx.SaveChangesAsync();
    }

    [Fact]
    public void Static_ReturnsGivenUserId()
    {
        var provider = new StaticAuditUserProvider("system");

        Assert.Equal("system", provider.GetCurrentUserId());
    }

    [Fact]
    public void Static_NullUserId_ReturnsNull()
    {
        var provider = new StaticAuditUserProvider(null);

        Assert.Null(provider.GetCurrentUserId());
    }

    [Fact]
    public void NullProvider_Instance_IsSingleton()
    {
        Assert.Same(NullAuditUserProvider.Instance, NullAuditUserProvider.Instance);
    }

    [Fact]
    public void NullProvider_ReturnsNull()
    {
        Assert.Null(NullAuditUserProvider.Instance.GetCurrentUserId());
    }

    [Fact]
    public void Delegate_InvokesResolverOnEveryCall_NoCaching()
    {
        var calls = 0;
        var provider = new DelegateAuditUserProvider(() =>
        {
            calls++;
            return "user-" + calls;
        });

        var results = new List<string?>
        {
            provider.GetCurrentUserId(),
            provider.GetCurrentUserId(),
            provider.GetCurrentUserId(),
        };

        Assert.Equal(3, calls);
        Assert.Equal(new[] { "user-1", "user-2", "user-3" }, results);
    }

    [Fact]
    public void Delegate_ResolverThrows_ExceptionPropagatesUnchanged()
    {
        var expected = new InvalidOperationException("resolver failed");
        var provider = new DelegateAuditUserProvider(() => throw expected);

        var actual = Assert.Throws<InvalidOperationException>(() => provider.GetCurrentUserId());

        Assert.Same(expected, actual);
    }

    [Fact]
    public async Task FromAsyncLocal_ValueSetInsideTaskRun_IsVisibleOnlyInThatFlow()
    {
        var current = new AsyncLocal<string?>();
        var provider = DelegateAuditUserProvider.FromAsyncLocal(current);
        string? insideValue = null;

        await Task.Run(() =>
        {
            current.Value = "alice";
            insideValue = provider.GetCurrentUserId();
        });

        Assert.Equal("alice", insideValue);
        Assert.Null(provider.GetCurrentUserId());
        Assert.Null(current.Value);
    }

    [Fact]
    public async Task FromAsyncLocal_ParallelFlows_EachSeesItsOwnValue()
    {
        var current = new AsyncLocal<string?>();
        var provider = DelegateAuditUserProvider.FromAsyncLocal(current);

        async Task<string?> RunFlowAsync(string userId)
        {
            current.Value = userId;
            await Task.Yield();
            await Task.Delay(10);
            return provider.GetCurrentUserId();
        }

        var flowA = Task.Run(() => RunFlowAsync("a"));
        var flowB = Task.Run(() => RunFlowAsync("b"));

        Assert.Equal("a", await flowA);
        Assert.Equal("b", await flowB);
    }

    [Fact]
    public void FromAsyncLocal_NeverSet_ReturnsNull()
    {
        var provider = DelegateAuditUserProvider.FromAsyncLocal(new AsyncLocal<string?>());

        Assert.Null(provider.GetCurrentUserId());
    }

    [Fact]
    public async Task UseAuditTrail_FromAsyncLocal_ConcurrentFlowsRecordTheirOwnUsers()
    {
        var current = new AsyncLocal<string?>();
        var provider = DelegateAuditUserProvider.FromAsyncLocal(current);
        var storeA = new CollectingAuditStore();
        var storeB = new CollectingAuditStore();

        var flowA = Task.Run(() => SaveAsFlowAsync(current, provider, storeA, "alice", "Alice"));
        var flowB = Task.Run(() => SaveAsFlowAsync(current, provider, storeB, "bob", "Bob"));
        await Task.WhenAll(flowA, flowB);

        Assert.Equal("alice", Assert.Single(storeA.Entries).UserId);
        Assert.Equal("bob", Assert.Single(storeB.Entries).UserId);
    }

    [Fact]
    public async Task UseAuditTrail_NullProviderWithAnonymousUserId_RecordsAnonymousUserId()
    {
        var store = new CollectingAuditStore();
        await using var ctx = new TestDbContext(
            CreateOptions(NullAuditUserProvider.Instance, store, o => o.AnonymousUserId = "system"));

        ctx.Orders.Add(new Order { Customer = "Batch", Total = 5m, Status = "New" });
        await ctx.SaveChangesAsync();

        Assert.Equal("system", Assert.Single(store.Entries).UserId);
    }
}
