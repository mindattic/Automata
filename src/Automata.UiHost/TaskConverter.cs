using System.Text.Json;
using System.Text.Json.Nodes;
using Automata.Contract;
using Automata.Core.Automation;
using Automata.Core.Automation.Flow;
using Automata.Core.Automation.Model;

namespace Automata.UiHost;

/// <summary>
/// The one place Core's nested steps become the contract's flat ones and back. A step crosses to the renderer only
/// through here, and what a masked step types never does: the field is left out and named in
/// <see cref="TaskStep.Withheld"/>. So is the default of an input that a masked step takes its value from, named in
/// <see cref="TaskInputField.Withheld"/>. The two models share their JSON names, so the rest is carried over as JSON.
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
        var copy = Clone(task);
        var withheld = WithholdInputs(copy);
        var node = JsonSerializer.SerializeToNode(copy, AutomataJson.Options)!.AsObject();
        node["steps"] = JsonSerializer.SerializeToNode(Flatten(copy.Steps), ContractJson);
        foreach (var index in withheld) node["inputs"]![index]!["withheld"] = new JsonArray(DefaultField);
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
        WithholdInputs(copy);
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
    /// <paramref name="stored"/> has; listed on a step that is no longer masked, it is cleared. An input's default goes
    /// by the same rule, masked for as long as a masked step takes its value from it.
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
        RestoreInputs(task.Inputs, result, stored);
        return result;
    }

    private Step ToCore(TaskStep sent, Step? stored)
    {
        var node = JsonSerializer.SerializeToNode(sent with { ParentStepId = null, Withheld = null }, ContractJson)!;
        var step = node.Deserialize<Step>(AutomataJson.Options)!;

        var withheld = new HashSet<string>(sent.Withheld ?? [], StringComparer.Ordinal);
        var kept = stored is null || !step.Masked ? [] : MaskedFields.Of(stored).ToDictionary(f => f.Name, f => f.Get());
        foreach (var field in MaskedFields.Of(step).Where(f => withheld.Contains(f.Name)))
            field.Set(kept.GetValueOrDefault(field.Name));

        // What a masked step types must not live on in the label written before it was masked.
        if (step.Masked) CleanLabels(step, Learn(step));
        return step;
    }

    // ---- what a masked step types ----

    /// <summary>Takes what a masked step types out of <paramref name="copy"/>, and names the fields it was in.</summary>
    private List<string> Withhold(Step copy)
    {
        var names = new List<string>();
        if (!copy.Masked) return names;
        var secrets = Learn(copy);
        foreach (var field in MaskedFields.Of(copy))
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
        var secrets = MaskedFields.Secrets(step);
        masked.Learn(secrets);
        return secrets;
    }

    private static void CleanLabels(Step step, List<string> secrets)
    {
        step.Label = MaskedText.Redact(step.Label, secrets);
        foreach (var (_, binding) in MaskedFields.Bindings(step))
            if (binding.Label is { } label) binding.Label = MaskedText.Redact(label, secrets);
    }

    // ---- the inputs masked steps take their value from ----

    private const string DefaultField = "default";

    /// <summary>Takes the default out of every input of <paramref name="copy"/> that a masked step takes its value
    /// from, and answers with their places in the list.</summary>
    private List<int> WithholdInputs(TaskDefinition copy)
    {
        var withheld = new List<int>();
        CleanInputText(copy);
        var names = MaskedFields.SecretInputs(copy);
        for (var i = 0; i < copy.Inputs.Count; i++)
        {
            if (!names.Contains(copy.Inputs[i].Name) || string.IsNullOrEmpty(copy.Inputs[i].Default)) continue;
            copy.Inputs[i].Default = null;
            withheld.Add(i);
        }
        return withheld;
    }

    /// <summary>Gives the inputs of <paramref name="result"/> whose default was withheld what is stored, or nothing
    /// when no masked step takes its value from them any more.</summary>
    private void RestoreInputs(IReadOnlyList<TaskInputField> sent, TaskDefinition result, TaskDefinition? stored)
    {
        var names = MaskedFields.SecretInputs(result);
        var before = stored?.Inputs ?? [];
        var listed = result.Inputs.Where((_, i) => sent[i].Withheld?.Contains(DefaultField) == true).ToList();

        // An input has no id. One that is gone and one that is new, both withheld, are one input renamed.
        var gone = stored is null ? [] : MaskedFields.SecretInputs(stored)
            .Where(name => Named(before, name)?.Default is { Length: > 0 } && Named(result.Inputs, name) is null).ToList();
        var renamed = listed.Where(input => Named(before, input.Name) is null).ToList();

        foreach (var input in listed)
        {
            var source = Named(before, input.Name)
                ?? (gone.Count == 1 && renamed.Count == 1 ? Named(before, gone[0]) : null);
            input.Default = names.Contains(input.Name) ? source?.Default : null;
        }
        CleanInputText(result);

        static TaskInput? Named(List<TaskInput> inputs, string name) =>
            inputs.Find(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Takes the withheld inputs' defaults out of the text beside them: their descriptions and the masked
    /// steps' labels.</summary>
    private void CleanInputText(TaskDefinition task)
    {
        var names = MaskedFields.SecretInputs(task);
        var inputs = task.Inputs.Where(i => names.Contains(i.Name)).ToList();
        var secrets = inputs.Select(i => i.Default).OfType<string>().ToList();
        masked.Learn(secrets);
        foreach (var input in inputs)
            if (input.Description is { } description) input.Description = MaskedText.Redact(description, secrets);
        foreach (var step in Step.Flatten(task.Steps).Where(s => s.Masked)) CleanLabels(step, secrets);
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
