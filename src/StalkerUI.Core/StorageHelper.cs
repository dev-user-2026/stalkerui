using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace StalkerUI;

public static class StorageHelper
{
    public static async Task<string?> PickTextFileAsync(Control anchor, string title, params string[] patterns)
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top?.StorageProvider == null) return null;

        var filter = patterns.Length > 0
            ? new[]
              {
                  new FilePickerFileType(title) { Patterns = patterns },
                  new FilePickerFileType("Alle Dateien (*.*)") { Patterns = new[] { "*.*" } }
              }
            : new[] { new FilePickerFileType("Alle Dateien (*.*)") { Patterns = new[] { "*.*" } } };

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = filter
        });
        var file = files.FirstOrDefault();
        if (file == null) return null;

        await using var stream = await file.OpenReadAsync();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }
}