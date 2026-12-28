using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Bifrost;

public partial class MainWindow : Window
{
    Workspace state;
    Project P => state.Current;
    Entry? entry;
    bool loading;
    bool dirty;
    readonly MemoryQueue scans = new();
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(600) };

    public MainWindow(Workspace workspace)
    {
        state = workspace;
        InitializeComponent();
        script = new ScriptConnection(bridge,BrowserRequest,Dispatcher,App.Home);
        Loaded += (_, _) => { StartBrowser(); ResumeScript(); };
        scans.Finished += _ => Save();
        scans.Changed += p => { if (P == p) UpdateInbox(); };
        Closed += (_, _) => { scans.Dispose(); StopBrowser(); _ = script.Stop(false); };
        timer.Tick += (_, _) => { timer.Stop(); Save(); };
        Closing += (_, e) => { if (dirty && !Save()) e.Cancel = true; };
        Refresh();
    }

    bool Save()
    {
        try
        {
            state.Save(App.FileName, true);
            dirty = false;
            Status.Text = "Saved on this PC";
            return true;
        }
        catch (Exception ex)
        {
            dirty = true;
            Status.Text = "Unsaved changes. " + ex.Message;
            return false;
        }
    }

    void Run(Action action)
    {
        try { action(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Bifröst"); }
    }

    void Refresh()
    {
        loading = true;
        Projects.ItemsSource = state.Projects.Select(x => x.Parent is Guid id ?
            state.Projects.First(t => t.Id == id).Name + "  /  " + x.Name : x.Name).ToList();
        Projects.SelectedIndex = state.Projects.IndexOf(P);
        Projects.ScrollIntoView(Projects.SelectedItem);
        ProjectTitle.Text = P.Name;
        Locked.IsChecked = P.LocalOnly;
        CloudButton.IsEnabled = !P.LocalOnly;
        Count.Text = $"{P.Entries.Count} entries   ·   {P.References.Count} linked";
        entry = P.Entries.Find(e => e.Id == P.Selected) ?? P.Entries.LastOrDefault();
        P.Selected = entry?.Id;
        Entries.ItemsSource = P.Entries.AsEnumerable().Reverse().ToList();
        Entries.SelectedItem = entry;
        if (entry != null) Entries.ScrollIntoView(entry);
        Editor.Visibility = entry == null ? Visibility.Collapsed : Visibility.Visible;
        Empty.Visibility = entry == null ? Visibility.Visible : Visibility.Collapsed;
        Heading.IsUndoEnabled = Body.IsUndoEnabled = false;
        Heading.Text = entry?.Title ?? "";
        Body.Text = entry?.Body ?? "";
        Heading.IsUndoEnabled = Body.IsUndoEnabled = true;
        Body.ScrollToHome();
        Approved.IsChecked = entry?.Shareable == true;
        Approved.IsEnabled = !P.LocalOnly;
        SourceButton.Visibility = entry?.Origin is { SourceId: var source } && source != Guid.Empty
            ? Visibility.Visible : Visibility.Collapsed;
        UpdateInbox();
        loading = false;
        if (dirty) Save(); else Status.Text = "Local workspace  ·  Changes save automatically";
    }

    void UpdateInbox()
    {
        var count = P.Memory.Inbox.Count;
        InboxButton.Content = count > 0 ? $"Memory inbox   ·   {count}" : "Memory inbox";
        var errors = P.Entries.Count(x => x.Report is { Complete:false });
        ExtractionState.Text = scans.Count(P) > 0 ? scans.Status(P)
            : (P.Memory.Automatic ? "Auto-scan on" : "Manual scans") +
              (errors == 0 ? "" : $"   ·   {errors} failed");
    }

    void OpenInbox(object s,RoutedEventArgs e) => Run(() =>
    {
        if (dirty && !Save()) return;
        var dialog = new MemoryWindow(this,P,scans,Save);
        dialog.ShowDialog();
        if (dialog.OpenSource is Guid id) P.Selected = id;
        Changed();
    });

    void ViewSource(object s,RoutedEventArgs e)
    {
        if (entry?.Origin is not { } origin) return;
        var source = P.Entries.Find(item => item.Id == origin.SourceId);
        if (source == null) return;
        if (MessageBox.Show(this,$"From {source.Title}\nModel  ·  {origin.Model}\n\n{origin.Quote}\n\nOpen the source entry?",
            "Memory source", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        P.Selected = source.Id;
        Changed();
        int pos = Body.Text.IndexOf(origin.Quote,StringComparison.Ordinal);
        if (pos >= 0)
        {
            Body.Focus();
            Body.Select(pos,origin.Quote.Length);
            int line = Body.GetLineIndexFromCharacterIndex(pos);
            if (line >= 0) Body.ScrollToLine(line);
        }
    }

    void Changed() { dirty = true; Refresh(); }

    void SwitchProject(object sender, SelectionChangedEventArgs args)
    {
        if (loading || Projects.SelectedIndex < 0) return;
        state.Active = state.Projects[Projects.SelectedIndex].Id;
        Changed();
    }

    void SwitchEntry(object sender, SelectionChangedEventArgs args)
    {
        if (loading || Entries.SelectedItem is not Entry e) return;
        P.Selected = e.Id;
        Changed();
    }

    void Edit(object sender, TextChangedEventArgs args)
    {
        if (loading || entry == null) return;
        bool refreshList = entry.Title != Heading.Text || entry.Shareable;
        if (entry.Body != Body.Text)
        {
            scans.Stop(P,entry);
            P.Memory.Invalidate(entry);
            UpdateInbox();
        }
        entry.Title = Heading.Text;
        entry.Body = Body.Text;
        entry.Shareable = false;
        Approved.IsChecked = false;
        loading = true;
        if (refreshList) Entries.Items.Refresh();
        loading = false;
        dirty = true;
        Status.Text = "Editing locally  ·  Edits clear cloud approval";
        timer.Stop();
        timer.Start();
    }

    void SetLock(object sender, RoutedEventArgs args)
    {
        P.LocalOnly = Locked.IsChecked == true;
        if (P.LocalOnly) foreach (var e in P.Entries) e.Shareable = false;
        Changed();
    }

    void Approve(object sender, RoutedEventArgs args)
    {
        if (entry == null) return;
        entry.Shareable = !P.LocalOnly && Approved.IsChecked == true;
        Changed();
    }

    void Create(Guid? parent) => Run(() =>
    {
        if (Dialog.NamePrompt(this, parent == null ? "New project" : "New subproject of " + P.Name) is string name)
        {
            state.Add(name, parent);
            Changed();
        }
    });
    void NewProject(object s, RoutedEventArgs e) => Create(null);
    void Child(object s, RoutedEventArgs e) => Create(P.Id);
    void Rename(object s, RoutedEventArgs e) => Run(() =>
    {
        if (Dialog.NamePrompt(this,"Rename project", P.Name) is not string name) return;
        if (name == "" || state.Projects.Any(p => p != P && p.Name.Equals(name,StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a unique project name.");
        P.Name = name;
        Changed();
    });

    void Add(Entry e)
    {
        P.Entries.Add(e);
        P.Selected = e.Id;
        Changed();
        Heading.Focus();
        Heading.SelectAll();
    }
    void NewEntry(object s, RoutedEventArgs e) => Add(new Entry { Title = "Untitled note" });
    void Excerpt(object s, RoutedEventArgs e)
    {
        if (entry == null) return;
        var body = Body.SelectedText;
        if (body.Length == 0)
        {
            int start = Math.Max(0, entry.Body.Length - 6000);
            if (start > 0 && char.IsLowSurrogate(entry.Body[start])) start++;
            body = (start > 0 ? "[Earlier text omitted]\r\n" : "") + entry.Body[start..];
        }
        Add(new Entry { Title = "Excerpt · " + entry.Title, Body = body });
    }

    void Checkpoint(object s, RoutedEventArgs e) => Add(new Entry
    {
        Title = $"Checkpoint · {DateTime.Now:g}",
        Body = "Current goal\r\n\r\nDecisions\r\n\r\nRecent progress\r\n\r\nOpen questions\r\n\r\nNext step\r\n"
    });

    async void ImportChat(object s, RoutedEventArgs e)
    {
        var open = new OpenFileDialog { Filter = "ChatGPT export or transcript|*.zip;*.json;*.md;*.txt" };
        if (open.ShowDialog(this) != true) return;
        IsEnabled = false;
        Status.Text = "Reading conversations…";
        try
        {
            var path = open.FileName;
            var entries = await Task.Run(() => Import.Load(path));
            IsEnabled = true;
            var chosen = entries.Count == 1 ? entries : Dialog.Pick(this,"Select conversations", entries,
                item => item.Title, item => item.Body, item => false,"Import");
            if (chosen is not { Count: > 0 }) { Status.Text = "Import canceled"; return; }
            P.Entries.AddRange(chosen);
            P.Selected = chosen.Last().Id;
            Changed();
            if (!dirty) scans.Enqueue(P,chosen,true);
        }
        catch (Exception ex) { Status.Text = "Import failed. " + ex.Message; }
        finally { IsEnabled = true; }
    }

    void Search(object s, RoutedEventArgs e)
    {
        var hit = Dialog.Pick(this,"Search all local projects",state.Search(""), h => h.Label,h => h.Item.Body)?.FirstOrDefault();
        if (hit == null) return;
        state.Active = hit.Owner.Id;
        P.Selected = hit.Item.Id;
        Changed();
    }

    void Links(object s, RoutedEventArgs e)
    {
        var hits = Dialog.Pick(this,"Link notes from other projects", state.Search("").Where(h => h.Owner != P),
            h => h.Label,h => h.Item.Body,h => P.References.Contains(h.Item.Id),"Apply");
        if (hits == null) return;
        P.References = hits.Select(h => h.Item.Id).ToList();
        Changed();
    }

    void Local(object s, RoutedEventArgs e)
    {
        if (Dialog.Review(this,state,false) is string context) Chat(context);
    }
    void Blank(object s, RoutedEventArgs e) => Chat("");
    void Chat(string context) => Run(() =>
    {
        if (dirty && !Save()) return;
        var chat = new ChatWindow(this,P,context,Save);
        chat.ShowDialog();
        Refresh();
        if (!dirty && chat.SavedTranscript is Entry transcript) scans.Enqueue(P,[transcript],true);
    });
    void Cloud(object s, RoutedEventArgs e) => Dialog.Review(this,state,true,listener == null && !script.Running ? null : bridge);

    void Export(object s, RoutedEventArgs e) => Run(() =>
    {
        var save = new SaveFileDialog { Filter = "Markdown|*.md", FileName = "Entry.md" };
        if (entry != null && save.ShowDialog(this) == true)
            File.WriteAllText(save.FileName, "# " + entry.Title + Environment.NewLine + Environment.NewLine + entry.Body);
    });

    void Delete(object s, RoutedEventArgs e)
    {
        if (entry == null || MessageBox.Show(this,"Delete this entry and all references to it?","Bifröst",
            MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        foreach (var p in state.Projects) p.References.RemoveAll(id => id == entry.Id);
        scans.Stop(P,entry);
        P.Memory.ForgetSource(P,entry);
        P.Entries.Remove(entry);
        Changed();
    }

    void Backup(object s, RoutedEventArgs e) => Run(() =>
    {
        var save = new SaveFileDialog { Filter = "All projects, including private notes|*.json", FileName = $"Backup-{DateTime.Now:yyyyMMdd-HHmm}.bifrost.json" };
        if (save.ShowDialog(this) == true)
        {
            state.Save(save.FileName);
            Status.Text = "All projects backed up. Keep this unencrypted file private.";
        }
    });

    void Restore(object s, RoutedEventArgs e) => Run(() =>
    {
        var open = new OpenFileDialog { Filter = "Workspace backup|*.json;*.previous" };
        if (open.ShowDialog(this) != true) return;
        var restored = Workspace.Read(open.FileName);
        if (MessageBox.Show(this,$"Replace this workspace with {restored.Projects.Count} projects? Automatic scans will be off. A recovery copy will be kept in {App.Home}.",
            "Restore backup",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No) != MessageBoxResult.Yes) return;
        state.Save(Path.Combine(App.Home,$"before-restore-{Guid.NewGuid()}.json"));
        foreach (var p in restored.Projects) p.Memory.Automatic = false;
        restored.Save(App.FileName,true);
        scans.Stop();
        bridge.Clear();
        state = restored;
        Refresh();
    });
}
