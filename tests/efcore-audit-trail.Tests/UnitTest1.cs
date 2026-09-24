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
}
