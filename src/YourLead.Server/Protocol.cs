using System.Text.Json;
using System.Text.Json.Serialization;
using YourLead.Engine;

namespace YourLead.Server;

/// <summary>Shared JSON settings: camelCase, enums as readable strings.</summary>
public static class Wire
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public record CardDto(string Suit, string Rank, string Text)
{
    public static CardDto From(Card c) => new(c.Suit.ToString(), c.Rank.ToString(), c.ToString());
    public Card ToCard() => new(Enum.Parse<Suit>(Suit), Enum.Parse<Rank>(Rank));
}

/// <summary>
/// A command on the wire. The same shape travels both ways: the server sends legal moves
/// as <see cref="CommandDto"/>s, and the client echoes the chosen one straight back. The
/// client never needs to know the rules — it just renders and returns legal moves.
/// </summary>
public record CommandDto(string Kind, string? Suit = null, bool Alone = false, CardDto? Card = null, string? Upgrade = null)
{
    public static CommandDto From(GameCommand c) => c switch
    {
        Pass => new("pass"),
        OrderUp o => new("orderUp", Alone: o.Alone),
        CallTrump ct => new("callTrump", Suit: ct.Suit.ToString(), Alone: ct.Alone),
        Discard d => new("discard", Card: CardDto.From(d.Card)),
        PlayCard p => new("playCard", Card: CardDto.From(p.Card)),
        // Shop is not yet wired into the server's per-player netcode (DESIGN.md §9 step 5);
        // the harness drives it for now. Serialized here so a stray legal-command list never throws.
        BuyUpgrade b => new("buyUpgrade", Upgrade: b.Id?.ToString()),
        _ => throw new ArgumentOutOfRangeException(nameof(c)),
    };

    public GameCommand ToCommand() => Kind switch
    {
        "pass" => new Pass(),
        "orderUp" => new OrderUp(Alone),
        "callTrump" => new CallTrump(Enum.Parse<Suit>(Suit!), Alone),
        "discard" => new Discard(Card!.ToCard()),
        "playCard" => new PlayCard(Card!.ToCard()),
        "buyUpgrade" => new BuyUpgrade(Upgrade is null ? null : Enum.Parse<UpgradeId>(Upgrade)),
        _ => throw new ArgumentException($"Unknown command kind '{Kind}'."),
    };
}

public record PlayedCardDto(string Seat, CardDto Card);

/// <summary>One seat's redacted view, ready to render on the client.</summary>
public record ViewDto(
    string Phase,
    int HandNumber,
    string Dealer,
    string ToAct,
    bool IsYourTurn,
    string You,
    string YourTeam,
    List<CardDto> YourHand,
    Dictionary<string, int> OpponentCardCounts,
    CardDto? UpCard,
    string? Trump,
    string? Maker,
    string? AlonePlayer,
    List<PlayedCardDto> CurrentTrick,
    int[] TricksWon,
    int[] Scores,
    bool GameOver,
    string? Winner,
    List<CommandDto> LegalMoves)
{
    public static ViewDto From(GameView v) => new(
        Phase: v.Phase.ToString(),
        HandNumber: v.HandNumber,
        Dealer: v.Dealer.ToString(),
        ToAct: v.ToAct.ToString(),
        IsYourTurn: v.IsYourTurn,
        You: v.Viewer.ToString(),
        YourTeam: v.Viewer.Team().ToString(),
        YourHand: v.YourHand.Select(CardDto.From).ToList(),
        OpponentCardCounts: v.OpponentCardCounts.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
        UpCard: v.UpCard is { } uc ? CardDto.From(uc) : null,
        Trump: v.Trump?.ToString(),
        Maker: v.Maker?.ToString(),
        AlonePlayer: v.AlonePlayer?.ToString(),
        CurrentTrick: v.CurrentTrick.Select(p => new PlayedCardDto(p.Seat.ToString(), CardDto.From(p.Card))).ToList(),
        TricksWon: v.TricksWon.ToArray(),
        Scores: v.Scores.ToArray(),
        GameOver: v.GameOver,
        Winner: v.Winner?.ToString(),
        LegalMoves: v.LegalCommands.Select(CommandDto.From).ToList());
}

public record LobbyPlayerDto(string Seat, string Name, bool IsBot, bool IsYou);

public record LobbyDto(string Room, List<LobbyPlayerDto> Players, bool Started, bool CanStart);
