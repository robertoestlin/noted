using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Noted.Services;

public sealed class JsonPrettyHistoryEntry
{
    public string Text { get; set; } = string.Empty;
    public DateTime SavedUtc { get; set; }

    /// <summary>The JSON on one line without extra whitespace. Used to compare entries and as the text in the list.</summary>
    [JsonIgnore]
    public string Compact { get; set; } = string.Empty;
}

/// <summary>The last JSON documents used in JSON Pretty, newest first.</summary>
public sealed class JsonPrettyHistory
{
    public const string FileName = "plugin-json-pretty-history.json";
    public const int MaxEntries = 50;
    /// <summary>Longer documents are not kept, so the history file stays a reasonable size.</summary>
    public const int MaxTextLength = 1_000_000;

    public const string SampleJson = """
        {
          "name": "John",
          "age": 35,
          "active": true,
          "address": {
            "street": "Main Street 42",
            "city": "Stockholm",
            "country": "Sweden"
          },
          "skills": [
            "C#",
            ".NET",
            "MongoDB",
            "Azure"
          ],
          "metadata": {
            "createdAt": "2026-12-29T18:00:00Z",
            "version": 1.0,
            "tags": ["developer", "architect"]
          }
        }
        """;

    public static readonly JsonDocumentOptions ParseOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    private static readonly JsonSerializerOptions CompactOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions FileOptions = new() { WriteIndented = true };
    private static readonly string SampleCompact = TryCompact(SampleJson)!;

    private readonly string _path;
    private readonly List<JsonPrettyHistoryEntry> _entries;

    public JsonPrettyHistory(string folder)
    {
        _path = Path.Combine(folder, FileName);
        _entries = Load(_path);
    }

    public IReadOnlyList<JsonPrettyHistoryEntry> Entries => _entries;

    /// <summary>
    /// Puts <paramref name="text"/> first in the history and returns its entry, or null when it is not kept:
    /// invalid JSON, a single value, an empty object or array, the sample, or too long.
    /// JSON already in the history is moved to the top. <paramref name="replaces"/> is the entry this text is
    /// an edited version of, so that typing doesn't fill the history with every step.
    /// </summary>
    public JsonPrettyHistoryEntry? Record(string text, JsonPrettyHistoryEntry? replaces = null)
    {
        if (text.Length > MaxTextLength)
            return null;
        var compact = TryCompact(text);
        if (compact is null or "{}" or "[]" || compact == SampleCompact)
            return null;

        var entry = new JsonPrettyHistoryEntry { Text = text, SavedUtc = DateTime.UtcNow, Compact = compact };
        _entries.RemoveAll(e => ReferenceEquals(e, replaces) || e.Compact == compact);
        _entries.Insert(0, entry);
        if (_entries.Count > MaxEntries)
            _entries.RemoveRange(MaxEntries, _entries.Count - MaxEntries);
        Save();
        return entry;
    }

    public void Remove(JsonPrettyHistoryEntry entry)
    {
        if (_entries.Remove(entry))
            Save();
    }

    public void Clear()
    {
        _entries.Clear();
        Save();
    }

    /// <summary>The JSON on one line, or null when it isn't a valid object or array.</summary>
    private static string? TryCompact(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text, ParseOptions);
            return doc.RootElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                ? JsonSerializer.Serialize(doc.RootElement, CompactOptions)
                : null;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    private static List<JsonPrettyHistoryEntry> Load(string path)
    {
        var entries = new List<JsonPrettyHistoryEntry>();
        try
        {
            if (!File.Exists(path))
                return entries;

            var loaded = JsonSerializer.Deserialize<List<JsonPrettyHistoryEntry?>>(File.ReadAllText(path)) ?? [];
            foreach (var entry in loaded.Take(MaxEntries))
            {
                if (entry?.Text is null || TryCompact(entry.Text) is not { } compact)
                    continue;
                entry.Compact = compact;
                entries.Add(entry);
            }
        }
        catch
        {
            // Non-critical persistence.
        }

        return entries;
    }

    private void Save()
    {
        try
        {
            WindowSettingsStore.WriteUtf8IfChanged(_path, JsonSerializer.Serialize(_entries, FileOptions));
        }
        catch
        {
            // Non-critical persistence.
        }
    }
}
