using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class DbContextAuditStoreIntegrationTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public DbContextAuditStoreIntegrationTests()
    {
        _connection.Open();

        using var context = new AuditedShopContext(PlainOptions<AuditedShopContext>(_connection));
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task InsertOrder_WritesOneAuditRow_WithDbAssignedKey()
    {
        await using var context = CreateShopContext();

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        Assert.Equal(1L, Count(_connection, "SELECT COUNT(*) FROM AuditLog"));
        Assert.Equal(order.Id.ToString(), Text(_connection, "SELECT EntityKey FROM AuditLog"));
        Assert.Equal("Insert", Text(_connection, "SELECT Operation FROM AuditLog"));
    }

    [Fact]
    public async Task UpdateOrder_RowChangesJsonDecodesToStatusDiff()
    {
        await using var context = CreateShopContext();

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        order.Status = "Paid";
        await context.SaveChangesAsync();

        var record = await context.Set<AuditLogRecord>().SingleAsync(r => r.Operation == AuditOperation.Update);
        var entry = record.ToEntry();

        Assert.Equal(order.Id.ToString(), entry.EntityKey);
        Assert.Equal("u1", entry.UserId);
        Assert.Equal(new[] { "Status" }, entry.Changes.Keys);
        Assert.Equal("New", entry.Changes["Status"].OldValue);
        Assert.Equal("Paid", entry.Changes["Status"].NewValue);
    }

    [Fact]
    public async Task DeleteOrder_WritesDeleteRow()
    {
        await using var context = CreateShopContext();

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        context.Orders.Remove(order);
        await context.SaveChangesAsync();

        Assert.Equal(2L, Count(_connection, "SELECT COUNT(*) FROM AuditLog"));
        Assert.Equal(1L, Count(_connection, "SELECT COUNT(*) FROM AuditLog WHERE Operation = 'Delete'"));
        Assert.Equal(order.Id.ToString(), Text(_connection, "SELECT EntityKey FROM AuditLog WHERE Operation = 'Delete'"));
    }

    [Fact]
    public async Task FailedSave_WritesNoAuditRow()
    {
        await using var context = CreateShopContext();

        context.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await context.SaveChangesAsync();

        // Customer has a unique index, so this insert violates it and the save fails.
        context.Orders.Add(new Order { Customer = "Alice", Total = 7.00m, Status = "New" });
        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

        Assert.Equal(1L, Count(_connection, "SELECT COUNT(*) FROM AuditLog"));
    }

    [Fact]
    public async Task CustomTableName_RowsLandInThatTable()
    {
        using var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();

        var store = new DbContextAuditStore<OrderHistoryContext>(
            new ContextFactory<OrderHistoryContext>(() => new OrderHistoryContext(PlainOptions<OrderHistoryContext>(connection))));

        var options = new DbContextOptionsBuilder<OrderHistoryContext>()
            .UseSqlite(connection)
            .UseAuditTrail(new StaticAuditUserProvider("u1"), store, o => o.ExcludedEntityTypes.Add(typeof(AuditLogRecord)))
            .Options;

        await using var context = new OrderHistoryContext(options);
        context.Database.EnsureCreated();

        context.Orders.Add(new Order { Customer = "Alice", Total = 42.00m, Status = "New" });
        await context.SaveChangesAsync();

        Assert.Equal(1L, Count(connection, "SELECT COUNT(*) FROM OrderHistory"));
        Assert.Equal(0L, Count(connection, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'AuditLog'"));
    }

    [Fact]
    public async Task StoreCancellation_Throws_OperationCanceled()
    {
        var store = new DbContextAuditStore<AuditedShopContext>(
            new ContextFactory<AuditedShopContext>(() => new AuditedShopContext(PlainOptions<AuditedShopContext>(_connection))));

        var entries = new[]
        {
            new AuditEntry { EntityType = "Order", EntityKey = "1", Operation = AuditOperation.Insert },
        };

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveAsync(entries, cancellation.Token));

        Assert.Equal(0L, Count(_connection, "SELECT COUNT(*) FROM AuditLog"));
    }

    private AuditedShopContext CreateShopContext()
    {
        var store = new DbContextAuditStore<AuditedShopContext>(
            new ContextFactory<AuditedShopContext>(() => new AuditedShopContext(PlainOptions<AuditedShopContext>(_connection))));

        var options = new DbContextOptionsBuilder<AuditedShopContext>()
            .UseSqlite(_connection)
            .UseAuditTrail(new StaticAuditUserProvider("u1"), store, o => o.ExcludedEntityTypes.Add(typeof(AuditLogRecord)))
            .Options;

        return new AuditedShopContext(options);
    }

    private static DbContextOptions<TContext> PlainOptions<TContext>(SqliteConnection connection)
        where TContext : DbContext
    {
        return new DbContextOptionsBuilder<TContext>().UseSqlite(connection).Options;
    }

    private static long Count(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar());
    }

    private static string Text(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (string)command.ExecuteScalar()!;
    }

    private sealed class ContextFactory<TContext>(Func<TContext> create) : IDbContextFactory<TContext>
        where TContext : DbContext
    {
        public TContext CreateDbContext() => create();

        public Task<TContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(create());
        }
    }

    public class AuditedShopContext(DbContextOptions<AuditedShopContext> options) : DbContext(options)
    {
        public DbSet<Order> Orders => Set<Order>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Order>().HasIndex(o => o.Customer).IsUnique();
            modelBuilder.ApplyAuditLog();
        }
    }

    public class OrderHistoryContext(DbContextOptions<OrderHistoryContext> options) : DbContext(options)
    {
        public DbSet<Order> Orders => Set<Order>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.ApplyAuditLog("OrderHistory");
        }
    }
}
