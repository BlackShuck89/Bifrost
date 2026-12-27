using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Bifrost;

public sealed record BrowserClient(Guid Id, string Name, DateTimeOffset Paired, string TokenHash)
{
    public string Label => $"{Name}   ·   {Paired.LocalDateTime:g}   ·   {Id.ToString("N")[..6]}";
}

// Local settings stay outside the portable workspace and its backups.
public sealed class Pairings
{
    readonly string path;
    readonly object gate = new();
    List<BrowserClient> clients;
    string? ticket;
    DateTimeOffset deadline;
    int remaining;

    public Pairings(string file)
    {
        path = file;
        clients = File.Exists(file) ? JsonSerializer.Deserialize<List<BrowserClient>>(File.ReadAllText(file)) ??
            throw new InvalidDataException("Invalid pairing file.") : [];
        if (clients.Any(x => x is null || x.TokenHash is not { Length:64 } || x.Name == null))
            throw new InvalidDataException("Invalid pairing data.");
    }

    public BrowserClient[] Clients { get { lock (gate) return clients.ToArray(); } }

    public string Begin(DateTimeOffset now)
    {
        lock (gate)
        {
            ticket = Convert.ToHexString(RandomNumberGenerator.GetBytes(6));
            deadline = now.AddMinutes(3);
            remaining = 5;
            return ticket[..6] + "-" + ticket[6..];
        }
    }

    public bool Pending(DateTimeOffset now)
    {
        lock (gate) return ticket != null && now < deadline && remaining > 0;
    }

    public void Cancel() { lock (gate) ticket = null; }

    static string Hash(string input) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    public string? Exchange(string code, string browser, DateTimeOffset now)
    {
        lock (gate)
        {
            if (!Pending(now)) return null;
            remaining--;
            if (ticket != code.Trim().Replace("-","").ToUpperInvariant()) return null;
            ticket = null;
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            string label = browser is "Firefox" or "Chrome" or "Edge" or "Chromium" or "Opera" ? browser : "Browser";
            Write([..clients, new BrowserClient(Guid.NewGuid(),label,now,Hash(token))]);
            return token;
        }
    }

    public Guid? Identify(string token)
    {
        if (token.Length != 64) return null;
        var hash = Encoding.ASCII.GetBytes(Hash(token));
        lock (gate) return clients.FirstOrDefault(c =>
            CryptographicOperations.FixedTimeEquals(hash,Encoding.ASCII.GetBytes(c.TokenHash)))?.Id;
    }

    public void Revoke(Guid id)
    {
        lock (gate) Write(clients.Where(c => c.Id != id).ToList());
    }

    public void Reset()
    {
        lock (gate)
        {
            ticket = null;
            File.Delete(path);
            clients.Clear();
        }
    }

    void Write(List<BrowserClient> next)
    {
        var temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllText(temp,JsonSerializer.Serialize(next));
            File.Move(temp,path,true);
            clients = next;
        }
        finally { File.Delete(temp); }
    }
}
