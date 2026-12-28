using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Bifrost;

internal sealed class Dialog : Window
{
    readonly DockPanel panel = new() { Margin = new Thickness(20) };
    readonly WrapPanel actions = new() { HorizontalAlignment = HorizontalAlignment.Right };

    Dialog(Window owner, string title, double width, double height)
    {
        Owner = owner;
        Title = "Bifröst  ·  " + title;
        Width = Math.Min(SystemParameters.WorkArea.Width, width);
        Height = Math.Min(SystemParameters.WorkArea.Height, height);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Content = panel;
        Place(actions, Dock.Bottom);
        actions.Children.Add(new Button { Content = "Cancel", IsCancel = true });
    }

    void Place(UIElement control, Dock side = Dock.Top)
    {
        DockPanel.SetDock(control, side);
        panel.Children.Add(control);
    }

    Button ActionButton(string title, Action action)
    {
        var button = new Button { Content = title, Background = new SolidColorBrush(Color.FromRgb(24,92,187)), Foreground = Brushes.White };
        button.Click += (_, _) =>
        {
            try { action(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Title); }
        };
        actions.Children.Add(button);
        return button;
    }

    public static string? NamePrompt(Window owner, string title, string initial = "")
    {
        var d = new Dialog(owner, title, 460, 195);
        var box = new TextBox { Text = initial, MaxLength = 80 };
        d.Place(new TextBlock { Text = title });
        d.Place(box);
        d.ActionButton("Save", () => d.DialogResult = true).IsDefault = true;
        d.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return d.ShowDialog() == true ? box.Text.Trim() : null;
    }

    public static List<T>? Pick<T>(Window owner, string title, IEnumerable<T> source,
        Func<T,string> label, Func<T,string> body, Func<T,bool>? check = null, string confirm = "Open") where T:class
    {
        var d = new Dialog(owner, title, 820, 610);
        var all = source.ToList();
        var chosen = all.Where(x => check?.Invoke(x) == true).ToHashSet();
        var filter = new TextBox();
        var list = new ListBox();
        var preview = new TextBox { Height = 155, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        d.Place(new TextBlock { Text = title + "   ·   Search titles and text" });
        d.Place(filter);
        d.Place(preview, Dock.Bottom);
        d.Place(list);
        var accept = d.ActionButton(confirm, () =>
        {
            if (check == null)
            {
                if (list.SelectedItem is not ListBoxItem row) return;
                chosen.Add((T)row.Tag);
            }
            d.DialogResult = true;
        });
        list.SelectionChanged += (_, _) => preview.Text = list.SelectedItem is ListBoxItem row ? body((T)row.Tag) : "";
        void Refresh()
        {
            list.Items.Clear();
            foreach (var x in all.Where(x => label(x).Contains(filter.Text,StringComparison.OrdinalIgnoreCase) ||
                         body(x).Contains(filter.Text,StringComparison.OrdinalIgnoreCase)))
            {
                var caption = new TextBlock { Text = label(x), TextWrapping = TextWrapping.Wrap };
                var row = new ListBoxItem { Tag = x };
                if (check != null)
                {
                    var box = new CheckBox { Content = caption, IsChecked = chosen.Contains(x) };
                    box.Click += (_, _) =>
                    {
                        if (box.IsChecked == true) chosen.Add(x); else chosen.Remove(x);
                        row.IsSelected = true;
                        accept.Content = $"{confirm} ({chosen.Count})";
                    };
                    row.Content = box;
                }
                else row.Content = caption;
                list.Items.Add(row);
            }
            if (list.Items.Count > 0) list.SelectedIndex = 0;
        }
        filter.TextChanged += (_, _) => Refresh();
        d.Loaded += (_, _) => filter.Focus();
        Refresh();
        return d.ShowDialog() == true ? all.Where(chosen.Contains).ToList() : null;
    }

    public static string? Review(Window owner, Workspace state, bool cloud, BrowserBridge? bridge = null)
    {
        var p = state.Current;
        var d = new Dialog(owner, cloud ? "Return to ChatGPT" : "Continue locally", 1030, 720);
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,12),
            Text = cloud ? "ChatGPT  /  Only approved entries from unlocked projects are available. Review the entire preview before sharing."
                         : "Local model  /  Review the context, then open a local chat or copy it to another app." };
        d.Place(info);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8,0,8) };
        d.Place(status, Dock.Bottom);
        var left = new DockPanel { Width = 300, Margin = new Thickness(0,0,15,0) };
        d.Place(left, Dock.Left);
        var budget = new ComboBox { ItemsSource = new[] { 4000, 12000, 32000, 64000, 128000, 500000 }, SelectedIndex = 2, Padding = new Thickness(6) };
        var settings = new StackPanel();
        settings.Children.Add(new TextBlock { Text = "Character limit" });
        settings.Children.Add(budget);
        settings.Children.Add(new TextBlock { Text = "Include in handoff", Margin = new Thickness(0,16,0,8) });
        DockPanel.SetDock(settings,Dock.Top);
        left.Children.Add(settings);
        var notes = new StackPanel();
        left.Children.Add(new ScrollViewer { Content = notes, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var preview = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(14) };
        d.Place(preview);
        var selected = new HashSet<Guid>();
        var export = d.ActionButton("Save Markdown", () =>
        {
            var save = new SaveFileDialog { Filter = "Markdown|*.md", FileName = cloud ? "ChatGPT-handoff.md" : "Local-handoff.md" };
            if (save.ShowDialog(d) == true) File.WriteAllText(save.FileName,preview.Text);
        });
        var copy = d.ActionButton("Copy handoff", () =>
        {
            Clipboard.SetText(preview.Text);
            status.Text = "Copied. Paste into your chosen chat. No messages were sent.";
        });
        var chat = cloud ? null : d.ActionButton("Open local chat", () => d.DialogResult = true);
        var stage = bridge == null ? null : d.ActionButton("Stage for browser", () =>
        {
            bridge.Stage(state,selected,DateTimeOffset.UtcNow);
            status.Text = "Ready for one pickup within 10 minutes. Open Bifröst in your browser and choose Get draft.";
        });
        if (bridge != null) d.ActionButton("Clear draft", () => { bridge.Clear(); status.Text = "Staged draft cleared."; });
        void Update()
        {
            try
            {
                preview.Text = state.Handoff(p, cloud, selected, (int)budget.SelectedItem);
                status.Text = preview.Text.Length == 0 ? "Select entries with text. For ChatGPT, approve entries in the editor first."
                    : $"{preview.Text.Length:N0} characters   ·   Check the preview for sensitive text before copying.";
            }
            catch (InvalidOperationException ex) { preview.Text = ""; status.Text = ex.Message; }
            copy.IsEnabled = export.IsEnabled = preview.Text.Length > 0;
            if (stage != null) stage.IsEnabled = copy.IsEnabled;
            if (chat != null) chat.IsEnabled = copy.IsEnabled;
        }
        var memories = new Dictionary<Guid,CheckBox>();
        foreach (var hit in state.Context(p))
        {
            if (cloud && (hit.Owner.LocalOnly || !hit.Item.Shareable)) continue;
            var id = hit.Item.Id;
            if (hit.Owner == p && id == p.Selected) selected.Add(id);
            var box = new CheckBox { Content = new TextBlock { Text = hit.Label, TextWrapping = TextWrapping.Wrap, MaxWidth = 244 },
                IsChecked = selected.Contains(id), Margin = new Thickness(0,6,0,6) };
            box.Click += (_, _) => { if (box.IsChecked == true) selected.Add(id); else selected.Remove(id); Update(); };
            notes.Children.Add(box);
            if (hit.Owner == p && hit.Item.Origin != null) memories.Add(id,box);
        }
        if (memories.Count > 0)
        {
            var toggle = new Button { Content = $"Toggle saved memories ({memories.Count})" };
            toggle.Click += (_,_) =>
            {
                bool include = memories.Keys.Any(id => !selected.Contains(id));
                foreach (var (id,box) in memories)
                {
                    box.IsChecked = include;
                    if (include) selected.Add(id); else selected.Remove(id);
                }
                Update();
            };
            settings.Children.Add(toggle);
        }
        budget.SelectionChanged += (_, _) => Update();
        Update();
        return d.ShowDialog() == true ? preview.Text : null;
    }
}
