using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;

namespace Bifrost;

public partial class MemoryWindow : Window
{
    readonly Project project;
    readonly MemoryQueue queue;
    readonly Func<bool> save;
    readonly ObservableCollection<MemorySuggestion> pending;
    CancellationTokenSource? loading;
    bool ready;
    public Guid? OpenSource { get; private set; }
    Engine Server => (Engine)Backend.SelectedIndex;
    ProjectMemory Memory => project.Memory;

    public MemoryWindow(Window owner,Project project,MemoryQueue queue,Func<bool> save)
    {
        Owner = owner;
        this.project = project;
        this.queue = queue;
        this.save = save;
        InitializeComponent();
        Heading.Text = $"Memory inbox   /   {project.Name}";
        Backend.SelectedIndex = (int)(Memory.Model?.Backend ?? project.Chat.Backend);
        Port.Text = DefaultPort().ToString();
        Automatic.IsChecked = Memory.Automatic;
        Kind.ItemsSource = ProjectMemory.Kinds;
        Entries.ItemsSource = project.Entries.Where(MemoryQueue.Eligible).Reverse().ToList();
        Entries.SelectedItem = project.Entries.Find(x => x.Id == project.Selected && MemoryQueue.Eligible(x));
        if (Entries.SelectedIndex < 0) Entries.SelectedIndex = 0;
        Inbox.ItemsSource = pending = new(Memory.Inbox);
        if (pending.Count > 0) Inbox.SelectedIndex = 0;
        ready = true;
        UpdateStatus();
        queue.Changed += OnChange;
        Loaded += (_,_) => Discover();
        Closed += (_,_) =>
        {
            ready = false;
            queue.Changed -= OnChange;
            loading?.Cancel();
        };
    }

    int DefaultPort() => Memory.Model is { } m && m.Backend == Server ? m.Port :
        Server == Engine.Ollama ? project.Chat.OllamaPort : project.Chat.LlamaPort;

    void ServerChanged(object s,SelectionChangedEventArgs e)
    {
        if (!ready) return;
        Port.Text = DefaultPort().ToString();
        Discover();
    }

    void PortChanged(object s,TextChangedEventArgs e)
    {
        if (!ready) return;
        loading?.Cancel();
        Model.ItemsSource = null;
        ServerStatus.Text = "Refresh models to check this port.";
    }

    void SettingsChanged(object s,RoutedEventArgs e)
    {
        if (ready) ServerStatus.Text = "Save settings to apply your choices to this project.";
    }

    void Reload(object s,RoutedEventArgs e) => Discover();

    async void Discover()
    {
        loading?.Cancel();
        using var request = loading = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        string? prior = Model.SelectedItem as string;
        Model.ItemsSource = null;
        ServerStatus.Text = "Looking for local models…";
        try
        {
            if (!int.TryParse(Port.Text,out int port) || port is < 1 or > 65535)
                throw new ArgumentException("Enter a port between 1 and 65535.");
            var names = await new LocalChat(Server,port).Models(request.Token);
            if (!ready || loading != request || Port.Text != port.ToString()) return;
            bool configured = Memory.Model is { } m && m.Backend == Server && m.Port == port;
            string preferred = configured ? Memory.Model!.Name :
                Server == Engine.Ollama ? project.Chat.OllamaModel : project.Chat.LlamaModel;
            Model.ItemsSource = names;
            Model.SelectedItem = prior != null && names.Contains(prior) ? prior : preferred;
            if (!configured && Model.SelectedIndex < 0 && names.Count > 0) Model.SelectedIndex = 0;
            ServerStatus.Text = names.Count == 0 ? "No local models available. Check your server." :
                Model.SelectedIndex < 0 ? "Saved model unavailable. Choose another local model." :
                Memory.Model == Target() ? SavedStatus() : "Scan an entry or save settings to use this model.";
        }
        catch (Exception ex)
        {
            if (ready && loading == request)
                ServerStatus.Text = ex is ArgumentException ? ex.Message : "Cannot list models. Check the local server and port, then refresh.";
        }
        finally { if (loading == request) loading = null; }
    }

    string SavedStatus() => (Memory.Automatic ? "Automatic scans on" : "Manual scans") +
        (Memory.Model == null ? "" : $"   ·   {Memory.Model.Label}");
    MemoryModel? Target() => Model.SelectedItem is string name && int.TryParse(Port.Text,out int port)
        ? new MemoryModel(Server,port,name) : null;

    bool Configure(bool scanning)
    {
        var choice = Target();
        bool auto = Automatic.IsChecked == true;
        if ((scanning || auto) && choice is not { Valid:true })
        {
            ServerStatus.Text = "Refresh models and select a local chat model first.";
            return false;
        }
        var previous = (Memory.Model,Memory.Automatic);
        Memory.Model = choice ?? Memory.Model;
        Memory.Automatic = auto;
        if (!save())
        {
            (Memory.Model,Memory.Automatic) = previous;
            ServerStatus.Text = "Could not save settings. Check the workspace and try again.";
            return false;
        }
        if (previous.Model != Memory.Model || (previous.Automatic && !auto)) queue.Stop(project);
        ServerStatus.Text = SavedStatus();
        return true;
    }

    void ApplySettings(object s,RoutedEventArgs e) => Configure(false);
    void StopScans(object s,RoutedEventArgs e) => queue.Stop(project);
    void ScanEntry(object s,RoutedEventArgs e)
    {
        if (Entries.SelectedItem is Entry entry && Configure(true))
            Notice.Text = queue.Enqueue(project,[entry],false) == 0 ? "This entry is already queued." :
                "Scanning locally. You can close this window and keep working.";
    }
    IEnumerable<Entry> Unprocessed() => project.Entries.Where(x => MemoryQueue.Eligible(x) && x.Report?.Complete != true);
    void ScanBatch(object s,RoutedEventArgs e)
    {
        var batch = Unprocessed().ToList();
        if (batch.Count == 0 || Target() == null) { ServerStatus.Text = "Select a local model first."; return; }
        if (MessageBox.Show(this,$"Send {batch.Count} unprocessed or failed entries, including private text, to {Target()!.Label} on this PC?",
            "Scan project",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes || !Configure(true)) return;
        int added = queue.Enqueue(project,batch,false);
        Notice.Text = $"{added} queued. Scans continue while Bifröst is open.";
    }

    void EntryChanged(object s,SelectionChangedEventArgs e) { if (ready) UpdateStatus(); }
    void OnChange(Project p)
    {
        if (p != project || !ready) return;
        // Only append new results. Keep the current review and unsaved edits in place.
        for (int i = pending.Count; i < Memory.Inbox.Count; i++) pending.Add(Memory.Inbox[i]);
        if (Inbox.SelectedIndex < 0 && pending.Count > 0) Inbox.SelectedIndex = 0;
        UpdateStatus();
    }
    void UpdateStatus()
    {
        Counts.Text = $"{pending.Count} pending   ·   {project.Entries.Count(x => x.Origin != null)} saved";
        int remaining = Unprocessed().Count();
        Batch.Content = $"Scan unprocessed ({remaining})";
        Batch.IsEnabled = remaining > 0;
        Scan.IsEnabled = Entries.SelectedItem != null;
        Stop.IsEnabled = queue.Count(project) > 0;
        var report = (Entries.SelectedItem as Entry)?.Report;
        ScanStatus.Text = Stop.IsEnabled ? queue.Status(project) :
            report != null ? $"{report.At.LocalDateTime:g}   ·   {(report.Complete ? "" : "Failed  ·  ")}{report.Message}" :
            Scan.IsEnabled ? "This entry has not been scanned." : "Import a chat or write a note to begin.";
        ScanStatus.ToolTip = ScanStatus.Text;
    }
    void Selected(object s,SelectionChangedEventArgs e)
    {
        var item = Inbox.SelectedItem as MemorySuggestion;
        Empty.Visibility = item == null ? Visibility.Visible : Visibility.Collapsed;
        Editor.Visibility = item == null ? Visibility.Collapsed : Visibility.Visible;
        if (item == null) return;
        Kind.SelectedItem = item.Origin.Kind;
        Statement.IsUndoEnabled = false;
        Statement.Text = item.Text;
        Statement.IsUndoEnabled = true;
        Evidence.Text = item.Origin.Quote;
        Evidence.ScrollToHome();
        SourceTitle.Text = project.Entries.Find(x => x.Id == item.Origin.SourceId)?.Title ?? "";
        ModelName.Text = $"Source passage   ·   {item.Origin.Model}";
    }
    void GoToSource(object s,RoutedEventArgs e)
    {
        OpenSource = (Inbox.SelectedItem as MemorySuggestion)?.Origin.SourceId;
        Close();
    }
    void Done(object s,RoutedEventArgs e) => Close();
    void KeepItem(object s,RoutedEventArgs e) => Review(true);
    void DismissItem(object s,RoutedEventArgs e) => Review(false);
    void Review(bool keep)
    {
        if (Inbox.SelectedItem is not MemorySuggestion item) return;
        int index = Inbox.SelectedIndex;
        try
        {
            if (keep) Memory.Accept(project,item,Kind.SelectedItem as string ?? "",Statement.Text);
            else Memory.Dismiss(project,item);
            pending.RemoveAt(index);
            if (pending.Count > 0) Inbox.SelectedIndex = Math.Min(index,pending.Count-1);
            UpdateStatus();
            Notice.Text = !save() ? "Unsaved changes. Check your disk and back up this workspace." :
                keep ? "Saved as a private entry. Approve it separately for cloud handoffs." : "Suggestion dismissed.";
        }
        catch (Exception ex) { Notice.Text = ex.Message; }
    }
}
