namespace YourLead.Engine;

/// <summary>The roguelike layer's catalog ids (DESIGN.md §4.2). Small on purpose — a
/// vertical slice covering both axes (duration, target), not the full content set.</summary>
public enum UpgradeId
{
    /// <summary>Permanent, self: doubles the bower-trick bonus your team earns.</summary>
    BowerBonus,

    /// <summary>Permanent, self: +1 extra Mark every trick your team wins.</summary>
    TrickHoarder,

    /// <summary>One-round, self: see the 3 kitty cards during bidding this hand.</summary>
    KittyPeek,

    /// <summary>One-round, sabotage: the opposing team is forced to pass in round-2 bidding this hand.</summary>
    Silence,

    /// <summary>One-round, sabotage: if the opposing team orders up, their dealer discards a random card.</summary>
    BlindDiscard,

    /// <summary>Permanent, self: +2 Marks when your team makes trump and wins the hand.</summary>
    CallersEdge,

    /// <summary>Permanent, self: +2 Marks when your team euchres the makers.</summary>
    Spoiler,

    /// <summary>Permanent, self: +3 extra Marks when your team goes alone and sweeps.</summary>
    LonerBounty,

    /// <summary>Cheap, permanent, self: +1 Mark whenever your team wins a hand.</summary>
    TipJar,

    /// <summary>Cheap, permanent, self: +1 extra Mark whenever your team loses a hand (comeback fuel).</summary>
    Sandbagger,

    /// <summary>Permanent, self: +1 Mark per level on every trick you win with a trump card.</summary>
    Sharpshooter,

    /// <summary>Permanent, self: +1 Mark per level every hand, no strings attached.</summary>
    Patron,

    /// <summary>One-round, sabotage: immediately steal up to 2 Marks from the opposing team.</summary>
    Thief,
}

public enum UpgradeTier { Trinket, Tactic }

public enum UpgradeTarget { SelfTeam, OpponentTeam }

public enum UpgradeDuration { Permanent, OneRound }

public sealed record UpgradeDef(
    UpgradeId Id,
    string Name,
    string Description,
    int Cost,
    UpgradeTier Tier,
    UpgradeTarget Target,
    UpgradeDuration Duration);

public static class UpgradeCatalog
{
    public static readonly UpgradeDef[] All =
    {
        new(UpgradeId.BowerBonus, "Bower Bonus",
            "Permanent: your team earns an extra Mark (on top of the usual bower bonus) every trick you win with a bower.",
            5, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.TrickHoarder, "Trick Hoarder",
            "Permanent: your team earns +1 extra Mark for every trick it wins.",
            6, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.KittyPeek, "Kitty Peek",
            "This hand only: your team can see all 3 kitty cards during bidding.",
            3, UpgradeTier.Tactic, UpgradeTarget.SelfTeam, UpgradeDuration.OneRound),

        // Sabotage is spice: a minority of the catalog, priced a notch higher (DESIGN.md §4.2).
        new(UpgradeId.Silence, "Silence",
            "This hand only: the opposing team is forced to pass in round-2 bidding.",
            5, UpgradeTier.Tactic, UpgradeTarget.OpponentTeam, UpgradeDuration.OneRound),

        new(UpgradeId.BlindDiscard, "Blind Discard",
            "This hand only: if the opposing team orders up, their dealer discards a random card instead of choosing.",
            5, UpgradeTier.Tactic, UpgradeTarget.OpponentTeam, UpgradeDuration.OneRound),

        // Self-building trinkets (the core fantasy) — these outnumber the sabotage cards.
        new(UpgradeId.CallersEdge, "Caller's Edge",
            "Permanent: +2 Marks whenever your team makes trump and wins the hand.",
            5, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.Spoiler, "Spoiler",
            "Permanent: +2 Marks whenever your team euchres the makers.",
            5, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.LonerBounty, "Loner's Bounty",
            "Permanent: +3 extra Marks when your team goes alone and sweeps all five tricks.",
            6, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        // Cheap early-game options (DESIGN.md §4.1 — accessible when Marks are scarce).
        new(UpgradeId.TipJar, "Tip Jar",
            "Permanent: +1 Mark whenever your team wins a hand.",
            2, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.Sandbagger, "Sandbagger",
            "Permanent: +1 extra Mark whenever your team loses a hand (comeback fuel).",
            2, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.Sharpshooter, "Sharpshooter",
            "Permanent: +1 Mark (per level) on every trick you win with a trump card.",
            4, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.Patron, "Patron",
            "Permanent: +1 Mark (per level) every hand, no strings attached.",
            3, UpgradeTier.Trinket, UpgradeTarget.SelfTeam, UpgradeDuration.Permanent),

        new(UpgradeId.Thief, "Thief",
            "This hand only: immediately steal up to 2 Marks from the opposing team.",
            3, UpgradeTier.Tactic, UpgradeTarget.OpponentTeam, UpgradeDuration.OneRound),
    };

    /// <summary>Permanent upgrades can be leveled up to here by re-buying them.</summary>
    public const int MaxPermanentLevel = 3;

    public static int MaxLevel(UpgradeId id) =>
        Get(id).Duration == UpgradeDuration.Permanent ? MaxPermanentLevel : 1;

    /// <summary>
    /// Base cost ramps slightly as rounds go on (DESIGN.md §4.1): +1 every four hands.
    /// </summary>
    public static int CostAtHand(UpgradeId id, int handNumber) =>
        Get(id).Cost + Math.Max(0, handNumber - 1) / 4;

    /// <summary>
    /// What a team pays right now: the hand-ramped base, plus +3 for each level it already
    /// owns (leveling a permanent up costs more each time).
    /// </summary>
    public static int PurchaseCost(UpgradeId id, int handNumber, int currentLevel) =>
        CostAtHand(id, handNumber) + currentLevel * 3;

    public static UpgradeDef Get(UpgradeId id) => _byId[id];

    private static readonly Dictionary<UpgradeId, UpgradeDef> _byId =
        All.ToDictionary(u => u.Id);
}
