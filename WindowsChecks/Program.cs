using System.Windows;
using System.Windows.Controls;
using Bifrost;

internal class Program
{
    [STAThread]
    public static int Main()
    {
        var app = new Application();
        var owner = new Window();
        owner.Loaded += async (_,_) =>
        {
            try
            {
                await CheckHost();
                await PairWindow.Run(owner);
                await CheckChat(owner);
                Console.WriteLine("PASS  Windows chat across Ollama and llama.cpp fixtures");
                app.Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                app.Shutdown(1);
            }
        };
        return app.Run(owner);
    }

    static async Task CheckHost()
    {
        var path = Environment.GetEnvironmentVariable("BIFROST_TEST_HOST");
        if (string.IsNullOrEmpty(path)) return;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var listener = BrowserBridge.Listen((message,_) => Task.FromResult(message),stop.Token);
        try
        {
            for (int i=0;i<2;i++)
            {
                var info = new System.Diagnostics.ProcessStartInfo(path) {
                    UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true
                };
                using var process = System.Diagnostics.Process.Start(info)!;
                var payload = System.Text.Encoding.UTF8.GetBytes("{\"name\":\"Bifröst\"}");
                await NativeProtocol.Write(process.StandardInput.BaseStream,payload,stop.Token);
                var result = await NativeProtocol.Read(process.StandardOutput.BaseStream,stop.Token);
                if (!result.SequenceEqual(payload)) throw new Exception(System.Text.Encoding.UTF8.GetString(result));
                await process.WaitForExitAsync(stop.Token);
                if (process.ExitCode != 0) throw new Exception("Native host returned a failure");
            }
            Console.WriteLine("PASS  Browser native messaging process and Windows pipe");
        }
        finally { stop.Cancel(); await listener; }
    }

    static async Task CheckChat(Window owner)
    {
        await using var server = await TestServer.Start();
        var project = Workspace.Start().Current;
        project.Chat.OllamaPort = project.Chat.LlamaPort = new Uri(server.Urls.Single()).Port;
        int saves = 0;
        var window = new ChatWindow(owner,project,"source",() => { saves++; return true; });
        window.Show();
        var model = (ComboBox)window.FindName("Model");
        var backend = (ComboBox)window.FindName("Backend");
        var prompt = (TextBox)window.FindName("Prompt");
        var send = (Button)window.FindName("Send");
        var status = (TextBlock)window.FindName("Status");
        async Task Wait(Func<bool> ready)
        {
            for (int i = 0; i < 200; i++)
            {
                if (ready()) return;
                await Task.Delay(50);
            }
            throw new TimeoutException(status.Text);
        }

        async Task Turn(string expected, string text, int count)
        {
            await Wait(() => model.SelectedItem as string == expected);
            prompt.Text = text;
            if (!send.IsEnabled) throw new Exception("Send disabled");
            send.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Wait(() => saves == count);
        }
        await Turn("local:test","first",1);
        backend.SelectedIndex = 1;
        await Turn("sample.gguf","next",2);
        var saved = project.Entries.Single();
        if (saved.Shareable || !saved.Body.Contains("next") || !saved.Body.Contains("Bifröst"))
            throw new Exception("Expected private transcript");
        window.Close();
        await server.StopAsync();
    }
}
