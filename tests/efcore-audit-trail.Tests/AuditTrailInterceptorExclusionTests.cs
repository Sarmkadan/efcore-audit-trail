using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorExclusionTests
{
    private static (TestDbContext Context, CollectingAuditStore Store) CreateContext(
        Action<AuditTrailOptions>? configure = null,
        string userId = "user-1")
    {
        var options = new AuditTrailOptions();
        configure?.Invoke(options);

        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(options, new FixedUserProvider(userId), store);
        var dbOptions = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        return (new TestDbContext(dbOptions), store);
    }

    [Fact]
    public async Task ExcludedProperty_IsOmittedFromInsertChanges()
    {
        var (ctx, store) = CreateContext(o => o.ExcludedProperties.Add("PasswordHash"));
        await using var _ = ctx;

        ctx.Users.Add(new User { Email = "alice@example.com", PasswordHash = "hash-value" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Insert, entry.Operation);
        Assert.Contains("Email", entry.Changes.Keys);
        Assert.DoesNotContain("PasswordHash", entry.Changes.Keys);
    }

    [Fact]
    public async Task ExcludedEntityType_IsNotAudited_WhileOtherEntitiesAre()
    {
        var (ctx, store) = CreateContext(o => o.ExcludedEntityTypes.Add(typeof(User)));
        await using var _ = ctx;

        ctx.Users.Add(new User { Email = "alice@example.com", PasswordHash = "hash-value" });
        ctx.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Contains("Order", entry.EntityType);
        Assert.DoesNotContain("User", entry.EntityType);
    }

    [Fact]
    public async Task StoreDiffDisabled_InsertEntryHasNoChanges()
    {
        var (ctx, store) = CreateContext(o => o.StoreDiff = false);
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Insert, entry.Operation);
        Assert.Empty(entry.Changes);
    }

    [Fact]
    public async Task AllEntityTypesExcluded_StoreIsNeverCalled()
    {
        var (ctx, store) = CreateContext(o =>
        {
            o.ExcludedEntityTypes.Add(typeof(User));
            o.ExcludedEntityTypes.Add(typeof(Order));
        });
        await using var _ = ctx;

        ctx.Users.Add(new User { Email = "alice@example.com", PasswordHash = "hash-value" });
        ctx.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await ctx.SaveChangesAsync();

        Assert.Equal(0, store.SaveCallCount);
        Assert.Empty(store.Entries);
    }
}
