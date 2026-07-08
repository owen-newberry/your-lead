using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using YourLead.Engine;
using YourLead.Server;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<RoomManager>();

var app = builder.Build();

// Serve the browser client from wwwroot.
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseWebSockets();

app.Map("/ws", HandleClientAsync);

// Listen on all interfaces so friends on your LAN (or via a tunnel) can reach it.
app.Run("http://0.0.0.0:5147");

// ----------------------------------------------------------------------------

static async Task HandleClientAsync(HttpContext context, RoomManager rooms)
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    using var socket = await context.WebSockets.AcceptWebSocketAsync();

    GameRoom? room = null;
    Seat? seat = null;

    try
    {
        while (socket.State == WebSocketState.Open)
        {
            var message = await ReceiveTextAsync(socket);
            if (message is null) break; // closed

            JsonElement msg;
            try { msg = JsonDocument.Parse(message).RootElement; }
            catch { continue; }

            var type = msg.TryGetProperty("type", out var t) ? t.GetString() : null;

            switch (type)
            {
                case "join" when room is null:
                {
                    var name = GetString(msg, "name") ?? "Player";
                    var code = GetString(msg, "room");
                    var token = GetString(msg, "token");
                    room = rooms.GetOrCreate(code);
                    seat = await room.JoinAsync(name, token, socket);
                    if (seat is null)
                    {
                        await SendAsync(socket, new { type = "error", message = "Room is full or already started (and no matching seat to rejoin)." });
                        room = null;
                    }
                    break;
                }

                case "start" when room is not null:
                    await room.StartAsync();
                    break;

                case "command" when room is not null && seat is Seat s:
                    if (msg.TryGetProperty("command", out var cmdEl))
                    {
                        var dto = cmdEl.Deserialize<CommandDto>(Wire.Json);
                        if (dto is not null) await room.CommandAsync(s, dto);
                    }
                    break;

                case "chat" when room is not null && seat is Seat chatSeat:
                    var text = GetString(msg, "text");
                    if (!string.IsNullOrWhiteSpace(text)) await room.ChatAsync(chatSeat, text);
                    break;
            }
        }
    }
    catch (WebSocketException) { /* client dropped */ }
    finally
    {
        if (room is not null && seat is Seat leaving)
            await room.DisconnectAsync(leaving);
    }
}

static async Task<string?> ReceiveTextAsync(WebSocket socket)
{
    var buffer = new byte[8192];
    using var ms = new MemoryStream();
    WebSocketReceiveResult result;
    do
    {
        result = await socket.ReceiveAsync(buffer, CancellationToken.None);
        if (result.MessageType == WebSocketMessageType.Close)
        {
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
            return null;
        }
        ms.Write(buffer, 0, result.Count);
    }
    while (!result.EndOfMessage);

    return Encoding.UTF8.GetString(ms.ToArray());
}

static string? GetString(JsonElement el, string name) =>
    el.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

static async Task SendAsync(WebSocket socket, object payload)
{
    var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Wire.Json);
    await socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
}
