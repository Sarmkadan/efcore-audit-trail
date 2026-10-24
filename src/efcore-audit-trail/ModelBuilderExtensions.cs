using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace EfCoreAuditTrail;

/// <summary>
/// Model configuration helpers for mapping the audit log table in a <see cref="DbContext"/>.
/// </summary>
public static class ModelBuilderExtensions
{
    /// <summary>
    /// Maps <see cref="AuditLogRecord"/> to a table with the given name, including key, column constraints
    /// and indexes for looking up history by entity and by time.
    /// </summary>
    /// <param name="modelBuilder">Model builder of the context that stores the audit log.</param>
    /// <param name="tableName">Name of the audit log table. Default: <c>AuditLog</c>.</param>
    /// <returns>The same model builder for chaining.</returns>
    public static ModelBuilder ApplyAuditLog(this ModelBuilder modelBuilder, string tableName = "AuditLog")
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(tableName);

        modelBuilder.Entity<AuditLogRecord>(entity =>
        {
            entity.ToTable(tableName);

            entity.HasKey(e => e.Id);

            entity.Property(e => e.EntityType)
                .IsRequired()
                .HasMaxLength(512);

            entity.Property(e => e.EntityKey)
                .IsRequired()
                .HasMaxLength(256);

            entity.Property(e => e.Operation)
                .HasConversion<string>()
                .IsRequired()
                .HasMaxLength(16);

            entity.Property(e => e.UserId)
                .HasMaxLength(256);

            entity.HasIndex(e => new { e.EntityType, e.EntityKey });

            entity.HasIndex(e => e.TimestampUtc);
        });

        return modelBuilder;
    }

    /// <summary>
    /// Maps <see cref="AuditLogRecord"/> using the table name from <paramref name="options"/>.
    /// </summary>
    /// <param name="modelBuilder">Model builder of the context that stores the audit log.</param>
    /// <param name="options">Audit configuration whose <see cref="AuditTrailOptions.TableName"/> is used.</param>
    /// <returns>The same model builder for chaining.</returns>
    public static ModelBuilder ApplyAuditLog(this ModelBuilder modelBuilder, AuditTrailOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return modelBuilder.ApplyAuditLog(options.TableName);
    }
}
