using Automata.Core.Automation;
using Microsoft.Win32;

namespace Automata.App;

/// <summary><see cref="IFilePicker"/> over the standard Windows open and save dialogs.</summary>
internal sealed class WpfFilePicker : IFilePicker
{
    public Task<PickedFiles?> SaveAsync(FilePickerRequest request) => Show(new SaveFileDialog(), request);

    public Task<PickedFiles?> OpenAsync(FilePickerRequest request) =>
        Show(new OpenFileDialog { Multiselect = request.Multiple }, request);

    private static Task<PickedFiles?> Show(FileDialog dialog, FilePickerRequest request)
    {
        dialog.Filter = string.Join("|", request.Filters.Select(f => $"{f.Label}|{string.Join(";", f.Patterns)}"));
        if (request.SuggestedName != null) dialog.FileName = request.SuggestedName;
        if (request.Title != null) dialog.Title = request.Title;
        if (dialog.ShowDialog() != true) return Task.FromResult<PickedFiles?>(null);

        // FilterIndex counts from 1.
        var filter = request.Filters.ElementAtOrDefault(dialog.FilterIndex - 1);
        return Task.FromResult<PickedFiles?>(new PickedFiles(dialog.FileNames, filter));
    }
}
