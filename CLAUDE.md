# efcore-audit-trail

Automatic audit logging for EF Core entity changes with user tracking and diff storage.

## Commands

```
dotnet build
dotnet test
dotnet pack src/efcore-audit-trail -c Release
```

## Architecture

- `src/efcore-audit-trail/` - the library (`EfCoreAuditTrail` package)
  - `AuditTrailInterceptor` - `SaveChangesInterceptor`; captures changes before save, persists after
  - `IAuditUserProvider` - resolves current user id
  - `IAuditStore` - persists `AuditEntry` batches
  - `AuditEntry` / `PropertyChange` / `AuditOperation` - the data model
  - `AuditTrailOptions` - exclusions, diff toggle, table name
  - `DbContextOptionsBuilderExtensions.UseAuditTrail` - registration entry point
- `tests/efcore-audit-trail.Tests/` - xunit tests

## Conventions

- File-scoped namespaces, braces always, 4-space indent (see `.editorconfig`)
- Nullable enabled, warnings are errors (`Directory.Build.props`)
- Public members need XML docs
- No EF provider dependency in the library; tests use InMemory/SQLite
- Commit messages: conventional commits (`feat:`, `fix:`, `test:`, `docs:`)
