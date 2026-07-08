using System.Net.WebSockets;
using System.Text.Json;
using YourLead.Engine;
using YourLead.Engine.Ai;

namespace YourLead.Server;

/// <summary>
/// One match room. Holds the single authoritative <see cref="GameState"/>, fills empty
/// seats with bots, drives bot turns server-side, and pushes each human a redacted
/// <see cref="GameView"/>. All state changes happen under a single async gate so the
/// engine is only ever touched one command at a time.
/// </summary>
public sealed class GameRoom
{
    // A beat between bot plays so humans can follow. Override with YL_BOT_DELAY_MS (e.g. for fast tests).
    private static readonly int BotDelayMs =
        int.TryParse(Environment.GetEnvironmentVariable("YL_BOT_DELAY_MS"), out var ms) ? ms : 1600;

    // How long the completed four-card trick lingers on screen before it clears. YL_TRICK_LINGER_MS.
    private static readonly int TrickLingerMs =
        int.TryParse(Environment.GetEnvironmentVariable("YL_TRICK_LINGER_MS"), out var t) ? t : 1700;

    // A human who doesn't act within this many seconds gets auto-played. Override with YL_IDLE_SECONDS.
    private static readonly double IdleSeconds =
        double.TryParse(Environment.GetEnvironmentVariable("YL_IDLE_SECONDS"), out var s) ? s : 30;

    private sealed class Player
    {
        public required Seat Seat;
        public string Name = "";
        public WebSocket? Socket;   // null => bot or disconnected
        public bool IsBot;
        public string Token = Guid.NewGuid().ToString("N"); // secret handle for rejoin
    }

    public string Code { get; }

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Player?[] _players = new Player?[4]; // indexed by (int)Seat
    private readonly IPlayerAgent[] _bots =
    {
        new HeuristicBot(), new HeuristicBot(), new HeuristicBot(), new HeuristicBot(),
    };
    private GameState? _state;

    private CancellationTokenSource? _idleCts;
    private int _turnId; // bumped each time a fresh human turn begins; guards stale idle timers

    public GameRoom(string code) => Code = code;

    public bool Started => _state is not null;
    public bool IsEmpty => _players.All(p => p is null || p.IsBot);

    // ---------- membership ----------

    /// <summary>
    /// Seat a human. If <paramref name="token"/> matches a seat in this room, that seat is
    /// reclaimed (rejoin) even mid-game; otherwise a new seat is taken if the game hasn't
    /// started. Returns null if there's no seat to give.
    /// </summary>
    public async Task<Seat?> JoinAsync(string name, string? token, WebSocket socket)
    {
        await _gate.WaitAsync();
        try
        {
            // Rejoin: reclaim the seat tied to this token.
            if (!string.IsNullOrEmpty(token))
            {
                var existing = _players.FirstOrDefault(p => p is not null && p.Token == token);
                if (existing is not null)
                {
                    existing.Socket = socket;
                    existing.IsBot = false;
                    if (!string.IsNullOrWhiteSpace(name)) existing.Name = name;

                    await SendAsync(socket, new { type = "joined", seat = existing.Seat.ToString(), room = Code, token = existing.Token });
                    await BroadcastAsync($"{existing.Name} reconnected.");
                    await BroadcastSeatsAsync();
                    await BroadcastLobbyAsync();
                    if (Started) await DriveAsync(); // re-broadcasts the board and re-arms the clock
                    return existing.Seat;
                }
            }

            if (Started) return null;
            int seatIndex = Array.FindIndex(_players, p => p is null);
            if (seatIndex < 0) return null;

            var seat = (Seat)seatIndex;
            var player = new Player { Seat = seat, Name = name, Socket = socket };
            _players[seatIndex] = player;

            await SendAsync(socket, new { type = "joined", seat = seat.ToString(), room = Code, token = player.Token });
            await BroadcastLobbyAsync();
            return seat;
        }
        finally { _gate.Release(); }
    }

    public async Task DisconnectAsync(Seat seat)
    {
        await _gate.WaitAsync();
        try
        {
            var player = _players[(int)seat];
            if (player is null) return;

            if (!Started)
            {
                _players[(int)seat] = null; // free the seat in the lobby
                await BroadcastLobbyAsync();
                return;
            }

            // Mid-game: a bot takes over so the table keeps playing. The seat (and its token)
            // are kept so the player can rejoin.
            player.Socket = null;
            player.IsBot = true;
            await BroadcastAsync($"{player.Name} disconnected — a bot takes over (they can rejoin).");
            await BroadcastSeatsAsync();
            await DriveAsync(); // in case it was their turn
        }
        finally { _gate.Release(); }
    }

    // ---------- commands from the client ----------

    public async Task StartAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (Started) return;
            for (int i = 0; i < 4; i++)
                _players[i] ??= new Player { Seat = (Seat)i, Name = $"Bot {(Seat)i}", IsBot = true };

            _state = GameEngine.NewGame(new MatchConfig(), (ulong)Random.Shared.NextInt64(), Seat.North);
            await BroadcastLobbyAsync();
            await BroadcastSeatsAsync();
            await BroadcastAsync("Game started. Good luck!");
            await BroadcastViewsAsync();
            await DriveAsync();
        }
        finally { _gate.Release(); }
    }

    public async Task CommandAsync(Seat seat, CommandDto dto)
    {
        await _gate.WaitAsync();
        try
        {
            if (_state is not GameState s || s.GameOver)
            {
                await SendErrorAsync(seat, "No game in progress.");
                return;
            }
            if (s.ToAct != seat)
            {
                await SendErrorAsync(seat, "It isn't your turn.");
                return;
            }

            GameCommand command;
            try { command = dto.ToCommand(); }
            catch (Exception ex) { await SendErrorAsync(seat, $"Bad command: {ex.Message}"); return; }

            if (!GameEngine.IsLegal(s, command))
            {
                await SendErrorAsync(seat, "That move isn't legal.");
                return;
            }

            await ApplyAndBroadcastAsync(command);
            await DriveAsync();
        }
        finally { _gate.Release(); }
    }

    // ---------- engine driving ----------

    /// <summary>
    /// Auto-resolve every move that doesn't need a human: bot seats, and forced single-option
    /// plays (e.g. the last trick, where each player has only one card). Stops on a human
    /// decision and arms the idle clock.
    /// </summary>
    private async Task DriveAsync()
    {
        while (_state is { GameOver: false } s)
        {
            var seat = s.ToAct;
            GameCommand? cmd = null;

            if (_players[(int)seat]!.IsBot)
            {
                cmd = _bots[(int)seat].Decide(GameView.For(s, seat));
            }
            else if (s.Phase == Phase.Playing)
            {
                var legal = GameEngine.LegalCommands(s);
                if (legal.Count == 1) cmd = legal[0]; // forced — play it for them
            }

            if (cmd is null) break; // a human must decide

            await ApplyAndBroadcastAsync(cmd);
            await Task.Delay(BotDelayMs);
        }

        await BroadcastViewsAsync();
        await ArmIdleTimerAsync();
    }

    private async Task ApplyAndBroadcastAsync(GameCommand command)
    {
        var preTrick = new List<PlayedCard>(_state!.CurrentTrick);
        var (next, events) = GameEngine.Apply(_state, command);
        _state = next;

        var logLines = events.Select(Describe).Where(l => l.Length > 0).ToList();
        var won = events.OfType<TrickWon>().FirstOrDefault();
        var played = events.OfType<CardPlayed>().FirstOrDefault();

        if (won is not null && played is not null)
        {
            // Linger on the full four-card trick (engine has already cleared it) so players
            // can see who won, then reveal the cleared board.
            var completed = preTrick.Append(new PlayedCard(played.Seat, played.Card)).ToList();
            await BroadcastCompletedTrickAsync(completed, won.Winner);
            foreach (var line in logLines) await BroadcastAsync(line);
            await Task.Delay(TrickLingerMs);
            await BroadcastViewsAsync();
        }
        else
        {
            await BroadcastViewsAsync();
            foreach (var line in logLines) await BroadcastAsync(line);
        }
    }

    /// <summary>Push a one-off view showing the completed trick + its winner before it clears.</summary>
    private async Task BroadcastCompletedTrickAsync(List<PlayedCard> completed, Seat winner)
    {
        if (_state is not GameState s) return;
        var trick = completed.Select(pc => new PlayedCardDto(pc.Seat.ToString(), CardDto.From(pc.Card))).ToList();
        foreach (var player in Humans())
        {
            var dto = ViewDto.From(GameView.For(s, player.Seat)) with { CurrentTrick = trick, TrickWinner = winner.ToString() };
            await SendAsync(player.Socket!, new { type = "view", view = dto });
        }
    }

    // ---------- idle auto-play (DESIGN.md playtest feedback) ----------

    private int HumanCount() => Humans().Count();

    private async Task ArmIdleTimerAsync()
    {
        _idleCts?.Cancel();
        _idleCts = null;
        if (_state is not GameState s || s.GameOver) return;

        // No idle auto-play for bot turns, or in singleplayer (one human) where nobody is waiting.
        if (_players[(int)s.ToAct]!.IsBot || HumanCount() < 2)
        {
            await BroadcastTurnClockAsync(0);
            return;
        }

        int myTurn = ++_turnId;
        var cts = new CancellationTokenSource();
        _idleCts = cts;
        _ = IdleAutoPlayAsync(myTurn, cts.Token);
        await BroadcastTurnClockAsync((int)IdleSeconds);
    }

    /// <summary>Tell clients whose turn it is and how long until auto-play (0 = no timer).</summary>
    private async Task BroadcastTurnClockAsync(int seconds)
    {
        if (_state is not GameState s) return;
        foreach (var p in Humans())
            await SendAsync(p.Socket!, new { type = "turnclock", seat = s.ToAct.ToString(), seconds });
    }

    private async Task IdleAutoPlayAsync(int turnId, CancellationToken token)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(IdleSeconds), token); }
        catch (TaskCanceledException) { return; }

        await _gate.WaitAsync();
        try
        {
            if (turnId != _turnId) return;                         // turn already moved on
            if (_state is not { GameOver: false } s) return;
            var seat = s.ToAct;
            if (_players[(int)seat]!.IsBot) return;                // became a bot meanwhile

            await BroadcastAsync($"{NameOf(seat)} ran out of time — auto-playing.");
            var cmd = _bots[(int)seat].Decide(GameView.For(s, seat));
            await ApplyAndBroadcastAsync(cmd);
            await DriveAsync();
        }
        finally { _gate.Release(); }
    }

    // ---------- team chat (DESIGN.md §5.1) ----------

    /// <summary>Private partnership chat: delivered ONLY to humans on the sender's team.</summary>
    public async Task ChatAsync(Seat from, string text)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        if (text.Length > 300) text = text[..300];

        await _gate.WaitAsync();
        try
        {
            var fromName = NameOf(from);
            var team = from.Team();
            foreach (var p in Humans())
                if (p.Seat.Team() == team)
                    await SendAsync(p.Socket!, new { type = "chat", from = fromName, seat = from.ToString(), text });
        }
        finally { _gate.Release(); }
    }

    // ---------- broadcasting ----------

    private async Task BroadcastViewsAsync()
    {
        if (_state is not GameState s) return;
        foreach (var player in Humans())
            await SendAsync(player.Socket!, new { type = "view", view = ViewDto.From(GameView.For(s, player.Seat)) });
    }

    /// <summary>The seat → name/bot roster, so clients can label everyone during the game.</summary>
    private async Task BroadcastSeatsAsync()
    {
        var seats = Seats.All.Select(seat =>
        {
            var p = _players[(int)seat];
            return new { seat = seat.ToString(), name = p?.Name ?? seat.ToString(), isBot = p?.IsBot ?? true };
        }).ToList();
        foreach (var player in Humans())
            await SendAsync(player.Socket!, new { type = "seats", seats });
    }

    private async Task BroadcastLobbyAsync()
    {
        foreach (var recipient in Humans())
        {
            var players = Seats.All
                .Where(seat => _players[(int)seat] is not null)
                .Select(seat =>
                {
                    var p = _players[(int)seat]!;
                    return new LobbyPlayerDto(seat.ToString(), p.Name, p.IsBot, p.Seat == recipient.Seat);
                })
                .ToList();
            bool canStart = !Started && Humans().Any();
            await SendAsync(recipient.Socket!, new { type = "lobby", lobby = new LobbyDto(Code, players, Started, canStart) });
        }
    }

    private async Task BroadcastAsync(string logLine)
    {
        foreach (var player in Humans())
            await SendAsync(player.Socket!, new { type = "log", line = logLine });
    }

    private async Task SendErrorAsync(Seat seat, string message)
    {
        var socket = _players[(int)seat]?.Socket;
        if (socket is not null) await SendAsync(socket, new { type = "error", message });
    }

    private IEnumerable<Player> Humans() =>
        _players.Where(p => p is { Socket: not null } && p.Socket.State == WebSocketState.Open)!.Cast<Player>();

    private string NameOf(Seat seat) => _players[(int)seat]?.Name ?? seat.ToString();

    private static async Task SendAsync(WebSocket socket, object payload)
    {
        if (socket.State != WebSocketState.Open) return;
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Wire.Json);
            await socket.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
        }
        catch (WebSocketException) { /* peer went away; DisconnectAsync will clean up */ }
    }

    // ---------- event → human-readable log (uses player names) ----------

    private string Describe(GameEvent ev) => ev switch
    {
        HandStarted e => $"— Hand {e.HandNumber} — {NameOf(e.Dealer)} deals, up card {e.UpCard}",
        PlayerPassed e => $"{NameOf(e.Seat)} passes",
        TrumpDecided e => $"{NameOf(e.Maker)} makes {e.Trump} trump{(e.Alone ? " ALONE" : "")} ({(e.FromUpCard ? "ordered up" : "called")})",
        DealerPickedUp e => $"{NameOf(e.Dealer)} picks up the up card",
        DealerDiscarded e => $"{NameOf(e.Dealer)} discards",
        BlindDiscardForced e => $"🎲 SABOTAGE: {NameOf(e.Dealer)}'s discard was forced at random",
        CardPlayed e => $"{NameOf(e.Seat)} plays {e.Card}",
        TrickWon e => $"Trick {e.TrickNumber} → {NameOf(e.Winner)} ({e.Team}) with {e.WinningCard}",
        HandScored e => $"{e.ScoringTeam} +{e.Points} (makers took {e.MakerTricks}"
                        + $"{(e.Euchred ? ", EUCHRED!" : "")}{(e.March ? ", MARCH" : "")}{(e.Alone ? ", alone" : "")})",
        ScoreUpdated e => $"Score — NS {e.NorthSouth}, EW {e.EastWest}",
        UpgradePurchased e => $"🛒 {e.Team} buys {UpgradeCatalog.Get(e.Upgrade).Name}",
        ShopRerolled e => $"🔄 {e.Team} rerolls the shop (◆{e.Cost})",
        GameEnded e => $"🏆 GAME OVER — {e.Winner} wins!",
        _ => "",
    };
}
