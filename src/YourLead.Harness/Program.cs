using YourLead.Engine;
using YourLead.Engine.Ai;

// YourLead headless harness: drives full Euchre games with bots, no UI.
// Usage:
//   dotnet run                 -> one paced verbose game (pauses each hand), then a 2000-game simulation
//   dotnet run -- fast         -> one verbose game, no pauses
//   dotnet run -- sim 50000    -> just simulate N games and print aggregate stats

if (args.Length >= 2 && args[0] == "sim" && int.TryParse(args[1], out int simCount))
{
    Simulate(simCount);
    return;
}

bool paced = !(args.Length >= 1 && args[0] == "fast");

Console.WriteLine("=== YourLead — verbose sample game (4 heuristic bots) ===\n");
PlayVerbose(seed: 20260616, paced);

Console.WriteLine("\n=== Simulation: 2000 games ===\n");
Simulate(2000);

// ----------------------------------------------------------------------------

static IPlayerAgent[] MakeBots() => new IPlayerAgent[]
{
    new HeuristicBot(),
    new HeuristicBot(),
    new HeuristicBot(),
    new HeuristicBot(),
};

static void PlayVerbose(ulong seed, bool paced)
{
    var state = GameEngine.NewGame(new MatchConfig(), seed, Seat.North);
    var bots = MakeBots();

    Console.WriteLine($"Hand 1 dealt. Dealer: {state.Dealer}. Up card: {state.UpCard}");
    PrintHands(state);

    while (!state.GameOver)
    {
        var view = GameView.For(state, state.ToAct);
        var command = bots[(int)state.ToAct].Decide(view);
        var actor = state.ToAct;
        var (next, events) = GameEngine.Apply(state, command);
        foreach (var ev in events) Console.WriteLine(Describe(ev, actor));
        state = next;

        bool handBoundary = events.Any(e => e is HandStarted) || state.GameOver;
        if (paced && handBoundary)
        {
            PrintHandSummary(state);
            if (!state.GameOver)
            {
                Console.Write("-- press Enter for the next hand --");
                Console.ReadLine();
                Console.WriteLine();
            }
        }
    }

    Console.WriteLine($"\nFinal score — NS: {state.Scores[0]}, EW: {state.Scores[1]}. Winner: {state.Winner}");
}

static void Simulate(int games)
{
    int[] wins = new int[2];
    long totalHands = 0, alones = 0, euchres = 0, marches = 0;

    for (int g = 0; g < games; g++)
    {
        var state = GameEngine.NewGame(new MatchConfig(), (ulong)g * 2654435761UL + 1, (Seat)(g % 4));
        var bots = MakeBots();

        while (!state.GameOver)
        {
            var view = GameView.For(state, state.ToAct);
            var command = bots[(int)state.ToAct].Decide(view);
            var (next, events) = GameEngine.Apply(state, command);
            foreach (var ev in events)
            {
                if (ev is HandScored hs)
                {
                    if (hs.Alone) alones++;
                    if (hs.Euchred) euchres++;
                    if (hs.March) marches++;
                }
            }
            state = next;
        }

        wins[(int)state.Winner!]++;
        totalHands += state.HandNumber;
    }

    Console.WriteLine($"Games:           {games}");
    Console.WriteLine($"NS wins:         {wins[0]} ({100.0 * wins[0] / games:F1}%)");
    Console.WriteLine($"EW wins:         {wins[1]} ({100.0 * wins[1] / games:F1}%)");
    Console.WriteLine($"Avg hands/game:  {(double)totalHands / games:F1}");
    Console.WriteLine($"Alone calls:     {alones} ({(double)alones / games:F2}/game)");
    Console.WriteLine($"Euchres:         {euchres} ({(double)euchres / games:F2}/game)");
    Console.WriteLine($"Marches:         {marches} ({(double)marches / games:F2}/game)");
}

static void PrintHands(GameState s)
{
    foreach (var seat in Seats.All)
    {
        var cards = s.Hands[(int)seat]
            .OrderBy(c => c.Suit).ThenBy(c => c.Rank)
            .Select(c => c.ToString());
        Console.WriteLine($"  {seat,-5} ({seat.Team()}): {string.Join(" ", cards)}");
    }
    Console.WriteLine();
}

static void PrintHandSummary(GameState s)
{
    Console.WriteLine();
    Console.WriteLine("=========================================================");
    Console.WriteLine($" Points  — NS: {s.Scores[0]}   EW: {s.Scores[1]}");
    Console.WriteLine($" Marks   — NS: {s.Marks[0]}   EW: {s.Marks[1]}");
    Console.WriteLine($" Owned   — NS: {OwnedText(s, Team.NorthSouth)}");
    Console.WriteLine($"           EW: {OwnedText(s, Team.EastWest)}");
    Console.WriteLine("=========================================================");

    if (!s.GameOver)
    {
        PrintHands(s);
        Console.WriteLine($"Hand {s.HandNumber}. Dealer: {s.Dealer}. Up card: {s.UpCard}");
        Console.WriteLine();
    }
}

static string OwnedText(GameState s, Team team) =>
    s.OwnedUpgrades[(int)team].Count == 0
        ? "(none)"
        : string.Join(", ", s.OwnedUpgrades[(int)team]
            .Select(kv => UpgradeCatalog.Get(kv.Key).Name + (kv.Value > 1 ? $" Lv{kv.Value}" : "")));

static string Describe(GameEvent ev, Seat actor) => ev switch
{
    HandStarted e => $"-- Hand {e.HandNumber} -- dealer {e.Dealer}, up card {e.UpCard}",
    PlayerPassed e => $"   {e.Seat} passes",
    TrumpDecided e => $"   {e.Maker} makes trump {e.Trump}{(e.Alone ? " ALONE" : "")} ({(e.FromUpCard ? "ordered up" : "called")})",
    DealerPickedUp e => $"   {e.Dealer} (dealer) picks up",
    DealerDiscarded e => $"   {e.Dealer} (dealer) discards",
    BlindDiscardForced e => $"   >>> SABOTAGE: {e.Dealer}'s discard was forced at random (Blind Discard)",
    CardPlayed e => $"     {e.Seat} plays {e.Card}",
    TrickWon e => $"   -> trick {e.TrickNumber} won by {e.Winner} ({e.Team}) with {e.WinningCard}",
    HandScored e => $"   HAND SCORED: {e.ScoringTeam} +{e.Points} "
                    + $"(makers {e.Makers} took {e.MakerTricks}"
                    + $"{(e.Euchred ? ", EUCHRED" : "")}{(e.March ? ", MARCH" : "")}{(e.Alone ? ", alone" : "")})",
    ScoreUpdated e => $"   score: NS {e.NorthSouth} - EW {e.EastWest}",
    MarksAwarded e => $"   +{e.Amount} Marks -> {e.Team} ({e.Reason})",
    ShopOffered e => $"   shop: {e.Team} is offered [{string.Join(", ", e.Offer.Select(id => UpgradeCatalog.Get(id).Name))}]",
    UpgradePurchased e => $"   >>> {e.Team} buys {UpgradeCatalog.Get(e.Upgrade).Name} ({UpgradeCatalog.Get(e.Upgrade).Description})",
    ShopSkipped e => $"   {e.Team} skips the shop",
    GameEnded e => $"   *** GAME OVER: {e.Winner} wins ***",
    _ => $"   {ev}",
};
