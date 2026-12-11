using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailInterceptorConcurrencyTests
{
    private static DbContextOptions<TestDbContext> CreateSharedOptions(string databaseName, params IInterceptor[] interceptors) =>
        new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase(databaseName)
            .AddInterceptors(interceptors)
            .Options;

    [Fact]
    public async Task SharedInterceptor_TwoContextsInterleaved_EachBatchGoesToItsOwnSave()
    {
        var store = new CollectingAuditStore();
        var interceptor = new AuditTrailInterceptor(new AuditTrailOptions(), new FixedUserProvider("user-1"), store);
        var gate = new GateOnFirstSaveInterceptor();
        var options = CreateSharedOptions(Guid.NewGuid().ToString(), interceptor, gate);

        await using var ctxA = new TestDbContext(options);
        await using var ctxB = new TestDbContext(options);

        var orderA = new Order { Customer = "Alice", Total = 10m, Status = "New" };
        var orderB = new Order { Customer = "Bob", Total = 20m, Status = "New" };
        ctxA.Orders.Add(orderA);
        ctxB.Orders.Add(orderB);

        // A captures its batch, then parks inside SavingChanges (after the interceptor has captured).
        var saveA = ctxA.SaveChangesAsync();
        await gate.Entered;

        // B runs its whole save while A is parked.
        await ctxB.SaveChangesAsync();

        gate.Release();
        await saveA;

        Assert.Equal(2, store.Entries.Count);
        Assert.All(store.Entries, e => Assert.Equal(AuditOperation.Insert, e.Operation));

        var entryA = Assert.Single(store.Entries, e => CustomerOf(e) == "Alice");
        Assert.Equal(orderA.Id.ToString(), entryA.EntityKey);

        var entryB = Assert.Single(store.Entries, e => CustomerOf(e) == "Bob");
        Assert.Equal(orderB.Id.ToString(), entryB.EntityKey);
    }

    [Fact]
    public async Task SharedInterceptor_ParallelSaves_RecordsAllInserts()
    {
        const int count = 50;
        var store = new InMemoryAuditStore();
        var interceptor = new AuditTrailInterceptor(new AuditTrailOptions(), new FixedUserProvider("user-1"), store);
        var options = CreateSharedOptions(Guid.NewGuid().ToString(), interceptor);

        var tasks = Enumerable.Range(0, count).Select(async i =>
        {
            await using var ctx = new TestDbContext(options);
            ctx.Orders.Add(new Order { Customer = $"customer-{i}", Total = i, Status = "New" });
            await ctx.SaveChangesAsync();
        });

        await Task.WhenAll(tasks);

        var entries = store.Entries;
        Assert.Equal(count, entries.Count);
        Assert.All(entries, e => Assert.Equal(AuditOperation.Insert, e.Operation));
        Assert.Equal(count, entries.Select(CustomerOf).Distinct().Count());
    }

    private static string? CustomerOf(AuditEntry entry) =>
        entry.Changes.TryGetValue("Customer", out var change) ? change.NewValue as string : null;

    /// <summary>
    /// Parks the first <c>SavingChangesAsync</c> call until <see cref="Release"/> is invoked.
    /// Registered after the audit interceptor, so the audit batch is already captured when it parks.
    /// </summary>
    private sealed class GateOnFirstSaveInterceptor : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        public Task Entered => _entered.Task;

        public void Release() => _release.TrySetResult();

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                _entered.TrySetResult();
                await _release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }

            return result;
        }
    }
}
