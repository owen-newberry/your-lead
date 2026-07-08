# Your Lead

Euchre + roguelike card game (singleplayer & online 2v2). See [DESIGN.md](DESIGN.md)
for the full design and architecture.

Gameslop proprietary code, unfit for reuse.

## Projects

| Project | What it is |
|---------|------------|
| `src/YourLead.Engine` | Pure, deterministic Euchre rules engine (no I/O). The shared heart. |
| `src/YourLead.Engine.Tests` | xUnit tests for the engine. |
| `src/YourLead.Harness` | Headless CLI: play/simulate games with bots, no UI. |
| `src/YourLead.Server` | ASP.NET Core authoritative host + browser client (online multiplayer). |

## Build & test

```bash
dotnet build
dotnet test
```

## Play in the browser (multiplayer)

Start the server:

```bash
dotnet run --project src/YourLead.Server -c Release
```

Then open **http://localhost:5147** in a browser. Enter a name, leave the room code
blank to create a room (or type a friend's code to join), and click **Start** — empty
seats fill with bots, so 1–4 humans can play.

### Letting friends connect

- **Same Wi‑Fi/LAN:** friends open `http://<your-lan-ip>:5147` (e.g.
  `http://192.168.128.59:5147`). The server already listens on all interfaces.
- **Over the internet (cloudflared):** in a *second* terminal run
  `cloudflared tunnel --url http://localhost:5147`. It prints a public
  `https://<random>.trycloudflare.com` link — share that. The link is live only while
  both the server and the tunnel keep running. (Tunnels serve HTTPS; the client
  auto-uses `wss://`. cloudflared is installed via `winget install Cloudflare.cloudflared`.)

Tuning knob: set `YL_BOT_DELAY_MS` to change how fast bots play (default `750`).

## Headless simulation (rules/balance)

```bash
dotnet run --project src/YourLead.Harness -c Release            # verbose game + 2000-game sim
dotnet run --project src/YourLead.Harness -c Release -- sim 30000   # just aggregate stats
```
