namespace YourLead.Engine;

/// <summary>
/// A small, explicit-state PRNG (xorshift64*). We do NOT use System.Random because its
/// sequence is not guaranteed stable across .NET versions, and determinism is the
/// foundation of server authority, replays, and reproducible tests.
/// </summary>
public sealed class DeterministicRng
{
    private ulong _state;

    public DeterministicRng(ulong seed) =>
        _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;

    private DeterministicRng(ulong state, bool _) => _state = state;

    public ulong NextULong()
    {
        _state ^= _state >> 12;
        _state ^= _state << 25;
        _state ^= _state >> 27;
        return _state * 0x2545F4914F6CDD1DUL;
    }

    /// <summary>A value in [0, maxExclusive).</summary>
    public int Next(int maxExclusive) => (int)(NextULong() % (ulong)maxExclusive);

    /// <summary>In-place Fisher–Yates shuffle.</summary>
    public void Shuffle<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    /// <summary>A deep copy preserving the exact internal state (for state snapshots).</summary>
    public DeterministicRng Clone() => new(_state, true);
}
