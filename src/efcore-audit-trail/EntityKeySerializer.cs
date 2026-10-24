using System.Globalization;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EfCoreAuditTrail;

/// <summary>
/// Builds the textual primary-key identifier stored in <see cref="AuditEntry.EntityKey"/>.
/// Values are formatted with <see cref="CultureInfo.InvariantCulture"/> so the same row yields the same
/// key regardless of the server's culture.
/// </summary>
internal static class EntityKeySerializer
{
    private const string KeySeparator = "|";

    /// <summary>
    /// Serializes the current primary-key values of a tracked entity.
    /// </summary>
    /// <param name="entry">The tracked entity.</param>
    /// <returns>
    /// The key value for a single-column key, or the key values joined with "|" in metadata order for a
    /// composite key. Returns <see cref="string.Empty"/> when the entity type has no primary key.
    /// </returns>
    public static string Serialize(EntityEntry entry)
    {
        var keyProps = entry.Metadata.FindPrimaryKey()?.Properties;
        if (keyProps is not { Count: > 0 })
            return string.Empty;

        return string.Join(KeySeparator, keyProps.Select(p => FormatValue(entry.Property(p.Name).CurrentValue)));
    }

    /// <summary>
    /// Formats a single key value. Guid, DateTime and DateTimeOffset use fixed invariant formats
    /// ("D" and "O") so that the key does not depend on culture or on the default <c>ToString</c> format.
    /// </summary>
    private static string FormatValue(object? value) => value switch
    {
        Guid guid => guid.ToString("D", CultureInfo.InvariantCulture),
        DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
    };
}
