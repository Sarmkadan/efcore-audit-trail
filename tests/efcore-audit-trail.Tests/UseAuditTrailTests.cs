using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class UseAuditTrailTests
{
    [Fact]
    public void UseAuditTrail_ReturnsSameBuilder_ForFluentChaining()
    {
        var store = new CollectingAuditStore();
        var builder = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("FluentChaining");

        var returned = builder.UseAuditTrail(new FixedUserProvider("u"), store);

        Assert.Same(builder, returned);
    }

    [Fact]
    public void UseAuditTrail_Generic_ReturnsSameTypedBuilder_ForFluentChaining()
    {
        var store = new CollectingAuditStore();
        var builder = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("GenericFluentChaining");

        DbContextOptionsBuilder<TestDbContext> returned = builder.UseAuditTrail(new FixedUserProvider("u"), store);

        Assert.Same(builder, returned);
    }

    [Fact]
    public async Task UseAuditTrail_RegistersInterceptor_CapturesInsert()
    {
        var store = new CollectingAuditStore();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("CapturesInsert")
            .UseAuditTrail(new FixedUserProvider("u"), store)
            .Options;

        await using var ctx = new TestDbContext((DbContextOptions<TestDbContext>)options);
        ctx.Orders.Add(new Order { Customer = "Pizza", Total = 12.50m });
        await ctx.SaveChangesAsync();

        Assert.Single(store.Entries);
        var entry = store.Entries[0];
        Assert.Equal(AuditOperation.Insert, entry.Operation);
        Assert.Equal(typeof(Order).FullName, entry.EntityType);
        Assert.Equal("u", entry.UserId);
    }

    [Fact]
    public async Task UseAuditTrail_ConfigureCallback_ExcludesProperty()
    {
        var store = new CollectingAuditStore();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("ConfigureCallback")
            .UseAuditTrail(
                new FixedUserProvider("u"),
                store,
                configure: o => o.ExcludedProperties.Add("Total"))
            .Options;

        await using var ctx = new TestDbContext((DbContextOptions<TestDbContext>)options);
        ctx.Orders.Add(new Order { Customer = "Burger", Total = 9.99m });
        await ctx.SaveChangesAsync();

        Assert.Single(store.Entries);
        var changes = store.Entries[0].Changes;
        Assert.DoesNotContain("Total", changes.Keys);
        Assert.Contains("Customer", changes.Keys);
    }

    [Fact]
    public async Task UseAuditTrail_NullConfigure_Works()
    {
        var store = new CollectingAuditStore();
        var options = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("NullConfigure")
            .UseAuditTrail(new FixedUserProvider("u"), store, configure: null)
            .Options;

        await using var ctx = new TestDbContext((DbContextOptions<TestDbContext>)options);
        ctx.Orders.Add(new Order { Customer = "Salad", Total = 7.00m });
        await ctx.SaveChangesAsync();

        Assert.Single(store.Entries);
        Assert.Contains("Total", store.Entries[0].Changes.Keys);
    }
}
