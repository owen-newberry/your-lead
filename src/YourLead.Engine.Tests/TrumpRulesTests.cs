using YourLead.Engine;

namespace YourLead.Engine.Tests;

public class TrumpRulesTests
{
    [Fact]
    public void RightBower_IsHighestTrump()
    {
        // With Spades trump, Jack of Spades is the right bower.
        var js = new Card(Suit.Spades, Rank.Jack);
        Assert.True(TrumpRules.IsRightBower(js, Suit.Spades));
        Assert.True(TrumpRules.IsTrump(js, Suit.Spades));
    }

    [Fact]
    public void LeftBower_CountsAsTrump_NotItsPrintedSuit()
    {
        // With Spades trump, Jack of Clubs (same color) is the left bower and is trump.
        var jc = new Card(Suit.Clubs, Rank.Jack);
        Assert.True(TrumpRules.IsLeftBower(jc, Suit.Spades));
        Assert.True(TrumpRules.IsTrump(jc, Suit.Spades));
        Assert.Equal(Suit.Spades, TrumpRules.EffectiveSuit(jc, Suit.Spades));
    }

    [Fact]
    public void LeftBower_RanksBelowRight_AboveAceOfTrump()
    {
        var trump = Suit.Hearts;
        int right = TrumpRules.TrickStrength(new Card(Suit.Hearts, Rank.Jack), trump, trump);
        int left = TrumpRules.TrickStrength(new Card(Suit.Diamonds, Rank.Jack), trump, trump);
        int aceTrump = TrumpRules.TrickStrength(new Card(Suit.Hearts, Rank.Ace), trump, trump);

        Assert.True(right > left);
        Assert.True(left > aceTrump);
    }

    [Fact]
    public void AnyTrump_BeatsAnyNonTrump()
    {
        var trump = Suit.Clubs;
        // Led hearts: Ace of Hearts is the best non-trump, lowest trump is 9 of Clubs.
        int aceLed = TrumpRules.TrickStrength(new Card(Suit.Hearts, Rank.Ace), trump, ledSuit: Suit.Hearts);
        int lowTrump = TrumpRules.TrickStrength(new Card(Suit.Clubs, Rank.Nine), trump, ledSuit: Suit.Hearts);
        Assert.True(lowTrump > aceLed);
    }

    [Fact]
    public void OffSuit_OffTrump_CannotWin()
    {
        var trump = Suit.Clubs;
        // Led hearts; a spade that is neither trump nor led scores below any led card.
        int offSuit = TrumpRules.TrickStrength(new Card(Suit.Spades, Rank.Ace), trump, ledSuit: Suit.Hearts);
        int lowLed = TrumpRules.TrickStrength(new Card(Suit.Hearts, Rank.Nine), trump, ledSuit: Suit.Hearts);
        Assert.True(offSuit < lowLed);
    }

    [Fact]
    public void LeadingLeftBower_EstablishesTrumpAsLedSuit()
    {
        var trump = Suit.Spades;
        var leftBower = new Card(Suit.Clubs, Rank.Jack);
        Assert.Equal(Suit.Spades, TrumpRules.LedSuit(leftBower, trump));
    }
}
