using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorDeleteTests
{
    private static TestDbContext CreateContext(string databaseName, CollectingAuditStore store, AuditTrailOptions? options = null)
    {
        var interceptor = new AuditTrailInterceptor(options ?? new AuditTrailOptions(), new FixedUserProvider("u"), store);
        var dbOptions = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(databaseName)
            .AddInterceptors(interceptor)
            .Options;

        return new TestDbContext(dbOptions);
    }

    private static async Task<int> InsertOrderAsync(string databaseName, string customer = "Alice")
    {
        await using var ctx = CreateContext(databaseName, new CollectingAuditStore());

        var order = new Order { Customer = customer, Total = 42.00m, Status = "New" };
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();

        return order.Id;
    }

    [Fact]
    public async Task SaveChanges_WhenOrderRemoved_RecordsSingleDeleteWithOriginalValues()
    {
        var databaseName = Guid.NewGuid().ToString();
        var orderId = await InsertOrderAsync(databaseName);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(databaseName, store);

        var order = await ctx.Orders.SingleAsync(o => o.Id == orderId);
        ctx.Orders.Remove(order);
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Delete, entry.Operation);
        Assert.Equal(orderId.ToString(), entry.EntityKey);
        Assert.Equal("Alice", entry.Changes["Customer"].OldValue);
        Assert.Null(entry.Changes["Customer"].NewValue);
    }

    [Fact]
    public async Task SaveChanges_WhenStoreDiffDisabled_RecordsDeleteWithEmptyChanges()
    {
        var databaseName = Guid.NewGuid().ToString();
        var orderId = await InsertOrderAsync(databaseName);

        var store = new CollectingAuditStore();
        var options = new AuditTrailOptions { StoreDiff = false };
        await using var ctx = CreateContext(databaseName, store, options);

        var order = await ctx.Orders.SingleAsync(o => o.Id == orderId);
        ctx.Orders.Remove(order);
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Delete, entry.Operation);
        Assert.Equal(orderId.ToString(), entry.EntityKey);
        Assert.Empty(entry.Changes);
    }

    [Fact]
    public async Task SaveChanges_WhenTwoOrdersRemovedInOneSave_StoresBothInSingleBatch()
    {
        var databaseName = Guid.NewGuid().ToString();
        int firstId, secondId;
        await using (var seed = CreateContext(databaseName, new CollectingAuditStore()))
        {
            var first = new Order { Customer = "Alice", Total = 10m, Status = "New" };
            var second = new Order { Customer = "Bob", Total = 20m, Status = "New" };
            seed.Orders.AddRange(first, second);
            await seed.SaveChangesAsync();
            firstId = first.Id;
            secondId = second.Id;
        }

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(databaseName, store);

        var orders = await ctx.Orders.Where(o => o.Id == firstId || o.Id == secondId).ToListAsync();
        ctx.Orders.RemoveRange(orders);
        await ctx.SaveChangesAsync();

        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal(2, store.Entries.Count);
        Assert.All(store.Entries, e => Assert.Equal(AuditOperation.Delete, e.Operation));
        Assert.Equal(
            new[] { firstId.ToString(), secondId.ToString() }.OrderBy(k => k),
            store.Entries.Select(e => e.EntityKey).OrderBy(k => k));
    }
}
