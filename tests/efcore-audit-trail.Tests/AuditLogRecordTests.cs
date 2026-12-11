using System.Globalization;
using System.Text.Json;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditLogRecordTests
{
    private const string Property = "Value";

    [Fact]
    public void FromEntry_NoChanges_ChangesJsonIsNull()
    {
        var entry = NewEntry(new Dictionary<string, PropertyChange>());

        var record = AuditLogRecord.FromEntry(entry);

        Assert.Null(record.ChangesJson);
    }

    [Fact]
    public void FromEntry_CopiesIdTypeKeyOperationUserTimestamp()
    {
        var id = Guid.NewGuid();
        var timestamp = new DateTimeOffset(2026, 12, 11, 10, 30, 0, TimeSpan.Zero);
        var entry = new AuditEntry
        {
            Id = id,
            EntityType = "Order",
            EntityKey = "42",
            Operation = AuditOperation.Delete,
            UserId = "alice",
            TimestampUtc = timestamp,
        };

        var record = AuditLogRecord.FromEntry(entry);

        Assert.Equal(id, record.Id);
        Assert.Equal("Order", record.EntityType);
        Assert.Equal("42", record.EntityKey);
        Assert.Equal(AuditOperation.Delete, record.Operation);
        Assert.Equal("alice", record.UserId);
        Assert.Equal(timestamp, record.TimestampUtc);
    }

    [Fact]
    public void RoundTrip_Int_BecomesLong()
    {
        var change = RoundTrip(5);

        Assert.Equal(5L, Assert.IsType<long>(change.NewValue));
    }

    [Fact]
    public void RoundTrip_Decimal_1_5_StaysDecimal()
    {
        var change = RoundTrip(1.5m);

        Assert.Equal(1.5m, Assert.IsType<decimal>(change.NewValue));
    }

    [Fact]
    public void RoundTrip_LargeDouble_1e300_BecomesDouble()
    {
        var change = RoundTrip(1e300);

        Assert.Equal(1e300, Assert.IsType<double>(change.NewValue));
    }

    [Fact]
    public void RoundTrip_Bool_And_Null()
    {
        var change = RoundTrip(true, false);
        Assert.Equal(true, change.OldValue);
        Assert.Equal(false, change.NewValue);

        var nullChange = RoundTrip(null);
        Assert.Null(nullChange.NewValue);
    }

    [Fact]
    public void RoundTrip_Guid_And_DateTime_BecomeIsoStrings()
    {
        // Lossy by design: the stored JSON carries no type information, so Guid and DateTime come back as strings.
        var guid = Guid.Parse("3f2504e0-4f89-11d3-9a0c-0305e82c3301");
        var dateTime = new DateTime(2026, 12, 11, 10, 30, 0, DateTimeKind.Utc);

        var guidChange = RoundTrip(guid);
        Assert.Equal(guid.ToString(), Assert.IsType<string>(guidChange.NewValue));

        var dateChange = RoundTrip(dateTime);
        var text = Assert.IsType<string>(dateChange.NewValue);
        Assert.Equal(dateTime, DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    [Fact]
    public void RoundTrip_ByteArray_BecomesBase64String()
    {
        var bytes = new byte[] { 0x01, 0x02, 0xFF };

        var change = RoundTrip(bytes);

        Assert.Equal(Convert.ToBase64String(bytes), Assert.IsType<string>(change.NewValue));
    }

    [Fact]
    public void RoundTrip_PropertyNameWithUnicodeAndDots()
    {
        const string name = "Адрес.City";
        var entry = NewEntry(new Dictionary<string, PropertyChange>
        {
            [name] = new PropertyChange("old", "new"),
        });

        var restored = AuditLogRecord.FromEntry(entry).ToEntry();

        Assert.Equal("new", restored.Changes[name].NewValue);
    }

    [Fact]
    public void ChangesJson_UsesPascalCaseOldValueNewValue()
    {
        var entry = NewEntry(new Dictionary<string, PropertyChange>
        {
            [Property] = new PropertyChange(1, 2),
        });

        var json = AuditLogRecord.FromEntry(entry).ChangesJson;

        Assert.NotNull(json);
        Assert.Contains("\"OldValue\"", json);
        Assert.Contains("\"NewValue\"", json);
    }

    [Fact]
    public void ToEntry_MalformedChangesJson_ThrowsJsonException()
    {
        var record = NewRecord("{not json");

        Assert.Throws<JsonException>(() => record.ToEntry());
    }

    [Fact]
    public void ToEntry_ChangesJsonLiteralNull_ReturnsEmptyChanges()
    {
        var record = NewRecord("null");

        var entry = record.ToEntry();

        Assert.Empty(entry.Changes);
    }

    [Fact]
    public void FromEntry_NullEntry_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => AuditLogRecord.FromEntry(null!));
    }

    [Fact]
    public void RoundTrip_UnderDeDeCulture_DecimalUnchanged()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            var change = RoundTrip(1.5m);

            Assert.Equal(1.5m, Assert.IsType<decimal>(change.NewValue));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static PropertyChange RoundTrip(object? newValue) => RoundTrip(null, newValue);

    private static PropertyChange RoundTrip(object? oldValue, object? newValue)
    {
        var entry = NewEntry(new Dictionary<string, PropertyChange>
        {
            [Property] = new PropertyChange(oldValue, newValue),
        });

        return AuditLogRecord.FromEntry(entry).ToEntry().Changes[Property];
    }

    private static AuditEntry NewEntry(IReadOnlyDictionary<string, PropertyChange> changes) => new()
    {
        EntityType = "Order",
        EntityKey = "1",
        Operation = AuditOperation.Update,
        Changes = changes,
    };

    private static AuditLogRecord NewRecord(string? changesJson) => new()
    {
        EntityType = "Order",
        EntityKey = "1",
        Operation = AuditOperation.Update,
        ChangesJson = changesJson,
    };
}
