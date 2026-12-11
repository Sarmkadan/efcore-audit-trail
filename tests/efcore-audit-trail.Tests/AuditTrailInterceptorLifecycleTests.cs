using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorLifecycleTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public AuditTrailInterceptorLifecycleTests()
    {
        _connection.Open();

        using var context = new UniqueCustomerContext(PlainOptions());
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public void SyncSaveChanges_Insert_RecordsEntry()
    {
        var store = new CollectingAuditStore();
        using var ctx = CreateContext(store);

        var order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
        ctx.Orders.Add(order);
        ctx.SaveChanges();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Insert, entry.Operation);
        Assert.Equal(order.Id.ToString(), entry.EntityKey);
        Assert.Equal("Alice", entry.Changes["Customer"].NewValue);
        Assert.Equal(1, store.SaveCallCount);
    }

    [Fact]
    public void SyncSaveChanges_Update_RecordsDiff()
    {
        var seedStore = new CollectingAuditStore();
        Order order;
        using (var seed = CreateContext(seedStore))
        {
            order = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
            seed.Orders.Add(order);
            seed.SaveChanges();
        }

        var store = new CollectingAuditStore();
        using var ctx = CreateContext(store);

        var tracked = ctx.Orders.Single(o => o.Id == order.Id);
        tracked.Status = "Paid";
        ctx.SaveChanges();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Update, entry.Operation);
        Assert.Equal(order.Id.ToString(), entry.EntityKey);
        Assert.Equal(new[] { "Status" }, entry.Changes.Keys);
        Assert.Equal("New", entry.Changes["Status"].OldValue);
        Assert.Equal("Paid", entry.Changes["Status"].NewValue);
    }

    [Fact]
    public async Task FailedSave_DoesNotCallStore()
    {
        SeedRawCustomer("Alice");

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(store);

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 1m, Status = "New" });
        await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());

        Assert.Equal(0, store.SaveCallCount);
        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task FailedSave_ThenSuccessfulSave_OnlySecondBatchStored()
    {
        SeedRawCustomer("Alice");

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(store);

        var bad = new Order { Customer = "Alice", Total = 1m, Status = "New" };
        ctx.Orders.Add(bad);
        await Assert.ThrowsAsync<DbUpdateException>(() => ctx.SaveChangesAsync());

        ctx.Entry(bad).State = EntityState.Detached;

        var good = new Order { Customer = "Bob", Total = 2m, Status = "New" };
        ctx.Orders.Add(good);
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Insert, entry.Operation);
        Assert.Equal(good.Id.ToString(), entry.EntityKey);
        Assert.Equal("Bob", entry.Changes["Customer"].NewValue);
        Assert.Equal(1, store.SaveCallCount);
    }

    [Fact]
    public async Task StoreThrows_ExceptionPropagatesFromSaveChangesAsync_DataStillCommitted()
    {
        var store = new FlakyAuditStore { FailNextSave = true };
        await using var ctx = CreateContext(store);

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 1m, Status = "New" });

        // Current behaviour: the store runs after the database commit, so its exception reaches the caller
        // but the order row is already persisted and no audit entry is recorded.
        await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.SaveChangesAsync());

        Assert.Equal(1L, CountRows("SELECT COUNT(*) FROM Orders"));
        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task StoreThrows_NextSaveStartsWithCleanBatch()
    {
        var store = new FlakyAuditStore { FailNextSave = true };
        await using var ctx = CreateContext(store);

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 1m, Status = "New" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => ctx.SaveChangesAsync());

        var good = new Order { Customer = "Bob", Total = 2m, Status = "New" };
        ctx.Orders.Add(good);
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(good.Id.ToString(), entry.EntityKey);
        Assert.Equal("Bob", entry.Changes["Customer"].NewValue);
    }

    [Fact]
    public async Task MixedOperationsInOneSave_SingleBatchWithInsertUpdateDelete()
    {
        var seedStore = new CollectingAuditStore();
        Order alice;
        Order bob;
        using (var seed = CreateContext(seedStore))
        {
            alice = new Order { Customer = "Alice", Total = 42.00m, Status = "New" };
            bob = new Order { Customer = "Bob", Total = 10.00m, Status = "New" };
            seed.Orders.AddRange(alice, bob);
            seed.SaveChanges();
        }

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(store);

        var trackedAlice = await ctx.Orders.SingleAsync(o => o.Id == alice.Id);
        var trackedBob = await ctx.Orders.SingleAsync(o => o.Id == bob.Id);
        trackedAlice.Status = "Paid";
        ctx.Orders.Remove(trackedBob);
        var carol = new Order { Customer = "Carol", Total = 5m, Status = "New" };
        ctx.Orders.Add(carol);
        await ctx.SaveChangesAsync();

        Assert.Equal(1, store.SaveCallCount);
        Assert.Equal(3, store.Entries.Count);

        var update = Assert.Single(store.Entries, e => e.Operation == AuditOperation.Update);
        Assert.Equal(alice.Id.ToString(), update.EntityKey);
        Assert.Equal("Paid", update.Changes["Status"].NewValue);

        var delete = Assert.Single(store.Entries, e => e.Operation == AuditOperation.Delete);
        Assert.Equal(bob.Id.ToString(), delete.EntityKey);
        Assert.Equal("Bob", delete.Changes["Customer"].OldValue);

        var insert = Assert.Single(store.Entries, e => e.Operation == AuditOperation.Insert);
        Assert.Equal(carol.Id.ToString(), insert.EntityKey);
        Assert.Equal("Carol", insert.Changes["Customer"].NewValue);
    }

    [Fact]
    public void UserProviderCalledOncePerSave()
    {
        var provider = new CountingUserProvider("u");
        var store = new CollectingAuditStore();
        using var ctx = CreateContext(store, provider);

        ctx.Orders.Add(new Order { Customer = "Alice", Total = 1m, Status = "New" });
        ctx.Orders.Add(new Order { Customer = "Bob", Total = 2m, Status = "New" });
        ctx.SaveChanges();

        Assert.Equal(2, store.Entries.Count);
        Assert.Equal(1, provider.CallCount);
    }

    private UniqueCustomerContext CreateContext(IAuditStore store, IAuditUserProvider? userProvider = null)
    {
        var interceptor = new AuditTrailInterceptor(
            new AuditTrailOptions(),
            userProvider ?? new FixedUserProvider("u"),
            store);

        var options = new DbContextOptionsBuilder<UniqueCustomerContext>()
            .UseSqlite(_connection)
            .AddInterceptors(interceptor)
            .Options;

        return new UniqueCustomerContext(options);
    }

    private DbContextOptions<UniqueCustomerContext> PlainOptions() =>
        new DbContextOptionsBuilder<UniqueCustomerContext>().UseSqlite(_connection).Options;

    private void SeedRawCustomer(string customer)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = "INSERT INTO Orders (Customer, Total, Status) VALUES ($customer, 0, 'New')";
        command.Parameters.AddWithValue("$customer", customer);
        command.ExecuteNonQuery();
    }

    private long CountRows(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }

    /// <summary>Orders with a unique index on <see cref="Order.Customer"/>, so a duplicate insert fails in SQLite.</summary>
    private sealed class UniqueCustomerContext(DbContextOptions<UniqueCustomerContext> options) : DbContext(options)
    {
        public DbSet<Order> Orders => Set<Order>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Order>().HasIndex(o => o.Customer).IsUnique();
        }
    }

    private sealed class FlakyAuditStore : IAuditStore
    {
        public bool FailNextSave { get; set; }

        public List<AuditEntry> Entries { get; } = new();

        public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
        {
            if (FailNextSave)
            {
                FailNextSave = false;
                throw new InvalidOperationException("audit store unavailable");
            }

            Entries.AddRange(entries);
            return Task.CompletedTask;
        }
    }

    private sealed class CountingUserProvider(string userId) : IAuditUserProvider
    {
        public int CallCount { get; private set; }

        public string? GetCurrentUserId()
        {
            CallCount++;
            return userId;
        }
    }
}
