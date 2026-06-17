using System.Collections.Concurrent;

namespace YourLead.Server;

/// <summary>Tracks active rooms by code and hands out new codes.</summary>
public sealed class RoomManager
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no easily-confused chars
    private readonly ConcurrentDictionary<string, GameRoom> _rooms = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Find an existing room, or create one (generating a code when none is given).</summary>
    public GameRoom GetOrCreate(string? code)
    {
        if (!string.IsNullOrWhiteSpace(code))
            return _rooms.GetOrAdd(code.Trim().ToUpperInvariant(), c => new GameRoom(c));

        string fresh = NewCode();
        var room = new GameRoom(fresh);
        _rooms[fresh] = room;
        return room;
    }

    public void Remove(string code) => _rooms.TryRemove(code, out _);

    private string NewCode()
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            var chars = new char[4];
            for (int i = 0; i < chars.Length; i++)
                chars[i] = Alphabet[Random.Shared.Next(Alphabet.Length)];
            var code = new string(chars);
            if (!_rooms.ContainsKey(code)) return code;
        }
        return Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
    }
}
