using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditEntryTests
{
    [Fact]
    public void NewEntries_GetDistinctNonEmptyIds()
    {
        var first = new AuditEntry { EntityType = "Order", EntityKey = "1", Operation = AuditOperation.Insert };
        var second = new AuditEntry { EntityType = "Order", EntityKey = "2", Operation = AuditOperation.Insert };

        Assert.NotEqual(Guid.Empty, first.Id);
        Assert.NotEqual(Guid.Empty, second.Id);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void TimestampUtc_DefaultsToCurrentUtcTime()
    {
        var before = DateTimeOffset.UtcNow;
        var entry = new AuditEntry { EntityType = "Order", EntityKey = "1", Operation = AuditOperation.Insert };
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(TimeSpan.Zero, entry.TimestampUtc.Offset);
        Assert.InRange(entry.TimestampUtc, before.AddSeconds(-5), after.AddSeconds(5));
    }

    [Fact]
    public void Changes_DefaultsToEmptyDictionary()
    {
        var entry = new AuditEntry { EntityType = "Order", EntityKey = "1", Operation = AuditOperation.Insert };

        Assert.NotNull(entry.Changes);
        Assert.Empty(entry.Changes);
    }

    [Fact]
    public void PropertyChange_HasValueEquality()
    {
        Assert.Equal(new PropertyChange("a", "b"), new PropertyChange("a", "b"));
        Assert.NotEqual(new PropertyChange("a", "b"), new PropertyChange("a", "c"));
    }

    [Fact]
    public void Changes_ExposesPropertyChangeByName()
    {
        var entry = new AuditEntry
        {
            EntityType = "Order",
            EntityKey = "1",
            Operation = AuditOperation.Update,
            Changes = new Dictionary<string, PropertyChange>
            {
                ["Status"] = new PropertyChange("New", "Paid"),
            },
        };

        Assert.Single(entry.Changes);
        Assert.Equal(new PropertyChange("New", "Paid"), entry.Changes["Status"]);
    }

    [Fact]
    public void UserId_DefaultsToNull()
    {
        var entry = new AuditEntry { EntityType = "Order", EntityKey = "1", Operation = AuditOperation.Insert };

        Assert.Null(entry.UserId);
    }
}
