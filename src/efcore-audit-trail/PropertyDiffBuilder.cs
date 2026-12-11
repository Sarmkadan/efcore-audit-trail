using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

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
            if (!options.ExcludedProperties.Contains(name))
                Record(prop, name, operation, changes);
        }

        foreach (var complex in entry.ComplexProperties)
        {
            AddComplex(complex, complex.Metadata.Name, operation, options, changes);
        }

        return changes;
    }

    // Walks a complex property and records its scalar members under dotted names (e.g. "Address.City").
    private static void AddComplex(
        ComplexPropertyEntry complex,
        string path,
        AuditOperation operation,
        AuditTrailOptions options,
        Dictionary<string, PropertyChange> changes)
    {
        foreach (var prop in complex.Properties)
        {
            var dottedName = $"{path}.{prop.Metadata.Name}";
            if (!options.ExcludedProperties.Contains(prop.Metadata.Name)
                && !options.ExcludedProperties.Contains(dottedName))
            {
                Record(prop, dottedName, operation, changes);
            }
        }

        foreach (var nested in complex.ComplexProperties)
        {
            AddComplex(nested, $"{path}.{nested.Metadata.Name}", operation, options, changes);
        }
    }

    private static void Record(
        PropertyEntry prop,
        string name,
        AuditOperation operation,
        Dictionary<string, PropertyChange> changes)
    {
        switch (operation)
        {
            case AuditOperation.Insert:
                changes[name] = new PropertyChange(null, prop.CurrentValue);
                break;
            case AuditOperation.Delete:
                changes[name] = new PropertyChange(prop.OriginalValue, null);
                break;
            case AuditOperation.Update when prop.IsModified
                && !prop.Metadata.GetValueComparer().Equals(prop.OriginalValue, prop.CurrentValue):
                changes[name] = new PropertyChange(prop.OriginalValue, prop.CurrentValue);
                break;
        }
    }
}
