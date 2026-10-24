using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorUserTests
{
    private sealed class MutableUserProvider : IAuditUserProvider
    {
        public string? UserId { get; set; }

        public string? GetCurrentUserId() => UserId;
    }

    private static (TestDbContext Context, CollectingAuditStore Store) CreateContext(
        IAuditUserProvider userProvider,
        AuditTrailOptions? options = null)
    {
        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(options ?? new AuditTrailOptions(), userProvider, store);
        var dbOptions = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        return (new TestDbContext(dbOptions), store);
    }

    [Fact]
    public async Task SaveChanges_ProviderReturnsUser_RecordsThatUser()
    {
        var (ctx, store) = CreateContext(new FixedUserProvider("alice"));
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 1m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal("alice", entry.UserId);
    }

    [Fact]
    public async Task SaveChanges_ProviderReturnsNull_FallsBackToAnonymousUserId()
    {
        var (ctx, store) = CreateContext(
            new FixedUserProvider(null),
            new AuditTrailOptions { AnonymousUserId = "system" });
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Bob", Total = 2m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal("system", entry.UserId);
    }

    [Fact]
    public async Task SaveChanges_ProviderReturnsNullAndNoAnonymousUserId_RecordsNullUser()
    {
        var (ctx, store) = CreateContext(new FixedUserProvider(null));
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Carol", Total = 3m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Null(entry.UserId);
    }

    [Fact]
    public async Task SaveChanges_ProviderValueChangesBetweenSaves_EachEntryCarriesUserAtSaveTime()
    {
        var provider = new MutableUserProvider { UserId = "alice" };
        var (ctx, store) = CreateContext(provider);
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "First", Total = 1m, Status = "New" });
        await ctx.SaveChangesAsync();

        provider.UserId = "bob";
        ctx.Orders.Add(new Order { Customer = "Second", Total = 2m, Status = "New" });
        await ctx.SaveChangesAsync();

        Assert.Equal(2, store.Entries.Count);
        Assert.Equal("alice", store.Entries[0].UserId);
        Assert.Equal("bob", store.Entries[1].UserId);
    }

    [Fact]
    public async Task SaveChanges_ProviderReturnsUser_WinsOverAnonymousUserId()
    {
        var (ctx, store) = CreateContext(
            new FixedUserProvider("alice"),
            new AuditTrailOptions { AnonymousUserId = "system" });
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Dave", Total = 4m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal("alice", entry.UserId);
    }
}
