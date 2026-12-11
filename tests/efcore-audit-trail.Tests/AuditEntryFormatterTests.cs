using System.Globalization;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditEntryFormatterTests
{
    [Fact]
    public void Format_ReadmeExample_MatchesDocumentedLine()
    {
        var entry = CreateEntry(
            userId: "user-7",
            changes: ("Status", "New", "Paid"));

        Assert.Equal(
            "2026-10-24T10:15:00Z Update Shop.Order#42 by user-7: Status 'New' -> 'Paid'",
            AuditEntryFormatter.Format(entry));
    }

    [Fact]
    public void Format_NewlineInStringValue_ProducesSingleLine()
    {
        var entry = CreateEntry(
            userId: "user-7",
            changes: ("Status", "New", "Paid\n2026-10-24T10:15:00Z Delete Shop.Order#1 by admin"));

        var line = AuditEntryFormatter.Format(entry);

        Assert.DoesNotContain('\n', line);
        Assert.DoesNotContain('\r', line);
        Assert.Contains(@"\n", line);
    }

    [Fact]
    public void Format_CarriageReturnTabAndLineSeparators_AreEscaped()
    {
        var entry = CreateEntry(changes: ("Note", null, "a\rb\tc\u2028d\u2029e\u0001f"));

        var line = AuditEntryFormatter.Format(entry);

        Assert.Contains(@"'a\rb\tc\u2028d\u2029e\u0001f'", line);
    }

    [Fact]
    public void Format_QuotesAndBackslashesInStringValue_AreEscaped()
    {
        var entry = CreateEntry(changes: ("Name", "O'Brien", @"C:\temp"));

        Assert.Equal(
            @"2026-10-24T10:15:00Z Update Shop.Order#42 by user-7: Name 'O\'Brien' -> 'C:\\temp'",
            AuditEntryFormatter.Format(entry));
    }

    [Fact]
    public void Format_NullUser_UsesAnonymousPlaceholder()
    {
        var entry = CreateEntry(userId: null, changes: ("Status", "New", "Paid"));

        Assert.Equal(
            "2026-10-24T10:15:00Z Update Shop.Order#42 by <anonymous>: Status 'New' -> 'Paid'",
            AuditEntryFormatter.Format(entry));
    }

    [Fact]
    public void Format_UserIdWithNewline_IsEscaped()
    {
        var entry = CreateEntry(userId: "admin\nforged", changes: []);

        var line = AuditEntryFormatter.Format(entry);

        Assert.DoesNotContain('\n', line);
        Assert.Equal("2026-10-24T10:15:00Z Delete Shop.Order#42 by admin\\nforged", line);
    }

    [Fact]
    public void Format_ChangesAreOrderedOrdinally()
    {
        var entry = CreateEntry(changes: [("a", 1, 2), ("B", 3, 4)]);

        Assert.Equal(
            "2026-10-24T10:15:00Z Update Shop.Order#42 by user-7: B 3 -> 4, a 1 -> 2",
            AuditEntryFormatter.Format(entry));
    }

    [Fact]
    public void Format_DecimalUsesInvariantFormatting_UnderGermanCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            var entry = CreateEntry(changes: ("Ratio", null, 1.5m));

            Assert.EndsWith(": Ratio null -> 1.5", AuditEntryFormatter.Format(entry));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Format_DateTime_UsesRoundTripFormat()
    {
        var entry = CreateEntry(changes: ("Shipped", null, new DateTime(2026, 10, 24, 10, 15, 0, DateTimeKind.Utc)));

        Assert.EndsWith(": Shipped null -> 2026-10-24T10:15:00.0000000Z", AuditEntryFormatter.Format(entry));
    }

    [Fact]
    public void Format_LongString_IsCappedWithEllipsis()
    {
        var entry = CreateEntry(changes: ("Notes", null, new string('x', 1000)));

        var line = AuditEntryFormatter.Format(entry);
        var rendered = line[(line.IndexOf("Notes null -> ", StringComparison.Ordinal) + "Notes null -> ".Length)..];

        Assert.True(rendered.Length <= 256);
        Assert.EndsWith("...", rendered);
        Assert.Equal(256, rendered.Length);
    }

    [Fact]
    public void Format_LongEscapedString_IsNotCutInsideAnEscape()
    {
        var entry = CreateEntry(changes: ("Notes", null, new string('\n', 300)));

        var line = AuditEntryFormatter.Format(entry);
        var rendered = line[(line.IndexOf("Notes null -> ", StringComparison.Ordinal) + "Notes null -> ".Length)..];

        Assert.True(rendered.Length <= 256);
        Assert.Matches(@"^'(\\n)*\.\.\.$", rendered);
    }

    [Fact]
    public void Format_ByteArray_RendersHex()
    {
        var entry = CreateEntry(changes: ("Hash", null, new byte[] { 1, 2 }));

        Assert.EndsWith(": Hash null -> 0x0102", AuditEntryFormatter.Format(entry));
    }

    [Fact]
    public void Format_LongByteArray_IsTruncatedTo32Bytes()
    {
        var bytes = Enumerable.Range(0, 40).Select(i => (byte)i).ToArray();
        var entry = CreateEntry(changes: ("Hash", null, bytes));

        var expected = "0x" + Convert.ToHexString(bytes, 0, 32).ToLowerInvariant() + "...";
        Assert.EndsWith(": Hash null -> " + expected, AuditEntryFormatter.Format(entry));
    }

    [Fact]
    public void Format_NullEntry_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => AuditEntryFormatter.Format(null!));
    }

    private static AuditEntry CreateEntry(
        string? userId = "user-7",
        params (string Name, object? Old, object? New)[] changes)
    {
        return new AuditEntry
        {
            EntityType = "Shop.Order",
            EntityKey = "42",
            Operation = changes.Length == 0 ? AuditOperation.Delete : AuditOperation.Update,
            UserId = userId,
            TimestampUtc = new DateTimeOffset(2026, 10, 24, 10, 15, 0, TimeSpan.Zero),
            Changes = changes.ToDictionary(c => c.Name, c => new PropertyChange(c.Old, c.New)),
        };
    }
}
