namespace YourLead.Engine;

/// <summary>
/// A player's intended action. Commands are the only way to mutate game state — this is
/// the Command pattern, and it is what makes the engine network-ready: a command
/// serializes cleanly, can be validated server-side, replayed, and fed to bot search.
///
/// Commands never carry a seat. The engine applies them as the player whose turn it is
/// (<see cref="GameState.ToAct"/>); the networking layer is responsible for proving that
/// a given connection is allowed to act for that seat.
/// </summary>
public abstract record GameCommand;

/// <summary>Decline to bid (pass) in either bidding round.</summary>
public sealed record Pass : GameCommand;

/// <summary>Round 1: order up the turned card, making its suit trump. Optionally go alone.</summary>
public sealed record OrderUp(bool Alone = false) : GameCommand;

/// <summary>Round 2: name a suit as trump (must differ from the turned-down card's suit).</summary>
public sealed record CallTrump(Suit Suit, bool Alone = false) : GameCommand;

/// <summary>After being ordered up, the dealer discards one card down to five.</summary>
public sealed record Discard(Card Card) : GameCommand;

/// <summary>Play a card to the current trick (must follow suit when able).</summary>
public sealed record PlayCard(Card Card) : GameCommand;

/// <summary>In the between-hand shop: buy the named upgrade for the acting team, or pass with <c>null</c>.</summary>
public sealed record BuyUpgrade(UpgradeId? Id) : GameCommand;

/// <summary>In the shop: pay a ramping cost (1, then 2, …) to replace the current offer.</summary>
public sealed record RerollShop : GameCommand;
