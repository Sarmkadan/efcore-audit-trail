namespace EfCoreAuditTrail;

/// <summary>
/// Validates <see cref="AuditTrailOptions"/> so that misconfiguration fails at startup rather than on the first save.
/// </summary>
public static class AuditTrailOptionsValidator
{
    /// <summary>Maximum allowed length of <see cref="AuditTrailOptions.TableName"/>.</summary>
    public const int MaxTableNameLength = 128;

    /// <summary>
    /// Checks <paramref name="options"/> and throws if any setting is invalid.
    /// </summary>
    /// <param name="options">Options to validate.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">
    /// <see cref="AuditTrailOptions.TableName"/> is empty, too long or contains characters other than letters,
    /// digits and underscore; an <see cref="AuditTrailOptions.ExcludedProperties"/> entry is <c>null</c> or
    /// whitespace; or <see cref="AuditTrailOptions.AnonymousUserId"/> is set but empty or whitespace.
    /// </exception>
    public static void Validate(AuditTrailOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        ValidateTableName(options.TableName);
        ValidateExcludedProperties(options.ExcludedProperties);
        ValidateAnonymousUserId(options.AnonymousUserId);
    }

    /// <summary>
    /// Validates <paramref name="options"/> and returns it, so validation can be chained fluently.
    /// </summary>
    /// <param name="options">Options to validate.</param>
    /// <returns>The same <paramref name="options"/> instance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="Validate"/>.</exception>
    public static AuditTrailOptions Validated(this AuditTrailOptions options)
    {
        Validate(options);
        return options;
    }

    private static void ValidateTableName(string? tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
        {
            throw new InvalidOperationException("AuditTrailOptions.TableName must not be null, empty or whitespace.");
        }

        if (tableName.Length > MaxTableNameLength)
        {
            throw new InvalidOperationException(
                $"AuditTrailOptions.TableName must be at most {MaxTableNameLength} characters long, but was {tableName.Length}.");
        }

        foreach (var c in tableName)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                throw new InvalidOperationException(
                    $"AuditTrailOptions.TableName '{tableName}' contains invalid character '{c}'. " +
                    "Only letters, digits and underscore are allowed.");
            }
        }
    }

    private static void ValidateExcludedProperties(IEnumerable<string?> excludedProperties)
    {
        foreach (var name in excludedProperties)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new InvalidOperationException(
                    "AuditTrailOptions.ExcludedProperties must not contain null, empty or whitespace entries.");
            }
        }
    }

    private static void ValidateAnonymousUserId(string? anonymousUserId)
    {
        // Null means "no fallback user"; only a provided value must be meaningful.
        if (anonymousUserId is not null && string.IsNullOrWhiteSpace(anonymousUserId))
        {
            throw new InvalidOperationException(
                "AuditTrailOptions.AnonymousUserId must be null or a non-whitespace value, but was empty or whitespace.");
        }
    }
}
