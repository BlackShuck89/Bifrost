using System.Text.Json;

namespace Bifrost;

// Called from the desktop dispatcher. Model I/O runs off the UI thread.
// One active inference at a time avoids loading competing analysis models.
public sealed class MemoryQueue : IDisposable
{
    sealed record Job(Project Owner, Entry Source, MemoryModel Target);
    readonly List<Job> waiting = [];
    Job? running;
    CancellationTokenSource? cancel;
    bool disposed;
    string progress = "";
    public event Action<Project>? Changed;
    public event Action<Project>? Finished;
    public Task Idle { get; private set; } = Task.CompletedTask;

    public int Count(Project p) => waiting.Count(j => j.Owner == p) + (running?.Owner == p ? 1 : 0);
    public string Status(Project p)
    {
        int count = Count(p);
        if (running?.Owner == p) return $"{progress} · {running.Source.Title} · {count-1} waiting";
        return count > 0 ? $"{count} waiting for the local model" : "";
    }

    public static bool Eligible(Entry e) => e.Origin == null && !string.IsNullOrWhiteSpace(e.Body);
    public int Enqueue(Project project,IEnumerable<Entry> entries,bool automatic)
    {
        if (disposed || (automatic && !project.Memory.Automatic)) return 0;
        if (project.Memory.Model is not { Valid:true } model) return 0;
        var owned = project.Entries.ToHashSet();
        var queued = waiting.Select(j => j.Source).ToHashSet();
        if (running != null && cancel?.IsCancellationRequested != true) queued.Add(running.Source);
        int added = 0;
        foreach (var e in entries)
        {
            if (!owned.Contains(e) || !Eligible(e) || (automatic && e.Report != null) || !queued.Add(e)) continue;
            waiting.Add(new Job(project,e,model));
            added++;
        }
        if (added > 0)
        {
            if (Idle.IsCompleted) Idle = Run();
            Changed?.Invoke(project);
        }
        return added;
    }

    public void Stop(Project? project = null, Entry? source = null)
    {
        bool Match(Job job) => (project == null || project == job.Owner) && (source == null || source == job.Source);
        waiting.RemoveAll(j => Match(j));
        if (running != null && Match(running)) cancel?.Cancel();
        if (!disposed && project != null) Changed?.Invoke(project);
    }

    async Task Run()
    {
        await Task.Yield();
        while (!disposed && waiting.Count > 0)
        {
            var job = running = waiting[0];
            waiting.RemoveAt(0);
            var p = job.Owner;
            var e = job.Source;
            var body = e.Body;
            using var stop = cancel = new CancellationTokenSource();
            progress = "Connecting";
            Changed?.Invoke(p);
            var track = new Progress<string>(message =>
            {
                if (running != job || disposed || stop.IsCancellationRequested) return;
                progress = message;
                Changed?.Invoke(p);
            });
            bool current() => !disposed && !stop.IsCancellationRequested && p.Entries.Contains(e) && e.Body == body;
            try
            {
                var result = await MemoryExtractor.Scan(job.Target,e.Id,body,
                    (n,total) => ((IProgress<string>)track).Report($"Part {n} of {total}"),stop.Token);
                if (!current()) continue;
                int added = p.Memory.Offer(p,e,result.Items);
                string summary = $"{added} new · {result.Items.Count-added} duplicates or reviewed · {result.Rejected} unsupported";
                e.Report = new ScanReport(true,summary,DateTimeOffset.Now);
            }
            catch (Exception ex)
            {
                if (!current()) continue;
                string message = ex switch
                {
                    OperationCanceledException => "Timed out. Check the server or scan an excerpt.",
                    JsonException => "Invalid model output. Try a different model or shorter excerpt.",
                    HttpRequestException h when h.StatusCode != null => $"Server returned {(int)h.StatusCode}. Check structured output support and context size.",
                    HttpRequestException => "Cannot connect. Start your local server and verify the port.",
                    _ => ex.Message
                };
                e.Report = new ScanReport(false,message,DateTimeOffset.Now);
                if (ex is HttpRequestException { StatusCode: null } or OperationCanceledException)
                    waiting.RemoveAll(j => j.Owner == p);
            }
            finally
            {
                running = null;
                cancel = null;
                if (current()) Finished?.Invoke(p);
                if (!disposed) Changed?.Invoke(p);
            }
        }
    }

    public void Dispose()
    {
        disposed = true;
        Stop();
    }
}
