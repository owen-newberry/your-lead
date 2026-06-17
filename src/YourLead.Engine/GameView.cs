namespace YourLead.Engine;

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
    IReadOnlyList<IReadOnlyList<UpgradeId>> OwnedUpgrades,
    IReadOnlyList<UpgradeId>? ShopOffer,
    IReadOnlyList<Card>? VisibleKitty)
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

        return new GameView(
            Viewer: viewer,
            Phase: s.Phase,
            HandNumber: s.HandNumber,
            Dealer: s.Dealer,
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
            // Legal commands are only meaningful for the player to act.
            LegalCommands: isYourTurn ? GameEngine.LegalCommands(s) : Array.Empty<GameCommand>(),
            Marks: (int[])s.Marks.Clone(),
            OwnedUpgrades: new IReadOnlyList<UpgradeId>[]
            {
                s.OwnedUpgrades[0].ToList(),
                s.OwnedUpgrades[1].ToList(),
            },
            ShopOffer: s.Phase == Phase.Shop ? s.ShopOffer : null,
            VisibleKitty: kittyVisible ? new List<Card>(s.Kitty) : null);
    }
}
