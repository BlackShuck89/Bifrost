using System.IO.Compression;
using Bifrost;

int passed = 0;
void Check(bool valid, string description)
{
    if (!valid) throw new Exception(description);
    Console.WriteLine("PASS  " + description);
    passed++;
}
void Throws<T>(Action test, string description) where T : Exception
{
    try { test(); }
    catch (T) { Check(true,description); return; }
    throw new Exception(description);
}

var root = Directory.CreateTempSubdirectory();
try
{
    var state = Workspace.Start();
    var project = state.Current;
    var global = state.Projects[0];
    var local = new Entry { Title = "Sensitive title", Body = "private discussion" };
    var decision = new Entry { Title = "Decision", Body = "Use Bifröst", Shareable = true };
    var shared = new Entry { Title = "Style", Body = "Prefer concise prose", Shareable = true };
    var unrelated = new Entry { Title = "Elsewhere", Body = "Other project", Shareable = true };
    project.Entries.AddRange([local,decision]);
    project.Selected = local.Id;
    global.Entries.AddRange([shared,unrelated]);
    project.References.Add(shared.Id);
    var all = state.Search("").Select(x => x.Item.Id).ToList();
    string Pack(bool cloud, int max = 4000) => state.Handoff(project,cloud,all,max);
    Throws<InvalidOperationException>(() => Pack(true),"Project starts locked");
    Check(Pack(false).Contains(local.Body) && !Pack(false).Contains(unrelated.Body),"Only own entries and explicit references");
    project.LocalOnly = false;
    Check(!Pack(true).Contains(local.Title) && !Pack(true).Contains(local.Body) && Pack(true).Contains(decision.Body),"Private titles and content excluded");
    Check(!Pack(true).Contains(shared.Body),"Locked source project blocks even an approved link");
    global.LocalOnly = false;
    Check(Pack(true).Contains(shared.Body) && !Pack(true).Contains(unrelated.Body),"Only approved linked entry included");
    Check(state.Handoff(project,true,[local.Id],4000) == "","Empty selection cannot export header");
    Throws<InvalidOperationException>(() => Pack(true,20),"Oversize preview fails without silent truncation");
    var sub = state.Add("Subproject",project.Id);
    Check(!state.Context(sub).Any(),"Children do not inherit private project data");
    Check(state.Search("BIFRÖST").Single().Item == decision,"Case insensitive global search");
    Throws<ArgumentException>(() => state.Add(" subProject "),"Duplicate project name rejected");
    var file = Path.Combine(root.FullName,"workspace.json");
    state.Save(file,true);
    state.Active = project.Id;
    state.Save(file,true);
    var restored = Workspace.Read(file);
    Check(restored.Current.Selected == local.Id && restored.Current.References.Single() == shared.Id &&
        restored.Handoff(restored.Current,true,all,4000) == Pack(true),"Restore selection, links and cloud filters");
    Check(Workspace.Read(file + ".previous").Active == sub.Id,"Recovery snapshot");
    var invalid = Path.Combine(root.FullName,"bad.json");
    File.WriteAllText(invalid,"{}");
    Throws<InvalidDataException>(() => Workspace.Read(invalid),"Invalid workspace rejected");
    var zip = Path.Combine(root.FullName,"export.zip");
    using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
    {
        using var writer = new StreamWriter(archive.CreateEntry("chat/conversations-000.json").Open());
        writer.Write("""
        [{"title":"Branch test","current_node":"c","mapping":{
          "a":{"parent":null,"message":{"author":{"role":"user"},"content":{"parts":["hello"]}}},
          "b":{"parent":"a","message":{"author":{"role":"assistant"},"content":{"parts":["discard"]}}},
          "h":{"parent":"a","message":{"author":{"role":"user"},"metadata":{"is_visually_hidden_from_conversation":true},"content":{"parts":["hidden"]}}},
          "c":{"parent":"h","message":{"author":{"role":"assistant"},"content":{"parts":["world"]}}}
        }}]
        """);
    }
    var chat = Import.Load(zip).Single();
    Check(!chat.Shareable && chat.Body.Contains("hello") && chat.Body.Contains("world") &&
        !chat.Body.Contains("discard") && !chat.Body.Contains("hidden"),"Active ChatGPT branch imported privately");
    File.WriteAllText(invalid,"""{"messages":[{"role":"assistant","content":"local return"}]}""");
    var reply = Import.Load(invalid).Single();
    restored.Current.Entries.Add(reply);
    Check(restored.Handoff(restored.Current,true,[reply.Id],4000) == "","Local return is private until approved");
    reply.Shareable = true;
    Check(restored.Handoff(restored.Current,true,[reply.Id],4000).Contains("local return"),"Approved return to ChatGPT");
    var markdown = Path.Combine(root.FullName,"notes.md");
    File.WriteAllText(markdown,Pack(false));
    Check(Import.Load(markdown).Single().Body == Pack(false),"Markdown round trip");
    Console.WriteLine($"{passed} checks passed.");
}
finally { root.Delete(true); }
