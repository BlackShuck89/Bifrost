using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bifrost;

public partial class ChatWindow : Window
{
    public Entry? SavedTranscript { get; private set; }
    readonly Project project;
    readonly Conversation session;
    readonly Func<bool> persist;
    readonly string context;
    readonly ChatSettings prefs;
    CancellationTokenSource? scan, generation;
    bool ready, closing;
    Engine BackendId => Backend.SelectedIndex == 1 ? Engine.LlamaCpp : Engine.Ollama;

    public ChatWindow(Window owner, Project project, string context, Func<bool> persist)
    {
        this.project = project;
        this.persist = persist;
        this.context = context;
        prefs = project.Chat;
        session = new Conversation(context);
        InitializeComponent();
        Owner = owner;
        ProjectName.Text = project.Name;
        Source.Visibility = context.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Source.Header = $"Review project context  ·  {context.Length:N0} characters";
        SourceText.Text = context;
        Backend.SelectedIndex = prefs.Backend == Engine.LlamaCpp ? 1 : 0;
        History.Text = "Type a message below. Completed exchanges save as one private project entry.\r\n\r\n" +
            (context.Length == 0 ? "No project notes selected." : "The selected context accompanies each message. It is excluded from the saved transcript.");
        Loaded += (_, _) => { ready = true; SelectServer(); Prompt.Focus(); };
        Closing += (_, e) =>
        {
            if (generation != null)
            {
                e.Cancel = true;
                generation.Cancel();
                return;
            }
            if (!string.IsNullOrWhiteSpace(Prompt.Text) &&
                MessageBox.Show(this,"Discard your unsent draft and close this chat?","Bifröst",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No) != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            closing = true;
            scan?.Cancel();
        };
    }

    void Notice(string message, bool error = false)
    {
        Status.Foreground = error ? Brushes.Firebrick : Brushes.DarkSlateBlue;
        Status.Text = message;
        Status.ToolTip = message;
    }

    void Update()
    {
        if (!ready) return;
        Send.IsEnabled = generation == null && Model.SelectedItem is string && !string.IsNullOrWhiteSpace(Prompt.Text);
        Count.Text = $"{session.Count} exchanges   ·   {session.Characters + Prompt.Text.Length:N0} characters";
    }

    void PortChanged(object sender, TextChangedEventArgs e)
    {
        if (!ready) return;
        scan?.Cancel();
        Model.ItemsSource = null;
        Destination.Text = $"127.0.0.1:{Port.Text}   ·   Use a trusted local server. A proxy could forward your text.";
        Notice("Refresh models after changing the port.");
        Update();
    }

    void ChangeBackend(object sender, SelectionChangedEventArgs e)
    {
        if (ready) SelectServer();
    }

    void SelectServer()
    {
        Port.Text = (BackendId == Engine.Ollama ? prefs.OllamaPort : prefs.LlamaPort).ToString();
        _ = RefreshModels();
    }

    void ChooseModel(object sender, SelectionChangedEventArgs e) => Update();
    void DraftChanged(object sender, TextChangedEventArgs e) => Update();
    void Discover(object sender, RoutedEventArgs e) => _ = RefreshModels();

    async Task RefreshModels()
    {
        scan?.Cancel();
        var backend = BackendId;
        var previous = Model.SelectedItem as string;
        Model.ItemsSource = null;
        Update();
        if (!int.TryParse(Port.Text,out var port) || port is < 1 or > 65535)
        {
            Notice("Enter a port between 1 and 65535.",true);
            return;
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        scan = timeout;
        string name = backend == Engine.Ollama ? "Ollama" : "llama-server";
        Notice($"Looking for {name} models on port {port}…");
        try
        {
            var models = await new LocalChat(backend,port).Models(timeout.Token);
            if (closing || scan != timeout || timeout.IsCancellationRequested) return;
            Model.ItemsSource = models;
            var preferred = backend == Engine.Ollama ? prefs.OllamaModel : prefs.LlamaModel;
            Model.SelectedItem = previous != null && models.Contains(previous) ? previous :
                models.Contains(preferred) ? preferred : models.FirstOrDefault();
            Notice(models.Count > 0 ? $"Found {models.Count} models. Review the selection before sending." :
                $"No local models found. Load a chat model in {name} and refresh.",models.Count == 0);
        }
        catch (Exception ex)
        {
            if (!closing && scan == timeout && (ex is not OperationCanceledException || timeout.IsCancellationRequested))
                Notice($"Start {name} on port {port} or change the port and refresh. {ex.Message}",true);
        }
        finally { if (scan == timeout) scan = null; }
    }

    void Shortcut(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control) return;
        e.Handled = true;
        if (Send.IsEnabled) _ = Generate();
    }
    void Submit(object sender, RoutedEventArgs e) => _ = Generate();
    void Cancel(object sender, RoutedEventArgs e) => generation?.Cancel();

    async Task Generate()
    {
        if (!Send.IsEnabled || Model.SelectedItem is not string model || !int.TryParse(Port.Text,out var port)) return;
        var prompt = Prompt.Text.Trim();
        var backend = BackendId;
        var client = new LocalChat(backend,port);
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(30));
        generation = stop;
        Controls.IsEnabled = Send.IsEnabled = false;
        Stop.IsEnabled = Prompt.IsReadOnly = true;
        if (session.Count == 0) History.Clear();
        History.AppendText($"You\r\n{prompt}\r\n\r\n{model}\r\n");
        History.ScrollToEnd();
        Notice("Waiting for a reply. Loading a model can take a while.");
        var reply = new StringBuilder();
        int shown = 0;
        void Flush()
        {
            if (reply.Length == shown) return;
            History.AppendText(reply.ToString(shown,reply.Length-shown));
            History.ScrollToEnd();
            shown = reply.Length;
        }
        try
        {
            long tick = 0;
            await foreach (var part in client.Stream(model,session.Request(prompt),stop.Token))
            {
                reply.Append(part);
                if (Environment.TickCount64 - tick >= 60)
                {
                    Flush();
                    Notice($"Receiving reply  ·  {shown:N0} characters");
                    tick = Environment.TickCount64;
                    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                }
            }
            stop.Token.ThrowIfCancellationRequested();
            Flush();
            SavedTranscript = session.Commit(project,prompt,reply.ToString(),model);
            prefs.Remember(backend,port,model);
            Prompt.Clear();
            History.AppendText("\r\n\r\n");
            if (persist()) Notice("Saved privately in " + project.Name + ". Send another message or close to review.");
            else Notice("Save failed. Copy your reply before closing and check disk space.",true);
        }
        catch (Exception ex)
        {
            Flush();
            History.AppendText("\r\n[Incomplete · excluded from saved history]\r\n\r\n");
            Notice(ex is OperationCanceledException ? "Stopped or timed out. Your draft is ready to retry." :
                $"Reply failed. {ex.Message}",true);
        }
        finally
        {
            generation = null;
            Stop.IsEnabled = Prompt.IsReadOnly = false;
            Controls.IsEnabled = true;
            Update();
            Prompt.Focus();
        }
    }
}
