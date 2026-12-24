using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Contract;
using AutoWebNav;

namespace Automata.UiHost;

/// <summary>
/// Reads what a web page posts to the host. Any script on the page can post too, so nothing in a message is believed:
/// only the recorder's own envelope is read, its fields have to be of the right kind and size, and what is passed on is
/// written anew from them. A message can only say what a person did on the page or which element they picked; none can
/// start, stop or change anything.
/// </summary>
internal static class RecorderMessages
{
    /// <summary>In characters. A long text typed into a page arrives whole with each key.</summary>
    public const int MaxLength = 1_000_000;
    private const int MaxText = 4_000;
    private const int MaxClasses = 200;

    /// <param name="Event">What the person did; null for a harvest pick.</param>
    /// <param name="Message">The same, in the form the controller takes.</param>
    public sealed record Read(RecorderEvent? Event, JsonObject Message);

    /// <summary>The message in <paramref name="payload"/>, or null when it isn't one the recorder sends.</summary>
    public static Read? TryRead(string payload)
    {
        if (payload.Length > MaxLength) return null;
        try
        {
            if (JsonNode.Parse(payload, documentOptions: new() { MaxDepth = 8 }) is not JsonObject posted) return null;
            if (Text(posted, "source") != "automata-recorder") return null;
            return Text(posted, "kind") switch
            {
                "click" or "input" or "change" or "key" => ReadEvent(posted),
                "pick" => ReadPick(posted),
                _ => null,
            };
        }
        // ArgumentException: a property named twice.
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The event of a message <see cref="TryRead"/> passed on.</summary>
    public static RecorderEvent? ParseEvent(string json) => TryRead(json)?.Event;

    private static Read? ReadEvent(JsonObject posted)
    {
        if (posted.Deserialize<RecorderEvent>(WebNavJson.Options) is not { Fingerprint: { } target } done) return null;
        if (done.TargetKind is not ("checkbox" or "radio" or "select" or "option" or "file" or "text" or "button" or "other")) return null;
        if (done.Kind == "key" && done.Value != "Enter") return null;
        if (string.IsNullOrEmpty(target.Tag)) return null;
        target.ClassList ??= [];
        if (target.ClassList.Count > MaxClasses || target.ClassList.Any(c => c is null || c.Length > MaxText)) return null;
        if (new[]
            {
                done.Url, done.SelectedText, target.Id, target.CssSelector, target.XPath, target.Tag, target.NameAttr, target.TypeAttr,
                target.VisibleText, target.AriaRole, target.AriaLabel, target.NearbyLabelText, target.Placeholder,
            }.Any(text => text?.Length > MaxText)) return null;

        done.Masked |= string.Equals(target.TypeAttr, "password", StringComparison.OrdinalIgnoreCase);
        if (done.Masked && done.Kind is "input" or "change") done.Value = "";
        done.Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var message = JsonSerializer.SerializeToNode(done, WebNavJson.Options)!.AsObject();
        message["source"] = "automata-recorder";
        return new Read(done, message);
    }

    private static Read? ReadPick(JsonObject posted)
    {
        if (posted.Deserialize<HarvestPicked>(JsonSerializerOptions.Web) is not { } pick) return null;
        if (pick.Selector?.Length > MaxText || pick.Error?.Length > MaxText || pick.Href?.Length > MaxText) return null;
        if (pick.Count < 0 || pick.Resolves < 0 || pick.Total < 0) return null;
        var message = JsonSerializer.SerializeToNode(pick, JsonSerializerOptions.Web)!.AsObject();
        message["source"] = "automata-recorder";
        message["kind"] = "pick";
        return new Read(null, message);
    }

    private static string? Text(JsonObject message, string name) =>
        message[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
