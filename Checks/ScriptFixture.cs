using System.Text.Json;
using Bifrost;

// Browser tests use the production HTTP endpoint with an ephemeral workspace.
internal static class ScriptFixture
{
    public static async Task Run()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var store = new Pairings(Path.Combine(dir.FullName,"paired.json"));
            var state = Workspace.Start();
            var project = state.Current;
            project.LocalOnly = false;
            state.Projects[0].Memory.Model = new(Engine.Ollama,11434,"test");
            state.Projects[0].Memory.Automatic = true;
            var note = new Entry { Title = "Checkpoint", Body = "A staged Bifröst draft", Shareable = true };
            project.Entries.Add(note);
            var bridge = new BrowserBridge();
            bridge.Stage(state,[note.Id],DateTimeOffset.UtcNow);
            await using var server = new ScriptServer(store,(client,data,token) =>
            {
                using var doc = JsonDocument.Parse(data);
                var req = doc.RootElement;
                object result;
                switch (req.GetProperty("action").GetString())
                {
                    case "projects":
                        result = new { active = state.Active, projects = state.Projects.Select(p => new { id = p.Id, name = p.Name, automatic = p.Memory.Automatic }) };
                        break;
                    case "draft":
                        result = new { text = bridge.Take(state,DateTimeOffset.UtcNow) };
                        break;
                    default:
                        var saved = BrowserBridge.Import(state,req.GetProperty("project").GetGuid(),req.GetProperty("title").GetString()!,req.GetProperty("text").GetString()!);
                        result = new { saved = !saved.Item.Shareable, added = saved.Added };
                        break;
                }
                return Task.FromResult(JsonSerializer.SerializeToUtf8Bytes(result));
            },0);
            await server.StartAsync();
            Console.WriteLine(JsonSerializer.Serialize(new { url = server.Address, code = store.Begin(DateTimeOffset.UtcNow) }));
            await Console.In.ReadLineAsync().WaitAsync(TimeSpan.FromMinutes(2));
        }
        finally { dir.Delete(true); }
    }
}
