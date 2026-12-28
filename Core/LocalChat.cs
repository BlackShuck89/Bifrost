using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bifrost;

public enum Engine { Ollama, LlamaCpp }

public sealed class ChatSettings
{
    public Engine Backend { get; set; }
    public int OllamaPort { get; set; } = 11434;
    public int LlamaPort { get; set; } = 8080;
    public string OllamaModel { get; set; } = "";
    public string LlamaModel { get; set; } = "";

    public void Remember(Engine backend, int port, string model)
    {
        Backend = backend;
        if (backend == Engine.Ollama) (OllamaPort, OllamaModel) = (port, model);
        else (LlamaPort, LlamaModel) = (port, model);
    }
}

public record ChatMessage([property: JsonPropertyName("role")] string Role,
                          [property: JsonPropertyName("content")] string Content);

public sealed class Conversation(string context)
{
    readonly List<ChatMessage> turns = [];
    Entry? transcript;
    public int Count => turns.Count / 2;
    public int Characters => context.Length + turns.Sum(x => x.Content.Length);

    public List<ChatMessage> Request(string prompt)
    {
        if (string.IsNullOrWhiteSpace(prompt)) throw new ArgumentException("Type a message first.");
        List<ChatMessage> messages = [];
        if (context.Length > 0) messages.Add(new("system", context));
        messages.AddRange(turns);
        messages.Add(new("user", prompt));
        return messages;
    }

    public Entry Commit(Project project, string prompt, string answer, string model)
    {
        if (string.IsNullOrWhiteSpace(answer)) throw new InvalidDataException("No text returned.");
        if (transcript == null)
        {
            transcript = new Entry { Title = $"Local chat · {DateTime.Now:g} · {model}" };
            project.Entries.Add(transcript);
        }
        else if (!project.Entries.Contains(transcript)) throw new InvalidOperationException("The project changed.");
        turns.Add(new("user",prompt));
        turns.Add(new("assistant",answer));
        transcript.Shareable = false;
        transcript.Body += $"### You\r\n\r\n{prompt}\r\n\r\n### {model}\r\n\r\n{answer}\r\n\r\n";
        project.Selected = transcript.Id;
        return transcript;
    }
}

public sealed class LocalChat
{
    static readonly HttpClient Local = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(5)
    }) { Timeout = Timeout.InfiniteTimeSpan };

    readonly HttpClient http;
    readonly bool ollama;
    readonly string root;

    public LocalChat(Engine backend, int port, HttpClient? transport = null)
    {
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        http = transport ?? Local;
        ollama = backend == Engine.Ollama;
        root = $"http://127.0.0.1:{port}/";
    }

    static string Field(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name,out var prop)
            && prop.ValueKind == JsonValueKind.String ? prop.GetString()! : "";

    static bool Remote(JsonElement value) =>
        Field(value,"remote_host") != "" || Field(value,"remote_model") != "";

    static bool CloudTag(string model) =>
        model.EndsWith(":cloud",StringComparison.OrdinalIgnoreCase) ||
        model.EndsWith("-cloud",StringComparison.OrdinalIgnoreCase) ||
        model.EndsWith(":cloud:latest",StringComparison.OrdinalIgnoreCase);

    static void CheckError(JsonElement obj)
    {
        if (obj.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Unexpected server response.");
        if (!obj.TryGetProperty("error",out var error) || error.ValueKind == JsonValueKind.Null) return;
        throw new InvalidDataException(error.ValueKind == JsonValueKind.String ? error.GetString() : Field(error,"message"));
    }

    async Task<JsonElement> Read(HttpRequestMessage request, CancellationToken ct)
    {
        using (request)
        using (var response = await http.SendAsync(request,ct).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            var value = await response.Content.ReadFromJsonAsync<JsonElement>(ct).ConfigureAwait(false);
            CheckError(value);
            return value;
        }
    }

    public async Task<List<string>> Models(CancellationToken ct)
    {
        var obj = await Read(new(HttpMethod.Get,root + (ollama ? "api/tags" : "v1/models")),ct).ConfigureAwait(false);
        if (!obj.TryGetProperty(ollama ? "models" : "data", out var list) || list.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Unexpected model list. Check the selected server and port.");
        return list.EnumerateArray().Where(x => !Remote(x)).Select(x => Field(x,ollama ? "name" : "id"))
            .Where(name => !string.IsNullOrWhiteSpace(name) && !CloudTag(name)).Distinct().Order().ToList();
    }

    async Task ValidateModel(string model,CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(model) || CloudTag(model)) throw new InvalidOperationException("Choose a local model.");
        if (ollama)
        {
            var info = await Read(new(HttpMethod.Post,root+"api/show") { Content = JsonContent.Create(new { model }) },ct)
                .ConfigureAwait(false);
            if (Remote(info)) throw new InvalidOperationException("Ollama reports a remote model. Choose a local one.");
            if (info.TryGetProperty("capabilities",out var caps) && caps.ValueKind == JsonValueKind.Array &&
                caps.GetArrayLength() > 0 && !caps.EnumerateArray().Any(x => x.GetString() == "completion"))
                throw new InvalidOperationException("This model cannot chat. Choose a text generation model.");
        }

    }

    public async Task<string> Structured(string model,List<ChatMessage> messages,JsonElement schema,CancellationToken ct)
    {
        await ValidateModel(model,ct).ConfigureAwait(false);
        object body = ollama
            ? new { model,messages,stream=false,format=schema,options=new { temperature=0, num_predict=2400 } }
            : new { model,messages,stream=false,temperature=0,max_tokens=2400,
                response_format=new { type="json_object",schema } };
        var json = await Read(new(HttpMethod.Post,root+(ollama ? "api/chat" : "v1/chat/completions"))
            { Content = JsonContent.Create(body) },ct).ConfigureAwait(false);
        var result = json;
        if (!ollama)
        {
            if (!json.TryGetProperty("choices",out var choices) || choices.ValueKind != JsonValueKind.Array ||
                choices.GetArrayLength() == 0) throw new InvalidDataException("Missing response from llama.cpp.");
            result = choices[0];
        }
        if (Field(result,ollama ? "done_reason" : "finish_reason") == "length")
            throw new InvalidDataException("Model output was cut short. Try a shorter excerpt.");
        if (!result.TryGetProperty("message",out var message) || Field(message,"content") is not { Length: > 0 } text)
            throw new InvalidDataException("Model returned no JSON. Check its chat template and available context.");
        return text;
    }

    public async IAsyncEnumerable<string> Stream(string model, List<ChatMessage> messages,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await ValidateModel(model,ct).ConfigureAwait(false);
        using var request = new HttpRequestMessage(HttpMethod.Post,root+(ollama ? "api/chat" : "v1/chat/completions"))
        {
            Content = JsonContent.Create(new { model, messages, stream = true })
        };
        using var response = await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new InvalidDataException($"Server returned {(int)response.StatusCode}. " + error[..Math.Min(400,error.Length)]);
        }
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false));
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is string line)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (!ollama)
            {
                if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                line = line[5..].Trim();
                if (line == "[DONE]") yield break;
            }
            using var doc = JsonDocument.Parse(line);
            var obj = doc.RootElement;
            CheckError(obj);
            if (ollama)
            {
                if (obj.TryGetProperty("message",out var message) && Field(message,"content") is { Length: > 0 } text)
                    yield return text;
                if (obj.TryGetProperty("done",out var done) && done.ValueKind == JsonValueKind.True) yield break;
            }
            else if (obj.TryGetProperty("choices",out var choices) && choices.GetArrayLength() > 0)
            {
                var choice = choices[0];
                if (choice.TryGetProperty("delta",out var delta) && Field(delta,"content") is { Length: > 0 } text)
                    yield return text;
                if (Field(choice,"finish_reason") != "") yield break;
            }
        }
        throw new EndOfStreamException("The connection closed before the reply finished.");
    }
}
