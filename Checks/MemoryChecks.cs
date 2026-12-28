using Bifrost;

internal static class MemoryChecks
{
    public static async Task Run(string folder, Action<bool,string> check)
    {
        string file = Path.Combine(folder,"memory.json");
        var id = Guid.NewGuid();
        File.WriteAllText(file,$$"""{"Version":1,"Active":"{{id}}","Projects":[{"Id":"{{id}}","Name":"Old","Entries":[{"Title":"Note","Body":"old"}]}]}""");
        var legacy = Workspace.Read(file).Current;
        check(!legacy.Memory.Automatic && legacy.Memory.Inbox.Count == 0 && legacy.Entries.Single().Body == "old",
            "Existing projects upgrade with extraction off");
        var state = Workspace.Start();
        var p = state.Current;
        const string first = "Northhaven is the private capital.";
        const string second = "We need to map the harbor.";
        var source = new Entry { Title="Private project chat", Body=$"User\r\n{first}\r\nAssistant\r\nAssistant proposal\r\nUser\r\n{second}" };
        p.Entries.Add(source);
        var memory = p.Memory;
        string user = MemoryExtractor.SourceText(source.Body);
        check(user == $"{first}\n\n{second}" && MemoryExtractor.SourceText("Assistant\nAn idea") == "",
            "Recognized chat excludes assistant turns");
        var conversation = new Conversation("Not a user entry");
        var unrelated = conversation.Commit(state.Projects[0],"First","Assistant proposal","sample.gguf");
        conversation.Commit(state.Projects[0],"Second","Assistant proposal","sample.gguf");
        check(MemoryExtractor.SourceText(unrelated.Body) == "First\n\nSecond" &&
            MemoryExtractor.SourceText("Unstructured note") == "Unstructured note","Local chat and plain note handling");
        string longText = new string('a',5999)+"🌉"+new string('b',6500)+" END";
        var parts = MemoryExtractor.Parts(longText).ToArray();
        check(parts.Length == 3 && parts.Last().EndsWith(" END") && parts.SelectMany(MemoryExtractor.Passages)
            .All(x => x.Length <= 600 && !char.IsLowSurrogate(x[0]) && !char.IsHighSurrogate(x[^1]) && longText.Contains(x)),
            "Long notes split into intact source passages without broken surrogate pairs");
        var malformed = MemoryExtractor.Parse("""
            {"items":[null,{},{"source":0,"text":"bad","kind":"Fact"},{"source":1,"kind":"Other","text":"bad"},
             {"source":"1","kind":"Task","text":"bad"},{"source":1,"text":"ok","kind":"Question","quote":"fabricated"}]}
            """,source.Id,[first],"model");
        check(malformed.Rejected == 5 && malformed.Items.Single().Origin.Quote == first,
            "Only valid source numbers and categories accepted. Evidence copied from the original");
        await using var server = await TestServer.Start();
        int port = new Uri(server.Urls.Single()).Port;
        var target = new MemoryModel(Engine.Ollama,port,"local:test");
        memory.Model = target;
        using var queue = new MemoryQueue();
        check(queue.Enqueue(p,[source],true) == 0 && queue.Enqueue(p,[unrelated,new Entry()],false) == 0,
            "Opt-in and project isolation enforced");
        memory.Automatic = true;
        check(queue.Enqueue(p,[source,source],true) == 1,"One scan queued per entry");
        await queue.Idle;
        check(source.Report is { Complete:true } && memory.Inbox.Count == 2 && memory.Inbox[0].Origin.Quote == first &&
            memory.Inbox[1].Origin.Quote == second && source.Report.Message.Contains("1 unsupported"),
            "Ollama structured output, duplicate and unsupported evidence filtering. " + source.Report?.Message);
        check(!state.Handoff(p,false,[source.Id],5000).Contains("Map the harbor.") && queue.Enqueue(p,[source],true) == 0,
            "Pending suggestions excluded from handoff and already processed inputs skipped");
        state.Save(file);
        var reloaded = Workspace.Read(file).Current;
        check(reloaded.Memory.Automatic && reloaded.Memory.Model == target && reloaded.Memory.Inbox.SequenceEqual(memory.Inbox) &&
            reloaded.Entries.Single().Report == source.Report,"Review queue and model settings survive a restart");
        p.LocalOnly = false;
        var note = memory.Accept(p,memory.Inbox.First(),"Decision","Use Northhaven.");
        memory.Dismiss(p,memory.Inbox.Single());
        check(!note.Shareable && note.Origin?.Kind == "Decision" && note.Body == "Use Northhaven." &&
            state.Handoff(p,true,[note.Id],5000) == "" && queue.Enqueue(p,[note],false) == 0,
            "Edited memory is private even in an unlocked project and cannot recursively scan itself");
        note.Shareable = true;
        var cloud = state.Handoff(p,true,[source.Id,note.Id],5000);
        check(cloud.Contains(note.Body) && !cloud.Contains(first) && !cloud.Contains(source.Title) && !cloud.Contains(target.Name),
            "Approved memory shares no private origin or extra model metadata");
        memory.Model = new MemoryModel(Engine.LlamaCpp,port,"sample.gguf");
        queue.Enqueue(p,[source],false);
        await queue.Idle;
        check(source.Report?.Complete == true && memory.Inbox.Count == 0 && source.Report.Message.Contains("0 new"),
            "llama.cpp structured output respects previously kept and dismissed suggestions");
        memory.Invalidate(source);
        queue.Enqueue(p,[source],true);
        await queue.Idle;
        check(memory.Inbox.Count == 2 && memory.Inbox.All(x => x.Origin.Model == "sample.gguf"),"Changed sources can be reviewed again");
        memory.ForgetSource(p,source);
        p.Entries.Remove(source);
        state.Save(file);
        check(Workspace.Read(file).Current.Entries.Single().Origin is {Quote:"",SourceId:var linked} && linked == Guid.Empty &&
            memory.Inbox.Count == 0 && !File.ReadAllText(file).Contains(first),"Source deletion removes pending items and attached quotes");
        var slow = new Entry { Body="wait" };
        p.Entries.Add(slow);
        queue.Enqueue(p,[slow],false);
        await Task.Delay(60);
        slow.Body = "Edited";
        await queue.Idle;
        check(memory.Inbox.Count == 0 && slow.Report == null,"Source edited during inference cannot receive stale results");
        slow.Body = "wait";
        queue.Enqueue(p,[slow],false);
        await Task.Delay(60);
        queue.Stop(p);
        await queue.Idle;
        check(slow.Report == null && queue.Count(p) == 0 && memory.Inbox.Count == 0,"Canceled scan leaves no partial results");
        slow.Body = new string('a',6500)+"bad-output";
        queue.Enqueue(p,[slow],false);
        await queue.Idle;
        check(slow.Report is { Complete:false } && memory.Inbox.Count == 0,"Invalid later segment discards partial scan");
        memory.Model = target with {Name="example:cloud"};
        queue.Enqueue(p,[slow],false);
        await queue.Idle;
        check(slow.Report is {Complete:false} && slow.Report.Message.Contains("unavailable"),"Remote model not available for extraction");
        memory.Inbox.Add(new("stale",new(slow.Id,"Fact","no such passage","model")));
        state.Save(file);
        try { Workspace.Read(file); throw new Exception("Invalid inbox restored"); }
        catch (InvalidDataException) { check(true,"Missing evidence blocks invalid backup"); }
        await server.StopAsync();
    }
}
