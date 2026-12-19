using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace JavonixPOS.App.Services;

/// <summary>File pickers and opening links, from view models.</summary>
public static class DialogService
{
    public static TopLevel? Root { get; set; }

    public static async Task<IStorageFile?> OpenFileAsync(string title, params (string Name, string[] Patterns)[] types)
    {
        if (Root == null) return null;
        var files = await Root.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = types.Select(t => new FilePickerFileType(t.Name) { Patterns = t.Patterns }).ToList()
        });
        return files.FirstOrDefault();
    }

    public static async Task<string?> SaveFileAsync(string title, string suggestedName, string extension)
    {
        if (Root == null) return null;
        var file = await Root.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension,
            ShowOverwritePrompt = true
        });
        return file?.TryGetLocalPath();
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    public static void OpenFolder(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { }
    }
}
