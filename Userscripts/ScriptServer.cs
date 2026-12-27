using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;

namespace Bifrost;

public sealed class ScriptServer : IAsyncDisposable
{
    public const int DefaultPort = 47381;
    public const int Limit = 960000;
    readonly WebApplication app;
    readonly Pairings pairings;
    readonly Func<Guid,byte[],CancellationToken,Task<byte[]>> dispatch;
    public Uri Address => new(app.Urls.Single());

    public ScriptServer(Pairings pairings,Func<Guid,byte[],CancellationToken,Task<byte[]>> dispatch,int port = DefaultPort)
    {
        this.pairings = pairings;
        this.dispatch = dispatch;
        var b = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
        b.Configuration.Sources.Clear();
        b.Logging.ClearProviders();
        b.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Listen(IPAddress.Loopback,port,o => o.Protocols = HttpProtocols.Http1);
            k.Limits.MaxConcurrentConnections = 16;
            k.Limits.MaxRequestBodySize = Limit;
            k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(8);
            k.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(10);
        });
        app = b.Build();
        app.Run(Handle);
    }

    public Task StartAsync() => app.StartAsync();
    public async ValueTask DisposeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try { await app.StopAsync(timeout.Token).ConfigureAwait(false); }
        finally { await app.DisposeAsync().ConfigureAwait(false); }
    }

    async Task Handle(HttpContext context)
    {
        var req = context.Request;
        var res = context.Response;
        res.Headers.CacheControl = "no-store";
        res.Headers["X-Content-Type-Options"] = "nosniff";
        res.ContentType = "application/json; charset=utf-8";
        // No CORS, preflight, GET, cookies or query-string credentials.
        if (context.Connection.RemoteIpAddress?.Equals(IPAddress.Loopback) != true ||
            req.Host.Value != "127.0.0.1:" + context.Connection.LocalPort ||
            req.Method != "POST" || req.Path.Value != "/v1/bifrost" || req.QueryString.HasValue ||
            req.Headers["X-Bifrost-Client"].ToString() != "userscript-v1" ||
            !req.HasJsonContentType() || req.Headers.ContainsKey("Cookie"))
        {
            res.StatusCode = 403;
            return;
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        var ct = timeout.Token;
        try
        {
            var authorization = req.Headers.Authorization.ToString();
            bool pairing = authorization.Length == 0;
            var client = authorization.StartsWith("Bearer ",StringComparison.Ordinal)
                ? pairings.Identify(authorization[7..]) : null;
            if (!pairing && client == null || pairing && !pairings.Pending(DateTimeOffset.UtcNow))
            {
                res.StatusCode = 401;
                return;
            }
            int max = pairing ? 512 : Limit;
            if (req.ContentLength > max) { res.StatusCode = 413; return; }
            using var data = new MemoryStream();
            var chunk = new byte[8192];
            int n;
            while ((n = await req.Body.ReadAsync(chunk,ct)) > 0)
            {
                if (data.Length + n > max) { res.StatusCode = 413; return; }
                data.Write(chunk,0,n);
            }
            var bytes = data.ToArray();
            using var json = JsonDocument.Parse(bytes);
            var message = json.RootElement;
            string action = message.GetProperty("action").GetString() ?? "";
            if (pairing)
            {
                if (action != "pair") { res.StatusCode = 401; return; }
                var token = pairings.Exchange(message.GetProperty("code").GetString() ?? "",
                    message.GetProperty("browser").GetString() ?? "",DateTimeOffset.UtcNow);
                if (token == null) { res.StatusCode = 401; return; }
                await res.WriteAsJsonAsync(new { token },ct);
                return;
            }
            if (action == "forget")
            {
                pairings.Revoke(client!.Value);
                await res.WriteAsJsonAsync(new { removed = true },ct);
                return;
            }
            if (action is not ("projects" or "save" or "continue" or "draft"))
            {
                res.StatusCode = 400;
                return;
            }
            var output = await dispatch(client!.Value,bytes,ct);
            if (output.Length > Limit) { res.StatusCode = 413; return; }
            await res.Body.WriteAsync(output,ct);
        }
        catch (OperationCanceledException) { context.Abort(); }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException ex) when (!res.HasStarted)
        {
            res.StatusCode = ex.StatusCode;
        }
        catch (Exception ex) when (!res.HasStarted && ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            res.StatusCode = 400;
        }
    }
}
