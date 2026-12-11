using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class EntityKeySerializerTests
{
    [Fact]
    public void CompositeKey_EscapesSeparatorInFirstPart()
    {
        using var ctx = CreateContext();
        var line = new OrderLine { OrderNo = "a|b", Sku = "c" };
        ctx.Add(line);

        Assert.Equal("a\\|b|c", EntityKeySerializer.Serialize(ctx.Entry(line)));
    }

    [Fact]
    public void CompositeKey_EscapesSeparatorInSecondPart()
    {
        using var ctx = CreateContext();
        var line = new OrderLine { OrderNo = "a", Sku = "b|c" };
        ctx.Add(line);

        Assert.Equal("a|b\\|c", EntityKeySerializer.Serialize(ctx.Entry(line)));
    }

    [Fact]
    public void CompositeKey_DoublesBackslashes()
    {
        using var ctx = CreateContext();
        var line = new OrderLine { OrderNo = "x\\y", Sku = "z" };
        ctx.Add(line);

        Assert.Equal("x\\\\y|z", EntityKeySerializer.Serialize(ctx.Entry(line)));
    }

    [Fact]
    public void CompositeKey_DistinctTuplesProduceDistinctKeys()
    {
        using var ctx = CreateContext();
        var first = new OrderLine { OrderNo = "a|b", Sku = "c" };
        var second = new OrderLine { OrderNo = "a", Sku = "b|c" };
        ctx.AddRange(first, second);

        Assert.NotEqual(
            EntityKeySerializer.Serialize(ctx.Entry(first)),
            EntityKeySerializer.Serialize(ctx.Entry(second)));
    }

    [Fact]
    public void SingleIntKey_IsUnchanged()
    {
        using var ctx = CreateContext();
        var counter = new Counter { Id = 42 };
        ctx.Add(counter);

        Assert.Equal("42", EntityKeySerializer.Serialize(ctx.Entry(counter)));
    }

    [Fact]
    public void SingleByteArrayKey_IsLowercaseHex()
    {
        using var ctx = CreateContext();
        var doc = new Doc { Hash = new byte[] { 0xAB, 0x01 } };
        ctx.Add(doc);

        Assert.Equal("ab01", EntityKeySerializer.Serialize(ctx.Entry(doc)));
    }

    [Fact]
    public void SingleDateTimeKey_UsesRoundTripFormat()
    {
        using var ctx = CreateContext();
        var stamp = new Stamp { At = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc) };
        ctx.Add(stamp);

        Assert.Equal("2026-01-02T03:04:05.0000000Z", EntityKeySerializer.Serialize(ctx.Entry(stamp)));
    }

    private static KeyTestContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<KeyTestContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        return new KeyTestContext(options);
    }
}

public class OrderLine
{
    public string OrderNo { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
}

public class Doc
{
    public byte[] Hash { get; set; } = Array.Empty<byte>();
}

public class Counter
{
    public int Id { get; set; }
}

public class Stamp
{
    public DateTime At { get; set; }
}

public class KeyTestContext : DbContext
{
    public KeyTestContext(DbContextOptions<KeyTestContext> options) : base(options) { }

    public DbSet<OrderLine> OrderLines => Set<OrderLine>();

    public DbSet<Doc> Docs => Set<Doc>();

    public DbSet<Counter> Counters => Set<Counter>();

    public DbSet<Stamp> Stamps => Set<Stamp>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrderLine>(e => e.HasKey(x => new { x.OrderNo, x.Sku }));
        modelBuilder.Entity<Doc>(e => e.HasKey(x => x.Hash));
        modelBuilder.Entity<Counter>(e => e.HasKey(x => x.Id));
        modelBuilder.Entity<Stamp>(e => e.HasKey(x => x.At));
    }
}
