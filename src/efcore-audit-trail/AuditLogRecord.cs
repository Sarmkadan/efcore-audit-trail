using System.Text.Json;
using System.Text.Json.Serialization;

namespace EfCoreAuditTrail;

/// <summary>
/// Flat, EF Core-mappable representation of an <see cref="AuditEntry"/>. Per-property changes are stored
/// as a JSON document in <see cref="ChangesJson"/>, so the record maps to a single table without
/// owned or navigation types.
/// </summary>
public sealed class AuditLogRecord
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Unique identifier of the audit record.</summary>
    public Guid Id { get; set; }

    /// <summary>CLR type name of the audited entity.</summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>Serialized primary key of the audited entity.</summary>
    public string EntityKey { get; set; } = string.Empty;

    /// <summary>Kind of change.</summary>
    public AuditOperation Operation { get; set; }

    /// <summary>Identifier of the user who made the change, or <c>null</c> if unknown.</summary>
    public string? UserId { get; set; }

    /// <summary>UTC timestamp when the change was persisted.</summary>
    public DateTimeOffset TimestampUtc { get; set; }

    /// <summary>
    /// JSON object mapping each changed property name to its <c>OldValue</c> and <c>NewValue</c>,
    /// or <c>null</c> when the entry recorded no property changes.
    /// </summary>
    public string? ChangesJson { get; set; }

    /// <summary>
    /// Creates a record from an audit entry, serializing its changes into <see cref="ChangesJson"/>.
    /// </summary>
    /// <param name="entry">The audit entry to convert.</param>
    /// <returns>A record holding the same data as <paramref name="entry"/>.</returns>
    public static AuditLogRecord FromEntry(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        string? changesJson = null;
        if (entry.Changes.Count > 0)
        {
            var changes = entry.Changes.ToDictionary(
                change => change.Key,
                change => new PropertyChangeJson
                {
                    OldValue = JsonSerializer.SerializeToElement(change.Value.OldValue, JsonOptions),
                    NewValue = JsonSerializer.SerializeToElement(change.Value.NewValue, JsonOptions),
                });

            changesJson = JsonSerializer.Serialize(changes, JsonOptions);
        }

        return new AuditLogRecord
        {
            Id = entry.Id,
            EntityType = entry.EntityType,
            EntityKey = entry.EntityKey,
            Operation = entry.Operation,
            UserId = entry.UserId,
            TimestampUtc = entry.TimestampUtc,
            ChangesJson = changesJson,
        };
    }

    /// <summary>
    /// Converts this record back into an <see cref="AuditEntry"/>. Property values are returned as plain
    /// CLR values: strings, <see cref="long"/> or <see cref="decimal"/>/<see cref="double"/> for numbers,
    /// <see cref="bool"/>, or <c>null</c>. Nested objects and arrays are returned as their raw JSON text.
    /// </summary>
    /// <returns>An audit entry holding the same data as this record.</returns>
    public AuditEntry ToEntry()
    {
        var changes = new Dictionary<string, PropertyChange>();
        if (ChangesJson is not null)
        {
            var stored = JsonSerializer.Deserialize<Dictionary<string, PropertyChangeJson>>(ChangesJson, JsonOptions);
            foreach (var (property, change) in stored ?? [])
            {
                changes[property] = new PropertyChange(ToClrValue(change.OldValue), ToClrValue(change.NewValue));
            }
        }

        return new AuditEntry
        {
            Id = Id,
            EntityType = EntityType,
            EntityKey = EntityKey,
            Operation = Operation,
            UserId = UserId,
            TimestampUtc = TimestampUtc,
            Changes = changes,
        };
    }

    /// <summary>
    /// Converts a JSON value to the closest plain CLR value.
    /// </summary>
    /// <param name="element">The JSON value to convert.</param>
    /// <returns>The converted value, or the raw JSON text for objects and arrays.</returns>
    private static object? ToClrValue(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => element.GetString(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => element.TryGetInt64(out var integer)
            ? integer
            : element.TryGetDecimal(out var number) ? number : element.GetDouble(),
        _ => element.GetRawText(),
    };

    /// <summary>
    /// Shape of one property's entry inside <see cref="ChangesJson"/>.
    /// </summary>
    private sealed class PropertyChangeJson
    {
        /// <summary>Value before the change.</summary>
        [JsonPropertyName("OldValue")]
        public JsonElement OldValue { get; set; }

        /// <summary>Value after the change.</summary>
        [JsonPropertyName("NewValue")]
        public JsonElement NewValue { get; set; }
    }
}
