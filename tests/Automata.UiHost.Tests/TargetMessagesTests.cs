using System.Text.Json;
using Automata.Core.Automation;
using AutoWebNav;

namespace Automata.UiHost.Tests;

/// <summary>What a web page's messages may say, and what the session recording keeps of them.</summary>
public class TargetMessagesTests
{
    private const string Secret = "Zx9-made-up-password";

    private static string Posted(object message) => JsonSerializer.Serialize(message);

    private static object Field(string type = "text") => new { tag = "input", cssSelector = "#code", typeAttr = type, ariaLabel = "Code" };

    [Test]
    public void OnlyTheRecordersMessages_AreRead()
    {
        var typed = RecorderMessages.TryRead(Posted(new { source = "automata-recorder", kind = "input", targetKind = "text", value = "hello", action = "runTask", fingerprint = Field() }))!;
        Assert.That(typed.Event!.Value, Is.EqualTo("hello"));
        Assert.That(typed.Message.ContainsKey("action"), Is.False);
        Assert.That(RecorderMessages.TryRead(Posted(new { source = "automata-recorder", kind = "pick", ok = true, selector = "li", count = 3 }))!.Event, Is.Null);

        foreach (var refused in new[]
        {
            "", "[]", "null", "{\"source\":", "{\"source\":\"automata-recorder\",\"source\":\"automata-recorder\",\"kind\":\"click\"}",
            Posted(new { action = "runTask" }),
            Posted(new { source = "other", kind = "click", targetKind = "button", fingerprint = Field() }),
            Posted(new { source = "automata-recorder", kind = "navigate", url = "http://127.0.0.1/" }),
            Posted(new { source = "automata-recorder", kind = "click", targetKind = "button", fingerprint = "a button" }),
            Posted(new { source = "automata-recorder", kind = "click", targetKind = "button" }),
            Posted(new { source = "automata-recorder", kind = "click", targetKind = "button", fingerprint = new { tag = "b", xPath = new string('x', 5000) } }),
            Posted(new { source = "automata-recorder", kind = "input", targetKind = "text", value = new string('x', RecorderMessages.MaxLength), fingerprint = Field() }),
            Posted(new { source = "automata-recorder", kind = "pick", ok = true, count = "three" }),
        })
            Assert.That(RecorderMessages.TryRead(refused), Is.Null, refused[..Math.Min(80, refused.Length)]);
    }

    [Test]
    public void APasswordFieldsText_IsNeverPassedOn()
    {
        var read = RecorderMessages.TryRead(Posted(new { source = "automata-recorder", kind = "input", targetKind = "text", value = Secret, masked = false, fingerprint = Field("password") }))!;
        Assert.That(read.Event!.Masked, Is.True);
        Assert.That(read.Message.ToJsonString(), Does.Not.Contain(Secret));
    }

    [Test]
    public void TheSessionRecording_KeepsNoTypedTextAndNoAddressQuery()
    {
        var masked = new MaskedText();
        masked.Learn([Secret]);
        const string page = "https://shop.example/cart/12345678?token=abc#x";
        RecorderEvent? Kept(RecorderEvent done, string at = page) => TargetSessionRecording.Redact(done, at, masked);

        var typed = Kept(new() { Kind = "input", TargetKind = "text", Value = "123456", Fingerprint = new() { Tag = "input", CssSelector = "#otp" } })!;
        Assert.That((typed.Value, typed.Masked), Is.EqualTo(((string?)null, true)));
        var clicked = Kept(new() { Kind = "click", TargetKind = "button", Fingerprint = new() { Tag = "button", VisibleText = $"Sent {Secret}" } })!;
        Assert.That(clicked.Fingerprint!.VisibleText, Does.StartWith("Sent").And.Not.Contain(Secret));
        Assert.That(Kept(new() { Kind = "navigate", Url = page })!.Url, Is.EqualTo("https://shop.example/cart/…/"));
        Assert.That(Kept(new() { Kind = "navigate" }, "https://shop.example/login/step?code=1")!.Url, Is.EqualTo("https://shop.example/"));
        Assert.That(Kept(new() { Kind = "click", TargetKind = "button", Fingerprint = new() { Tag = "button" } }, "https://accounts.example/x"), Is.Null);
    }
}
