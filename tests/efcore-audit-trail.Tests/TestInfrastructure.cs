using Microsoft.EntityFrameworkCore;

namespace EfCoreAuditTrail.Tests;

public class Order
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public decimal Total { get; set; }
}

public class TestDbContext : DbContext
{
    public TestDbContext(DbContextOptions<TestDbContext> options) : base(options) { }

    public DbSet<Order> Orders => Set<Order>();
}

public class CollectingAuditStore : IAuditStore
{
    public List<AuditEntry> Entries { get; } = new();

    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        Entries.AddRange(entries);
        return Task.CompletedTask;
    }
}

public class FixedUserProvider : IAuditUserProvider
{
    private readonly string? _userId;

    public FixedUserProvider(string? userId)
    {
        _userId = userId;
    }

    public string? GetCurrentUserId() => _userId;
}
