namespace EfCoreAuditTrail;

/// <summary>
/// An <see cref="IAuditUserProvider"/> that resolves the user id by invoking a caller-supplied delegate
/// on every call. Use it when the current user lives in a source the library cannot know about.
/// </summary>
/// <example>
/// <code>
/// // Resolve from a service you already have:
/// var provider = new DelegateAuditUserProvider(() => httpContextAccessor.HttpContext?.User.Identity?.Name);
///
/// // Or set the user per logical flow in a console or worker app:
/// var currentUser = new AsyncLocal&lt;string?&gt;();
/// var provider = DelegateAuditUserProvider.FromAsyncLocal(currentUser);
/// currentUser.Value = "alice";
/// await SaveChangesAsync(); // audited as "alice"
/// </code>
/// </example>
/// <param name="resolver">Delegate invoked on every <see cref="GetCurrentUserId"/> call. Must not be <c>null</c>.</param>
/// <exception cref="ArgumentNullException"><paramref name="resolver"/> is <c>null</c>.</exception>
public sealed class DelegateAuditUserProvider(Func<string?> resolver) : IAuditUserProvider
{
    private readonly Func<string?> _resolver = resolver ?? throw new ArgumentNullException(nameof(resolver));

    /// <summary>
    /// Creates a provider that reads the user id from <paramref name="current"/> each time it is queried.
    /// Values set on <paramref name="current"/> are scoped to the logical async flow that set them.
    /// </summary>
    /// <param name="current">The <see cref="AsyncLocal{T}"/> holding the current user id.</param>
    /// <returns>A provider that returns <c>current.Value</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="current"/> is <c>null</c>.</exception>
    public static DelegateAuditUserProvider FromAsyncLocal(AsyncLocal<string?> current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return new DelegateAuditUserProvider(() => current.Value);
    }

    /// <summary>
    /// Invokes the resolver and returns its result.
    /// </summary>
    /// <returns>The user id produced by the resolver, or <c>null</c> if it produced none.</returns>
    public string? GetCurrentUserId() => _resolver();
}
