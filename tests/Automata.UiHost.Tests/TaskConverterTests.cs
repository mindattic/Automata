using System.Text.Json;
using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Model;

namespace Automata.UiHost.Tests;

/// <summary>Core's nested steps to the contract's flat ones and back, and what a masked step types in neither.</summary>
public class TaskConverterTests
{
    private const string Secret = "Zx9!made-up \"pass\"";

    private MaskedText masked = null!;
    private TaskConverter tasks = null!;

    [SetUp]
    public void SetUp()
    {
        masked = new MaskedText();
        tasks = new TaskConverter(masked);
    }

    private static TaskDefinition Task(params Step[] steps) => new()
    {
        Id = "task", CollectionId = "home", Name = "Sign in", Steps = [.. steps],
        CreatedUtc = DateTimeOffset.UnixEpoch, ModifiedUtc = DateTimeOffset.UnixEpoch,
    };

    private static Step Password(string? value = Secret) => new()
    {
        Id = "password", Action = StepAction.TypeText, Label = "Type the password", Masked = true, Value = value,
    };

    private static string Json(object value) => JsonSerializer.Serialize(value, AutomataJson.Options);

    /// <summary>The secret as it is and as JSON writes it.</summary>
    private static void AssertNoSecret(string text) => Assert.Multiple(() =>
    {
        Assert.That(text, Does.Not.Contain(Secret));
        Assert.That(text, Does.Not.Contain("Zx9"));
    });

    [Test]
    public void NestedSteps_ComeBackAsTheyWere()
    {
        var task = Task(
            new Step
            {
                Id = "loop", Action = StepAction.ForEach, Label = "Each row",
                ForEach = new ForEachSpec { Source = new BindingRef { Kind = BindingKind.DatasetRow, DatasetName = "a.csv" } },
                Children =
                [
                    new Step { Id = "group", Action = StepAction.Group, Children = [new Step { Id = "deep", Action = StepAction.Click, Label = "Go" }] },
                    new Step
                    {
                        Id = "wait", Action = StepAction.Wait,
                        Wait = new WaitSpec { Mode = WaitMode.UntilTimeOfDay, TimeOfDay = new TimeOnly(9, 30), TimeoutMs = 5 },
                    },
                ],
            },
            new Step
            {
                Id = "write", Action = StepAction.WriteDataset, TimeoutMs = 1200,
                Settings = new EngineSettingsOverride { Retry = new RetryPolicy { MaxAttempts = 3 } },
                WriteDataset = new DatasetWriteSpec { DatasetName = "b.csv", Columns = { ["Sku"] = new BindingRef { Literal = "x" } } },
            });

        var sent = tasks.ToContract(task);

        Assert.That(sent.Steps.Select(s => (s.Id, s.ParentStepId)), Is.EqualTo(new (string, string?)[]
        {
            ("loop", null), ("group", "loop"), ("deep", "group"), ("wait", "loop"), ("write", null),
        }));
        Assert.That(Json(tasks.ToCore(sent, task)), Is.EqualTo(Json(task)));
    }

    [Test]
    public void EveryFieldAMaskedStepTypesIn_IsNamedAndNotSent_AndIsKeptOnSave()
    {
        BindingRef Typed() => new() { Literal = Secret, Prefix = Secret, Suffix = Secret, Label = $"'{Secret}'" };
        var step = Password();
        step.Label = $"Type '{Secret}' into Password";
        step.Url = "https://example.test/?t=" + Secret;
        step.Bindings = new() { ["Value"] = Typed() };
        step.RunTaskInputs = new() { ["pass"] = Typed() };
        step.WriteDataset = new DatasetWriteSpec { Columns = { ["pass"] = Typed() } };
        step.Condition = new ConditionSpec { Left = Typed(), Right = Typed() };
        step.Wait = new WaitSpec { Condition = new ConditionSpec { Left = Typed(), Right = Typed() } };
        step.ForEach = new ForEachSpec { Source = Typed(), InlineValues = [Secret, "Zx9 another"] };
        var task = Task(step);

        var sent = tasks.ToContract(task);

        AssertNoSecret(JsonSerializer.Serialize(sent));
        var sites = new[]
        {
            "bindings.Value", "runTaskInputs.pass", "writeDataset.columns.pass", "condition.left", "condition.right",
            "wait.condition.left", "wait.condition.right", "forEach.source",
        };
        Assert.That(sent.Steps[0].Withheld, Is.EquivalentTo(
            sites.SelectMany(s => new[] { s + ".literal", s + ".prefix", s + ".suffix" })
                .Concat(["value", "url", "forEach.inlineValues"])));

        var saved = tasks.ToCore(sent, task).Steps[0];
        Assert.Multiple(() =>
        {
            Assert.That(saved.Value, Is.EqualTo(Secret));
            Assert.That(saved.Url, Is.EqualTo(step.Url));
            Assert.That(saved.Bindings!["Value"].Prefix, Is.EqualTo(Secret));
            Assert.That(saved.Wait!.Condition!.Right!.Suffix, Is.EqualTo(Secret));
            Assert.That(saved.ForEach!.InlineValues, Is.EqualTo(new[] { Secret, "Zx9 another" }));
            Assert.That(saved.Label, Does.Not.Contain("Zx9"));
        });
        Assert.That(step.Value, Is.EqualTo(Secret), "The stored step itself must not be blanked.");
    }

    [Test]
    public void AMaskedStepWithNothingTyped_WithholdsNothing() =>
        Assert.That(tasks.ToContract(Task(Password(""))).Steps[0].Withheld, Is.Null);

    [Test]
    public void AStepThatIsNotMasked_IsSentWhole()
    {
        var step = Password();
        step.Masked = false;
        var sent = tasks.ToContract(Task(step)).Steps[0];
        Assert.That((sent.Value, sent.Withheld), Is.EqualTo((Secret, (IReadOnlyList<string>?)null)));
    }

    [Test]
    public void Unmasking_ClearsWhatWasWithheld()
    {
        var task = Task(Password());
        var sent = tasks.ToContract(task);
        var unmasked = sent with { Steps = [sent.Steps[0] with { Masked = false }] };

        var saved = tasks.ToCore(unmasked, task);

        Assert.That(saved.Steps[0].Value, Is.Null);
        AssertNoSecret(JsonSerializer.Serialize(tasks.ToContract(saved)));
    }

    [Test]
    public void Unmasking_WithoutNamingTheField_StillDoesNotRevealIt()
    {
        var task = Task(Password());
        var sent = tasks.ToContract(task);
        var saved = tasks.ToCore(sent with { Steps = [sent.Steps[0] with { Masked = false, Withheld = null }] }, task);
        Assert.That(saved.Steps[0].Value, Is.Null);
    }

    [Test]
    public void AFieldNoLongerListed_BecomesWhatWasSent()
    {
        var task = Task(Password());
        var sent = tasks.ToContract(task);
        Step Save(string? value) =>
            tasks.ToCore(sent with { Steps = [sent.Steps[0] with { Withheld = [], Value = value }] }, task).Steps[0];
        Assert.That((Save("a new one").Value, Save(null).Value), Is.EqualTo(("a new one", (string?)null)));
    }

    [Test]
    public void AStepTheHostDoesNotHave_GetsNothingForAWithheldField()
    {
        var task = Task(Password());
        var sent = tasks.ToContract(task);
        var copied = sent with { Steps = [sent.Steps[0] with { Id = "copy" }] };
        Assert.That(tasks.ToCore(copied, task).Steps[0].Value, Is.Null);
    }

    [Test]
    public void AStepRecordedAtAGap_KeepsItsValueWhenItIsFirstSaved()
    {
        var recorded = tasks.FlattenAndHold([Password()]);
        AssertNoSecret(JsonSerializer.Serialize(recorded));
        var saved = tasks.ToCore(tasks.ToContract(Task()) with { Steps = recorded }, Task());
        Assert.That(saved.Steps[0].Value, Is.EqualTo(Secret));
    }

    /// <summary>A masked step that types the input "pass", whose default is the secret, and an input that is no secret.</summary>
    private static TaskDefinition WithSecretInput()
    {
        var step = Password(null);
        step.Label = $"Type '{Secret}' into Password";
        step.Bindings = new() { ["Value"] = new BindingRef { Kind = BindingKind.TaskInput, ParameterName = "Pass" } };
        var task = Task(step);
        task.Inputs =
        [
            new TaskInput { Name = "user", Default = "ryan" },
            new TaskInput { Name = "pass", Default = Secret, Description = $"not '{Secret}' for long" },
        ];
        return task;
    }

    [Test]
    public void AnInputAMaskedStepTypes_HasItsDefaultWithheld_AndKeptOnSave()
    {
        var task = WithSecretInput();
        var sent = tasks.ToContract(task);
        AssertNoSecret(JsonSerializer.Serialize(sent));
        AssertNoSecret(JsonSerializer.Serialize(tasks.Feature(new Collection { Name = "Home" }, task)));
        AssertNoSecret(masked.Redact(Secret));
        Assert.That(sent.Inputs[0], Is.EqualTo(new TaskInputField("user", Default: "ryan")));
        Assert.That(sent.Inputs[1].Withheld, Is.EqualTo(new[] { "default" }));

        var saved = tasks.ToCore(sent, task);
        Assert.That(saved.Inputs.Select(i => i.Default), Is.EqualTo(new[] { "ryan", Secret }));
        Assert.That(task.Inputs[1].Default, Is.EqualTo(Secret), "The stored task itself must not be blanked.");
    }

    [Test]
    public void AnInputNoMaskedStepTypesAnyMore_IsCleared()
    {
        var task = WithSecretInput();
        var sent = tasks.ToContract(task);
        var unmasked = tasks.ToCore(sent with { Steps = [sent.Steps[0] with { Masked = false }] }, task);
        var unbound = tasks.ToCore(sent with { Steps = [sent.Steps[0] with { Bindings = null }] }, task);
        Assert.That((unmasked.Inputs[1].Default, unbound.Inputs[1].Default), Is.EqualTo(((string?)null, (string?)null)));
        AssertNoSecret(JsonSerializer.Serialize(tasks.ToContract(unmasked)));
    }

    [Test]
    public void AWithheldDefault_IsReplacedWhenNoLongerListed_AndFollowsARename()
    {
        var task = WithSecretInput();
        var sent = tasks.ToContract(task);
        AutomationTask Second(TaskInputField input) => sent with { Inputs = [sent.Inputs[0], input] };
        Assert.That(tasks.ToCore(Second(new("pass", Default: "a new one")), task).Inputs[1].Default, Is.EqualTo("a new one"));
        Assert.That(tasks.ToCore(Second(new("pass")), task).Inputs[1].Default, Is.Null);

        var binding = sent.Steps[0].Bindings!["Value"] with { ParameterName = "pin" };
        var renamed = Second(sent.Inputs[1] with { Name = "pin" }) with
        {
            Steps = [sent.Steps[0] with { Bindings = new Dictionary<string, Binding> { ["Value"] = binding } }],
        };
        Assert.That(tasks.ToCore(renamed, task).Inputs[1].Default, Is.EqualTo(Secret));
    }

    [Test]
    public void StepsThatAreNoTree_AreRefused()
    {
        var sent = tasks.ToContract(Task(new Step { Id = "a" }, new Step { Id = "b" }));
        void Save(params (string Id, string? Parent)[] steps) =>
            tasks.ToCore(sent with { Steps = [.. steps.Select(s => sent.Steps[0] with { Id = s.Id, ParentStepId = s.Parent })] }, null);
        Assert.Multiple(() =>
        {
            Assert.That(() => Save(("a", null), ("a", null)), Throws.ArgumentException);
            Assert.That(() => Save(("a", "gone")), Throws.ArgumentException);
            Assert.That(() => Save(("a", "b"), ("b", "a")), Throws.ArgumentException);
        });
    }

    [Test]
    public void Gherkin_LeavesOutWhatAMaskedStepTypes()
    {
        var step = Password();
        step.Label = $"Type '{Secret}' into Password";
        var group = new Step { Id = "g", Action = StepAction.Group, Label = "Sign in", Children = [step] };
        var task = Task(group, new Step { Id = "user", Action = StepAction.TypeText, Label = "User", Value = "ryan" });

        var view = tasks.Feature(new Collection { Name = "Home" }, task);

        AssertNoSecret(JsonSerializer.Serialize(view));
        Assert.Multiple(() =>
        {
            Assert.That(view.FeatureText, Does.Contain("ryan"));
            Assert.That(view.IsLossy, Is.True);
            Assert.That(view.Reasons, Has.Some.Contains("masked"));
        });
    }

    [Test]
    public void RedactedText_CoversEveryFormASecretTakes()
    {
        masked.Learn([Secret]);
        AssertNoSecret(masked.Redact($"plain {Secret} json {JsonSerializer.Serialize(Secret)} url {Uri.EscapeDataString(Secret)}"));
        AssertNoSecret(masked.Redact($"→ Type '{Secret[..9]}…' into Password"));
    }

    [Test]
    public void AShortSecret_IsRedactedOnlyWhereItStandsAlone()
    {
        masked.Learn(["test", "no"]);
        Assert.That(masked.Redact("typed 'no' then test, not the latest"),
            Is.EqualTo($"typed '{MaskedText.Placeholder}' then {MaskedText.Placeholder}, not the latest"));
    }
}
