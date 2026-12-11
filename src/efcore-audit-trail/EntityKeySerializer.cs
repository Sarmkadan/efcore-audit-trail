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
    /// The key value for a single-column key, unescaped. For a composite key, the key values in metadata order,
    /// joined with "|"; within each part, "\" is written as "\\" and "|" as "\|" so that different key tuples
    /// cannot produce the same string. Returns <see cref="string.Empty"/> when the entity type has no primary key.
    /// </returns>
    public static string Serialize(EntityEntry entry)
    {
        var keyProps = entry.Metadata.FindPrimaryKey()?.Properties;
        if (keyProps is not { Count: > 0 })
            return string.Empty;

        var isComposite = keyProps.Count > 1;
        return string.Join(KeySeparator, keyProps.Select(p =>
        {
            var text = FormatValue(entry.Property(p.Name).CurrentValue);
            return isComposite ? EscapePart(text) : text;
        }));
    }

    /// <summary>
    /// Escapes a composite key part so that the "|" separator is unambiguous. Backslashes are doubled first,
    /// then separators are prefixed with a backslash.
    /// </summary>
    private static string EscapePart(string text) =>
        text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(KeySeparator, "\\" + KeySeparator, StringComparison.Ordinal);

    /// <summary>
    /// Formats a single key value. Guid, DateTime and DateTimeOffset use fixed invariant formats
    /// ("D" and "O") so that the key does not depend on culture or on the default <c>ToString</c> format.
    /// byte[] values are written as lowercase hex without separators.
    /// </summary>
    private static string FormatValue(object? value) => value switch
    {
        Guid guid => guid.ToString("D", CultureInfo.InvariantCulture),
        DateTime dateTime => dateTime.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dateTimeOffset => dateTimeOffset.ToString("O", CultureInfo.InvariantCulture),
        byte[] bytes => Convert.ToHexString(bytes).ToLowerInvariant(),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty
    };
}
