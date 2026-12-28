using Bifrost;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

internal static class TestServer
{
    internal static async Task<WebApplication> Start()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback,0));
        var app = builder.Build();
        app.MapGet("/api/tags",() => Results.Text("""
            {"models":[{"name":"local:test"},{"name":"example:cloud"},{"name":"test:5b-cloud"},{"name":"alias","remote_host":"https://example.invalid"}]}
            ""","application/json"));
        app.MapGet("/v1/models",() => new { data = new[] { new { id = "sample.gguf" } } });
        app.MapPost("/api/show",async (HttpContext ctx) =>
        {
            var data = await ctx.Request.ReadFromJsonAsync<JsonElement>();
            return data.GetProperty("model").GetString() switch
            {
                "alias" => Results.Json(new { remote_host = "https://example.invalid" }),
                "embed" => Results.Json(new { capabilities = new[] { "embedding" } }),
                _ => Results.Json(new { capabilities = new[] { "completion" } })
            };
        });
        app.MapPost("/api/chat",ctx => Answer(ctx,true));
        app.MapPost("/v1/chat/completions",ctx => Answer(ctx,false));
        await app.StartAsync();
        return app;
    }

    static async Task Answer(HttpContext ctx,bool ollama)
    {
        var data = await ctx.Request.ReadFromJsonAsync<JsonElement>();
        string? model = data.GetProperty("model").GetString();
        if (model != (ollama ? "local:test" : "sample.gguf"))
        {
            ctx.Response.StatusCode = 400;
            return;
        }
        var messages = data.GetProperty("messages");
        var prompt = messages[messages.GetArrayLength()-1].GetProperty("content").GetString();
        if (!data.GetProperty("stream").GetBoolean())
        {
            var schema = ollama ? data.GetProperty("format") : data.GetProperty("response_format").GetProperty("schema");
            if (schema.GetRawText() != MemoryExtractor.Schema.GetRawText() || messages.GetArrayLength() != 2 ||
                messages[0].GetProperty("role").GetString() != "system" || prompt == null ||
                !prompt.StartsWith("[1] ") || prompt.Contains("Assistant proposal"))
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            if (prompt == "[1] wait") await Task.Delay(300,ctx.RequestAborted);
            var message = new { content = prompt.Contains("bad-output") ? "{}" :
                JsonSerializer.Serialize(new { items = new[] {
                    new { source=1,kind="Fact",text="Northhaven is the capital." },
                    new { source=1,kind="Fact",text="NORTHHAVEN is the capital" },
                    new { source=2,kind="Task",text="Map the harbor." },
                    new { source=9999,kind="Task",text="Invented source" }
                } }) };
            if (ollama) await ctx.Response.WriteAsJsonAsync(new { message,done=true });
            else await ctx.Response.WriteAsJsonAsync(new { choices = new[] { new { message,finish_reason="stop" } } });
            return;
        }
        ctx.Response.ContentType = ollama ? "application/x-ndjson" : "text/event-stream";
        if (prompt == "fail")
        {
            await ctx.Response.WriteAsync("{\"error\":\"test error\"}\n");
            return;
        }
        if (prompt == "interrupt") return;
        if (prompt == "cancel")
        {
            await Task.Delay(TimeSpan.FromSeconds(5),ctx.RequestAborted);
            return;
        }
        if (prompt == "first" && (messages.GetArrayLength() != 2 ||
            messages[0].GetProperty("role").GetString() != "system" ||
            messages[0].GetProperty("content").GetString() != "source"))
        {
            ctx.Response.StatusCode = 400;
            return;
        }
        if (prompt == "next" && (messages.GetArrayLength() != 4 ||
            messages[2].GetProperty("role").GetString() != "assistant" ||
            messages[2].GetProperty("content").GetString() != "Bifröst"))
        {
            ctx.Response.StatusCode = 400;
            return;
        }
        var content = ollama ? """
            {"message":{"thinking":"skip"},"done":false}
            {"message":{"content":"Bif"},"done":false}
            {"message":{"content":"röst"},"done":false}
            {"done":true}
            """ : """
            : ping

            data: {"choices":[{"delta":{"role":"assistant"}}]}

            data: {"choices":[{"delta":{"content":"Bif"}}]}

            data: {"choices":[{"delta":{"content":"röst"}}]}

            data: [DONE]
            """;
        foreach (var line in content.Split('\n'))
        {
            await ctx.Response.WriteAsync(line+"\n");
            await ctx.Response.Body.FlushAsync();
        }
    }
}
