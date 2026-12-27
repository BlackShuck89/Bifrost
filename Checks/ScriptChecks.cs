using Bifrost;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

internal static class ScriptChecks
{
    public static async Task Run(string root, Action<bool,string> check)
    {
        var file = Path.Combine(root, "userscript-browsers.json");
        var store = new Pairings(file);
        var now = DateTimeOffset.UtcNow;
        var old = store.Begin(now);
        check(store.Exchange(old,"Firefox",now.AddMinutes(3)) == null, "Pairing code expires in three minutes");
        var code = store.Begin(now);
        for (var i = 0; i < 5; i++) store.Exchange("invalid","Firefox",now);
        check(store.Exchange(code,"Firefox",now) == null, "Five failed attempts retire a code");
        var replacement = store.Begin(now);
        store.Cancel();
        check(store.Exchange(replacement,"Firefox",now) == null,"Closing setup cancels the code");

        int dispatched = 0;
        await using var server = new ScriptServer(store,(id,data,ct) =>
        {
            Interlocked.Increment(ref dispatched);
            return Task.FromResult(JsonSerializer.SerializeToUtf8Bytes(new { id }));
        },0);
        await server.StartAsync();
        check(server.Address.Host == "127.0.0.1", "Script listener binds only to IPv4 loopback");
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
        {
            BaseAddress = server.Address, Timeout = TimeSpan.FromSeconds(8)
        };
        async Task<HttpResponseMessage> Post(object content, string? token = null, string? host = null, bool header = true)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post,"/v1/bifrost") { Content = JsonContent.Create(content) };
            if (header) req.Headers.Add("X-Bifrost-Client","userscript-v1");
            if (token != null) req.Headers.Authorization = new("Bearer",token);
            if (host != null) req.Headers.Host = host;
            return await client.SendAsync(req);
        }
        var projects = new { action = "projects" };
        check((await Post(projects)).StatusCode == HttpStatusCode.Unauthorized,"Project names require a pairing");
        check((await Post(projects,header:false)).StatusCode == HttpStatusCode.Forbidden,"Client marker required");
        check((await Post(projects,host:"other.invalid")).StatusCode == HttpStatusCode.Forbidden,"Foreign Host rejected");
        using var options = new HttpRequestMessage(HttpMethod.Options,"/v1/bifrost");
        options.Headers.Add("Origin","https://chatgpt.com");
        using var preflight = await client.SendAsync(options);
        check(preflight.StatusCode == HttpStatusCode.Forbidden && !preflight.Headers.Contains("Access-Control-Allow-Origin"),"No CORS preflight permission");
        var pair = new { action = "pair", code = store.Begin(DateTimeOffset.UtcNow), browser = "Firefox" };
        using var success = await Post(pair);
        success.EnsureSuccessStatusCode();
        var token = (await success.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        check(!File.ReadAllText(file).Contains(token) && !File.ReadAllText(file).Contains(pair.code), "Pair file contains no plaintext credentials");
        check((await Post(pair)).StatusCode == HttpStatusCode.Unauthorized,"Cannot replay a pairing code");
        var browser = store.Clients.Single();
        check(new Pairings(file).Identify(token) == browser.Id,"Pairing survives desktop restart");
        check((await Post(projects, new string('X',64))).StatusCode == HttpStatusCode.Unauthorized,"Wrong token rejected");
        check((await Post(new { action = "unknown" },token)).StatusCode == HttpStatusCode.BadRequest,"Unsupported action refused");
        check((await Post(new { action = "save", text = new string('B',ScriptServer.Limit) },token)).StatusCode == HttpStatusCode.RequestEntityTooLarge,
            "Oversized upload refused");
        check(dispatched == 0,"No rejected request reached workspace handlers");
        using var ok = await Post(projects,token);
        check(ok.IsSuccessStatusCode && ok.Headers.CacheControl?.NoStore == true &&
            (await ok.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid() == browser.Id,
            "Authenticated browser reaches the workspace and receives non-cacheable response");
        var code2 = store.Begin(DateTimeOffset.UtcNow);
        var second = store.Exchange(code2,"Edge",DateTimeOffset.UtcNow)!;
        store.Revoke(browser.Id);
        check((await Post(projects,token)).StatusCode == HttpStatusCode.Unauthorized &&
            (await Post(projects,second)).IsSuccessStatusCode,"Revoking one browser preserves another");
        check((await Post(new { action = "forget" },second)).IsSuccessStatusCode &&
            (await Post(projects,second)).StatusCode == HttpStatusCode.Unauthorized,"Browser can remove its own credential");
        store.Begin(DateTimeOffset.UtcNow);
        store.Reset();
        check(!File.Exists(file) && !store.Pending(DateTimeOffset.UtcNow),"Disable resets stored pairings and pending ticket");
    }
}
