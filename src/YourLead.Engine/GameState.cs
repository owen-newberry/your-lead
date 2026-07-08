namespace YourLead.Engine;

/// <summary>Where a hand currently is in its lifecycle (the State pattern's states).</summary>
public enum Phase
{
    /// <summary>Round 1: players may order up the turned card or pass.</summary>
    BiddingRound1,

    /// <summary>Round 2: players may name a different suit or pass.</summary>
    BiddingRound2,

    /// <summary>The dealer, having been ordered up, must discard down to five cards.</summary>
    DealerDiscard,

    /// <summary>Trump is set; players are playing out the five tricks.</summary>
    Playing,

    /// <summary>Hand is scored; each team in turn may spend Marks on an upgrade (the roguelike layer, DESIGN.md §4).</summary>
    Shop,

    /// <summary>The match is decided. No further commands are legal.</summary>
    GameOver,
}

/// <summary>Match-level rules. Kept tiny for now; the roguelike layer will extend it.</summary>
/// <summary>How a match decides a winner.</summary>
public enum MatchFormat
{
    /// <summary>Roguelike default (DESIGN.md §4.5): play <see cref="MatchConfig.HandsToPlay"/>
    /// hands, highest cumulative Points wins, with sudden-death hands to break a tie.</summary>
    FixedHands,

    /// <summary>Classic Euchre: first team to <see cref="MatchConfig.PointsToWin"/> points wins.</summary>
    RaceToPoints,
}

public sealed record MatchConfig(
    MatchFormat Format = MatchFormat.FixedHands,
    int HandsToPlay = 12,
    int PointsToWin = 10,
    bool StickTheDealer = true);

/// <summary>One card sitting in the current trick, with who played it.</summary>
public readonly record struct PlayedCard(Seat Seat, Card Card);

/// <summary>
/// The complete authoritative state of a match, including hidden information (every hand,
/// the kitty). Treated as a value: <see cref="GameEngine.Apply"/> never mutates the state
/// it is given — it clones, mutates the clone, and returns it. That keeps the engine a
/// pure reducer while staying readable in C#.
///
/// Never hand a raw <see cref="GameState"/> to a client; project it through
/// <see cref="GameView"/> first.
/// </summary>
public sealed class GameState
{
    // ---- Match ----
    public required MatchConfig Config { get; init; }
    public DeterministicRng Rng { get; set; } = new(1);
    public int[] Scores { get; set; } = new int[2]; // indexed by (int)Team
    public bool GameOver { get; set; }
    public Team? Winner { get; set; }

    // ---- Hand ----
    public int HandNumber { get; set; }
    public Phase Phase { get; set; }
    public Seat Dealer { get; set; }
    public Seat ToAct { get; set; }
    public List<Card>[] Hands { get; set; } = { new(), new(), new(), new() }; // by (int)Seat
    public Card? UpCard { get; set; }
    public List<Card> Kitty { get; set; } = new();

    // ---- Bidding ----
    public int BidsThisRound { get; set; }

    // ---- Trump / makers ----
    public Suit? Trump { get; set; }
    public Seat? Maker { get; set; }
    public Seat? AlonePlayer { get; set; }

    // ---- Trick play ----
    public List<PlayedCard> CurrentTrick { get; set; } = new();
    public Seat TrickLeader { get; set; }
    public int TricksPlayed { get; set; }
    public int[] TricksWon { get; set; } = new int[2]; // by (int)Team, reset each hand

    // ---- Roguelike layer (DESIGN.md §4) ----
    public int[] Marks { get; set; } = new int[2]; // by (int)Team, persists for the whole match
    public Dictionary<UpgradeId, int>[] OwnedUpgrades { get; set; } = { new(), new() }; // permanent upgrade -> level, by (int)Team

    /// <summary>The level a team owns an upgrade at (0 if not owned).</summary>
    public int Level(Team team, UpgradeId id) => OwnedUpgrades[(int)team].TryGetValue(id, out var l) ? l : 0;

    /// <summary>Teams forced to pass in round-2 bidding this hand only (the "Silence" sabotage).</summary>
    public HashSet<Team> SilencedTeams { get; set; } = new();

    /// <summary>Teams whose dealer must discard a random card if ordered up this hand ("Blind Discard").</summary>
    public HashSet<Team> BlindDiscardTargets { get; set; } = new();

    /// <summary>Teams that can see the kitty during bidding this hand ("Kitty Peek").</summary>
    public HashSet<Team> KittyPeekTeams { get; set; } = new();

    // ---- Shop (between-hand draft, Phase.Shop) ----
    public Team? ShopTeamToAct { get; set; }
    public UpgradeId[]? ShopOffer { get; set; }
    /// <summary>How many times the current team has paid to reroll this shop turn (ramps the cost).</summary>
    public int ShopRerolls { get; set; }
    /// <summary>Whether the first team in shop order (the dealer's team) has finished.</summary>
    public bool ShopFirstDone { get; set; }

    public bool IsAlone => AlonePlayer is not null;

    /// <summary>Whether a seat is sitting this hand out (the alone player's partner).</summary>
    public bool IsSittingOut(Seat seat) => AlonePlayer is Seat a && a.Partner() == seat;

    /// <summary>The next seat clockwise that is actually playing this hand.</summary>
    public Seat NextActive(Seat from)
    {
        var s = from.Next();
        while (IsSittingOut(s)) s = s.Next();
        return s;
    }

    public GameState Clone() => new()
    {
        Config = Config,
        Rng = Rng.Clone(),
        Scores = (int[])Scores.Clone(),
        GameOver = GameOver,
        Winner = Winner,
        HandNumber = HandNumber,
        Phase = Phase,
        Dealer = Dealer,
        ToAct = ToAct,
        Hands = new[]
        {
            new List<Card>(Hands[0]),
            new List<Card>(Hands[1]),
            new List<Card>(Hands[2]),
            new List<Card>(Hands[3]),
        },
        UpCard = UpCard,
        Kitty = new List<Card>(Kitty),
        BidsThisRound = BidsThisRound,
        Trump = Trump,
        Maker = Maker,
        AlonePlayer = AlonePlayer,
        CurrentTrick = new List<PlayedCard>(CurrentTrick),
        TrickLeader = TrickLeader,
        TricksPlayed = TricksPlayed,
        TricksWon = (int[])TricksWon.Clone(),
        Marks = (int[])Marks.Clone(),
        OwnedUpgrades = new[] { new Dictionary<UpgradeId, int>(OwnedUpgrades[0]), new Dictionary<UpgradeId, int>(OwnedUpgrades[1]) },
        SilencedTeams = new HashSet<Team>(SilencedTeams),
        BlindDiscardTargets = new HashSet<Team>(BlindDiscardTargets),
        KittyPeekTeams = new HashSet<Team>(KittyPeekTeams),
        ShopTeamToAct = ShopTeamToAct,
        ShopOffer = ShopOffer is null ? null : (UpgradeId[])ShopOffer.Clone(),
        ShopRerolls = ShopRerolls,
        ShopFirstDone = ShopFirstDone,
    };
}
