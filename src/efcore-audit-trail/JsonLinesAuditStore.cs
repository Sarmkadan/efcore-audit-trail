using System.Text.Json;
using System.Text.Json.Serialization;

namespace EfCoreAuditTrail;

/// <summary>
/// An <see cref="IAuditStore"/> that appends each <see cref="AuditEntry"/> to a file as one JSON object per line
/// (JSON Lines). The file and its directory are created on first write.
/// </summary>
/// <remarks>
/// Entries are serialized with <see cref="System.Text.Json"/> using <see cref="JsonSerializerDefaults.Web"/> and
/// enums written as strings. <see cref="PropertyChange"/> values are <c>object?</c>; they are written as JSON
/// (numbers, strings, booleans, objects), not as their CLR types, so a value read back will not keep its original type.
/// Concurrent <see cref="SaveAsync"/> calls are serialized so that lines from different batches never interleave.
/// </remarks>
public sealed class JsonLinesAuditStore : IAuditStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly byte[] NewLine = [(byte)'\n'];

    private readonly SemaphoreSlim _writeLock = new(1, 1);

    /// <summary>
    /// Creates a store that appends audit entries to the file at <paramref name="filePath"/>.
    /// </summary>
    /// <param name="filePath">Path of the JSON Lines file. Missing directories are created on first write.</param>
    /// <exception cref="ArgumentException"><paramref name="filePath"/> is <c>null</c>, empty or whitespace.</exception>
    public JsonLinesAuditStore(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        FilePath = filePath;
    }

    /// <summary>
    /// Path of the JSON Lines file that entries are appended to.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Appends each entry as one JSON line. An empty batch is a no-op: the file is not created or touched.
    /// </summary>
    /// <param name="entries">Entries to persist. An empty list is a no-op.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the lines have been written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <c>null</c>.</exception>
    public Task SaveAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);

        if (entries.Count == 0)
        {
            return Task.CompletedTask;
        }

        return AppendLinesAsync(entries, cancellationToken);
    }

    private async Task AppendLinesAsync(IReadOnlyList<AuditEntry> entries, CancellationToken cancellationToken)
    {
        var lines = new byte[entries.Count][];
        for (var i = 0; i < entries.Count; i++)
        {
            lines[i] = JsonSerializer.SerializeToUtf8Bytes(entries[i], SerializerOptions);
        }

        var directory = Path.GetDirectoryName(Path.GetFullPath(FilePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await using var stream = new FileStream(
                FilePath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.Read,
                4096,
                useAsync: true);

            foreach (var line in lines)
            {
                await stream.WriteAsync(line, cancellationToken).ConfigureAwait(false);
                await stream.WriteAsync(NewLine, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
