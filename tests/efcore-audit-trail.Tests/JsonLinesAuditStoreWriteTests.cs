using System.Text.Json;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class JsonLinesAuditStoreWriteTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "audit-jsonl-write-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_CancelledBeforeWrite_FileUnchanged()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);
        await store.SaveAsync([CreateEntry("1")]);
        var lengthBefore = new FileInfo(filePath).Length;

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(() => store.SaveAsync([CreateEntry("2")], cts.Token));

        Assert.Equal(lengthBefore, new FileInfo(filePath).Length);
    }

    [Fact]
    public async Task SaveAsync_TwoInstancesSamePath_ParallelBatches_AllLinesValidJson()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var first = new JsonLinesAuditStore(filePath);
        var second = new JsonLinesAuditStore(filePath);

        var writes = new List<Task>();
        for (var batch = 0; batch < 20; batch++)
        {
            var entries = Enumerable.Range(0, 50).Select(i => CreateEntry($"{batch}-{i}")).ToList();
            writes.Add(first.SaveAsync(entries));
            writes.Add(second.SaveAsync(entries));
        }

        await Task.WhenAll(writes);

        var lines = File.ReadAllLines(filePath);
        Assert.Equal(2000, lines.Length);
        foreach (var line in lines)
        {
            using var document = JsonDocument.Parse(line);
        }
    }

    [Fact]
    public async Task SaveAsync_BatchOf1000_EveryLineEndsWithNewline()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync(Enumerable.Range(0, 1000).Select(i => CreateEntry(i.ToString())).ToList());

        var bytes = File.ReadAllBytes(filePath);
        Assert.Equal((byte)'\n', bytes[^1]);
        Assert.Equal(1000, bytes.Count(b => b == (byte)'\n'));
    }

    private static AuditEntry CreateEntry(string key) => new()
    {
        EntityType = "Widget",
        EntityKey = key,
        Operation = AuditOperation.Update,
        Changes = new Dictionary<string, PropertyChange>
        {
            ["Name"] = new PropertyChange("old", "new"),
        },
    };
}
