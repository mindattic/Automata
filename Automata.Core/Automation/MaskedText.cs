using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Core.Automation.Model;

namespace Automata.Core.Automation;

/// <summary>
/// Knows what masked steps type, and takes it out of any text about to be shown or logged, wherever that text came from.
/// </summary>
public sealed class MaskedText
{
    /// <summary>What stands in for it, as in Core's own messages.</summary>
    public const string Placeholder = "••••••";

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>JSON properties that are ids, times or fixed words, never typed text.</summary>
    private static readonly HashSet<string> Fixed = new(StringComparer.Ordinal)
    {
        "id", "key", "chain", "status", "severity", "state", "target", "kind", "requiredOutcome", "catchUp", "theme",
    };

    private readonly Lock gate = new();
    private readonly HashSet<string> secrets = new(StringComparer.Ordinal);

    public void Learn(IEnumerable<string?> texts)
    {
        lock (gate)
            foreach (var text in texts)
                if (!string.IsNullOrWhiteSpace(text)) secrets.Add(text);
    }

    /// <summary>Learns what the task's masked steps type, with the inputs they take it from.</summary>
    /// <param name="supplied">The values the task is run with; an input's default is learned either way.</param>
    public void Learn(TaskDefinition task, IReadOnlyDictionary<string, string>? supplied = null)
    {
        Learn(Step.Flatten(task.Steps).Where(s => s.Masked).SelectMany(MaskedFields.Secrets));
        var names = MaskedFields.SecretInputs(task);
        Learn(task.Inputs.Where(i => names.Contains(i.Name)).Select(i => i.Default));
        Learn((supplied ?? new Dictionary<string, string>()).Where(i => names.Contains(i.Key)).Select(i => i.Value));
    }

    public string Redact(string text)
    {
        string[] known;
        lock (gate) known = [.. secrets];
        return Redact(text, known);
    }

    /// <summary>Redacts every text in <paramref name="node"/>, in place, but ids, times and fixed words.</summary>
    public JsonNode? Redact(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, value) in obj.ToList())
                    if (!Fixed.Contains(name) && !name.EndsWith("Id", StringComparison.Ordinal) && !name.EndsWith("Utc", StringComparison.Ordinal))
                        if (Redact(value) is var after && !ReferenceEquals(after, value)) obj[name] = after;
                return obj;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++)
                    if (Redact(array[i]) is var after && !ReferenceEquals(after, array[i])) array[i] = after;
                return array;
            case JsonValue value when value.TryGetValue<string>(out var text):
                var clean = Redact(text);
                return clean == text ? value : JsonValue.Create(clean);
            default:
                return node;
        }
    }

    public static string Redact(string text, IEnumerable<string> secrets)
    {
        // Longest first, so one secret inside another can't leave the rest of the longer one behind.
        foreach (var secret in secrets.OrderByDescending(s => s.Length))
        {
            if (string.IsNullOrWhiteSpace(secret)) continue;
            foreach (var form in Forms(secret)) text = Replace(text, form);
            text = ReplaceCutShort(text, secret);
        }
        return text;
    }

    /// <summary>As typed, and as it looks inside JSON or an address.</summary>
    private static IEnumerable<string> Forms(string secret) =>
        new[]
        {
            secret, secret.Trim(), secret.ReplaceLineEndings(" "),
            JsonSerializer.Serialize(secret)[1..^1], JsonSerializer.Serialize(secret, Relaxed)[1..^1],
            Uri.EscapeDataString(secret), Uri.EscapeDataString(secret).Replace("%20", "+"),
        }.Distinct(StringComparer.Ordinal).OrderByDescending(f => f.Length);

    /// <summary>
    /// A long secret goes wherever it is. A short one could be part of any word, and blanking it there would garble the
    /// text and give the secret away: under eight characters it has to stand alone, under four in quotes.
    /// </summary>
    private static string Replace(string text, string secret)
    {
        for (var at = text.IndexOf(secret, StringComparison.Ordinal); at >= 0;)
        {
            var end = at + secret.Length;
            var before = at == 0 ? ' ' : text[at - 1];
            var after = end == text.Length ? ' ' : text[end];
            var whole = secret.Length >= 8
                || (secret.Length >= 4 && !char.IsLetterOrDigit(before) && !char.IsLetterOrDigit(after))
                || (before is '\'' or '"' && after == before);
            if (whole) text = text[..at] + Placeholder + text[end..];
            var next = at + (whole ? Placeholder.Length : 1);
            at = next >= text.Length ? -1 : text.IndexOf(secret, next, StringComparison.Ordinal);
        }
        return text;
    }

    /// <summary>The start of a secret that a label or a log line cut short with "…".</summary>
    private static string ReplaceCutShort(string text, string secret)
    {
        for (var dots = text.IndexOf('…'); dots >= 0; dots = text.IndexOf('…', dots + 1))
        {
            for (var length = Math.Min(secret.Length - 1, dots); length >= 4; length--)
            {
                if (string.CompareOrdinal(text, dots - length, secret, 0, length) != 0) continue;
                text = text[..(dots - length)] + Placeholder + text[dots..];
                dots += Placeholder.Length - length;
                break;
            }
        }
        return text;
    }
}
