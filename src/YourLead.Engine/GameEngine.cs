namespace YourLead.Engine;

/// <summary>
/// The pure, deterministic rules engine. Every state transition flows through
/// <see cref="Apply"/>: clone the state, mutate the clone, return it with the events that
/// occurred. No I/O, no clocks, no ambient randomness — the same code runs on the
/// authoritative server, in client prediction, inside bot search, and in tests.
/// </summary>
public static class GameEngine
{
    // ---------- construction ----------

    public static List<Card> BuildDeck()
    {
        var deck = new List<Card>(24);
        foreach (var suit in new[] { Suit.Clubs, Suit.Diamonds, Suit.Hearts, Suit.Spades })
            foreach (var rank in new[] { Rank.Nine, Rank.Ten, Rank.Jack, Rank.Queen, Rank.King, Rank.Ace })
                deck.Add(new Card(suit, rank));
        return deck;
    }

    public static GameState NewGame(MatchConfig config, ulong seed, Seat firstDealer = Seat.North)
    {
        var state = new GameState
        {
            Config = config,
            Rng = new DeterministicRng(seed),
            Dealer = firstDealer,
        };
        StartHand(state, new List<GameEvent>());
        return state;
    }

    // ---------- legality ----------

    /// <summary>Every command the player to act may legally issue right now.</summary>
    public static IReadOnlyList<GameCommand> LegalCommands(GameState s)
    {
        var list = new List<GameCommand>();
        switch (s.Phase)
        {
            case Phase.BiddingRound1:
                list.Add(new Pass());
                list.Add(new OrderUp(false));
                list.Add(new OrderUp(true));
                break;

            case Phase.BiddingRound2:
                var forbidden = s.UpCard!.Value.Suit;
                bool silenced = s.SilencedTeams.Contains(s.ToAct.Team());
                bool mustCall = !silenced && s.Config.StickTheDealer && s.ToAct == s.Dealer;
                if (!mustCall) list.Add(new Pass());
                if (!silenced)
                {
                    foreach (var suit in new[] { Suit.Clubs, Suit.Diamonds, Suit.Hearts, Suit.Spades })
                    {
                        if (suit == forbidden) continue;
                        list.Add(new CallTrump(suit, false));
                        list.Add(new CallTrump(suit, true));
                    }
                }
                break;

            case Phase.DealerDiscard:
                foreach (var card in s.Hands[(int)s.Dealer])
                    list.Add(new Discard(card));
                break;

            case Phase.Playing:
                foreach (var card in LegalPlays(s, s.ToAct))
                    list.Add(new PlayCard(card));
                break;

            case Phase.Shop:
                var actingTeam = s.ShopTeamToAct!.Value;
                list.Add(new BuyUpgrade(null)); // skip / done
                foreach (var id in s.ShopOffer!)
                {
                    int level = s.Level(actingTeam, id);
                    if (level >= UpgradeCatalog.MaxLevel(id)) continue;
                    if (s.Marks[(int)actingTeam] >= UpgradeCatalog.PurchaseCost(id, s.HandNumber, level))
                        list.Add(new BuyUpgrade(id));
                }
                if (s.Marks[(int)actingTeam] >= RerollCost(s))
                    list.Add(new RerollShop());
                break;
        }
        return list;
    }

    public static bool IsLegal(GameState s, GameCommand command) =>
        LegalCommands(s).Contains(command);

    /// <summary>The cards <paramref name="seat"/> may legally play (follow-suit enforced).</summary>
    public static IReadOnlyList<Card> LegalPlays(GameState s, Seat seat)
    {
        var hand = s.Hands[(int)seat];
        if (s.CurrentTrick.Count == 0) return hand;

        var trump = s.Trump!.Value;
        var led = TrumpRules.LedSuit(s.CurrentTrick[0].Card, trump);
        var following = hand.Where(c => TrumpRules.EffectiveSuit(c, trump) == led).ToList();
        return following.Count > 0 ? following : hand;
    }

    // ---------- the reducer ----------

    public static (GameState State, IReadOnlyList<GameEvent> Events) Apply(GameState input, GameCommand command)
    {
        if (input.GameOver) throw new InvalidOperationException("The game is over.");

        var s = input.Clone();
        var events = new List<GameEvent>();

        switch (s.Phase)
        {
            case Phase.BiddingRound1: ApplyBiddingRound1(s, command, events); break;
            case Phase.BiddingRound2: ApplyBiddingRound2(s, command, events); break;
            case Phase.DealerDiscard: ApplyDiscard(s, command, events); break;
            case Phase.Playing: ApplyPlay(s, command, events); break;
            case Phase.Shop: ApplyShop(s, command, events); break;
            default: throw new InvalidOperationException($"No commands are legal in phase {s.Phase}.");
        }

        return (s, events);
    }

    // ---------- phase handlers ----------

    private static void ApplyBiddingRound1(GameState s, GameCommand command, List<GameEvent> events)
    {
        switch (command)
        {
            case Pass:
                events.Add(new PlayerPassed(s.ToAct));
                s.BidsThisRound++;
                if (s.BidsThisRound == 4)
                {
                    // All four passed the turned card. Move to round 2; the up card is
                    // turned down but its suit stays forbidden.
                    s.Phase = Phase.BiddingRound2;
                    s.BidsThisRound = 0;
                    s.ToAct = s.Dealer.Next();
                }
                else
                {
                    s.ToAct = s.ToAct.Next();
                }
                break;

            case OrderUp orderUp:
                var trump = s.UpCard!.Value.Suit;
                s.Trump = trump;
                s.Maker = s.ToAct;
                if (orderUp.Alone) s.AlonePlayer = s.ToAct;
                events.Add(new TrumpDecided(s.ToAct, trump, orderUp.Alone, FromUpCard: true));

                // The dealer takes the turned card into hand and must discard.
                s.Hands[(int)s.Dealer].Add(s.UpCard.Value);
                s.UpCard = null;
                events.Add(new DealerPickedUp(s.Dealer));

                if (s.BlindDiscardTargets.Contains(s.Dealer.Team()))
                {
                    // "Blind Discard" sabotage: no choice — a random card goes.
                    var dealerHand = s.Hands[(int)s.Dealer];
                    var forced = dealerHand[s.Rng.Next(dealerHand.Count)];
                    dealerHand.Remove(forced);
                    events.Add(new DealerDiscarded(s.Dealer));
                    events.Add(new BlindDiscardForced(s.Dealer));
                    BeginPlay(s);
                }
                else
                {
                    s.Phase = Phase.DealerDiscard;
                    s.ToAct = s.Dealer;
                }
                break;

            default:
                throw Illegal(command, s.Phase);
        }
    }

    private static void ApplyBiddingRound2(GameState s, GameCommand command, List<GameEvent> events)
    {
        var forbidden = s.UpCard!.Value.Suit;

        switch (command)
        {
            case Pass:
                bool silenced = s.SilencedTeams.Contains(s.ToAct.Team());
                if (!silenced && s.Config.StickTheDealer && s.ToAct == s.Dealer)
                    throw Illegal(command, s.Phase); // dealer is stuck and must call

                events.Add(new PlayerPassed(s.ToAct));
                s.BidsThisRound++;
                if (s.BidsThisRound == 4)
                {
                    // Everyone passed twice (only possible without stick-the-dealer):
                    // throw the hand in and redeal with the next dealer.
                    AdvanceDealerAndDeal(s, events);
                }
                else
                {
                    s.ToAct = s.ToAct.Next();
                }
                break;

            case CallTrump call:
                if (call.Suit == forbidden)
                    throw Illegal(command, s.Phase);
                s.Trump = call.Suit;
                s.Maker = s.ToAct;
                if (call.Alone) s.AlonePlayer = s.ToAct;
                s.UpCard = null;
                events.Add(new TrumpDecided(s.ToAct, call.Suit, call.Alone, FromUpCard: false));
                BeginPlay(s);
                break;

            default:
                throw Illegal(command, s.Phase);
        }
    }

    private static void ApplyDiscard(GameState s, GameCommand command, List<GameEvent> events)
    {
        if (command is not Discard discard)
            throw Illegal(command, s.Phase);

        var dealerHand = s.Hands[(int)s.Dealer];
        if (!dealerHand.Remove(discard.Card))
            throw new InvalidOperationException($"Dealer cannot discard {discard.Card}; not in hand.");

        events.Add(new DealerDiscarded(s.Dealer));
        BeginPlay(s);
    }

    private static void ApplyPlay(GameState s, GameCommand command, List<GameEvent> events)
    {
        if (command is not PlayCard play)
            throw Illegal(command, s.Phase);

        if (!LegalPlays(s, s.ToAct).Contains(play.Card))
            throw new InvalidOperationException($"{s.ToAct} cannot play {play.Card} (must follow suit).");

        s.Hands[(int)s.ToAct].Remove(play.Card);
        s.CurrentTrick.Add(new PlayedCard(s.ToAct, play.Card));
        events.Add(new CardPlayed(s.ToAct, play.Card));

        int activePlayers = s.IsAlone ? 3 : 4;
        if (s.CurrentTrick.Count < activePlayers)
        {
            s.ToAct = s.NextActive(s.ToAct);
            return;
        }

        // Trick complete: resolve the winner.
        var winner = TrickWinner(s.CurrentTrick, s.Trump!.Value);
        var winningCard = s.CurrentTrick.First(pc => pc.Seat == winner).Card;
        var winningTeam = winner.Team();
        s.TricksWon[(int)winningTeam]++;
        s.TricksPlayed++;
        s.CurrentTrick = new List<PlayedCard>();
        events.Add(new TrickWon(winner, winningTeam, s.TricksPlayed, winningCard));

        // Marks economy (DESIGN.md §4.1): +1 per trick, +1 more if won with a bower,
        // each amplified by that team's permanent Trinkets.
        int trickMarks = 1;
        trickMarks += s.Level(winningTeam, UpgradeId.TrickHoarder);

        bool wonWithBower = TrumpRules.IsRightBower(winningCard, s.Trump.Value)
            || TrumpRules.IsLeftBower(winningCard, s.Trump.Value);
        if (wonWithBower)
        {
            trickMarks++;
            trickMarks += s.Level(winningTeam, UpgradeId.BowerBonus);
        }
        if (TrumpRules.IsTrump(winningCard, s.Trump.Value))
            trickMarks += s.Level(winningTeam, UpgradeId.Sharpshooter);
        Award(s, winningTeam, trickMarks, wonWithBower ? "trick won with a bower" : "trick won", events);

        if (s.TricksPlayed == 5)
        {
            ScoreHand(s, events);
        }
        else
        {
            s.TrickLeader = winner;
            s.ToAct = winner; // the trick winner leads next — "your lead"
        }
    }

    // ---------- helpers ----------

    private static void BeginPlay(GameState s)
    {
        s.Phase = Phase.Playing;
        s.CurrentTrick = new List<PlayedCard>();
        s.TricksPlayed = 0;
        s.TrickLeader = s.NextActive(s.Dealer); // player to the dealer's left leads first
        s.ToAct = s.TrickLeader;
    }

    /// <summary>The winning seat of a completed trick.</summary>
    public static Seat TrickWinner(IReadOnlyList<PlayedCard> trick, Suit trump)
    {
        var led = TrumpRules.LedSuit(trick[0].Card, trump);
        var best = trick[0];
        int bestStrength = TrumpRules.TrickStrength(best.Card, trump, led);
        for (int i = 1; i < trick.Count; i++)
        {
            int strength = TrumpRules.TrickStrength(trick[i].Card, trump, led);
            if (strength > bestStrength)
            {
                bestStrength = strength;
                best = trick[i];
            }
        }
        return best.Seat;
    }

    private static void ScoreHand(GameState s, List<GameEvent> events)
    {
        var makers = s.Maker!.Value.Team();
        int makerTricks = s.TricksWon[(int)makers];
        bool euchred = makerTricks < 3;
        bool march = makerTricks == 5;
        bool alone = s.IsAlone;

        Team scoringTeam;
        int points;
        if (euchred)
        {
            scoringTeam = makers.Other();
            points = 2;
        }
        else if (march)
        {
            scoringTeam = makers;
            points = alone ? 4 : 2;
        }
        else
        {
            scoringTeam = makers;
            points = 1;
        }

        s.Scores[(int)scoringTeam] += points;
        events.Add(new HandScored(makers, scoringTeam, points, makerTricks, euchred, march, alone));
        events.Add(new ScoreUpdated(s.Scores[0], s.Scores[1]));

        if (march) Award(s, makers, 2, "march", events);
        if (alone && !euchred) Award(s, makers, 3, "went alone, succeeded", events);
        if (euchred) Award(s, scoringTeam, 3, "euchre", events); // scoringTeam == defenders here
        Award(s, scoringTeam.Other(), 1, "losing-side consolation", events);

        // Permanent self-build trinkets (DESIGN.md §4.2), scaled by their level.
        var handLoser = scoringTeam.Other();
        if (!euchred && s.Level(makers, UpgradeId.CallersEdge) is > 0 and var ce)
            Award(s, makers, 2 * ce, "Caller's Edge", events);
        if (euchred && s.Level(scoringTeam, UpgradeId.Spoiler) is > 0 and var sp)
            Award(s, scoringTeam, 2 * sp, "Spoiler", events);
        if (march && alone && !euchred && s.Level(makers, UpgradeId.LonerBounty) is > 0 and var lb)
            Award(s, makers, 3 * lb, "Loner's Bounty", events);
        if (s.Level(scoringTeam, UpgradeId.TipJar) is > 0 and var tj)
            Award(s, scoringTeam, 1 * tj, "Tip Jar", events);
        if (s.Level(handLoser, UpgradeId.Sandbagger) is > 0 and var sb)
            Award(s, handLoser, 1 * sb, "Sandbagger", events);

        // Patron pays both teams that own it, every hand.
        foreach (var t in new[] { Team.NorthSouth, Team.EastWest })
            if (s.Level(t, UpgradeId.Patron) is > 0 and var pa)
                Award(s, t, pa, "Patron", events);

        if (IsMatchOver(s))
        {
            // Winner is whoever leads on cumulative points (guaranteed un-tied here).
            var winner = s.Scores[0] >= s.Scores[1] ? Team.NorthSouth : Team.EastWest;
            s.GameOver = true;
            s.Winner = winner;
            s.Phase = Phase.GameOver;
            events.Add(new GameEnded(winner));
            return;
        }

        EnterShop(s, events);
    }

    /// <summary>
    /// Has the match been decided? For <see cref="MatchFormat.FixedHands"/> the scheduled
    /// hands must be played AND the score must not be tied — a tie triggers sudden-death
    /// hands (each hand awards points to exactly one team, so a tie always breaks next hand).
    /// </summary>
    private static bool IsMatchOver(GameState s) => s.Config.Format switch
    {
        MatchFormat.RaceToPoints => s.Scores[0] >= s.Config.PointsToWin || s.Scores[1] >= s.Config.PointsToWin,
        _ => s.HandNumber >= s.Config.HandsToPlay && s.Scores[0] != s.Scores[1],
    };

    private static void Award(GameState s, Team team, int amount, string reason, List<GameEvent> events)
    {
        s.Marks[(int)team] += amount;
        events.Add(new MarksAwarded(team, amount, reason));
    }

    // ---------- shop (roguelike layer, DESIGN.md §4.3) ----------

    private static void EnterShop(GameState s, List<GameEvent> events)
    {
        // One-round effects (Silence, Blind Discard, Kitty Peek) only cover the hand that
        // was just played; clear them before this shop hands out new ones.
        s.SilencedTeams.Clear();
        s.BlindDiscardTargets.Clear();
        s.KittyPeekTeams.Clear();

        // Shop order rotates with the dealer: the dealer's team shops first.
        var first = s.Dealer.Team();
        s.Phase = Phase.Shop;
        s.ShopFirstDone = false;
        s.ShopRerolls = 0;
        s.ShopTeamToAct = first;
        s.ShopOffer = GenerateOffer(s, first);
        s.ToAct = ShopActor(first);
        events.Add(new ShopOffered(first, s.ShopOffer));
    }

    /// <summary>The seat that acts on behalf of a team in the shop (its lower seat index).</summary>
    private static Seat ShopActor(Team team) => team == Team.NorthSouth ? Seat.North : Seat.East;

    /// <summary>The Marks cost of the next reroll for the current shopping team (1, then 2, …).</summary>
    public static int RerollCost(GameState s) => s.ShopRerolls + 1;

    private static void ApplyShop(GameState s, GameCommand command, List<GameEvent> events)
    {
        var team = s.ShopTeamToAct!.Value;

        // Reroll: pay the ramping cost, replace the offer, and stay on this team.
        if (command is RerollShop)
        {
            int cost = RerollCost(s);
            if (s.Marks[(int)team] < cost)
                throw new InvalidOperationException($"{team} cannot afford a reroll ({cost} Marks).");
            s.Marks[(int)team] -= cost;
            s.ShopRerolls++;
            s.ShopOffer = GenerateOffer(s, team);
            events.Add(new ShopRerolled(team, cost));
            events.Add(new ShopOffered(team, s.ShopOffer));
            return;
        }

        if (command is not BuyUpgrade buy)
            throw Illegal(command, s.Phase);

        // A buy keeps the team in the shop (buy as many as you can afford). Only the "skip"
        // command (BuyUpgrade with null) ends a team's turn and passes the shop on.
        if (buy.Id is { } id)
        {
            if (s.ShopOffer is null || !s.ShopOffer.Contains(id))
                throw new InvalidOperationException($"{id} was not offered to {team}.");

            var def = UpgradeCatalog.Get(id);
            int level = s.Level(team, id);
            if (level >= UpgradeCatalog.MaxLevel(id))
                throw new InvalidOperationException($"{team}'s {id} is already at max level.");
            int cost = UpgradeCatalog.PurchaseCost(id, s.HandNumber, level);
            if (s.Marks[(int)team] < cost)
                throw new InvalidOperationException($"{team} cannot afford {id} ({cost} Marks).");

            s.Marks[(int)team] -= cost;
            ApplyUpgradeEffect(s, team, def, events);
            events.Add(new UpgradePurchased(team, id));

            // Remove it from this visit's offer; the team may keep buying the rest.
            s.ShopOffer = s.ShopOffer!.Where(x => x != id).ToArray();
            return;
        }

        // Skip / Done — advance. The dealer's team shopped first; hand off, then deal.
        events.Add(new ShopSkipped(team));
        if (!s.ShopFirstDone)
        {
            s.ShopFirstDone = true;
            s.ShopRerolls = 0;
            var next = team.Other();
            s.ShopTeamToAct = next;
            s.ShopOffer = GenerateOffer(s, next);
            s.ToAct = ShopActor(next);
            events.Add(new ShopOffered(next, s.ShopOffer));
        }
        else
        {
            s.ShopTeamToAct = null;
            s.ShopOffer = null;
            AdvanceDealerAndDeal(s, events);
        }
    }

    private static void ApplyUpgradeEffect(GameState s, Team buyer, UpgradeDef def, List<GameEvent> events)
    {
        switch (def.Id)
        {
            // Permanent trinkets level up (re-buying raises the level and the effect).
            case UpgradeId.BowerBonus:
            case UpgradeId.TrickHoarder:
            case UpgradeId.CallersEdge:
            case UpgradeId.Spoiler:
            case UpgradeId.LonerBounty:
            case UpgradeId.TipJar:
            case UpgradeId.Sandbagger:
            case UpgradeId.Sharpshooter:
            case UpgradeId.Patron:
                s.OwnedUpgrades[(int)buyer][def.Id] = s.Level(buyer, def.Id) + 1;
                break;
            case UpgradeId.KittyPeek:
                s.KittyPeekTeams.Add(buyer);
                break;
            case UpgradeId.Silence:
                s.SilencedTeams.Add(buyer.Other());
                break;
            case UpgradeId.BlindDiscard:
                s.BlindDiscardTargets.Add(buyer.Other());
                break;
            case UpgradeId.Thief:
                int steal = Math.Min(2, s.Marks[(int)buyer.Other()]);
                if (steal > 0)
                {
                    s.Marks[(int)buyer.Other()] -= steal;
                    Award(s, buyer, steal, "Thief", events);
                }
                break;
        }
    }

    private static UpgradeId[] GenerateOffer(GameState s, Team team)
    {
        // Offer one-round tactics always, and permanents the team hasn't maxed (so they can level up).
        var pool = UpgradeCatalog.All
            .Where(u => s.Level(team, u.Id) < UpgradeCatalog.MaxLevel(u.Id))
            .Select(u => u.Id)
            .ToList();

        var offer = new List<UpgradeId>();
        int count = Math.Min(3, pool.Count);
        for (int i = 0; i < count; i++)
        {
            int idx = s.Rng.Next(pool.Count);
            offer.Add(pool[idx]);
            pool.RemoveAt(idx);
        }
        return offer.ToArray();
    }

    private static void AdvanceDealerAndDeal(GameState s, List<GameEvent> events)
    {
        s.Dealer = s.Dealer.Next();
        StartHand(s, events);
    }

    private static void StartHand(GameState s, List<GameEvent> events)
    {
        s.HandNumber++;
        s.Phase = Phase.BiddingRound1;
        s.Trump = null;
        s.Maker = null;
        s.AlonePlayer = null;
        s.BidsThisRound = 0;
        s.TricksWon = new int[2];
        s.TricksPlayed = 0;
        s.CurrentTrick = new List<PlayedCard>();

        var deck = BuildDeck();
        s.Rng.Shuffle(deck);
        for (int seat = 0; seat < 4; seat++)
            s.Hands[seat] = deck.GetRange(seat * 5, 5);
        s.UpCard = deck[20];
        s.Kitty = deck.GetRange(21, 3);

        s.ToAct = s.Dealer.Next(); // player to the dealer's left bids first
        events.Add(new HandStarted(s.HandNumber, s.Dealer, s.UpCard.Value));
    }

    private static InvalidOperationException Illegal(GameCommand command, Phase phase) =>
        new($"Command {command.GetType().Name} is not legal in phase {phase}.");
}
