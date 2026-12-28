using System.IO.Compression;
using Bifrost;

if (args is ["--script-fixture"]) { await ScriptFixture.Run(); return; }
if (args is ["--live-extraction", var backend, var livePort, var name])
{
    var model = new MemoryModel(Enum.Parse<Engine>(backend,true),int.Parse(livePort),name);
    const string sample = """
        User
        The capital of this fictional island is Northhaven. We chose teal for the official flag.
        Assistant
        We could add a lighthouse to the flag.
        User
        The lighthouse idea is still undecided. We need to finish the harbor map before Friday.
        """;
    var extracted = await MemoryExtractor.Scan(model, Guid.NewGuid(), sample, (i,total) =>
        Console.WriteLine($"Segment {i} of {total}"),CancellationToken.None);
    Console.WriteLine(System.Text.Json.JsonSerializer.Serialize(extracted));
    if (extracted.Items.Count == 0) throw new Exception("No supported suggestions for the test transcript.");
    return;
}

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
    var oldJson = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
    foreach (var node in oldJson["Projects"]!.AsArray()) node!.AsObject().Remove("Chat");
    File.WriteAllText(file,oldJson.ToJsonString());
    var upgrade = Workspace.Read(file);
    Check(upgrade.Current.Chat.OllamaPort == 11434 && upgrade.Current.Chat.LlamaPort == 8080 &&
        upgrade.Current.Entries.Count == project.Entries.Count,"0.1 workspace opens with existing entries and default ports");

    await using var server = await TestServer.Start();
    int port = new Uri(server.Urls.Single()).Port;
    var ollama = new LocalChat(Engine.Ollama,port);
    var llama = new LocalChat(Engine.LlamaCpp,port);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    Check((await ollama.Models(timeout.Token)).SequenceEqual(["local:test"]),"Ollama discovery excludes cloud entries");
    Check((await llama.Models(timeout.Token)).SequenceEqual(["sample.gguf"]),"llama.cpp discovery");
    var session = new Conversation("source");
    async Task<string> Ask(LocalChat client,string model,string prompt,CancellationToken ct)
    {
        var result = "";
        await foreach (var token in client.Stream(model,session.Request(prompt),ct)) result += token;
        return result;
    }
    var answer = await Ask(ollama,"local:test","first",timeout.Token);
    Check(answer == "Bifröst","Ollama streaming with reviewed context and no thinking text");
    var transcript = session.Commit(upgrade.Current,"first",answer,"local:test");
    Check(!transcript.Shareable && !transcript.Body.Contains("source") &&
        upgrade.Handoff(upgrade.Current,true,[transcript.Id],4000) == "","Transcript excludes source and starts private");
    var followup = await Ask(llama,"sample.gguf","next",timeout.Token);
    Check(followup == answer,"llama.cpp streaming after changing backends with history intact");
    transcript.Shareable = true;
    Check(session.Commit(upgrade.Current,"next",followup,"sample.gguf") == transcript &&
        !transcript.Shareable && session.Count == 2,"Appending a reply clears approval and keeps one entry");
    foreach (var model in new[] { "alias","embed","test:cloud" })
    {
        try { await Ask(ollama,model,"first",timeout.Token); throw new Exception("Unsafe model accepted"); }
        catch (InvalidOperationException) { Check(true,"Blocked " + model); }
    }
    try { await Ask(ollama,"local:test","fail",timeout.Token); throw new Exception("Stream error ignored"); }
    catch (InvalidDataException ex) { Check(ex.Message == "test error","Streaming error surfaced"); }
    try { await Ask(llama,"sample.gguf","interrupt",timeout.Token); throw new Exception("Accepted incomplete reply"); }
    catch (EndOfStreamException) { Check(true,"Incomplete SSE rejected"); }
    using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
    try { await Ask(llama,"sample.gguf","cancel",stop.Token); throw new Exception("Did not stop"); }
    catch (OperationCanceledException) { Check(session.Count == 2,"Cancel leaves conversation unchanged"); }
    upgrade.Current.Chat.Remember(Engine.LlamaCpp,port,"sample.gguf");
    upgrade.Save(file);
    var opened = Workspace.Read(file);
    Check(opened.Current.Chat.LlamaPort == port && opened.Current.Chat.LlamaModel == "sample.gguf" &&
        opened.Current.Selected == transcript.Id && opened.Projects[0].Chat.LlamaModel == "",
        "Per-project model preference and transcript survive restart");
    await server.StopAsync();
    var bridge = new BrowserBridge();
    var browserState = Workspace.Start();
    var dest = browserState.Projects.First();
    var capture = BrowserBridge.Import(browserState,dest.Id,"Test","Private transcript");
    Check(capture.Added && !capture.Item.Shareable && browserState.Current.Entries.Count == 0,
        "Browser capture is private and isolated in the chosen project");
    Check(!BrowserBridge.Import(browserState,dest.Id,"Test","Private transcript").Added,
        "Identical private capture is not duplicated");
    Throws<InvalidOperationException>(() => BrowserBridge.Import(browserState,Guid.NewGuid(),"Test","Text"),"Stale project ID refused");
    Throws<InvalidDataException>(() => BrowserBridge.Import(browserState,dest.Id,"Test",new string('x',240001)),"Oversized capture refused");
    var now = DateTimeOffset.UtcNow;
    var selected = new[] { capture.Item.Id };
    browserState.Active = dest.Id;
    Throws<InvalidOperationException>(() => bridge.Stage(browserState,selected,now),"Locked project cannot stage a draft");
    dest.LocalOnly = false;
    Throws<InvalidOperationException>(() => bridge.Stage(browserState,selected,now),"Private entry cannot be staged");
    capture.Item.Shareable = true;
    bridge.Stage(browserState,selected,now);
    Check(bridge.Take(browserState,now).Contains("Private transcript"),"Approved handoff retrieved");
    Throws<InvalidOperationException>(() => bridge.Take(browserState,now),"Second draft pickup refused");
    bridge.Stage(browserState,selected,now);
    Throws<InvalidOperationException>(() => bridge.Take(browserState,now.AddMinutes(10)),"Expired draft refused");
    bridge.Stage(browserState,selected,now);
    capture.Item.Shareable = false;
    Throws<InvalidOperationException>(() => bridge.Take(browserState,now),"Revoked approval blocks staged handoff");
    capture.Item.Shareable = true;
    bridge.Stage(browserState,selected,now);
    capture.Item.Body = "Changed";
    Throws<InvalidOperationException>(() => bridge.Take(browserState,now),"Changed content blocks staged handoff");
    bridge.Stage(browserState,selected,now);
    browserState.Active = browserState.Projects.Last().Id;
    Throws<InvalidOperationException>(() => bridge.Take(browserState,now),"Project switch blocks staged handoff");
    var frame = new MemoryStream();
    var payload = System.Text.Encoding.UTF8.GetBytes("Bifröst");
    await NativeProtocol.Write(frame,payload,CancellationToken.None);
    frame.Position = 0;
    Check(frame.ToArray()[0] == 8 && (await NativeProtocol.Read(frame,CancellationToken.None)).SequenceEqual(payload),
        "Native framing counts UTF-8 bytes");
    try { await NativeProtocol.Read(new MemoryStream([255,255,255,255]),CancellationToken.None); throw new Exception("Invalid length accepted"); }
    catch (InvalidDataException) { Check(true,"Invalid message size refused before allocation"); }
    await MemoryChecks.Run(root.FullName,Check);
    await ScriptChecks.Run(root.FullName,Check);
    Console.WriteLine($"{passed} checks passed.");
}
finally { root.Delete(true); }
