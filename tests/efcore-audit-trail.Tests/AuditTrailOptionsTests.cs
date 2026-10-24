using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailOptionsTests
{
    [Fact]
    public void Defaults_AreSensible()
    {
        var options = new AuditTrailOptions();

        Assert.True(options.StoreDiff);
        Assert.Equal("AuditLog", options.TableName);
        Assert.Empty(options.ExcludedProperties);
    }

    [Fact]
    public void ExcludedProperties_IsCaseSensitive()
    {
        var options = new AuditTrailOptions();

        options.ExcludedProperties.Add("PasswordHash");

        Assert.Contains("PasswordHash", options.ExcludedProperties);
        Assert.DoesNotContain("passwordhash", options.ExcludedProperties);
    }

    [Fact]
    public void ExcludedProperties_AddingSameNameTwice_KeepsSingleElement()
    {
        var options = new AuditTrailOptions();

        Assert.True(options.ExcludedProperties.Add("PasswordHash"));
        Assert.False(options.ExcludedProperties.Add("PasswordHash"));

        Assert.Single(options.ExcludedProperties);
    }

    [Fact]
    public void ExcludedEntityTypes_ContainsOnlyAddedTypes()
    {
        var options = new AuditTrailOptions();

        options.ExcludedEntityTypes.Add(typeof(AuditEntry));

        Assert.Contains(typeof(AuditEntry), options.ExcludedEntityTypes);
        Assert.DoesNotContain(typeof(string), options.ExcludedEntityTypes);
    }

    [Fact]
    public void AnonymousUserId_DefaultsToNull()
    {
        var options = new AuditTrailOptions();

        Assert.Null(options.AnonymousUserId);
    }

    [Fact]
    public void AnonymousUserId_RoundTripsSetValue()
    {
        var options = new AuditTrailOptions
        {
            AnonymousUserId = "anonymous"
        };

        Assert.Equal("anonymous", options.AnonymousUserId);
    }

    [Fact]
    public void StoreDiff_CanBeSwitchedOff()
    {
        var options = new AuditTrailOptions
        {
            StoreDiff = false
        };

        Assert.False(options.StoreDiff);
    }

    [Fact]
    public void TableName_RoundTripsCustomName()
    {
        var options = new AuditTrailOptions
        {
            TableName = "Audit_Custom"
        };

        Assert.Equal("Audit_Custom", options.TableName);
    }
}
