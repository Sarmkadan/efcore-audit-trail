using System.Buffers;
using System.Collections.Concurrent;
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
/// Instances whose paths resolve to the same full path share one lock within the process.
/// </remarks>
public sealed class JsonLinesAuditStore : IAuditStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly byte[] NewLine = [(byte)'\n'];

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static readonly ConcurrentDictionary<string, SemaphoreSlim> WriteLocks = new(PathComparer);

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
        cancellationToken.ThrowIfCancellationRequested();

        var batch = SerializeLines(entries);

        var fullPath = Path.GetFullPath(FilePath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var writeLock = WriteLocks.GetOrAdd(fullPath, static _ => new SemaphoreSlim(1, 1));
        await writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The whole batch goes out in one write that is not cancellable, so the file never ends in a partial line.
            await using var stream = new FileStream(
                FilePath,
                FileMode.Append,
                FileAccess.Write,
                FileShare.Read,
                4096,
                useAsync: true);

            await stream.WriteAsync(batch.WrittenMemory, CancellationToken.None).ConfigureAwait(false);
            await stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            writeLock.Release();
        }
    }

    private static ArrayBufferWriter<byte> SerializeLines(IReadOnlyList<AuditEntry> entries)
    {
        var buffer = new ArrayBufferWriter<byte>();
        foreach (var entry in entries)
        {
            using (var writer = new Utf8JsonWriter(buffer))
            {
                JsonSerializer.Serialize(writer, entry, SerializerOptions);
            }

            buffer.Write(NewLine);
        }

        return buffer;
    }
}
