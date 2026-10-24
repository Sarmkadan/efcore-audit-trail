using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class UseAuditTrailGuardTests
{
    [Fact]
    public void UseAuditTrail_NullBuilder_ThrowsWithParamName()
    {
        DbContextOptionsBuilder builder = null!;

        var ex = Assert.Throws<ArgumentNullException>(() =>
            builder.UseAuditTrail(new FixedUserProvider("u"), new CollectingAuditStore()));

        Assert.Equal("builder", ex.ParamName);
    }

    [Fact]
    public void UseAuditTrail_NullUserProvider_ThrowsWithParamName()
    {
        var builder = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("NullUserProvider");

        var ex = Assert.Throws<ArgumentNullException>(() =>
            builder.UseAuditTrail(null!, new CollectingAuditStore()));

        Assert.Equal("userProvider", ex.ParamName);
    }

    [Fact]
    public void UseAuditTrail_NullStore_ThrowsWithParamName()
    {
        var builder = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("NullStore");

        var ex = Assert.Throws<ArgumentNullException>(() =>
            builder.UseAuditTrail(new FixedUserProvider("u"), null!));

        Assert.Equal("store", ex.ParamName);
    }
}
