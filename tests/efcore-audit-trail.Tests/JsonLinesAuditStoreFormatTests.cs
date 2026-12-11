using System.Text.Json;
using Xunit;

namespace EfCoreAuditTrail.Tests;

public class JsonLinesAuditStoreFormatTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "audit-jsonl-format-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveAsync_WritesOneLinePerEntry()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync([CreateEntry("1"), CreateEntry("2"), CreateEntry("3")]);

        var text = File.ReadAllText(filePath);
        Assert.EndsWith("\n", text);
        var lines = text[..^1].Split('\n');
        Assert.Equal(3, lines.Length);
        foreach (var line in lines)
        {
            Assert.DoesNotContain('\r', line);
            using var document = JsonDocument.Parse(line);
            Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
        }
    }

    [Fact]
    public async Task SaveAsync_UsesCamelCasePropertyNames()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync([CreateEntry("1")]);

        using var document = ReadSingleLine(filePath);
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        Assert.Equal(
            new[] { "id", "entityType", "entityKey", "operation", "userId", "timestampUtc", "changes" }.ToHashSet(),
            names);
    }

    [Fact]
    public async Task SaveAsync_OperationIsSerializedAsString()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync([CreateEntry("1")]);

        using var document = ReadSingleLine(filePath);
        var operation = document.RootElement.GetProperty("operation");
        Assert.Equal(JsonValueKind.String, operation.ValueKind);
        Assert.Equal("Update", operation.GetString());
    }

    [Fact]
    public async Task SaveAsync_ChangesSerializeOldAndNewValue()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync([CreateEntry("1")]);

        using var document = ReadSingleLine(filePath);
        var status = document.RootElement.GetProperty("changes").GetProperty("Status");
        Assert.Equal("New", status.GetProperty("oldValue").GetString());
        Assert.Equal("Active", status.GetProperty("newValue").GetString());
    }

    [Fact]
    public async Task SaveAsync_AppendsAcrossCalls()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync([CreateEntry("first")]);
        var firstLineBefore = File.ReadAllLines(filePath)[0];

        await store.SaveAsync([CreateEntry("second")]);

        var lines = File.ReadAllLines(filePath);
        Assert.Equal(2, lines.Length);
        Assert.Equal(firstLineBefore, lines[0]);
        using var second = JsonDocument.Parse(lines[1]);
        Assert.Equal("second", second.RootElement.GetProperty("entityKey").GetString());
    }

    [Fact]
    public async Task SaveAsync_CreatesMissingNestedDirectory()
    {
        var filePath = Path.Combine(_directory, "nested", "deeper", "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync([CreateEntry("1")]);

        Assert.True(File.Exists(filePath));
        Assert.Single(File.ReadAllLines(filePath));
    }

    [Fact]
    public async Task SaveAsync_NonAsciiValue_WrittenAsValidUtf8()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);
        var entry = new AuditEntry
        {
            EntityType = "Widget",
            EntityKey = "1",
            Operation = AuditOperation.Update,
            Changes = new Dictionary<string, PropertyChange>
            {
                ["Name"] = new PropertyChange("Grüße €", "Grüße €"),
            },
        };

        await store.SaveAsync([entry]);

        // Strict UTF-8 decoding fails on invalid byte sequences, so this checks the file bytes themselves.
        var strict = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        var text = strict.GetString(File.ReadAllBytes(filePath));

        using var document = JsonDocument.Parse(text.TrimEnd('\n'));
        var name = document.RootElement.GetProperty("changes").GetProperty("Name");
        Assert.Equal("Grüße €", name.GetProperty("oldValue").GetString());
        Assert.Equal("Grüße €", name.GetProperty("newValue").GetString());
    }

    [Fact]
    public async Task SaveAsync_NullUserId_WrittenAsJsonNull()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        var store = new JsonLinesAuditStore(filePath);

        await store.SaveAsync([CreateEntry("1")]);

        using var document = ReadSingleLine(filePath);
        Assert.True(document.RootElement.TryGetProperty("userId", out var userId));
        Assert.Equal(JsonValueKind.Null, userId.ValueKind);
    }

    [Fact]
    public async Task SaveAsync_FileLockedExclusivelyByOther_ThrowsIOException()
    {
        var filePath = Path.Combine(_directory, "audit.jsonl");
        Directory.CreateDirectory(_directory);
        await using var locker = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        var store = new JsonLinesAuditStore(filePath);

        if (OperatingSystem.IsWindows())
        {
            await Assert.ThrowsAsync<IOException>(() => store.SaveAsync([CreateEntry("1")]));
        }
    }

    private static JsonDocument ReadSingleLine(string filePath)
    {
        var lines = File.ReadAllLines(filePath);
        Assert.Single(lines);
        return JsonDocument.Parse(lines[0]);
    }

    private static AuditEntry CreateEntry(string key) => new()
    {
        EntityType = "Widget",
        EntityKey = key,
        Operation = AuditOperation.Update,
        Changes = new Dictionary<string, PropertyChange>
        {
            ["Status"] = new PropertyChange("New", "Active"),
        },
    };
}
