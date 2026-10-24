using Microsoft.EntityFrameworkCore;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class AuditTrailOptionsValidatorTests
{
    public static IEnumerable<object?[]> InvalidTableNames()
    {
        yield return new object?[] { null };
        yield return new object?[] { "" };
        yield return new object?[] { "  " };
        yield return new object?[] { "Audit Log" };
        yield return new object?[] { "Audit-Log" };
        yield return new object?[] { new string('a', AuditTrailOptionsValidator.MaxTableNameLength + 1) };
    }

    public static IEnumerable<object?[]> ValidTableNames()
    {
        yield return new object?[] { "AuditLog" };
        yield return new object?[] { "Audit_Log_2" };
        yield return new object?[] { "_" };
        yield return new object?[] { new string('a', AuditTrailOptionsValidator.MaxTableNameLength) };
    }

    [Fact]
    public void Validate_DefaultOptions_DoNotThrow()
    {
        var options = new AuditTrailOptions();

        AuditTrailOptionsValidator.Validate(options);
    }

    [Theory]
    [MemberData(nameof(InvalidTableNames))]
    public void Validate_InvalidTableName_Throws(string? tableName)
    {
        var options = new AuditTrailOptions { TableName = tableName! };

        var ex = Assert.Throws<InvalidOperationException>(() => AuditTrailOptionsValidator.Validate(options));

        Assert.Contains("TableName", ex.Message);
    }

    [Theory]
    [MemberData(nameof(ValidTableNames))]
    public void Validate_ValidTableName_DoesNotThrow(string tableName)
    {
        var options = new AuditTrailOptions { TableName = tableName };

        AuditTrailOptionsValidator.Validate(options);
    }

    [Fact]
    public void Validate_NullOptions_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => AuditTrailOptionsValidator.Validate(null!));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Validate_ExcludedPropertyNullOrWhitespace_Throws(string? name)
    {
        var options = new AuditTrailOptions();
        options.ExcludedProperties.Add(name!);

        var ex = Assert.Throws<InvalidOperationException>(() => AuditTrailOptionsValidator.Validate(options));

        Assert.Contains("ExcludedProperties", ex.Message);
    }

    [Fact]
    public void Validate_ExcludedPropertiesWithValidNames_DoesNotThrow()
    {
        var options = new AuditTrailOptions();
        options.ExcludedProperties.Add("PasswordHash");
        options.ExcludedProperties.Add("Secret");

        AuditTrailOptionsValidator.Validate(options);
    }

    [Fact]
    public void Validate_AnonymousUserIdNull_DoesNotThrow()
    {
        var options = new AuditTrailOptions { AnonymousUserId = null };

        AuditTrailOptionsValidator.Validate(options);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_AnonymousUserIdEmptyOrWhitespace_Throws(string value)
    {
        var options = new AuditTrailOptions { AnonymousUserId = value };

        var ex = Assert.Throws<InvalidOperationException>(() => AuditTrailOptionsValidator.Validate(options));

        Assert.Contains("AnonymousUserId", ex.Message);
    }

    [Fact]
    public void Validated_ValidOptions_ReturnsSameInstance()
    {
        var options = new AuditTrailOptions { TableName = "Audit_Custom" };

        var returned = options.Validated();

        Assert.Same(options, returned);
    }

    [Fact]
    public void Validated_InvalidOptions_Throws()
    {
        var options = new AuditTrailOptions { TableName = "Audit Log" };

        Assert.Throws<InvalidOperationException>(() => options.Validated());
    }

    [Fact]
    public void UseAuditTrail_InvalidTableNameInConfigure_ThrowsInvalidOperationException()
    {
        var builder = new DbContextOptionsBuilder<TestDbContext>()
            .UseInMemoryDatabase("InvalidTableName");

        Assert.Throws<InvalidOperationException>(() =>
        {
            builder.UseAuditTrail(new FixedUserProvider("u"), new CollectingAuditStore(), configure: o => o.TableName = "");
        });
    }
}
