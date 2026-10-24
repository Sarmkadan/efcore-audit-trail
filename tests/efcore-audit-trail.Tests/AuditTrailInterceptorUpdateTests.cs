using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorUpdateTests
{
    private static TestDbContext CreateContext(string databaseName, CollectingAuditStore store)
    {
        var interceptor = new AuditTrailInterceptor(new AuditTrailOptions(), new FixedUserProvider("u"), store);
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(databaseName)
            .AddInterceptors(interceptor)
            .Options;

        return new TestDbContext(options);
    }

    private static async Task<int> InsertOrderAsync(string databaseName)
    {
        await using var ctx = CreateContext(databaseName, new CollectingAuditStore());

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();

        return order.Id;
    }

    [Fact]
    public async Task SaveChanges_WhenOnlyStatusChanges_RecordsSingleUpdateWithStatusDiff()
    {
        var databaseName = Guid.NewGuid().ToString();
        var orderId = await InsertOrderAsync(databaseName);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(databaseName, store);

        var order = await ctx.Orders.SingleAsync(o => o.Id == orderId);
        order.Status = "Paid";
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Update, entry.Operation);
        Assert.Equal(new[] { "Status" }, entry.Changes.Keys);
        Assert.Equal("New", entry.Changes["Status"].OldValue);
        Assert.Equal("Paid", entry.Changes["Status"].NewValue);
        Assert.False(entry.Changes.ContainsKey("Customer"));
        Assert.False(entry.Changes.ContainsKey("Total"));
    }

    [Fact]
    public async Task SaveChanges_WhenPropertySetToSameValue_DoesNotRecordEntry()
    {
        var databaseName = Guid.NewGuid().ToString();
        var orderId = await InsertOrderAsync(databaseName);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(databaseName, store);

        var order = await ctx.Orders.SingleAsync(o => o.Id == orderId);
        order.Status = "New";
        await ctx.SaveChangesAsync();

        Assert.Equal(0, store.SaveCallCount);
        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task SaveChanges_WhenTwoPropertiesChange_RecordsExactlyTwoChanges()
    {
        var databaseName = Guid.NewGuid().ToString();
        var orderId = await InsertOrderAsync(databaseName);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(databaseName, store);

        var order = await ctx.Orders.SingleAsync(o => o.Id == orderId);
        order.Status = "Paid";
        order.Total = 99.00m;
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(2, entry.Changes.Count);
        Assert.Equal(new[] { "Status", "Total" }, entry.Changes.Keys.OrderBy(k => k));
        Assert.Equal(42.00m, entry.Changes["Total"].OldValue);
        Assert.Equal(99.00m, entry.Changes["Total"].NewValue);
    }

    [Fact]
    public async Task SaveChanges_WhenUpdating_EntityKeyIsOrderIdAsString()
    {
        var databaseName = Guid.NewGuid().ToString();
        var orderId = await InsertOrderAsync(databaseName);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(databaseName, store);

        var order = await ctx.Orders.SingleAsync(o => o.Id == orderId);
        order.Status = "Paid";
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(orderId.ToString(), entry.EntityKey);
    }
}
