namespace YourLead.Engine;

/// <summary>An owned permanent upgrade and the level the team has it at.</summary>
public readonly record struct OwnedUpgrade(UpgradeId Id, int Level);

/// <summary>An upgrade on offer in the shop, with the price/level for the shopping team.</summary>
public readonly record struct ShopItem(UpgradeId Id, int Cost, int Level, int MaxLevel);

/// <summary>
/// What a single seat is allowed to see. The authoritative server holds the full
/// <see cref="GameState"/> and sends each connected player only their own
/// <see cref="GameView"/> — never the raw state. This is the boundary that keeps hidden
/// information (opponents' hands, the kitty, the dealer's discard) hidden.
/// </summary>
public sealed record GameView(
    Seat Viewer,
    Phase Phase,
    int HandNumber,
    Seat Dealer,
    Seat NextDealer,
    Seat ToAct,
    bool IsYourTurn,
    IReadOnlyList<Card> YourHand,
    IReadOnlyDictionary<Seat, int> OpponentCardCounts,
    Card? UpCard,
    Suit? Trump,
    Seat? Maker,
    Seat? AlonePlayer,
    IReadOnlyList<PlayedCard> CurrentTrick,
    IReadOnlyList<int> TricksWon,
    IReadOnlyList<int> Scores,
    bool GameOver,
    Team? Winner,
    IReadOnlyList<GameCommand> LegalCommands,
    IReadOnlyList<int> Marks,
    IReadOnlyList<IReadOnlyList<OwnedUpgrade>> OwnedUpgrades,
    IReadOnlyList<ShopItem>? ShopOffer,
    IReadOnlyList<Card>? VisibleKitty,
    int HandsToPlay,
    int ShopRerollCost)
{
    /// <summary>Project the authoritative state down to what <paramref name="viewer"/> may see.</summary>
    public static GameView For(GameState s, Seat viewer)
    {
        var counts = new Dictionary<Seat, int>();
        foreach (var seat in Seats.All)
            if (seat != viewer)
                counts[seat] = s.Hands[(int)seat].Count;

        bool isYourTurn = !s.GameOver && s.ToAct == viewer;
        bool kittyVisible = s.KittyPeekTeams.Contains(viewer.Team());

        // Only the team currently shopping sees its own offer, priced/leveled for that team.
        IReadOnlyList<ShopItem>? offer = null;
        if (s.Phase == Phase.Shop && s.ShopTeamToAct == viewer.Team() && s.ShopOffer is not null)
        {
            var team = viewer.Team();
            offer = s.ShopOffer.Select(id =>
            {
                int level = s.Level(team, id);
                return new ShopItem(id, UpgradeCatalog.PurchaseCost(id, s.HandNumber, level), level, UpgradeCatalog.MaxLevel(id));
            }).ToList();
        }

        return new GameView(
            Viewer: viewer,
            Phase: s.Phase,
            HandNumber: s.HandNumber,
            Dealer: s.Dealer,
            NextDealer: s.Dealer.Next(),
            ToAct: s.ToAct,
            IsYourTurn: isYourTurn,
            YourHand: new List<Card>(s.Hands[(int)viewer]),
            OpponentCardCounts: counts,
            UpCard: s.UpCard,
            Trump: s.Trump,
            Maker: s.Maker,
            AlonePlayer: s.AlonePlayer,
            CurrentTrick: new List<PlayedCard>(s.CurrentTrick),
            TricksWon: (int[])s.TricksWon.Clone(),
            Scores: (int[])s.Scores.Clone(),
            GameOver: s.GameOver,
            Winner: s.Winner,
            LegalCommands: isYourTurn ? GameEngine.LegalCommands(s) : Array.Empty<GameCommand>(),
            Marks: (int[])s.Marks.Clone(),
            OwnedUpgrades: new IReadOnlyList<OwnedUpgrade>[]
            {
                s.OwnedUpgrades[0].Select(kv => new OwnedUpgrade(kv.Key, kv.Value)).ToList(),
                s.OwnedUpgrades[1].Select(kv => new OwnedUpgrade(kv.Key, kv.Value)).ToList(),
            },
            ShopOffer: offer,
            VisibleKitty: kittyVisible ? new List<Card>(s.Kitty) : null,
            HandsToPlay: s.Config.HandsToPlay,
            ShopRerollCost: (s.Phase == Phase.Shop && s.ShopTeamToAct == viewer.Team()) ? GameEngine.RerollCost(s) : 0);
    }
}
