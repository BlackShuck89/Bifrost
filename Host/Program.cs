using System.IO.Pipes;
using System.Text;
using Bifrost;

// One browser sendNativeMessage call starts one instance. Keep stdout exclusively for framing.
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
var token = timeout.Token;
byte[] reply;
try
{
    var request = await NativeProtocol.Read(Console.OpenStandardInput(),token);
    await using var pipe = new NamedPipeClientStream(".",NativeProtocol.Pipe,PipeDirection.InOut,
        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
    await pipe.ConnectAsync(2200,token);
    await NativeProtocol.Write(pipe,request,token);
    reply = await NativeProtocol.Read(pipe,token);
}
catch (InvalidDataException)
{
    reply = Encoding.UTF8.GetBytes("""{"error":"Capture too large. Select a shorter passage."}""");
}
catch (Exception)
{
    reply = Encoding.UTF8.GetBytes("""{"error":"Open Bifröst and enable Extension setup, then reconnect."}""");
}
await NativeProtocol.Write(Console.OpenStandardOutput(),reply,CancellationToken.None);
