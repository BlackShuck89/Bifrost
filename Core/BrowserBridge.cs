using System.IO.Pipes;
using System.Text.Json;

namespace Bifrost;

public sealed class BrowserBridge
{
    sealed record Draft(Guid Project,Guid[] Entries,string Body,DateTimeOffset Until);
    Draft? staged;
    public void Clear() => staged = null;

    public void Stage(Workspace state, IEnumerable<Guid> selection, DateTimeOffset now)
    {
        var ids = selection.ToArray();
        string text = state.Handoff(state.Current,true,ids,500000);
        if (text.Length == 0) throw new InvalidOperationException("Select approved notes first.");
        if (JsonSerializer.SerializeToUtf8Bytes(new { text }).Length > NativeProtocol.Limit)
            throw new InvalidOperationException("Use a shorter excerpt for the browser.");
        staged = new Draft(state.Active,ids,text,now.AddMinutes(10));
    }

    public string Take(Workspace state, DateTimeOffset now)
    {
        var draft = staged;
        Clear();
        if (draft == null || now >= draft.Until || state.Active != draft.Project)
            throw new InvalidOperationException("Use Return to ChatGPT in Bifröst and stage a new draft first.");
        var current = state.Handoff(state.Current,true,draft.Entries,500000);
        if (draft.Body != current) throw new InvalidOperationException("The handoff changed. Review and stage it again.");
        return current;
    }

    public static (Project Project,Entry Item,bool Added) Import(Workspace state,Guid project,string title,string text)
    {
        var target = state.Projects.SingleOrDefault(x => x.Id == project)
            ?? throw new InvalidOperationException("Refresh the project list.");
        title = title.Trim();
        if (title.Length is 0 or > 180 || title.Any(char.IsControl))
            throw new InvalidDataException("Use a single-line title of up to 180 characters.");
        if (string.IsNullOrWhiteSpace(text) || text.Length > 240000 || text.Contains('\0'))
            throw new InvalidDataException("Choose up to 240,000 characters of chat text.");
        var existing = target.Entries.LastOrDefault(e => !e.Shareable && e.Body == text && e.Title == title);
        var item = existing ?? new Entry { Title = title, Body = text };
        if (existing == null) target.Entries.Add(item);
        return (target,item,existing == null);
    }

    public static async Task Listen(Func<byte[],CancellationToken,Task<byte[]>> handle,CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await using var pipe = new NamedPipeServerStream(NativeProtocol.Pipe,PipeDirection.InOut,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var session = CancellationTokenSource.CreateLinkedTokenSource(stop);
                session.CancelAfter(TimeSpan.FromSeconds(12));
                var input = await NativeProtocol.Read(pipe,session.Token).ConfigureAwait(false);
                var response = await handle(input,session.Token).ConfigureAwait(false);
                await NativeProtocol.Write(pipe,response,session.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidDataException) { }
        }
    }
}
