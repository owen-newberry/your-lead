namespace YourLead.Engine.Ai;

/// <summary>
/// A decision-making player. Agents see only a <see cref="GameView"/> — the same
/// redacted information a networked human would get — so a bot can never "see" through
/// the table. Implementations are swappable (the Strategy pattern) so difficulty and
/// personality are just different agents.
/// </summary>
public interface IPlayerAgent
{
    GameCommand Decide(GameView view);
}

/// <summary>Picks a uniformly random legal command. Useful as a baseline and for fuzzing.</summary>
public sealed class RandomBot : IPlayerAgent
{
    private readonly DeterministicRng _rng;
    public RandomBot(ulong seed) => _rng = new DeterministicRng(seed);

    public GameCommand Decide(GameView view)
    {
        var legal = view.LegalCommands;
        if (legal.Count == 0)
            throw new InvalidOperationException("Asked to act with no legal commands.");
        return legal[_rng.Next(legal.Count)];
    }
}

/// <summary>
/// A competent rule-of-thumb bot: evaluates trump strength to bid, discards its weakest
/// card, and plays to win cheaply / duck when its partner already has the trick. Not a
/// world champion — a solid sparring partner until the AI project gets its own home.
/// </summary>
public sealed class HeuristicBot : IPlayerAgent
{
    private const double OrderThreshold = 3.0;
    private const double AloneThreshold = 4.6;

    public GameCommand Decide(GameView view) => view.Phase switch
    {
        Phase.BiddingRound1 => DecideRound1(view),
        Phase.BiddingRound2 => DecideRound2(view),
        Phase.DealerDiscard => DecideDiscard(view),
        Phase.Playing => DecidePlay(view),
        Phase.Shop => DecideShop(view),
        _ => throw new InvalidOperationException($"Cannot decide in phase {view.Phase}."),
    };

    // ---- shop ----

    /// <summary>Always spend if anything is affordable, cheapest first — a placeholder
    /// economy strategy until the AI project gets real shop heuristics.</summary>
    private static GameCommand DecideShop(GameView view)
    {
        var affordable = view.LegalCommands
            .OfType<BuyUpgrade>()
            .Where(b => b.Id is not null)
            .OrderBy(b => UpgradeCatalog.Get(b.Id!.Value).Cost)
            .ToList();

        return affordable.Count > 0 ? affordable[0] : new BuyUpgrade(null);
    }

    // ---- bidding ----

    private static GameCommand DecideRound1(GameView view)
    {
        var suit = view.UpCard!.Value.Suit;
        double strength = TrumpStrength(view.YourHand, suit);
        // The dealer will gain the turned card, so ordering up is a touch stronger for them.
        if (view.Viewer == view.Dealer) strength += 0.6;

        if (strength >= OrderThreshold)
            return new OrderUp(strength >= AloneThreshold);
        return new Pass();
    }

    private static GameCommand DecideRound2(GameView view)
    {
        var forbidden = view.UpCard!.Value.Suit;
        Suit bestSuit = forbidden;
        double bestStrength = double.NegativeInfinity;
        foreach (var suit in new[] { Suit.Clubs, Suit.Diamonds, Suit.Hearts, Suit.Spades })
        {
            if (suit == forbidden) continue;
            double strength = TrumpStrength(view.YourHand, suit);
            if (strength > bestStrength)
            {
                bestStrength = strength;
                bestSuit = suit;
            }
        }

        bool canPass = view.LegalCommands.Any(c => c is Pass);
        if (canPass && bestStrength < OrderThreshold)
            return new Pass();

        return new CallTrump(bestSuit, bestStrength >= AloneThreshold);
    }

    private static GameCommand DecideDiscard(GameView view)
    {
        var trump = view.Trump!.Value;
        // Discard the least valuable card; keeping trump and high cards.
        Card worst = view.YourHand[0];
        double worstValue = double.PositiveInfinity;
        foreach (var card in view.YourHand)
        {
            double value = KeepValue(card, trump);
            if (value < worstValue)
            {
                worstValue = value;
                worst = card;
            }
        }
        return new Discard(worst);
    }

    // ---- play ----

    private static GameCommand DecidePlay(GameView view)
    {
        var trump = view.Trump!.Value;
        var plays = view.LegalCommands.OfType<PlayCard>().Select(p => p.Card).ToList();

        // Leading: lead our strongest card.
        if (view.CurrentTrick.Count == 0)
        {
            var lead = plays.OrderByDescending(c => TrumpRules.TrickStrength(c, trump, TrumpRules.EffectiveSuit(c, trump))).First();
            return new PlayCard(lead);
        }

        var led = TrumpRules.LedSuit(view.CurrentTrick[0].Card, trump);

        // Who is winning the trick right now?
        PlayedCard best = view.CurrentTrick[0];
        int bestStrength = TrumpRules.TrickStrength(best.Card, trump, led);
        foreach (var pc in view.CurrentTrick)
        {
            int strength = TrumpRules.TrickStrength(pc.Card, trump, led);
            if (strength > bestStrength)
            {
                bestStrength = strength;
                best = pc;
            }
        }

        bool partnerWinning = best.Seat == view.Viewer.Partner();
        if (partnerWinning)
            return new PlayCard(LowestThrow(plays, trump)); // partner has it — don't waste a card

        // Try to win as cheaply as possible.
        var winners = plays
            .Where(c => TrumpRules.TrickStrength(c, trump, led) > bestStrength)
            .OrderBy(c => TrumpRules.TrickStrength(c, trump, led))
            .ToList();
        if (winners.Count > 0)
            return new PlayCard(winners[0]);

        // Can't win — throw the lowest-value card.
        return new PlayCard(LowestThrow(plays, trump));
    }

    // ---- evaluation helpers ----

    /// <summary>Rough strength of a hand if <paramref name="trump"/> were trump.</summary>
    public static double TrumpStrength(IReadOnlyList<Card> hand, Suit trump)
    {
        double s = 0;
        foreach (var card in hand)
        {
            if (TrumpRules.IsRightBower(card, trump)) s += 2.0;
            else if (TrumpRules.IsLeftBower(card, trump)) s += 1.7;
            else if (TrumpRules.IsTrump(card, trump)) s += 1.0 + ((int)card.Rank - 9) * 0.05;
            else if (card.Rank == Rank.Ace) s += 0.5; // off-suit ace
        }
        return s;
    }

    /// <summary>How much we want to keep a card (higher = keep). Trump and bowers rank highest.</summary>
    private static double KeepValue(Card card, Suit trump) =>
        TrumpRules.IsTrump(card, trump)
            ? 100 + TrumpRules.TrickStrength(card, trump, trump)
            : (int)card.Rank;

    /// <summary>The lowest-value card to sacrifice (keeps trump where possible).</summary>
    private static Card LowestThrow(IReadOnlyList<Card> plays, Suit trump) =>
        plays.OrderBy(c => KeepValue(c, trump)).First();
}
