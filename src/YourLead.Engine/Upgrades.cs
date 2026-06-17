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

        new(UpgradeId.Silence, "Silence",
            "This hand only: the opposing team is forced to pass in round-2 bidding.",
            4, UpgradeTier.Tactic, UpgradeTarget.OpponentTeam, UpgradeDuration.OneRound),

        new(UpgradeId.BlindDiscard, "Blind Discard",
            "This hand only: if the opposing team orders up, their dealer discards a random card instead of choosing.",
            4, UpgradeTier.Tactic, UpgradeTarget.OpponentTeam, UpgradeDuration.OneRound),
    };

    public static UpgradeDef Get(UpgradeId id) => _byId[id];

    private static readonly Dictionary<UpgradeId, UpgradeDef> _byId =
        All.ToDictionary(u => u.Id);
}
