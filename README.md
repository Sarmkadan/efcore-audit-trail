# efcore-audit-trail

Automatic audit logging for all EF Core entity changes with user tracking and diff storage.

## Features

- Hooks into `SaveChanges` via an EF Core `SaveChangesInterceptor` - no changes to your entities
- Records insert / update / delete with entity type, primary key and UTC timestamp
- Attaches the current user id through a pluggable `IAuditUserProvider`
- Stores per-property old/new diffs (only changed properties for updates)
- Pluggable `IAuditStore` - same database, separate database, queue or file
- Exclude sensitive properties or whole entity types via options

## Quick start

The example below is a complete ASP.NET Core setup. It uses a custom user provider and a custom store; built-in alternatives are listed at the end of this section.

### 1. Register the audit trail

`UseAuditTrail` takes the user provider and the store. The optional callback configures `AuditTrailOptions`.

```csharp
using EfCoreAuditTrail;
using Microsoft.EntityFrameworkCore;
using Shop;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Default")!;

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IAuditUserProvider, HttpContextUserProvider>();
builder.Services.AddSingleton<IAuditStore, LoggingAuditStore>();

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    options.UseSqlServer(connectionString)
           .UseAuditTrail(
               userProvider: sp.GetRequiredService<IAuditUserProvider>(),
               store: sp.GetRequiredService<IAuditStore>(),
               configure: o =>
               {
                   o.ExcludedProperties.Add("PasswordHash");
                   o.AnonymousUserId = "system";
               });
});
```

### 2. Your context and entities

No audit-specific changes are needed on your entities.

```csharp
using Microsoft.EntityFrameworkCore;

namespace Shop;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Order> Orders => Set<Order>();
}

public sealed class Order
{
    public int Id { get; set; }
    public string Status { get; set; } = "New";
}
```

### 3. Implement `IAuditUserProvider`

```csharp
using System.Security.Claims;
using EfCoreAuditTrail;
using Microsoft.AspNetCore.Http;

public sealed class HttpContextUserProvider(IHttpContextAccessor accessor) : IAuditUserProvider
{
    public string? GetCurrentUserId() =>
        accessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
}
```

### 4. Implement `IAuditStore`

The store receives each batch after `SaveChanges` succeeds, so failed saves are not written.

```csharp
using EfCoreAuditTrail;
using Microsoft.Extensions.Logging;

public sealed class LoggingAuditStore(ILogger<LoggingAuditStore> logger) : IAuditStore
{
    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        foreach (var entry in entries)
        {
            logger.LogInformation("Audit {Operation} {EntityType}#{EntityKey} by {UserId} at {TimestampUtc:O}",
                entry.Operation, entry.EntityType, entry.EntityKey, entry.UserId ?? "<anonymous>", entry.TimestampUtc);
            foreach (var (property, change) in entry.Changes)
                logger.LogInformation("  {Property}: {OldValue} -> {NewValue}", property, change.OldValue, change.NewValue);
        }

        return Task.CompletedTask;
    }
}
```

### 5. What gets recorded

Saving a changed order:

```csharp
var order = await db.Orders.FindAsync(42);
order!.Status = "Paid";
await db.SaveChangesAsync();
```

The interceptor produces one `AuditEntry` for this update. `Id` and `TimestampUtc` are filled in automatically, and `Changes` contains only the properties that changed:

```csharp
new AuditEntry
{
    EntityType = "Shop.Order",
    EntityKey = "42",
    Operation = AuditOperation.Update,
    UserId = "user-7",
    Changes = new Dictionary<string, PropertyChange>
    {
        ["Status"] = new PropertyChange("New", "Paid"),
    },
};
```

`EntityKey` holds the primary-key value. For a single-column key it is the value itself (`42`, a GUID in `D` format, a `DateTime` in `O` format, a `byte[]` as lowercase hex). For a composite key the parts are joined with `|`, and inside each part `\` is written as `\\` and `|` as `\|`. For example, `HasKey(x => new { x.OrderNo, x.Sku })` with `("a|b", "c")` gives `a\|b|c`, and `("a", "b|c")` gives `a|b\|c`, so the two rows get different keys.

`entry.ToString()` renders it as one line:

```
2026-10-24T10:15:00Z Update Shop.Order#42 by user-7: Status 'New' -> 'Paid'
```

### Built-in stores and providers

- `InMemoryAuditStore` keeps entries in memory (`Entries`, `Clear()`). It is meant for tests and demos.
- `JsonLinesAuditStore(filePath)` appends one JSON object per line to a file.
- `DbContextAuditStore<TContext>` writes `AuditLogRecord` rows through an `IDbContextFactory<TContext>`. Call `modelBuilder.ApplyAuditLog()` in `OnModelCreating`. `AuditLogRecord` is excluded from auditing automatically, so the audit writes are not audited themselves.
- `CompositeAuditStore` sends each batch to several stores, one after another.
- `StaticAuditUserProvider(userId)` always returns the same user id, for example for background jobs.
- `DelegateAuditUserProvider` resolves the user from a delegate, or from an `AsyncLocal<string?>` via `FromAsyncLocal`.
- `NullAuditUserProvider.Instance` never resolves a user, so changes fall back to `AnonymousUserId`.

## Configuration

The optional `configure` callback of `UseAuditTrail` receives an `AuditTrailOptions` instance. Every property has a default, so the callback can be left out.

With dependency injection, `AddAuditTrail` runs `configure` once at registration and validates the result, so an invalid setting throws `InvalidOperationException` at startup. The first `AddAuditTrail` call wins: if the options are already registered, later calls are ignored, including their `configure` callbacks.

| Property | Type | Default | Purpose |
|---|---|---|---|
| `TableName` | `string` | `AuditLog` | Table that `AuditLogRecord` maps to when the model is configured with `ApplyAuditLog`. Pass the same name to `ApplyAuditLog`. |
| `StoreDiff` | `bool` | `true` | When `true`, each entry records the old and new values of the changed properties. When `false`, entries keep the operation, key, user and timestamp, but `Changes` is empty. |
| `ExcludedProperties` | `ISet<string>` | empty | Property names that are never recorded. Matching is ordinal and case-sensitive: `PasswordHash` excludes `PasswordHash` but not `passwordhash`. |
| `ExcludedEntityTypes` | `ISet<Type>` | empty | CLR types that are never audited. Matching uses the mapped CLR type, so proxies match their base type, and derived types are not excluded by their base type. `AuditLogRecord` is always excluded, so it does not need to be listed. |
| `AnonymousUserId` | `string?` | `null` | User id used when `IAuditUserProvider.GetCurrentUserId()` returns `null`, for example `"system"`. If it is also `null`, the entry's `UserId` is `null`. |

```csharp
options.UseAuditTrail(
    userProvider: sp.GetRequiredService<IAuditUserProvider>(),
    store: sp.GetRequiredService<IAuditStore>(),
    configure: o =>
    {
        o.TableName = "AuditLog";
        o.StoreDiff = true;
        o.ExcludedProperties.Add("PasswordHash");
        o.AnonymousUserId = "system";
    });
```

## How it works

- `AuditTrailInterceptor` captures the change tracker in `SavingChangesAsync` (the synchronous `SavingChanges` does the same), before anything is written. It keeps Added, Modified and Deleted entities, skipping excluded types and entities without a primary key.
- The user is resolved once per save through `IAuditUserProvider`, falling back to `AnonymousUserId`. The per-property diff is built using `ExcludedProperties` and `StoreDiff`.
- Inserted entities have no key until the database assigns one, so the interceptor holds on to their `EntityEntry`.
- In `SavedChangesAsync`, after the save succeeds, generated keys are resolved from those entries and the whole batch is passed to `IAuditStore.SaveAsync` in a single call.
- If the save fails, `SaveChangesFailedAsync` discards the captured batch, so a failed save produces no audit rows.
- The captured state is cleared after every save, so one save's batch never leaks into the next.

## Installation

```
dotnet add package EfCoreAuditTrail
```

Requires .NET 8 and EF Core 8.

## Status

Version 0.1.0, pre-release. The interceptor, the options, and the built-in stores and providers listed above are implemented. The API may still change before 1.0.

## License

MIT - see [LICENSE](LICENSE).
