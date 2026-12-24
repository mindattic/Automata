using System.Text.Json;
using Automata.Core.Automation.Model;

namespace Automata.Core.Automation;

/// <summary>Where a masked step keeps what it types: the one list that what is shown, kept and logged all go by.</summary>
public static class MaskedFields
{
    /// <summary>A text field of a step that can hold what it types.</summary>
    public sealed record Field(string Name, Func<string?> Get, Action<string?> Set);

    public static IEnumerable<Field> Of(Step step)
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

    /// <summary>Every binding a step holds, by the name its fields are listed under.</summary>
    public static IEnumerable<(string Name, BindingRef Binding)> Bindings(Step step)
    {
        foreach (var (field, binding) in step.Bindings ?? [])
            if (binding is not null) yield return ("bindings." + field, binding);
        foreach (var (name, binding) in step.RunTaskInputs ?? [])
            if (binding is not null) yield return ("runTaskInputs." + name, binding);
        foreach (var (name, binding) in step.WriteDataset?.Columns ?? [])
            if (binding is not null) yield return ("writeDataset.columns." + name, binding);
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

    /// <summary>What a masked step has stored to type, and what the environment variables it names hold.</summary>
    public static List<string> Secrets(Step step)
    {
        var secrets = new List<string>();
        foreach (var field in Of(step))
        {
            if (field.Get() is not { Length: > 0 } text) continue;
            if (field.Name == "forEach.inlineValues") secrets.AddRange(step.ForEach!.InlineValues!);
            else secrets.Add(text);
        }
        foreach (var (_, binding) in Bindings(step))
            if (binding is { Kind: BindingKind.EnvVar, EnvVarName: { Length: > 0 } variable }
                && Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value)
                secrets.Add(value);
        return secrets;
    }

    /// <summary>The names of the task's inputs that a masked step takes its value from.</summary>
    public static HashSet<string> SecretInputs(TaskDefinition task) =>
        Step.Flatten(task.Steps).Where(s => s.Masked).SelectMany(Bindings)
            .Where(b => b.Binding.Kind == BindingKind.TaskInput && !string.IsNullOrWhiteSpace(b.Binding.ParameterName))
            .Select(b => b.Binding.ParameterName!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
