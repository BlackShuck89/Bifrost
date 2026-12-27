using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Bifrost;

public static class Import
{
    public static List<Entry> Load(string path)
    {
        var results = new List<Entry>();
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension == ".zip")
        {
            using var zip = ZipFile.OpenRead(path);
            foreach (var f in zip.Entries.Where(x => Regex.IsMatch(x.Name,
                         @"^conversations(?:[-_]\d+)?\.json$", RegexOptions.IgnoreCase)))
            {
                using var input = f.Open();
                Parse(input, results);
            }
        }
        else if (extension == ".json")
        {
            using var input = File.OpenRead(path);
            Parse(input, results);
        }
        else
        {
            var body = File.ReadAllText(path);
            if (!string.IsNullOrWhiteSpace(body))
                results.Add(new Entry { Title = Path.GetFileNameWithoutExtension(path), Body = body });
        }
        if (results.Count == 0) throw new InvalidDataException("No readable conversations found. Try a text or Markdown transcript.");
        return results;
    }

    static string Str(JsonElement obj, string field) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(field, out var v) &&
        v.ValueKind == JsonValueKind.String ? v.GetString()! : "";

    static void Parse(Stream input, List<Entry> output)
    {
        using var doc = JsonDocument.Parse(input);
        var root = doc.RootElement;
        if (root.ValueKind == JsonValueKind.Array)
            foreach (var item in root.EnumerateArray()) Conversation(item, output);
        else Conversation(root, output);
    }

    static void Conversation(JsonElement item, List<Entry> output)
    {
        if (item.ValueKind != JsonValueKind.Object) return;
        var title = Str(item, "title");
        var messages = new Stack<JsonElement>();
        if (item.TryGetProperty("mapping", out var map) && map.ValueKind == JsonValueKind.Object)
        {
            var id = Str(item, "current_node");
            var visited = new HashSet<string>();
            while (id.Length > 0 && visited.Add(id) && map.TryGetProperty(id, out var node)
                   && node.ValueKind == JsonValueKind.Object)
            {
                if (node.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.Object)
                    messages.Push(msg);
                id = Str(node, "parent");
            }
        }
        else if (item.TryGetProperty("messages", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var msg in list.EnumerateArray().Reverse()) messages.Push(msg);

        var body = new StringBuilder();
        foreach (var m in messages)
        {
            if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("content", out var content)) continue;
            var role = m.TryGetProperty("author", out var author) ? Str(author, "role") : Str(m, "role");
            if (role is not ("user" or "assistant")) continue;
            if (m.TryGetProperty("metadata", out var meta) && meta.ValueKind == JsonValueKind.Object &&
                meta.TryGetProperty("is_visually_hidden_from_conversation", out var flag) && flag.ValueKind == JsonValueKind.True) continue;
            if (Str(m, "channel") == "analysis" || Str(m,"recipient") is not ("" or "all")) continue;
            string? text = null;
            if (content.ValueKind == JsonValueKind.String) text = content.GetString();
            else if (content.ValueKind == JsonValueKind.Object &&
                     Str(content, "content_type") is ("text" or "multimodal_text" or "") &&
                     content.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
                text = string.Join("\n", parts.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()));
            if (!string.IsNullOrWhiteSpace(text))
                body.AppendLine(role == "user" ? "User" : "Assistant").AppendLine(text).AppendLine();
        }
        if (body.Length > 0) output.Add(new Entry { Title = title == "" ? "Conversation" : title, Body = body.ToString().TrimEnd() });
    }
}
