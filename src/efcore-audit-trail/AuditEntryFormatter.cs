using System.Globalization;
using System.Text;

namespace EfCoreAuditTrail;

/// <summary>
/// Renders an <see cref="AuditEntry"/> as a single human-readable line suitable for log output.
/// </summary>
public static class AuditEntryFormatter
{
    /// <summary>
    /// Formats an audit entry as one line, for example
    /// <c>2026-09-24T10:15:00Z Update Orders.Order#42 by user-7: Status 'New' -> 'Paid', Total 10 -> 12.5</c>.
    /// </summary>
    /// <param name="entry">The audit entry to format.</param>
    /// <returns>
    /// The timestamp in UTC (second precision), operation, entity type and key, user (or <c>&lt;anonymous&gt;</c>),
    /// and then the changed properties sorted by name. The colon section is omitted when there are no changes.
    /// </returns>
    public static string Format(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var sb = new StringBuilder();
        sb.Append(entry.TimestampUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        sb.Append(' ').Append(entry.Operation).Append(' ');
        sb.Append(entry.EntityType).Append('#').Append(entry.EntityKey);
        sb.Append(" by ").Append(entry.UserId ?? "<anonymous>");

        if (entry.Changes.Count == 0)
            return sb.ToString();

        sb.Append(": ");
        var first = true;
        foreach (var (name, change) in entry.Changes.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            if (!first)
                sb.Append(", ");
            first = false;

            sb.Append(name).Append(' ')
                .Append(FormatValue(change.OldValue))
                .Append(" -> ")
                .Append(FormatValue(change.NewValue));
        }

        return sb.ToString();
    }

    private static string FormatValue(object? value) => value switch
    {
        null => "null",
        string s => $"'{s}'",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null",
    };
}
