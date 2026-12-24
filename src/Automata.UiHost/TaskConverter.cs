using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Contract;
using Automata.Core.Automation.Flow;
using Automata.Core.Automation.Model;

namespace Automata.UiHost;

/// <summary>
/// The one place Core's nested steps become the contract's flat ones and back. A step crosses to the renderer only
/// through here, and what a masked step types never does: the field is left out and named in
/// <see cref="TaskStep.Withheld"/>. The two models share their JSON names, so the rest is carried over as JSON.
/// </summary>
public sealed class TaskConverter(MaskedText masked)
{
    private static readonly JsonSerializerOptions ContractJson = new(JsonSerializerDefaults.Web);

    /// <summary>Recorded steps the renderer has been shown and has yet to save, by id.</summary>
    private readonly Dictionary<string, Step> held = new(StringComparer.Ordinal);

    // ---- to the renderer ----

    public TaskCollection ToContract(Collection collection, IEnumerable<TaskDefinition> tasks) =>
        new(collection.Id, collection.Name, collection.Description, [.. tasks.Select(ToContract)],
            Carry<EngineSettings>(collection.Settings));

    public AutomationTask ToContract(TaskDefinition task)
    {
        var node = JsonSerializer.SerializeToNode(task, AutomataJson.Options)!.AsObject();
        node["steps"] = JsonSerializer.SerializeToNode(Flatten(task.Steps), ContractJson);
        return node.Deserialize<AutomationTask>(ContractJson)!;
    }

    /// <summary>Every step at every depth, each before its substeps.</summary>
    public IReadOnlyList<TaskStep> Flatten(IEnumerable<Step> steps)
    {
        var flat = new List<TaskStep>();
        Add(steps, null);
        return flat;

        void Add(IEnumerable<Step> siblings, string? parentId)
        {
            foreach (var step in siblings)
            {
                flat.Add(ToContract(step, parentId));
                Add(step.Children, step.Id);
            }
        }
    }

    /// <summary>As <see cref="Flatten"/>, remembering the steps so that saving them can still find what was withheld.</summary>
    public IReadOnlyList<TaskStep> FlattenAndHold(IReadOnlyList<Step> steps)
    {
        lock (held)
            foreach (var step in Step.Flatten(steps).Where(s => s.Masked)) held[step.Id] = step;
        return Flatten(steps);
    }

    private TaskStep ToContract(Step step, string? parentId)
    {
        var copy = WithoutChildren(step);
        var withheld = Withhold(copy);
        var node = JsonSerializer.SerializeToNode(copy, AutomataJson.Options)!.AsObject();
        node.Remove("children");
        var flat = node.Deserialize<TaskStep>(ContractJson)!;
        return flat with { ParentStepId = parentId, Withheld = withheld.Count == 0 ? null : withheld };
    }

    /// <summary>The task as Gherkin, with what its masked steps type left out.</summary>
    public FeatureView Feature(Collection collection, TaskDefinition task)
    {
        var copy = Clone(task);
        var reasons = new List<string>();
        foreach (var step in Step.Flatten(copy.Steps))
            if (Withhold(step).Count > 0)
                reasons.Add($"'{step.Label}' is masked, so what it types is left out");

        var written = GherkinWriter.Write(collection, [copy]);
        reasons.AddRange(written.Reasons);
        return new FeatureView(task.Name, masked.Redact(written.Text), reasons.Count > 0,
            [.. reasons.Select(reason => masked.Redact(reason))]);
    }

    // ---- from the renderer ----

    /// <summary>
    /// The task to store. A masked step's field listed in <see cref="TaskStep.Withheld"/> keeps what
    /// <paramref name="stored"/> has; listed on a step that is no longer masked, it is cleared.
    /// </summary>
    /// <exception cref="ArgumentException">The steps are no tree: an id twice, or a parent that isn't there.</exception>
    public TaskDefinition ToCore(AutomationTask task, TaskDefinition? stored)
    {
        var node = JsonSerializer.SerializeToNode(task, ContractJson)!.AsObject();
        node.Remove("steps");
        var result = node.Deserialize<TaskDefinition>(AutomataJson.Options)!;

        var before = new Dictionary<string, Step>(StringComparer.Ordinal);
        foreach (var step in Step.Flatten(stored?.Steps ?? [])) before.TryAdd(step.Id, step);

        var after = new Dictionary<string, Step>(StringComparer.Ordinal);
        foreach (var sent in task.Steps)
        {
            Step? known;
            lock (held)
                if (!before.TryGetValue(sent.Id, out known)) held.TryGetValue(sent.Id, out known);
            if (!after.TryAdd(sent.Id, ToCore(sent, known)))
                throw new ArgumentException($"The task has two steps with the id '{sent.Id}'.");
        }
        foreach (var sent in task.Steps)
        {
            if (sent.ParentStepId is null) result.Steps.Add(after[sent.Id]);
            else if (after.TryGetValue(sent.ParentStepId, out var parent)) parent.Children.Add(after[sent.Id]);
            else throw new ArgumentException($"Step '{sent.Id}' is under a step that isn't in the task.");
        }
        // A step under itself is reachable from nowhere, and would be lost without a word.
        if (Step.Flatten(result.Steps).Count() != after.Count)
            throw new ArgumentException("The task has steps that are under each other.");
        return result;
    }

    private Step ToCore(TaskStep sent, Step? stored)
    {
        var node = JsonSerializer.SerializeToNode(sent with { ParentStepId = null, Withheld = null }, ContractJson)!;
        var step = node.Deserialize<Step>(AutomataJson.Options)!;

        var withheld = new HashSet<string>(sent.Withheld ?? [], StringComparer.Ordinal);
        var kept = stored is null || !step.Masked ? [] : Fields(stored).ToDictionary(f => f.Name, f => f.Get());
        foreach (var field in Fields(step).Where(f => withheld.Contains(f.Name)))
            field.Set(kept.GetValueOrDefault(field.Name));

        // What a masked step types must not live on in the label written before it was masked.
        if (step.Masked) CleanLabels(step, Learn(step));
        return step;
    }

    // ---- what a masked step types ----

    /// <summary>A text field of a step that can hold what it types.</summary>
    private sealed record Field(string Name, Func<string?> Get, Action<string?> Set);

    private static IEnumerable<Field> Fields(Step step)
    {
        yield return new("value", () => step.Value, v => step.Value = v);
        yield return new("url", () => step.Url, v => step.Url = v);
        if (step.ForEach is { } loop)
            yield return new("forEach.inlineValues",
                () => loop.InlineValues is { Count: > 0 } values ? JsonSerializer.Serialize(values) : null,
                v => loop.InlineValues = v is null ? null : JsonSerializer.Deserialize<List<string>>(v));
        foreach (var (name, binding) in Bindings(step))
        {
            yield return new(name + ".literal", () => binding.Literal, v => binding.Literal = v);
            yield return new(name + ".prefix", () => binding.Prefix, v => binding.Prefix = v);
            yield return new(name + ".suffix", () => binding.Suffix, v => binding.Suffix = v);
        }
    }

    /// <summary>Every binding a step holds, by the name <see cref="TaskStep.Withheld"/> gives it.</summary>
    private static IEnumerable<(string Name, BindingRef Binding)> Bindings(Step step)
    {
        foreach (var (field, binding) in step.Bindings ?? []) yield return ("bindings." + field, binding);
        foreach (var (name, binding) in step.RunTaskInputs ?? []) yield return ("runTaskInputs." + name, binding);
        foreach (var (name, binding) in step.WriteDataset?.Columns ?? []) yield return ("writeDataset.columns." + name, binding);
        if (step.Condition is { } condition)
        {
            yield return ("condition.left", condition.Left);
            if (condition.Right is { } right) yield return ("condition.right", right);
        }
        if (step.Wait?.Condition is { } awaited)
        {
            yield return ("wait.condition.left", awaited.Left);
            if (awaited.Right is { } right) yield return ("wait.condition.right", right);
        }
        if (step.ForEach is { } loop) yield return ("forEach.source", loop.Source);
    }

    /// <summary>Takes what a masked step types out of <paramref name="copy"/>, and names the fields it was in.</summary>
    private List<string> Withhold(Step copy)
    {
        var names = new List<string>();
        if (!copy.Masked) return names;
        var secrets = Learn(copy);
        foreach (var field in Fields(copy))
        {
            if (string.IsNullOrEmpty(field.Get())) continue;
            field.Set(null);
            names.Add(field.Name);
        }
        CleanLabels(copy, secrets);
        return names;
    }

    /// <summary>Tells <see cref="MaskedText"/> what the step types, and answers with it.</summary>
    private List<string> Learn(Step step)
    {
        var secrets = new List<string>();
        foreach (var field in Fields(step))
        {
            if (field.Get() is not { Length: > 0 } text) continue;
            if (field.Name == "forEach.inlineValues") secrets.AddRange(step.ForEach!.InlineValues!);
            else secrets.Add(text);
        }
        foreach (var (_, binding) in Bindings(step))
            if (binding is { Kind: BindingKind.EnvVar, EnvVarName: { Length: > 0 } variable }
                && Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
                secrets.Add(value);
        masked.Learn(secrets);
        return secrets;
    }

    private static void CleanLabels(Step step, List<string> secrets)
    {
        step.Label = MaskedText.Redact(step.Label, secrets);
        foreach (var (_, binding) in Bindings(step))
            if (binding.Label is { } label) binding.Label = MaskedText.Redact(label, secrets);
    }

    private static Step WithoutChildren(Step step)
    {
        var node = JsonSerializer.SerializeToNode(step, AutomataJson.Options)!.AsObject();
        node.Remove("children");
        return node.Deserialize<Step>(AutomataJson.Options)!;
    }

    private static TaskDefinition Clone(TaskDefinition task) =>
        JsonSerializer.SerializeToNode(task, AutomataJson.Options).Deserialize<TaskDefinition>(AutomataJson.Options)!;

    private static T? Carry<T>(object? value) where T : class =>
        value is null ? null : JsonSerializer.SerializeToNode(value, AutomataJson.Options).Deserialize<T>(ContractJson);
}
