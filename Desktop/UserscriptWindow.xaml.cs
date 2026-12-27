using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Bifrost;

internal sealed class ScriptConnection(BrowserBridge bridge, Func<byte[],byte[]> handle, Dispatcher dispatcher, string home, int port = ScriptServer.DefaultPort)
{
    readonly string PathName = Path.Combine(home,"userscript-browsers.json");
    ScriptServer? server;
    Pairings? store;
    public bool Running => server != null;
    internal Uri? Address => server?.Address;
    public bool Remembered => File.Exists(PathName);
    public Pairings Store => store ??= new Pairings(PathName);

    public async Task Start()
    {
        if (Running) return;
        var current = Store;
        var candidate = new ScriptServer(current,(id,data,token) =>
            dispatcher.InvokeAsync(() =>
            {
                token.ThrowIfCancellationRequested();
                if (!Running || !current.Clients.Any(c => c.Id == id))
                    throw new InvalidOperationException("Pairing revoked.");
                return handle(data);
            },DispatcherPriority.Normal,token).Task,port);
        try
        {
            await candidate.StartAsync();
            server = candidate;
        }
        catch
        {
            await candidate.DisposeAsync();
            throw;
        }
    }

    public void Remove(Guid id)
    {
        Store.Revoke(id);
        bridge.Clear();
    }

    public async Task Stop(bool forget)
    {
        var previous = server;
        server = null;
        store?.Cancel();
        if (forget) bridge.Clear();
        try
        {
            if (previous != null) await previous.DisposeAsync();
        }
        finally
        {
            if (forget)
            {
                if (store != null) store.Reset();
                else File.Delete(PathName);
            }
        }
    }
}

public partial class UserscriptWindow : Window
{
    readonly ScriptConnection link;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    BrowserClient[] shown = [];
    bool busy;

    internal UserscriptWindow(Window owner,ScriptConnection link)
    {
        this.link = link;
        Owner = owner;
        InitializeComponent();
        Refresh();
        timer.Tick += (_,_) => Refresh();
        timer.Start();
        Closing += (_,e) => { if (busy) e.Cancel = true; };
        Closed += (_,_) => { timer.Stop(); link.Store.Cancel(); };
    }

    void Refresh()
    {
        Indicator.Text = link.Running ? "Enabled" : "Off";
        var current = link.Store.Clients;
        bool changed = !shown.SequenceEqual(current);
        if (changed)
        {
            Clients.ItemsSource = current;
            shown = current;
        }
        if (Code.Text.Length > 0 && !link.Store.Pending(DateTimeOffset.UtcNow))
        {
            Code.Clear();
            CopyCode.IsEnabled = false;
            Notice.Text = changed ? "Browser paired. Click Done to start capturing chats."
                : "Code expired or canceled. Create another code to try again.";
        }
        if (Notice.Text == "") Notice.Text = link.Running ? "Ready for a paired browser." :
            "Creating a code enables the local connection.";
    }

    async void Execute(Func<Task> action)
    {
        if (busy) return;
        try
        {
            busy = true;
            IsEnabled = false;
            await action();
        }
        catch (Exception ex) { Notice.Text = ex.GetBaseException().Message; }
        finally { busy = false; IsEnabled = true; Refresh(); }
    }

    void Begin(object s,RoutedEventArgs e) => Execute(async () =>
    {
        await link.Start();
        Code.Text = link.Store.Begin(DateTimeOffset.UtcNow);
        CopyCode.IsEnabled = true;
        Notice.Text = "Waiting for a browser. Keep the pairing code private.";
    });
    void Selected(object s,SelectionChangedEventArgs e) => Remove.IsEnabled = Clients.SelectedItem != null;
    void Revoke(object s,RoutedEventArgs e) => Execute(async () =>
    {
        if (Clients.SelectedItem is not BrowserClient client) return;
        link.Remove(client.Id);
        if (link.Store.Clients.Length == 0 && !link.Store.Pending(DateTimeOffset.UtcNow)) await link.Stop(true);
        Notice.Text = "Pairing removed.";
    });
    void TurnOff(object s,RoutedEventArgs e) => Execute(async () =>
    {
        await link.Stop(true);
        Code.Clear();
        CopyCode.IsEnabled = false;
        Notice.Text = "Userscript connection disabled. All browser credentials revoked.";
    });

    void Copy(object sender,RoutedEventArgs e)
    {
        try { Clipboard.SetText(Code.Text); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
    void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
    void Manager(object s,RoutedEventArgs e) => Open("https://www.tampermonkey.net/");
    void Install(object s,RoutedEventArgs e) =>
        Open("https://raw.githubusercontent.com/BlackShuck89/Bifrost/main/Bifrost.user.js");
}

public partial class MainWindow
{
    readonly ScriptConnection script;
    async void ResumeScript()
    {
        if (!script.Remembered) return;
        try
        {
            if (script.Store.Clients.Length > 0) await script.Start();
        }
        catch (Exception ex) { Status.Text = "Userscript connection unavailable. " + ex.GetBaseException().Message; }
    }

    async void SetupScript(object sender,RoutedEventArgs e)
    {
        try
        {
            new UserscriptWindow(this,script).ShowDialog();
            if (script.Running && script.Store.Clients.Length == 0) await script.Stop(true);
        }
        catch (Exception ex) { Status.Text = "Userscript settings error. " + ex.GetBaseException().Message; }
    }
}
