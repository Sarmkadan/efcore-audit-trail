using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EfCoreAuditTrail;

/// <summary>
/// Builds the per-property change set stored on an <see cref="AuditEntry"/>.
/// </summary>
internal static class PropertyDiffBuilder
{
    /// <summary>
    /// Collects the property changes for a single tracked entity.
    /// </summary>
    /// <param name="entry">The tracked entity whose properties are inspected.</param>
    /// <param name="operation">The audit operation being recorded for the entity.</param>
    /// <param name="options">Audit configuration; controls diff capture and excluded properties.</param>
    /// <returns>
    /// Changes keyed by property name. Insert records the current value of every property, Delete records
    /// the original value of every property, and Update records only modified properties whose values differ.
    /// Empty when <see cref="AuditTrailOptions.StoreDiff"/> is <c>false</c>.
    /// </returns>
    internal static IReadOnlyDictionary<string, PropertyChange> Build(
        EntityEntry entry,
        AuditOperation operation,
        AuditTrailOptions options)
    {
        var changes = new Dictionary<string, PropertyChange>(StringComparer.Ordinal);
        if (!options.StoreDiff)
            return changes;

        foreach (var prop in entry.Properties)
        {
            var name = prop.Metadata.Name;
            if (options.ExcludedProperties.Contains(name))
                continue;

            switch (operation)
            {
                case AuditOperation.Insert:
                    changes[name] = new PropertyChange(null, prop.CurrentValue);
                    break;
                case AuditOperation.Delete:
                    changes[name] = new PropertyChange(prop.OriginalValue, null);
                    break;
                case AuditOperation.Update when prop.IsModified
                    && !Equals(prop.OriginalValue, prop.CurrentValue):
                    changes[name] = new PropertyChange(prop.OriginalValue, prop.CurrentValue);
                    break;
            }
        }

        return changes;
    }
}
