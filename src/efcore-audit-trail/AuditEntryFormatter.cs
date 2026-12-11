using System.Globalization;
using System.Text;

namespace EfCoreAuditTrail;

/// <summary>
/// Renders an <see cref="AuditEntry"/> as a single human-readable line suitable for log output.
/// </summary>
public static class AuditEntryFormatter
{
    private const int MaxValueLength = 256;
    private const int MaxBytesShown = 32;
    private const string Ellipsis = "...";

    /// <summary>
    /// Formats an audit entry as one line, for example
    /// <c>2026-09-24T10:15:00Z Update Orders.Order#42 by user-7: Status 'New' -> 'Paid', Total 10 -> 12.5</c>.
    /// </summary>
    /// <param name="entry">The audit entry to format.</param>
    /// <returns>
    /// The timestamp in UTC (second precision), operation, entity type and key, user (or <c>&lt;anonymous&gt;</c>),
    /// and then the changed properties sorted by name. The colon section is omitted when there are no changes.
    /// Control characters in the key, user id and property names are written as <c>\n</c>, <c>\r</c>, <c>\t</c>
    /// or <c>\uXXXX</c>, so the result is always a single line. Quotes and backslashes in string values are escaped,
    /// and each rendered value is at most 256 characters, ending in <c>...</c> when cut.
    /// </returns>
    public static string Format(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        var sb = new StringBuilder();
        sb.Append(entry.TimestampUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture));
        sb.Append(' ').Append(entry.Operation).Append(' ');
        sb.Append(entry.EntityType).Append('#');
        AppendEscaped(sb, entry.EntityKey, quoted: false);
        sb.Append(" by ");
        AppendEscaped(sb, entry.UserId ?? "<anonymous>", quoted: false);

        if (entry.Changes.Count == 0)
            return sb.ToString();

        sb.Append(": ");
        var first = true;
        foreach (var (name, change) in entry.Changes.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            if (!first)
                sb.Append(", ");
            first = false;

            AppendEscaped(sb, name, quoted: false);
            sb.Append(' ')
                .Append(FormatValue(change.OldValue))
                .Append(" -> ")
                .Append(FormatValue(change.NewValue));
        }

        return sb.ToString();
    }

    private static string FormatValue(object? value) => value switch
    {
        null => "null",
        string s => FormatString(s),
        DateTime dt => dt.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("O", CultureInfo.InvariantCulture),
        byte[] bytes => FormatBytes(bytes),
        _ => Cap(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null"),
    };

    private static string FormatString(string value)
    {
        // Build the quoted form and cut it at an escape boundary so the result, including the
        // closing quote or the ellipsis, stays within MaxValueLength.
        var boundaryLimit = MaxValueLength - Ellipsis.Length;
        var sb = new StringBuilder("'");
        var boundary = 1;

        foreach (var c in value)
        {
            AppendEscaped(sb, c, quoted: true);
            if (sb.Length > MaxValueLength - 1)
            {
                sb.Length = boundary;
                return sb.Append(Ellipsis).ToString();
            }

            if (sb.Length <= boundaryLimit)
                boundary = sb.Length;
        }

        return sb.Append('\'').ToString();
    }

    private static string FormatBytes(byte[] bytes)
    {
        var shown = Math.Min(bytes.Length, MaxBytesShown);
        var hex = "0x" + Convert.ToHexString(bytes, 0, shown).ToLowerInvariant();
        return shown < bytes.Length ? hex + Ellipsis : hex;
    }

    private static string Cap(string text) =>
        text.Length <= MaxValueLength ? text : text[..(MaxValueLength - Ellipsis.Length)] + Ellipsis;

    private static void AppendEscaped(StringBuilder sb, string text, bool quoted)
    {
        foreach (var c in text)
            AppendEscaped(sb, c, quoted);
    }

    private static void AppendEscaped(StringBuilder sb, char c, bool quoted)
    {
        switch (c)
        {
            case '\n':
                sb.Append(@"\n");
                return;
            case '\r':
                sb.Append(@"\r");
                return;
            case '\t':
                sb.Append(@"\t");
                return;
            case '\\' when quoted:
                sb.Append(@"\\");
                return;
            case '\'' when quoted:
                sb.Append(@"\'");
                return;
        }

        if (c < 0x20 || c == '\u2028' || c == '\u2029')
            sb.Append(@"\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
        else
            sb.Append(c);
    }
}
