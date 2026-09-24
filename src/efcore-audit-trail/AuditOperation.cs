namespace EfCoreAuditTrail;

/// <summary>
/// The kind of change applied to an entity.
/// </summary>
public enum AuditOperation
{
    /// <summary>A new entity was inserted.</summary>
    Insert,

    /// <summary>An existing entity was updated.</summary>
    Update,

    /// <summary>An existing entity was deleted.</summary>
    Delete,
}
