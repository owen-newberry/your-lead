namespace YourLead.Engine;

/// <summary>
/// A fact about something that happened. Applying a command yields a list of events.
/// Events are the broadcast/replay/animation surface: the server ships them to clients,
/// the UI turns them into the juice in DESIGN.md §4.6, and they form a replay log.
///
/// Events expose only public information. A player's private hand is delivered through
/// <see cref="GameView"/>, never through events.
/// </summary>
public abstract record GameEvent;

public sealed record HandStarted(int HandNumber, Seat Dealer, Card UpCard) : GameEvent;

public sealed record PlayerPassed(Seat Seat) : GameEvent;

/// <summary>Trump was decided. <paramref name="FromUpCard"/> distinguishes round 1 from round 2.</summary>
public sealed record TrumpDecided(Seat Maker, Suit Trump, bool Alone, bool FromUpCard) : GameEvent;

public sealed record DealerPickedUp(Seat Dealer) : GameEvent;

/// <summary>The dealer discarded (the discarded card is private and not included).</summary>
public sealed record DealerDiscarded(Seat Dealer) : GameEvent;

public sealed record CardPlayed(Seat Seat, Card Card) : GameEvent;

public sealed record TrickWon(Seat Winner, Team Team, int TrickNumber, Card WinningCard) : GameEvent;

public sealed record HandScored(
    Team Makers,
    Team ScoringTeam,
    int Points,
    int MakerTricks,
    bool Euchred,
    bool March,
    bool Alone) : GameEvent;

public sealed record ScoreUpdated(int NorthSouth, int EastWest) : GameEvent;

public sealed record GameEnded(Team Winner) : GameEvent;

// ---- Roguelike layer (DESIGN.md §4) ----

/// <summary>Marks (the meta-currency) were credited to a team, and why.</summary>
public sealed record MarksAwarded(Team Team, int Amount, string Reason) : GameEvent;

/// <summary>The shop turn passed to <paramref name="Team"/> with these 3 (or fewer) offers.</summary>
public sealed record ShopOffered(Team Team, IReadOnlyList<UpgradeId> Offer) : GameEvent;

public sealed record UpgradePurchased(Team Team, UpgradeId Upgrade) : GameEvent;

public sealed record ShopSkipped(Team Team) : GameEvent;

/// <summary>A team paid to reroll its shop offer.</summary>
public sealed record ShopRerolled(Team Team, int Cost) : GameEvent;

/// <summary>The "Blind Discard" sabotage fired: the dealer's discard was forced at random.</summary>
public sealed record BlindDiscardForced(Seat Dealer) : GameEvent;
