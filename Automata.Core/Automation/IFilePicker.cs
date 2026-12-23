namespace Automata.Core.Automation;

/// <summary>
/// Asks the person for a file, so the controller gets a path without knowing which dialog was
/// shown. Both methods return null when the person cancels.
/// </summary>
public interface IFilePicker
{
    /// <summary>Where to write a file.</summary>
    Task<PickedFiles?> SaveAsync(FilePickerRequest request);

    /// <summary>Which existing file (or files, with <see cref="FilePickerRequest.Multiple"/>) to read.</summary>
    Task<PickedFiles?> OpenAsync(FilePickerRequest request);
}

/// <param name="Filters">The file types offered, the first one selected.</param>
/// <param name="SuggestedName">The file name filled in to start with.</param>
/// <param name="Title">The dialog's title; null keeps the platform's own.</param>
/// <param name="Multiple">Whether more than one file can be opened. Ignored when saving.</param>
public sealed record FilePickerRequest(
    IReadOnlyList<FileTypeFilter> Filters,
    string? SuggestedName = null,
    string? Title = null,
    bool Multiple = false);

/// <param name="Label">The text shown for this file type.</param>
/// <param name="Patterns">What it matches, such as <c>*.json</c>.</param>
public sealed record FileTypeFilter(string Label, params string[] Patterns);

/// <param name="Paths">Full paths; exactly one unless several files were asked for.</param>
/// <param name="Filter">The request's file type that was selected, or null when the dialog can't tell.</param>
public sealed record PickedFiles(IReadOnlyList<string> Paths, FileTypeFilter? Filter = null)
{
    public string Path => Paths[0];
}
