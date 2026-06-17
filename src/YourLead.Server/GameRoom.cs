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
        int.TryParse(Environment.GetEnvironmentVariable("YL_BOT_DELAY_MS"), out var ms) ? ms : 750;

    private sealed class Player
    {
        public required Seat Seat;
        public string Name = "";
        public WebSocket? Socket;   // null => bot or disconnected
        public bool IsBot;
    }

    public string Code { get; }

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Player?[] _players = new Player?[4]; // indexed by (int)Seat
    private readonly IPlayerAgent[] _bots =
    {
        new HeuristicBot(), new HeuristicBot(), new HeuristicBot(), new HeuristicBot(),
    };
    private GameState? _state;

    public GameRoom(string code) => Code = code;

    public bool Started => _state is not null;
    public bool IsEmpty => _players.All(p => p is null || p.IsBot);

    // ---------- membership ----------

    /// <summary>Seat a human, or return null if the room is full or already started.</summary>
    public async Task<Seat?> TryJoinAsync(string name, WebSocket socket)
    {
        await _gate.WaitAsync();
        try
        {
            if (Started) return null;
            int seatIndex = Array.FindIndex(_players, p => p is null);
            if (seatIndex < 0) return null;

            var seat = (Seat)seatIndex;
            _players[seatIndex] = new Player { Seat = seat, Name = name, Socket = socket };

            await SendAsync(socket, new { type = "joined", seat = seat.ToString(), room = Code });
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

            // Mid-game: a bot takes over so the table keeps playing.
            player.Socket = null;
            player.IsBot = true;
            player.Name += " (left)";
            await BroadcastAsync($"{seat} disconnected — a bot takes over.");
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

    /// <summary>Auto-play while the seat to act is a bot (or a vacated seat).</summary>
    private async Task DriveAsync()
    {
        while (_state is { GameOver: false } s && _players[(int)s.ToAct]!.IsBot)
        {
            var seat = s.ToAct;
            var command = _bots[(int)seat].Decide(GameView.For(s, seat));
            await ApplyAndBroadcastAsync(command);
            await Task.Delay(BotDelayMs);
        }
        await BroadcastViewsAsync(); // make sure the human to act sees the latest
    }

    private async Task ApplyAndBroadcastAsync(GameCommand command)
    {
        var (next, events) = GameEngine.Apply(_state!, command);
        _state = next;
        await BroadcastViewsAsync();
        foreach (var line in events.Select(Describe))
            await BroadcastAsync(line);
    }

    // ---------- broadcasting ----------

    private async Task BroadcastViewsAsync()
    {
        if (_state is not GameState s) return;
        foreach (var player in Humans())
            await SendAsync(player.Socket!, new { type = "view", view = ViewDto.From(GameView.For(s, player.Seat)) });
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

    // ---------- event → human-readable log ----------

    private static string Describe(GameEvent ev) => ev switch
    {
        HandStarted e => $"— Hand {e.HandNumber} — {e.Dealer} deals, up card {e.UpCard}",
        PlayerPassed e => $"{e.Seat} passes",
        TrumpDecided e => $"{e.Maker} makes {e.Trump} trump{(e.Alone ? " ALONE" : "")} ({(e.FromUpCard ? "ordered up" : "called")})",
        DealerPickedUp e => $"{e.Dealer} picks up the up card",
        DealerDiscarded e => $"{e.Dealer} discards",
        CardPlayed e => $"{e.Seat} plays {e.Card}",
        TrickWon e => $"Trick {e.TrickNumber} → {e.Winner} ({e.Team})",
        HandScored e => $"{e.ScoringTeam} +{e.Points} (makers took {e.MakerTricks}"
                        + $"{(e.Euchred ? ", EUCHRED!" : "")}{(e.March ? ", MARCH" : "")}{(e.Alone ? ", alone" : "")})",
        ScoreUpdated e => $"Score — NS {e.NorthSouth}, EW {e.EastWest}",
        GameEnded e => $"GAME OVER — {e.Winner} wins!",
        _ => ev.ToString() ?? "",
    };
}
