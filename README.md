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

```csharp
services.AddDbContext<AppDbContext>((sp, options) =>
{
    options.UseSqlServer(connectionString)
           .UseAuditTrail(
               userProvider: sp.GetRequiredService<IAuditUserProvider>(),
               store: sp.GetRequiredService<IAuditStore>(),
               configure: o =>
               {
                   o.ExcludedProperties.Add("PasswordHash");
                   o.ExcludedEntityTypes.Add(typeof(AuditEntry));
               });
});
```

Implement `IAuditUserProvider` for your auth stack:

```csharp
public sealed class HttpContextUserProvider(IHttpContextAccessor accessor) : IAuditUserProvider
{
    public string? GetCurrentUserId() =>
        accessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
}
```

## Installation

```
dotnet add package EfCoreAuditTrail
```

Requires .NET 8 and EF Core 8.

## Status

Early scaffold. Public API is defined; interceptor logic is not implemented yet.

## License

MIT - see [LICENSE](LICENSE).
