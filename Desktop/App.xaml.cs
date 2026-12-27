using System.IO;
using System.Windows;

namespace Bifrost;

public partial class App : Application
{
    internal static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bifrost");
    internal static readonly string FileName = Path.Combine(Home, "workspace.json");
    FileStream? lease;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            Directory.CreateDirectory(Home);
            lease = File.Open(Path.Combine(Home, "session.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var state = File.Exists(FileName) ? Workspace.Read(FileName) : Workspace.Start();
            new MainWindow(state).Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not open Bifröst. Close any other instance. If the workspace is damaged, preserve it and check workspace.json.previous in {Home}.\n\n{ex.Message}", "Bifröst");
            Shutdown(1);
        }
    }
    protected override void OnExit(ExitEventArgs e)
    {
        lease?.Dispose();
        base.OnExit(e);
    }
}
