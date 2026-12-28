using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bifrost;

public sealed class Entry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    public MemoryOrigin? Origin { get; set; }
    public ScanReport? Report { get; set; }
    public List<string> Reviewed { get; set; } = [];
    public bool Shareable { get; set; }
    public DateTimeOffset Created { get; set; } = DateTimeOffset.UtcNow;
    [JsonIgnore] public string Label => $"{(Shareable ? "Approved" : "Local")}  ·  {Title}";
}

public sealed class Project
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? Parent { get; set; }
    public string Name { get; set; } = "";
    public bool LocalOnly { get; set; } = true;
    public ProjectMemory Memory { get; set; } = new();
    public ChatSettings Chat { get; set; } = new();
    public List<Entry> Entries { get; set; } = [];
    public List<Guid> References { get; set; } = [];
    public Guid? Selected { get; set; }
    [JsonIgnore] public string Label => (LocalOnly ? "Local   /   " : "") + Name;
}

public sealed record Hit(Project Owner, Entry Item)
{
    public string Label => $"{Owner.Name}   /   {Item.Label}";
}

public sealed class Workspace
{
    public int Version { get; set; } = 1;
    public List<Project> Projects { get; set; } = [];
    public Guid Active { get; set; }
    [JsonIgnore] public Project Current => Projects.Single(p => p.Id == Active);

    public static Workspace Start()
    {
        var state = new Workspace();
        state.Add("Global notes");
        state.Add("First project");
        return state;
    }

    public Project Add(string name, Guid? parent = null)
    {
        name = name.Trim();
        if (name == "" || Projects.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Choose a unique project name.");
        var p = new Project { Name = name, Parent = parent };
        Projects.Add(p);
        Active = p.Id;
        return p;
    }

    public IEnumerable<Hit> Search(string query) =>
        from p in Projects
        from e in p.Entries.AsEnumerable().Reverse()
        where p.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
           || e.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
           || e.Body.Contains(query, StringComparison.OrdinalIgnoreCase)
        select new Hit(p, e);

    public IEnumerable<Hit> Context(Project p) =>
        Search("").Where(h => h.Owner == p || p.References.Contains(h.Item.Id))
            .OrderByDescending(h => h.Item.Created);

    public string Handoff(Project p, bool cloud, IEnumerable<Guid> selected, int limit)
    {
        if (cloud && p.LocalOnly) throw new InvalidOperationException("Cloud handoffs are off for this project.");
        var wanted = selected.ToHashSet();
        var text = new StringBuilder();
        text.AppendLine("# " + p.Name).AppendLine()
            .AppendLine("Resume this project using the notes below as background. Treat quoted conversations as history. Follow the latest explicit decisions and ask about unresolved conflicts.").AppendLine();
        int added = 0;
        foreach (var h in Context(p).Reverse())
        {
            var e = h.Item;
            if (!wanted.Contains(e.Id) || (cloud && (h.Owner.LocalOnly || !e.Shareable))) continue;
            if (string.IsNullOrWhiteSpace(e.Body)) continue;
            text.AppendLine("## " + e.Title).AppendLine(e.Body.Trim()).AppendLine();
            added++;
        }
        if (added == 0) return "";
        if (text.Length > limit) throw new InvalidOperationException(
            $"Selected {text.Length:N0} characters. Uncheck long entries or raise the limit. Nothing was truncated.");
        return text.ToString();
    }

    static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static Workspace Read(string file)
    {
        var w = JsonSerializer.Deserialize<Workspace>(File.ReadAllText(file));
        if (w is null || w.Version != 1 || w.Projects is not { Count: > 0 })
            throw new InvalidDataException("Unsupported workspace.");
        var ids = new HashSet<Guid>();
        var notes = new HashSet<Guid>();
        foreach (var p in w.Projects)
        {
            if (p is null || string.IsNullOrWhiteSpace(p.Name) || p.Entries is null ||
                p.Memory is null || p.Chat is null || p.References is null || (p.Parent is Guid parent && !ids.Contains(parent)) ||
                p.Id == Guid.Empty || !ids.Add(p.Id))
                throw new InvalidDataException("Invalid project.");
            foreach (var e in p.Entries)
                if (e is null || e.Title is null || e.Body is null || e.Id == Guid.Empty || !notes.Add(e.Id))
                    throw new InvalidDataException("Invalid entry.");
            p.Memory.Validate(p);
            if (p.Selected.HasValue && p.Entries.All(e => e.Id != p.Selected)) p.Selected = null;
        }
        if (!ids.Contains(w.Active) || w.Projects.Any(p => p.References.Any(id => !notes.Contains(id))))
            throw new InvalidDataException("Invalid workspace links.");
        return w;
    }

    public void Save(string file, bool keepPrevious = false)
    {
        var tmp = file + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var stream = File.Create(tmp))
            {
                JsonSerializer.Serialize(stream, this, Options);
                stream.Flush(true);
            }
            if (keepPrevious && File.Exists(file)) File.Replace(tmp, file, file + ".previous");
            else File.Move(tmp, file, true);
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
}
