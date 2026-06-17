namespace YourLead.Engine;

/// <summary>
/// All trump-aware card logic lives here. The single most important Euchre subtlety
/// is the Left Bower (the Jack of the same color as trump): it counts as a trump card,
/// not as a card of its printed suit. Centralizing that here keeps the rest of the
/// engine honest.
/// </summary>
public static class TrumpRules
{
    /// <summary>The suit of the same color (Clubs↔Spades, Diamonds↔Hearts).</summary>
    public static Suit SameColor(Suit suit) => suit switch
    {
        Suit.Clubs => Suit.Spades,
        Suit.Spades => Suit.Clubs,
        Suit.Diamonds => Suit.Hearts,
        Suit.Hearts => Suit.Diamonds,
        _ => suit,
    };

    public static bool IsRightBower(Card card, Suit trump) =>
        card.Rank == Rank.Jack && card.Suit == trump;

    public static bool IsLeftBower(Card card, Suit trump) =>
        card.Rank == Rank.Jack && card.Suit == SameColor(trump);

    /// <summary>
    /// The card's effective suit for the purpose of following suit and winning tricks.
    /// The Left Bower's effective suit is trump.
    /// </summary>
    public static Suit EffectiveSuit(Card card, Suit trump) =>
        IsLeftBower(card, trump) ? trump : card.Suit;

    public static bool IsTrump(Card card, Suit trump) =>
        EffectiveSuit(card, trump) == trump;

    /// <summary>
    /// A comparable strength for a card *within the context of a single trick*: which
    /// suit is trump and which suit was led. Higher beats lower. Cards that can neither
    /// follow the led suit nor trump score below any contender and can never win.
    /// </summary>
    public static int TrickStrength(Card card, Suit trump, Suit ledSuit)
    {
        if (IsTrump(card, trump))
        {
            if (IsRightBower(card, trump)) return 1000;
            if (IsLeftBower(card, trump)) return 900;
            return 800 + (int)card.Rank; // A=814 … 9=809, all below the bowers
        }

        if (EffectiveSuit(card, trump) == ledSuit)
            return (int)card.Rank; // 9..14, all below any trump

        return -1; // off-suit, off-trump: cannot win the trick
    }

    /// <summary>The effective suit that a lead establishes (handles leading the Left Bower).</summary>
    public static Suit LedSuit(Card leadCard, Suit trump) => EffectiveSuit(leadCard, trump);
}
