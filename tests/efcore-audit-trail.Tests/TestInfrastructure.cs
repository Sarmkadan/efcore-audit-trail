using Microsoft.EntityFrameworkCore;

namespace EfCoreAuditTrail.Tests;

public class Order
{
    public int Id { get; set; }
    public string Customer { get; set; } = string.Empty;
    public decimal Total { get; set; }
    public string Status { get; set; } = string.Empty;
}

public class User
{
    public int Id { get; set; }
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
}

public class TestDbContext : DbContext
{
    public TestDbContext(DbContextOptions<TestDbContext> options) : base(options) { }

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<User> Users => Set<User>();
}

public class CollectingAuditStore : IAuditStore
{
    public List<AuditEntry> Entries { get; } = new();

    /// <summary>Number of times <see cref="SaveAsync"/> was invoked, regardless of batch size.</summary>
    public int SaveCallCount { get; private set; }

    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        SaveCallCount++;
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
