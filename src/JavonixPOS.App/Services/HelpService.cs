using System.Diagnostics;
using JavonixPOS.Infrastructure.Platform;

namespace JavonixPOS.App.Services;

/// <summary>
/// Opens the documentation in the browser. Online it opens pos.javonixone.com/docs (always the newest);
/// with no internet it opens the copy installed with the app (help\docs next to JavonixPOS.exe),
/// so help works at a stand with no signal too.
/// </summary>
public static class HelpService
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(2.5) };

    /// <param name="page">Docs page name without .html, e.g. "printers". Empty = the docs home.</param>
    /// <param name="anchor">Optional section id on that page, e.g. "printing".</param>
    public static void Open(string? page = null, string? anchor = null) => _ = OpenAsync(page, anchor);

    public static async Task OpenAsync(string? page, string? anchor)
    {
        var file = (string.IsNullOrWhiteSpace(page) ? "index" : page) + ".html";
        var fragment = string.IsNullOrWhiteSpace(anchor) ? "" : "#" + anchor;
        var online = AppServices.DocsUrl.TrimEnd('/') + "/" + file;
        var local = Path.Combine(AppContext.BaseDirectory, "help", "docs", file);

        bool reachable = false;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Head, online);
            using var res = await Http.SendAsync(req);
            reachable = res.IsSuccessStatusCode;
        }
        catch { /* offline, captive Wi-Fi, firewall… */ }

        if (reachable || !File.Exists(local)) Launch(online + fragment);
        else Launch(new Uri(local).AbsoluteUri + fragment);
    }

    static void Launch(string target)
    {
        try
        {
            if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS()) Process.Start("open", target);
            else Process.Start("xdg-open", target);
        }
        catch (Exception e)
        {
            AppPaths.Log("Help: couldn't open " + target + " — " + e.Message);
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                ViewModels.ShellViewModel.Instance.ShowToast("Couldn't open the help. It's at pos.javonixone.com/docs.", true));
        }
    }
}
