using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditStoreGuardTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "audit-guard-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void InMemorySaveAsync_NullEntries_ThrowsWithParamName()
    {
        var store = new InMemoryAuditStore();

        var ex = Assert.Throws<ArgumentNullException>(() => { _ = store.SaveAsync(null!); });

        Assert.Equal("entries", ex.ParamName);
        Assert.Empty(store.Entries);
    }

    [Fact]
    public async Task InMemorySaveAsync_EmptyList_IsNoOp()
    {
        var store = new InMemoryAuditStore();
        await store.SaveAsync([CreateEntry("1")]);

        var task = store.SaveAsync([]);

        Assert.True(task.IsCompletedSuccessfully);
        await task;
        Assert.Single(store.Entries);
    }

    [Fact]
    public void JsonLinesSaveAsync_NullEntries_ThrowsWithParamName()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        var ex = Assert.Throws<ArgumentNullException>(() => { _ = store.SaveAsync(null!); });

        Assert.Equal("entries", ex.ParamName);
        Assert.False(File.Exists(filePath));
    }

    [Fact]
    public void JsonLinesSaveAsync_EmptyList_IsNoOpAndDoesNotCreateFile()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        var task = store.SaveAsync([]);

        Assert.True(task.IsCompletedSuccessfully);
        Assert.False(File.Exists(filePath));
        Assert.False(Directory.Exists(_directory));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void JsonLinesConstructor_NullOrWhitespacePath_ThrowsArgumentException(string? filePath)
    {
        // ThrowIfNullOrWhiteSpace reports null as ArgumentNullException, which derives from ArgumentException.
        var ex = Assert.ThrowsAny<ArgumentException>(() => new JsonLinesAuditStore(filePath!));

        Assert.Equal("filePath", ex.ParamName);
    }

    [Fact]
    public void CompositeConstructor_NullStores_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new CompositeAuditStore((IEnumerable<IAuditStore>)null!));

        Assert.Equal("stores", ex.ParamName);
    }

    [Fact]
    public void CompositeConstructor_NullArray_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new CompositeAuditStore((IAuditStore[])null!));

        Assert.Equal("stores", ex.ParamName);
    }

    [Fact]
    public void CompositeConstructor_NullElement_ThrowsArgumentException()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            new CompositeAuditStore(new InMemoryAuditStore(), null!, new InMemoryAuditStore()));

        Assert.Equal("stores", ex.ParamName);
    }

    [Fact]
    public void CompositeConstructor_NullElementInEnumerable_ThrowsArgumentException()
    {
        var stores = new IAuditStore?[] { new InMemoryAuditStore(), null };

        var ex = Assert.Throws<ArgumentException>(() => new CompositeAuditStore(stores!));

        Assert.Equal("stores", ex.ParamName);
    }

    [Fact]
    public void CompositeSaveAsync_NullEntries_ThrowsWithParamName()
    {
        var inner = new CountingStore();
        var composite = new CompositeAuditStore(inner);

        var ex = Assert.Throws<ArgumentNullException>(() => { _ = composite.SaveAsync(null!); });

        Assert.Equal("entries", ex.ParamName);
        Assert.Equal(0, inner.Calls);
    }

    [Fact]
    public void CompositeSaveAsync_EmptyList_IsNoOpAndDoesNotCallInnerStores()
    {
        var inner = new CountingStore();
        var composite = new CompositeAuditStore(inner);

        var task = composite.SaveAsync([]);

        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(0, inner.Calls);
    }

    [Fact]
    public void DbContextSaveAsync_NullEntries_ThrowsWithParamName()
    {
        var factory = new ThrowingContextFactory();
        var store = new DbContextAuditStore<DbContext>(factory);

        var ex = Assert.Throws<ArgumentNullException>(() => { _ = store.SaveAsync(null!); });

        Assert.Equal("entries", ex.ParamName);
        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void DbContextSaveAsync_EmptyList_IsNoOpAndDoesNotCreateContext()
    {
        var factory = new ThrowingContextFactory();
        var store = new DbContextAuditStore<DbContext>(factory);

        var task = store.SaveAsync([]);

        Assert.True(task.IsCompletedSuccessfully);
        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void DelegateConstructor_NullResolver_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => new DelegateAuditUserProvider(null!));

        Assert.Equal("resolver", ex.ParamName);
    }

    [Fact]
    public void DelegateFromAsyncLocal_NullCurrent_ThrowsWithParamName()
    {
        var ex = Assert.Throws<ArgumentNullException>(() => DelegateAuditUserProvider.FromAsyncLocal(null!));

        Assert.Equal("current", ex.ParamName);
    }

    private static AuditEntry CreateEntry(string key) => new()
    {
        EntityType = "Widget",
        EntityKey = key,
        Operation = AuditOperation.Insert,
    };

    private sealed class CountingStore : IAuditStore
    {
        public int Calls { get; private set; }

        public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingContextFactory : IDbContextFactory<DbContext>
    {
        public int Calls { get; private set; }

        public DbContext CreateDbContext()
        {
            Calls++;
            throw new InvalidOperationException("Context must not be created for this call.");
        }

        public Task<DbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            throw new InvalidOperationException("Context must not be created for this call.");
        }
    }
}
