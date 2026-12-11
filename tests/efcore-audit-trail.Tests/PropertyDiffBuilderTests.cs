using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

// Uses SQLite rather than the InMemory provider: EF Core 8's InMemory provider cannot materialize complex types on query.
public class PropertyDiffBuilderTests
{
    private static async Task<SqliteConnection> OpenDatabaseAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        await using var ctx = CreateContext(connection, new CollectingAuditStore());
        await ctx.Database.EnsureCreatedAsync();

        return connection;
    }

    private static DiffContext CreateContext(
        SqliteConnection connection,
        CollectingAuditStore store,
        AuditTrailOptions? options = null)
    {
        var interceptor = new AuditTrailInterceptor(options ?? new AuditTrailOptions(), new FixedUserProvider("u"), store);
        var dbOptions = new DbContextOptionsBuilder<DiffContext>()
            .UseSqlite(connection)
            .AddInterceptors(interceptor)
            .Options;

        return new DiffContext(dbOptions);
    }

    private static async Task<int> SeedAsync(SqliteConnection connection)
    {
        await using var ctx = CreateContext(connection, new CollectingAuditStore());

        var document = new DiffDocument
        {
            Blob = new byte[] { 1, 2, 3 },
            Address = new DiffAddress { Street = "Main", City = "Kyiv" },
        };
        ctx.Documents.Add(document);
        await ctx.SaveChangesAsync();

        return document.Id;
    }

    [Fact]
    public async Task Update_ByteArraySameContentMarkedModified_NotRecorded()
    {
        await using var connection = await OpenDatabaseAsync();
        var documentId = await SeedAsync(connection);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(connection, store);

        var document = await ctx.Documents.SingleAsync(d => d.Id == documentId);
        document.Blob = new byte[] { 1, 2, 3 };
        ctx.Entry(document).Property(d => d.Blob).IsModified = true;
        await ctx.SaveChangesAsync();

        Assert.DoesNotContain(store.Entries.SelectMany(e => e.Changes.Keys), key => key == "Blob");
    }

    [Fact]
    public async Task Update_ByteArrayDifferentContent_Recorded()
    {
        await using var connection = await OpenDatabaseAsync();
        var documentId = await SeedAsync(connection);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(connection, store);

        var document = await ctx.Documents.SingleAsync(d => d.Id == documentId);
        document.Blob = new byte[] { 9, 9 };
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Update, entry.Operation);
        var change = entry.Changes["Blob"];
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.IsType<byte[]>(change.OldValue));
        Assert.Equal(new byte[] { 9, 9 }, Assert.IsType<byte[]>(change.NewValue));
    }

    [Fact]
    public async Task Update_ComplexPropertyCity_RecordedAsDottedName()
    {
        await using var connection = await OpenDatabaseAsync();
        var documentId = await SeedAsync(connection);

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(connection, store);

        var document = await ctx.Documents.SingleAsync(d => d.Id == documentId);
        document.Address.City = "Sofia";
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(new[] { "Address.City" }, entry.Changes.Keys);
        Assert.Equal("Kyiv", entry.Changes["Address.City"].OldValue);
        Assert.Equal("Sofia", entry.Changes["Address.City"].NewValue);
    }

    [Fact]
    public async Task Insert_ComplexProperty_IncludesNestedValues()
    {
        await using var connection = await OpenDatabaseAsync();

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(connection, store);

        ctx.Documents.Add(new DiffDocument
        {
            Blob = Array.Empty<byte>(),
            Address = new DiffAddress { Street = "Main", City = "Kyiv" },
        });
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(AuditOperation.Insert, entry.Operation);
        Assert.Null(entry.Changes["Address.City"].OldValue);
        Assert.Equal("Kyiv", entry.Changes["Address.City"].NewValue);
        Assert.Null(entry.Changes["Address.Street"].OldValue);
        Assert.Equal("Main", entry.Changes["Address.Street"].NewValue);
    }

    [Fact]
    public async Task ExcludedDottedName_IsOmitted()
    {
        await using var connection = await OpenDatabaseAsync();
        var documentId = await SeedAsync(connection);

        var options = new AuditTrailOptions();
        options.ExcludedProperties.Add("Address.City");

        var store = new CollectingAuditStore();
        await using var ctx = CreateContext(connection, store, options);

        var document = await ctx.Documents.SingleAsync(d => d.Id == documentId);
        document.Address.City = "Sofia";
        document.Address.Street = "Elm";
        await ctx.SaveChangesAsync();

        var entry = Assert.Single(store.Entries);
        Assert.Equal(new[] { "Address.Street" }, entry.Changes.Keys);
    }
}

public class DiffDocument
{
    public int Id { get; set; }
    public byte[] Blob { get; set; } = Array.Empty<byte>();
    public DiffAddress Address { get; set; } = new();
}

public class DiffAddress
{
    public string Street { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
}

public class DiffContext : DbContext
{
    public DiffContext(DbContextOptions<DiffContext> options) : base(options) { }

    public DbSet<DiffDocument> Documents => Set<DiffDocument>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<DiffDocument>().ComplexProperty(d => d.Address);
    }
}
