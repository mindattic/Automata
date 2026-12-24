using System.Text.RegularExpressions;
using Automata.Core.Automation;
using AutoWebNav;
using MindAttic.Export.Artifacts;

namespace Automata.UiHost;

/// <summary>
/// The always-on recording the WPF window keeps with AutoWebNav's SessionRecording: what the person and the runs do on
/// the target page, in one <c>Automata-session-&lt;stamp&gt;.autowebnav-recording.json</c> in Downloads (or
/// <c>AUTOMATA_RECORDINGS_ROOT</c>), rewritten every 30 seconds while there is something new and once more at the end.
/// It is apart from the Record button, which records a task to edit.
/// <para>
/// It isn't that class because that one needs the WebView2 package and picks its page by address, not target id
/// (AWN2-T67), and because this one keeps less (<see cref="Redact"/>): the page can be anybody's account anywhere.
/// </para>
/// </summary>
public sealed partial class TargetSessionRecording : IDisposable
{
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(30);
    private static readonly ArtifactOptions FlushOptions = new() { Existing = ExistingArtifact.Overwrite, SanitizeName = false };

    /// <summary>More than a long day's work; a page can post as many events as it likes.</summary>
    private const int MaxEvents = 20_000;

    private readonly List<RecorderEvent> events = [];
    private readonly Lock gate = new();
    private readonly Lock writing = new();
    private readonly DateTimeOffset startedAt = DateTimeOffset.Now;
    private readonly MaskedText masked;
    private readonly ILogger<TargetSessionRecording> log;
    private readonly Timer timer;
    private string pageUrl = "";
    private int changes;
    private int written;
    private bool disposed;

    public TargetSessionRecording(MaskedText masked, ILogger<TargetSessionRecording> log)
    {
        this.masked = masked;
        this.log = log;
        var folder = Environment.GetEnvironmentVariable("AUTOMATA_RECORDINGS_ROOT") is { Length: > 0 } root ? root : KnownFolders.Downloads;
        OutputPath = Path.Combine(folder, ArtifactNames.Timestamped("Automata-session", startedAt.DateTime, RecordingExport.FileExtension));
        timer = new Timer(_ => Flush(), null, FlushInterval, FlushInterval);
    }

    public string OutputPath { get; }

    /// <summary>The page went to <paramref name="url"/>.</summary>
    public void Navigated(string url)
    {
        lock (gate) pageUrl = url;
        Posted(new RecorderEvent { Kind = "navigate", Url = url, Ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
    }

    /// <summary>Something was done on the page.</summary>
    public void Posted(RecorderEvent done)
    {
        lock (gate)
        {
            if (disposed || Redact(done, pageUrl, masked) is not { } kept) return;
            var last = events.LastOrDefault();
            // Sites rewrite their own query as they go, which isn't kept, so nothing has changed here.
            if (kept.Kind == "navigate" && last?.Kind == "navigate" && last.Url == kept.Url) return;
            // Each key posts the field again, and what it holds isn't kept.
            if (kept.Kind == "input" && last?.Kind == "input" && last.Fingerprint?.CssSelector == kept.Fingerprint?.CssSelector) return;
            if (events.Count >= MaxEvents) return;
            events.Add(kept);
            changes++;
        }
    }

    // ---- what is kept ----

    /// <summary>
    /// What may be written of <paramref name="done"/>, or null for nothing. The WPF window masks password fields and keeps
    /// the rest: one-time codes, card numbers, addresses with their sign-in tokens, and what a run's masked steps type
    /// into an ordinary field. Here the event is built anew from what is safe on any site:
    /// <list type="bullet">
    /// <item>On sign-in pages, only which site it was.</item>
    /// <item>Elsewhere addresses without query, fragment or parts that look like a token; clicks; and that a field was
    /// filled in or an answer chosen, but never what with.</item>
    /// </list>
    /// </summary>
    /// <param name="pageUrl">The page the event's frame is in.</param>
    internal static RecorderEvent? Redact(RecorderEvent done, string pageUrl, MaskedText masked)
    {
        if (Page(pageUrl) is not { } page) return null;
        if (done.Kind == "navigate") return new RecorderEvent { Kind = "navigate", Url = masked.Redact(AddressOf(page)), Ts = done.Ts };

        if (IsSignIn(page) || done.Fingerprint is not { } target) return null;
        // A frame says its own address. One without an address (about:blank) is part of the page around it.
        var frameless = string.IsNullOrEmpty(done.Url) || done.Url.StartsWith("about:", StringComparison.OrdinalIgnoreCase);
        if (!frameless && (Page(done.Url!) is not { } own || IsSignIn(own))) return null;

        var kept = new RecorderEvent { Kind = done.Kind, TargetKind = done.TargetKind, Ts = done.Ts };
        switch (done.TargetKind)
        {
            case "checkbox" or "radio" or "option" or "select":
                // Which one was picked is the answer, so the step says only that something was. A native control's change
                // follows its click and says the same.
                if (done.Kind == "click" && target.Tag is "input" or "option" or "select") return null;
                kept.Kind = "change";
                kept.TargetKind = "text";
                kept.Masked = true;
                kept.Fingerprint = target.Tag == "select" ? Named(target) : new ElementFingerprint
                {
                    Tag = target.Tag,
                    TypeAttr = target.TypeAttr,
                    AriaRole = target.AriaRole,
                    // Radio buttons share their question's name; a checkbox's can be the answer itself.
                    NameAttr = done.TargetKind == "radio" ? target.NameAttr : null,
                };
                break;

            case "text":
                kept.Fingerprint = Named(target);
                if (done.Kind == "key") kept.Value = "Enter";
                else if (done.Kind != "click") kept.Masked = true;
                break;

            case "file":
                kept.Fingerprint = Named(target);   // the file's name is often the person's
                break;

            case "button" when done.Kind == "click":
                kept.Fingerprint = Named(target);
                kept.Fingerprint.NearbyLabelText = null;
                // A list box's button shows the answer picked in it.
                if (target.AriaRole is null or "button" or "link" or "tab" or "menuitem") kept.Fingerprint.VisibleText = Clean(target.VisibleText);
                break;

            default:
                if (done.Kind != "click") return null;
                kept.Fingerprint = Named(target);
                kept.Fingerprint.AriaLabel = kept.Fingerprint.NearbyLabelText = null;
                break;
        }
        Scrub(kept.Fingerprint, masked);
        return kept;
    }

    /// <summary>The element without its text, which for a field is what was typed in it, or what can be picked.</summary>
    private static ElementFingerprint Named(ElementFingerprint target) => new()
    {
        Id = target.Id,
        CssSelector = target.CssSelector,
        XPath = target.XPath,
        Tag = target.Tag,
        ClassList = target.ClassList,
        NameAttr = target.NameAttr,
        TypeAttr = target.TypeAttr,
        AriaRole = target.AriaRole,
        AriaLabel = Clean(target.AriaLabel),
        // A label around a text area or a list has its text in it, and without a label this is the nearest heading, so it
        // is only for a field that has no other name.
        NearbyLabelText = target.Tag == "input" && target.AriaLabel is null && target.Placeholder is null ? Clean(target.NearbyLabelText) : null,
        Placeholder = Clean(target.Placeholder),
    };

    /// <summary>The page's own words, without what a site puts in them about the person: e-mail addresses, links, and
    /// numbers of four digits or more (codes, phones, cards). A text naming a document, or too long to be a name, goes
    /// whole.</summary>
    private static string? Clean(string? text) =>
        text is null || text.Length > 80 || FileName().IsMatch(text) ? null : Personal().Replace(text, "…");

    /// <summary>A page can show what a masked step typed anywhere, in an id or a selector too.</summary>
    private static void Scrub(ElementFingerprint target, MaskedText masked)
    {
        string? Safe(string? text) => text is null ? null : masked.Redact(text);
        target.Id = Safe(target.Id);
        target.CssSelector = Safe(target.CssSelector);
        target.ClassList = [.. target.ClassList.Select(masked.Redact)];
        target.NameAttr = Safe(target.NameAttr);
        target.VisibleText = Safe(target.VisibleText);
        target.AriaLabel = Safe(target.AriaLabel);
        target.NearbyLabelText = Safe(target.NearbyLabelText);
        target.Placeholder = Safe(target.Placeholder);
    }

    [GeneratedRegex(@"\.(pdf|docx?|xlsx?|rtf|txt|odt|csv|jpe?g|png|zip)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FileName();

    [GeneratedRegex(@"https?://\S+|\S+@\S+|\+?\d(?:[\s().-]*\d){3,}")]
    private static partial Regex Personal();

    // ---- addresses ----

    private static Uri? Page(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme is "http" or "https" or "file" ? url : null;

    private static string AddressOf(Uri page)
    {
        // A local page's folder names the person; its own name is enough.
        if (page.IsFile) return "file:///" + page.Segments.LastOrDefault()?.Trim('/');
        var site = $"{page.Scheme}://{page.Authority}/";   // Authority leaves out a user name and password
        return IsSignIn(page) ? site : site + string.Concat(page.Segments.Skip(1).Select(s => IsPersonal(s.TrimEnd('/')) ? "…/" : s));
    }

    /// <summary>A part of a path that is about somebody or lets them in: a token, a code, an account number, an e-mail.</summary>
    private static bool IsPersonal(string part) =>
        part.Contains('@') || part.Contains("%40", StringComparison.Ordinal) || part.Count(char.IsDigit) >= 6
        || (part.Length > 20 && !part.Contains('-') && !part.Contains('_'));

    private static bool IsSignIn(Uri url) =>
        url.Segments.Any(s => SignInPart().IsMatch(s.TrimEnd('/'))) || SignInHost().IsMatch(url.Host);

    [GeneratedRegex(@"^(log-?[io]n|sign-?[iu][np]|s?sso|o?auth|uas|checkpoint|challenge|verif|2fa|mfa|otp|password|passcode|reset|recover|account)", RegexOptions.IgnoreCase)]
    private static partial Regex SignInPart();

    [GeneratedRegex(@"^(log-?in|sign-?in|accounts?|auth|sso|id|idp)\.", RegexOptions.IgnoreCase)]
    private static partial Regex SignInHost();

    // ---- writing ----

    private void Flush()
    {
        lock (writing)
        {
            RecorderEvent[] snapshot;
            int upTo;
            lock (gate)
            {
                if (changes == written) return;
                upTo = changes;
                snapshot = [.. events];
            }
            try
            {
                var steps = RecordingBuilder.Build(snapshot);
                if (steps.Count > 0)
                    ArtifactWriter.WriteTextAsync(Path.GetDirectoryName(OutputPath)!, Path.GetFileName(OutputPath),
                        RecordingExport.Export(steps, startedAt), FlushOptions).GetAwaiter().GetResult();
                written = upTo;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogWarning(ex, "The session recording wasn't written; it is tried again");
            }
        }
    }

    /// <summary>The final write.</summary>
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
        }
        timer.Dispose();
        Flush();
    }
}
