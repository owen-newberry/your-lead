using YourLead.Engine;
using YourLead.Engine.Ai;

namespace YourLead.Engine.Tests;

public class EngineTests
{
    // ---------- trick resolution ----------

    [Fact]
    public void TrickWinner_LeftBower_BeatsAceOfTrump()
    {
        var trump = Suit.Spades;
        var trick = new List<PlayedCard>
        {
            new(Seat.North, new Card(Suit.Spades, Rank.Ace)),   // led trump
            new(Seat.East, new Card(Suit.Clubs, Rank.Jack)),    // left bower (trump)
            new(Seat.South, new Card(Suit.Spades, Rank.King)),
            new(Seat.West, new Card(Suit.Hearts, Rank.Ace)),    // off-suit
        };
        Assert.Equal(Seat.East, GameEngine.TrickWinner(trick, trump));
    }

    [Fact]
    public void TrickWinner_HighestOfLedSuit_WhenNoTrump()
    {
        var trump = Suit.Spades;
        var trick = new List<PlayedCard>
        {
            new(Seat.North, new Card(Suit.Hearts, Rank.Ten)),
            new(Seat.East, new Card(Suit.Hearts, Rank.Ace)),
            new(Seat.South, new Card(Suit.Diamonds, Rank.Ace)), // off-suit, can't win
            new(Seat.West, new Card(Suit.Hearts, Rank.King)),
        };
        Assert.Equal(Seat.East, GameEngine.TrickWinner(trick, trump));
    }

    // ---------- follow-suit legality ----------

    [Fact]
    public void LegalPlays_MustFollowLedSuit_WhenAble()
    {
        var s = NewPlayingState(trump: Suit.Spades);
        s.Hands[(int)Seat.East] = new()
        {
            new Card(Suit.Hearts, Rank.Nine),
            new Card(Suit.Clubs, Rank.Ace),
        };
        s.CurrentTrick = new() { new PlayedCard(Seat.North, new Card(Suit.Hearts, Rank.King)) };
        s.ToAct = Seat.East;

        var legal = GameEngine.LegalPlays(s, Seat.East);
        Assert.Single(legal);
        Assert.Equal(new Card(Suit.Hearts, Rank.Nine), legal[0]);
    }

    [Fact]
    public void LegalPlays_LeftBower_DoesNotCountAsItsPrintedSuit_ForFollowing()
    {
        // Trump Clubs => Jack of Spades is the left bower (effectively a Club, not a Spade).
        var s = NewPlayingState(trump: Suit.Clubs);
        s.Hands[(int)Seat.East] = new()
        {
            new Card(Suit.Spades, Rank.Jack), // left bower => trump, NOT a spade
            new Card(Suit.Hearts, Rank.Ten),
        };
        s.CurrentTrick = new() { new PlayedCard(Seat.North, new Card(Suit.Spades, Rank.King)) }; // led spades
        s.ToAct = Seat.East;

        // East has no true spade, so anything is legal.
        var legal = GameEngine.LegalPlays(s, Seat.East);
        Assert.Equal(2, legal.Count);
    }

    // ---------- full-game invariants ----------

    [Fact]
    public void FullGames_AlwaysTerminate_WithAValidWinner()
    {
        for (int seed = 0; seed < 300; seed++)
        {
            var state = PlayOut((ulong)seed);

            Assert.True(state.GameOver);
            Assert.NotNull(state.Winner);
            // Fixed-hands format: the scheduled hands were played and the winner leads on points.
            int w = (int)state.Winner!.Value;
            int l = (int)state.Winner!.Value.Other();
            Assert.True(state.HandNumber >= state.Config.HandsToPlay, $"Too few hands: {state.HandNumber}");
            Assert.True(state.HandNumber < 200, $"Unreasonable hand count: {state.HandNumber}");
            Assert.True(state.Scores[w] > state.Scores[l], "Winner should lead on cumulative points.");
        }
    }

    [Fact]
    public void RaceToPoints_Format_EndsWhenATeamReachesTarget()
    {
        var config = new MatchConfig(MatchFormat.RaceToPoints, PointsToWin: 10);
        var state = GameEngine.NewGame(config, seed: 999, Seat.North);
        var bots = new IPlayerAgent[]
        {
            new HeuristicBot(), new HeuristicBot(), new HeuristicBot(), new HeuristicBot(),
        };

        int guard = 0;
        while (!state.GameOver)
        {
            var view = GameView.For(state, state.ToAct);
            (state, _) = GameEngine.Apply(state, bots[(int)state.ToAct].Decide(view));
            if (++guard > 100_000) throw new Exception("Game failed to terminate.");
        }

        Assert.True(state.Scores[(int)state.Winner!.Value] >= 10);
    }

    [Fact]
    public void SameSeed_ProducesIdenticalOutcome()
    {
        var a = PlayOut(12345);
        var b = PlayOut(12345);

        Assert.Equal(a.Scores[0], b.Scores[0]);
        Assert.Equal(a.Scores[1], b.Scores[1]);
        Assert.Equal(a.Winner, b.Winner);
        Assert.Equal(a.HandNumber, b.HandNumber);
    }

    // ---------- hidden information ----------

    [Fact]
    public void GameView_RevealsOnlyTheViewersHand()
    {
        var state = GameEngine.NewGame(new MatchConfig(), seed: 777, Seat.North);
        var view = GameView.For(state, Seat.East);

        Assert.Equal(5, view.YourHand.Count);
        Assert.Equal(3, view.OpponentCardCounts.Count); // the other three seats
        foreach (var count in view.OpponentCardCounts.Values)
            Assert.Equal(5, count);
    }

    [Fact]
    public void GameView_OnlyActingPlayerGetsLegalCommands()
    {
        var state = GameEngine.NewGame(new MatchConfig(), seed: 9, Seat.North);
        var acting = state.ToAct;
        var other = acting.Partner();

        Assert.NotEmpty(GameView.For(state, acting).LegalCommands);
        Assert.Empty(GameView.For(state, other).LegalCommands);
    }

    // ---------- helpers ----------

    private static GameState NewPlayingState(Suit trump) => new()
    {
        Config = new MatchConfig(),
        Phase = Phase.Playing,
        Trump = trump,
        Maker = Seat.North,
    };

    private static GameState PlayOut(ulong seed)
    {
        var state = GameEngine.NewGame(new MatchConfig(), seed, Seat.North);
        var bots = new IPlayerAgent[]
        {
            new HeuristicBot(), new HeuristicBot(), new HeuristicBot(), new HeuristicBot(),
        };

        int guard = 0;
        while (!state.GameOver)
        {
            var view = GameView.For(state, state.ToAct);
            var command = bots[(int)state.ToAct].Decide(view);
            (state, _) = GameEngine.Apply(state, command);
            if (++guard > 100_000) throw new Exception("Game failed to terminate.");
        }
        return state;
    }
}
