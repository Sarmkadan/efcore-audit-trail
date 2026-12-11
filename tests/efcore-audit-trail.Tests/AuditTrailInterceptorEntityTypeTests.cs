using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Proxies;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorEntityTypeTests
{
    private static (AuditLogContext Context, CollectingAuditStore Store) CreateContext(
        Action<AuditTrailOptions>? configure = null)
    {
        var options = new AuditTrailOptions();
        configure?.Invoke(options);

        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(options, new FixedUserProvider("user-1"), store);
        var dbOptions = new DbContextOptionsBuilder<AuditLogContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(interceptor)
            .Options;

        return (new AuditLogContext(dbOptions), store);
    }

    private static (ProxyCustomerContext Context, CollectingAuditStore Store) CreateProxyContext(
        Action<AuditTrailOptions>? configure = null)
    {
        var options = new AuditTrailOptions();
        configure?.Invoke(options);

        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(options, new FixedUserProvider("user-1"), store);
        var dbOptions = new DbContextOptionsBuilder<ProxyCustomerContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .UseChangeTrackingProxies()
            .AddInterceptors(interceptor)
            .Options;

        return (new ProxyCustomerContext(dbOptions), store);
    }

    [Fact]
    public async Task AuditLogRecordInserts_AreNeverAudited()
    {
        var (ctx, store) = CreateContext();
        await using var _ = ctx;

        ctx.AuditLogs.Add(new AuditLogRecord
        {
            Id = Guid.NewGuid(),
            EntityType = "EfCoreAuditTrail.Tests.Order",
            EntityKey = "1",
            Operation = AuditOperation.Insert,
            TimestampUtc = DateTimeOffset.UtcNow,
        });
        ctx.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.EndsWith(".Order", entry.EntityType);
    }

    [Fact]
    public async Task ExcludedEntityType_MatchesMetadataClrType()
    {
        var (ctx, store) = CreateContext(o => o.ExcludedEntityTypes.Add(typeof(User)));
        await using var _ = ctx;

        ctx.Users.Add(new User { Email = "alice@example.com", PasswordHash = "hash-value" });
        await ctx.SaveChangesAsync();

        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task EntityType_UsesModelName()
    {
        var (ctx, store) = CreateContext();
        await using var _ = ctx;

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal("EfCoreAuditTrail.Tests.Order", entry.EntityType);
    }

    [Fact]
    public async Task SharedTypeEntity_LogsModelNameInsteadOfDictionaryType()
    {
        var (ctx, store) = CreateContext();
        await using var _ = ctx;

        ctx.Set<Dictionary<string, object>>("Setting").Add(new Dictionary<string, object>
        {
            ["Id"] = 1,
            ["Value"] = "on",
        });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal("Setting", entry.EntityType);
    }

    [Fact]
    public async Task ChangeTrackingProxy_LogsBaseTypeName()
    {
        var (ctx, store) = CreateProxyContext();
        await using var _ = ctx;

        var customer = ctx.Customers.CreateProxy();
        customer.Name = "Alice";
        ctx.Customers.Add(customer);
        await ctx.SaveChangesAsync();

        Assert.NotEqual(typeof(ProxiedCustomer), customer.GetType());
        var entry = Assert.Single(store.Entries);
        Assert.Equal("EfCoreAuditTrail.Tests.ProxiedCustomer", entry.EntityType);
    }

    [Fact]
    public async Task ChangeTrackingProxy_IsExcludedByBaseType()
    {
        var (ctx, store) = CreateProxyContext(o => o.ExcludedEntityTypes.Add(typeof(ProxiedCustomer)));
        await using var _ = ctx;

        var customer = ctx.Customers.CreateProxy();
        customer.Name = "Alice";
        ctx.Customers.Add(customer);
        await ctx.SaveChangesAsync();

        Assert.NotEqual(typeof(ProxiedCustomer), customer.GetType());
        Assert.Empty(store.Entries);
    }
}

public class AuditLogContext : DbContext
{
    public AuditLogContext(DbContextOptions<AuditLogContext> options) : base(options) { }

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<User> Users => Set<User>();

    public DbSet<AuditLogRecord> AuditLogs => Set<AuditLogRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyAuditLog();

        modelBuilder.SharedTypeEntity<Dictionary<string, object>>("Setting", b =>
        {
            b.IndexerProperty<int>("Id");
            b.HasKey("Id");
            b.IndexerProperty<string>("Value");
        });
    }
}

// Change-tracking proxies require every entity type in the model to be proxyable (unsealed, virtual
// properties), so the proxy tests use a model without the sealed AuditLogRecord.
public class ProxyCustomerContext : DbContext
{
    public ProxyCustomerContext(DbContextOptions<ProxyCustomerContext> options) : base(options) { }

    public DbSet<ProxiedCustomer> Customers => Set<ProxiedCustomer>();
}

public class ProxiedCustomer
{
    public virtual int Id { get; set; }

    public virtual string Name { get; set; } = string.Empty;
}
