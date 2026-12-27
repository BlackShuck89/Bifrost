using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Bifrost;

internal static class PairWindow
{
    internal static async Task Run(Window owner)
    {
        var dir = System.IO.Directory.CreateTempSubdirectory();
        var link = new ScriptConnection(new BrowserBridge(), data => data, owner.Dispatcher,dir.FullName,0);
        var dialog = new UserscriptWindow(owner,link);
        async Task Until(Func<bool> ready)
        {
            for (int i=0;i<180;i++)
            {
                if (ready()) return;
                await Task.Delay(50);
            }
            throw new TimeoutException(dialog.Notice.Text);
        }
        try
        {
            dialog.Show();
            dialog.Generate.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => link.Running && dialog.Code.Text.Length > 0 && dialog.IsEnabled);
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = link.Address };
            client.DefaultRequestHeaders.Add("X-Bifrost-Client","userscript-v1");
            using var pair = await client.PostAsJsonAsync("v1/bifrost",new { action = "pair", code = dialog.Code.Text, browser = "Firefox" });
            pair.EnsureSuccessStatusCode();
            var token = (await pair.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString();
            await Until(() => dialog.Code.Text == "" && dialog.Clients.Items.Count == 1);
            client.DefaultRequestHeaders.Authorization = new("Bearer",token);
            using var result = await client.PostAsJsonAsync("v1/bifrost",new { action = "projects" });
            result.EnsureSuccessStatusCode();
            if ((await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("action").GetString() != "projects")
                throw new Exception("Desktop request was not dispatched.");
            dialog.Clients.SelectedIndex = 0;
            dialog.Remove.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => !link.Running && dialog.IsEnabled && dialog.Clients.Items.Count == 0);
            if (link.Remembered) throw new Exception("Credential file survived revocation.");
            Console.WriteLine("PASS  Userscript setup, pairing, WPF dispatch and revocation");
        }
        finally
        {
            dialog.Close();
            await link.Stop(true);
            dir.Delete(true);
        }
    }
}
