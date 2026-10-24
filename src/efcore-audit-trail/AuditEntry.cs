namespace EfCoreAuditTrail;

/// <summary>
/// A single recorded change to one entity, including who made it and what changed.
/// </summary>
public sealed class AuditEntry
{
    /// <summary>Unique identifier of the audit record.</summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>CLR type name of the audited entity.</summary>
    public required string EntityType { get; init; }

    /// <summary>Serialized primary key of the audited entity.</summary>
    public required string EntityKey { get; init; }

    /// <summary>Kind of change.</summary>
    public required AuditOperation Operation { get; init; }

    /// <summary>Identifier of the user who made the change, or <c>null</c> if unknown.</summary>
    public string? UserId { get; init; }

    /// <summary>UTC timestamp when the change was persisted.</summary>
    public DateTimeOffset TimestampUtc { get; init; } = DateTimeOffset.UtcNow;

    /// <summary>Per-property old/new values. Only changed properties are included for updates.</summary>
    public IReadOnlyDictionary<string, PropertyChange> Changes { get; init; } =
        new Dictionary<string, PropertyChange>();

    /// <summary>
    /// Returns a single human-readable log line describing this entry, as produced by
    /// <see cref="AuditEntryFormatter.Format"/>.
    /// </summary>
    /// <returns>The formatted audit line.</returns>
    public override string ToString() => AuditEntryFormatter.Format(this);
}

/// <summary>
/// Old and new values of a single property.
/// </summary>
/// <param name="OldValue">Value before the change, or <c>null</c> for inserts.</param>
/// <param name="NewValue">Value after the change, or <c>null</c> for deletes.</param>
public sealed record PropertyChange(object? OldValue, object? NewValue);
