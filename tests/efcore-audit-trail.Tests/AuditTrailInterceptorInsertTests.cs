using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorInsertTests
{
    private static (TestDbContext Context, CollectingAuditStore Store) CreateContext(string userId = "user-1")
    {
        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(new AuditTrailOptions(), new FixedUserProvider(userId), store);
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        return (new TestDbContext(options), store);
    }

    [Fact]
    public async Task SaveChanges_AfterAddingOrder_RecordsSingleInsertEntry()
    {
        var (ctx, store) = CreateContext();
        await using var _ = ctx;

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Insert, entry.Operation);
        Assert.Contains("Order", entry.EntityType);
        Assert.Equal(order.Id.ToString(), entry.EntityKey);
        Assert.Equal("user-1", entry.UserId);
    }

    [Fact]
    public async Task SaveChanges_AfterAddingOrder_RecordsCustomerChangeFromNullToValue()
    {
        var (ctx, store) = CreateContext();
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.True(entry.Changes.TryGetValue("Customer", out var customer));
        Assert.Null(customer!.OldValue);
        Assert.Equal("Alice", customer.NewValue);
    }

    [Fact]
    public async Task SaveChanges_IdentityKey_InsertDiffContainsDatabaseAssignedId()
    {
        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(new AuditTrailOptions(), new FixedUserProvider("user-1"), store);
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptor)
            .Options;
        await using var ctx = new TestDbContext(options);
        await ctx.Database.EnsureCreatedAsync();

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.True(order.Id > 0);
        Assert.Equal(order.Id, entry.Changes["Id"].NewValue);
        Assert.Equal(order.Id, int.Parse(entry.EntityKey));
    }

    [Fact]
    public async Task SaveChanges_StoreDiffDisabled_InsertStillHasEmptyChangesAfterKeyResolution()
    {
        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(
            new AuditTrailOptions { StoreDiff = false }, new FixedUserProvider("user-1"), store);
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptor)
            .Options;
        await using var ctx = new TestDbContext(options);
        await ctx.Database.EnsureCreatedAsync();

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        ctx.Orders.Add(order);
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(order.Id.ToString(), entry.EntityKey);
        Assert.Empty(entry.Changes);
    }

    [Fact]
    public async Task SaveChanges_WithNoChanges_DoesNotCallStore()
    {
        var (ctx, store) = CreateContext();
        await using var _ = ctx;

        await ctx.SaveChangesAsync();

        Assert.Equal(0, store.SaveCallCount);
        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task SaveChanges_RepeatedWithoutNewChanges_DoesNotCallStoreAgain()
    {
        var (ctx, store) = CreateContext();
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await ctx.SaveChangesAsync();
        await ctx.SaveChangesAsync();

        Assert.Equal(1, store.SaveCallCount);
        Assert.Single(store.Entries);
    }
}
