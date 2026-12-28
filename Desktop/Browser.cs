using Microsoft.Win32;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace Bifrost;

internal static class BrowserSetup
{
    internal static readonly string Folder = Path.Combine(App.Home,"Browser");
    internal static readonly string Marker = Path.Combine(Folder,"enabled.txt");
    static readonly string[] Browsers = [@"Mozilla", @"Google\Chrome", @"Microsoft\Edge", @"Chromium"];
    static string Key(string browser) => $@"Software\{browser}\NativeMessagingHosts\{NativeProtocol.Host}";
    static string Manifest(string browser) => Path.Combine(Folder,browser == "Mozilla" ? "firefox.json" : "chromium.json");

    public static void Enable()
    {
        string host = Path.Combine(AppContext.BaseDirectory,"BifrostHost.exe");
        if (!File.Exists(host)) throw new FileNotFoundException("Extract the entire ZIP. BifrostHost.exe must be next to Bifrost.exe.");
        Directory.CreateDirectory(Folder);
        foreach (string browser in Browsers)
        {
            var config = new Dictionary<string,object>
            {
                ["name"] = NativeProtocol.Host, ["type"] = "stdio", ["path"] = host,
                ["description"] = "Bifröst browser companion"
            };
            if (browser == "Mozilla") config["allowed_extensions"] = new[] { NativeProtocol.Firefox };
            else config["allowed_origins"] = new[] { $"chrome-extension://{NativeProtocol.Chromium}/" };
            var file = Manifest(browser);
            File.WriteAllText(file,JsonSerializer.Serialize(config));
            using var key = Registry.CurrentUser.CreateSubKey(Key(browser));
            key.SetValue("",file);
        }
        File.WriteAllText(Marker,host);
    }

    public static void Disable()
    {
        File.Delete(Marker);
        foreach (string browser in Browsers)
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key(browser));
            if (key?.GetValue("") as string == Manifest(browser))
                Registry.CurrentUser.DeleteSubKey(Key(browser),false);
            File.Delete(Manifest(browser));
        }
    }
}

public partial class MainWindow
{
    readonly BrowserBridge bridge = new();
    CancellationTokenSource? listener;
    bool accepting;

    void SetupBrowser(object sender,RoutedEventArgs e) => Run(() =>
    {
        var choice = MessageBox.Show(this,
            "Yes — enable or repair legacy extension integration for this Windows user.\n" +
            "No — disable integration and clear the staged draft.\nCancel — leave settings unchanged.\n\n" +
            "Keep this extracted folder in place. Load the companion from the Firefox or Chromium folder per README.md. " +
            "Keep Bifröst running. The companion can list project names, save private captures and retrieve a draft you explicitly stage.",
            "Bifröst  ·  Browser setup",MessageBoxButton.YesNoCancel,MessageBoxImage.Information,MessageBoxResult.Cancel);
        if (choice == MessageBoxResult.Yes)
        {
            BrowserSetup.Enable();
            StartBrowser();
            if (listener != null) Status.Text = "Browser bridge enabled. Load the companion in your browser.";
        }
        else if (choice == MessageBoxResult.No)
        {
            StopBrowser();
            BrowserSetup.Disable();
            Status.Text = "Browser bridge disabled";
        }
    });

    async void StartBrowser()
    {
        if (listener != null || !File.Exists(BrowserSetup.Marker)) return;
        using var source = new CancellationTokenSource();
        listener = source;
        try
        {
            await BrowserBridge.Listen((bytes,token) => Dispatcher.InvokeAsync(() =>
            {
                token.ThrowIfCancellationRequested();
                if (listener != source) throw new OperationCanceledException();
                return BrowserRequest(bytes);
            },DispatcherPriority.Normal,token).Task,source.Token);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex) { Status.Text = "Browser bridge stopped. " + ex.Message; }
        finally { if (listener == source) listener = null; }
    }

    void StopBrowser()
    {
        listener?.Cancel();
        bridge.Clear();
    }

    byte[] BrowserRequest(byte[] bytes)
    {
        static byte[] Json(object value) => JsonSerializer.SerializeToUtf8Bytes(value);
        try
        {
            using var doc = JsonDocument.Parse(bytes);
            var req = doc.RootElement;

            string? action = req.GetProperty("action").GetString();
            if (action == "projects")
                return Json(new { active = state.Active, projects = state.Projects.Select(p => new { id = p.Id, name = p.Name, automatic = p.Memory.Automatic }) });
            if (action == "draft") return Json(new { text = bridge.Take(state,DateTimeOffset.UtcNow) });
            if (action is not ("save" or "continue")) return Json(new { error = "Unknown browser action." });
            if (accepting || !IsEnabled || Application.Current.Windows.OfType<Window>().Any(w => w != this && w.IsVisible))
                return Json(new { error = "Finish the open Bifröst dialog, then retry." });
            if (dirty && !Save()) return Json(new { error = "Save the workspace before importing." });
            var (project,item,added) = BrowserBridge.Import(state,req.GetProperty("project").GetGuid(),
                req.GetProperty("title").GetString() ?? "",req.GetProperty("text").GetString() ?? "");
            var active = state.Active;
            var old = project.Selected;
            bool open = action == "continue";
            if (open)
            {
                state.Active = project.Id;
                project.Selected = item.Id;
            }
            if (!Save())
            {
                if (added) project.Entries.Remove(item);
                state.Active = active;
                project.Selected = old;
                return Json(new { error = "Could not save the capture. Check your workspace." });
            }
            if (open)
            {
                Refresh();
                accepting = true;
                Dispatcher.InvokeAsync(() =>
                {
                    try
                    {
                        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
                        Activate();
                        if (state.Active == project.Id && project.Selected == item.Id)
                            Chat(state.Handoff(project,false,[item.Id],500000));
                    }
                    finally
                    {
                        accepting = false;
                        if (added && state.Projects.Contains(project)) scans.Enqueue(project,[item],true);
                    }
                },DispatcherPriority.Background);
            }
            else if (project == P)
            {
                loading = true;
                Entries.ItemsSource = P.Entries.AsEnumerable().Reverse().ToList();
                Entries.SelectedItem = entry;
                loading = false;
                Count.Text = $"{P.Entries.Count} entries   ·   {P.References.Count} linked";
                if (entry == null) Refresh();
            }
            if (added && !open) scans.Enqueue(project,[item],true);
            Status.Text = $"Browser capture saved privately in {project.Name}";
            return Json(new { saved = true, added });
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or InvalidDataException)
        {
            return Json(new { error = ex.Message });
        }
    }
}
