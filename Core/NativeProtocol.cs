using System.Buffers.Binary;
using System.Text;

namespace Bifrost;

public static class NativeProtocol
{
    public const string Host = "io.github.blackshuck89.bifrost";
    public const string Pipe = Host + ".v1";
    public const string Chromium = "mbgoeekaipjnkdneapkainphfcbcabpk";
    public const string Firefox = "bifrost@blackshuck89.github.io";
    public const int Limit = 960_000;

    public static async Task<byte[]> Read(Stream stream,CancellationToken token)
    {
        var length = new byte[4];
        await stream.ReadExactlyAsync(length,token);
        int count = BinaryPrimitives.ReadInt32LittleEndian(length);
        if (count is <= 0 or > Limit) throw new InvalidDataException("Message exceeds browser limit.");
        byte[] body = new byte[count];
        await stream.ReadExactlyAsync(body,token);
        return body;
    }

    public static async Task Write(Stream stream,byte[] data,CancellationToken token)
    {
        if (data.Length is <= 0 or > Limit) throw new InvalidDataException("Invalid message size.");
        var length = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(length,data.Length);
        await stream.WriteAsync(length,token);
        await stream.WriteAsync(data,token);
        await stream.FlushAsync(token);
    }
}
