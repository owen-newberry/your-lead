# Your Lead — Design & Architecture

> Codename: **Your Lead**. A singleplayer + online-multiplayer card game: Euchre
> fused with Balatro-style roguelike build-crafting. Supports solo-vs-bots,
> 2-player co-op vs bots, and 2v2 PvP.

This document is the living design + architecture spec. It is intentionally
opinionated; open questions are collected at the end.

---

## 1. Vision & Pillars

1. **Euchre is the chassis, not a skin.** Trump, bowers, the kitty, going
   alone, marches, and euchres are the verbs we build on.
2. **One loop, every mode.** The same minute-to-minute experience whether you
   are solo vs bots, co-op vs bots, or in ranked 2v2.
3. **The match *is* the run.** Roguelike build-up happens *inside* a match,
   between hands — not as persistent account power. This keeps PvP fair and
   modes unified by construction.
4. **Read-and-react depth.** Hidden information and partnership signalling are
   the skill ceiling; upgrades raise the ceiling, they don't replace it.

---

## 2. The Unified Loop (the core insight)

The constraint "every mode shares a loop" is satisfied by making **a single
match a self-contained mini-roguelike**:

```
            ┌─────────────────────── MATCH (one "run") ───────────────────────┐
            │                                                                  │
  Deal ─► Bid ─► Play 5 tricks ─► Score hand ─► EARN currency ─► DRAFT/SHOP ─► (next hand)
            │                                                          │       │
            └──────────────── repeat until a team reaches the match goal ──────┘
```

- **Inner loop (IDENTICAL in all modes):** play a hand → earn currency from how
  well you played → draft/buy upgrades → next hand. Your build comes online over
  ~8–13 hands, which is exactly the length of a Euchre game to 10 points.
- **Outer loop (PvE only):** chain matches against escalating bot partnerships,
  carrying your build forward. This is the "ante" escalation. PvP has no outer
  loop — each ranked match is a fresh, symmetric run, which is *why* it stays
  balanced.

This nesting is the whole trick: **the inner loop is shared by everything; only
PvE wraps it in a campaign.** No persistent power leaks into competitive play.

---

## 3. Euchre Rules Baseline (the chassis)

Standard rules we implement first, exactly:

- **Deck:** 24 cards — 9, 10, J, Q, K, A in ♠♥♦♣. Four players, fixed 2v2
  partnerships (partners sit across).
- **Deal:** 5 cards each; remaining 4 form the kitty; top card turned up.
- **Bidding:**
  - *Round 1:* in turn, each player may "order up" (the turned suit becomes
    trump; dealer picks it up and discards) or pass.
  - *Round 2:* if all pass, each player may name a different suit as trump or
    pass; dealer must choose if it reaches them ("stick the dealer" optional).
  - The team that names trump are the **makers**.
  - Any player may **go alone** (partner sits out) for higher reward/risk.
- **Trump hierarchy:** Right Bower (J of trump) > Left Bower (J of same color) >
  A > K > Q > 10 > 9 of trump; then off-suit by natural rank. *The Left Bower
  counts as trump, not its printed suit* — this is the single most important
  rules subtlety and our engine must model "effective suit" cleanly.
- **Play:** must follow suit if able; highest trump, else highest of led suit,
  wins the trick; winner leads next ("**your lead**").
- **Scoring (baseline, before upgrades):** makers take 3–4 tricks = 1; all 5
  (**march**) = 2; alone march = 4; defenders **euchre** the makers (makers take
  < 3) = 2. Game to 10.

These map directly to currency hooks in §4.

---

## 4. The Roguelike Layer

### 4.1 Currency & economy (unified across modes)

The meta-currency is **Marks** (working name; distinct from match **Points**).
Marks are earned every hand from *play quality*, so both PvP teams earn
symmetrically and PvE bots earn too. Provisional values, for tuning:

| Source | Marks | Note |
|--------|-------|------|
| Trick won | +1 | ~5 Marks/hand split across both teams. |
| Trick won **with a bower** | +1 | Rewards trump pressure. |
| **March** (all 5 tricks) | +2 | |
| **Going alone**, succeeded | +3 | The spiciest income. |
| **Euchre** the makers | +3 | Defensive payoff. |
| Losing-side consolation | +1 | Rubber-band; keeps the trailing build alive. |

A team nets ~3–8 Marks/hand → ~30–60 over a match. Costs: **Trinket 3–5**,
**Tactic 6–9**, **Deck Mod 10–14**, **reroll 1 (escalating)**. That cadence puts
your first upgrade in hand 1–2 and a 5–8 piece build online by the back half —
the Balatro "engine comes online" arc, compressed into one Euchre game.

Spend between hands in a **draft/shop**: pick 1-of-N offered upgrades, plus
optional buy/reroll/sell.

**The snowball tension (important):** earning from play quality means the leading
team earns more and can pull away — fine in PvE (that's the power fantasy),
*dangerous in PvP*. **DECIDED (2026-06-17):** shop offers are **independently
random per team** (not mirrored) — we accept some offer-luck variance for
simplicity. The snowball is held in check by the strong **losing-side
consolation** and (later) leader cost-scaling, not by equalizing offers.

### 4.2 Upgrade taxonomy — "what are Euchre's jokers?"

Euchre exposes far more hooks than poker. Three tiers:

| Tier | Name | Affects | Example |
|------|------|---------|---------|
| Common | **Trinkets** (relics) | Your team's plays only | "+1 currency per trick won with a bower." |
| Uncommon | **Tactics** | A rule, once per hand | "Once per hand, ignore follow-suit." / "Peek at one kitty card during bidding." |
| Rare | **Deck Mods** | The *shared* deck (both teams) | "Add a third bower." / "Remove all 9s." Swingy, symmetric risk. |

Hook categories (the event surface upgrades subscribe to):

- **Bowers** — add bowers, score multipliers on bower tricks, third-jack rules.
- **Bidding / kitty** — peek, swap, extra info, cheaper "order up."
- **Trump** — change trump mid-hand, dual-trump, "follow-proof" suits.
- **Follow-suit** — legal reneges, lead-anything, forced leads.
- **Scoring** — per-trick points, fat **march**/**alone** multipliers, euchre bonuses.
- **Hold/carryover** — *hold a card between hands* (the "hold cards" mechanic),
  team stash, mulligan.
- **Partnership** — "when your partner leads…", "if partner went alone…". The
  flavor category nobody else can do; the title literally points at it.

**Going alone** is the built-in high-risk/high-reward lever — home for the
spiciest builds.

**DECIDED (2026-06-17): sabotage is spice, not a pillar.** Opponent-targeting
"take-that" upgrades (e.g. *Silence*, *Blind Discard*) stay a clear **minority**
of the catalog and are priced a little higher; the core fantasy is building your
own engine. This keeps Euchre's skill intact and outcomes less swingy.

### 4.3 Draft / shop

Between hands: pick 1 of N offered upgrades (draft) and/or spend currency in a
shop (reroll, buy, sell). Data-driven so content scales without code changes.

### 4.4 PvE escalation (outer loop)

A ladder of bot partnerships, each with a gimmick (e.g., "always goes alone,"
"hoards bowers"). Win the match → keep your build → face a harder team → repeat.
This is the difficulty curve; the inner loop never changes.

### 4.5 Match format — fixed hands, not race-to-10

Classic Euchre races to 10 points, but a snowballing build could end a game at
hand 5, *before the run has a chance to develop* — and it makes match length
unpredictable (bad for PvP queues). For roguelike modes we instead play a
**fixed number of hands (target ~10–13) and compare cumulative Points.** This:

- guarantees every build gets its full arc to come online,
- gives PvP matches a predictable, bounded length,
- keeps each hand meaningful via cumulative scoring.

Classic **race-to-10** is preserved as a separate "purist / no-upgrades" mode for
players who want straight Euchre.

### 4.6 Game feel & juice

The upgrade payoff sequence is where this game lives or dies — Balatro's
joker-scoring cascade is the bar. When a trick resolves, triggered upgrades
should fire **in sequence**, each with its own animation + sound + number
pop, so a fat **march** or a multiplied **alone** *feels* explosive. The literal
"**your lead**" beat — winning a trick and leading the next — should read as a
moment of power, especially with lead-based upgrades. Telegraph potential income
during bidding (e.g., "go alone → up to +X Marks") so risk/reward is legible.

---

## 5. Game Modes (all the same inner loop)

| Mode | Seats | Outer loop | Notes |
|------|-------|------------|-------|
| Solo vs bots | 1 human + 1 bot partner vs 2 bots | Campaign ladder | Your bot partner is competent AI, no progression. |
| Co-op vs bots | 2 humans vs 2 bots | Campaign ladder | Two players build complementary halves of one engine. |
| Ranked 2v2 PvP | 2 humans vs 2 humans, **no bots** | None | Fresh symmetric run per match; matchmaking/ranked outside. |

### 5.1 Communication & signalling

**DECIDED (2026-06-17): partners get a private team chat.** Unlike traditional
Euchre (where table talk is forbidden), each partnership has a **secret chat
channel** — visible only to the two teammates — for table talk and strategy
(which trump to call, who should go alone, what to buy in the shop). This is a
deliberate departure: **coordination becomes part of the skill**, and it pairs
naturally with team-owned upgrade builds (§10). The server enforces secrecy —
chat is broadcast only to seats on the same team; opponents never receive it.

(A reversal of the earlier "no coordination channel" stance — partner
communication is now a feature, not something we suppress.)

---

## 6. PvP Fairness Model

- Every match is a fresh run; no account power carries in.
- Both teams earn currency from the same symmetric rules.
- Shop offers are **independently random per team** (DECIDED — see §4.1); fairness
  leans on symmetric earning + consolation rather than equalized offers.
- Server is authoritative over all hidden state, the upgrade economy, and the
  secrecy of team chat (§5.1).

---

## 7. Code Architecture

### 7.1 Layered architecture (dependencies point inward)

```
┌─────────────────────────────────────────────────────────────┐
│ Presentation (UI / client rendering, input → intents)        │
├─────────────────────────────────────────────────────────────┤
│ Networking (server-authoritative; Commands up, Events down)  │
├─────────────────────────────────────────────────────────────┤
│ Application / Session (match orchestration, turn flow, RNG)   │
├─────────────────────────────────────────────────────────────┤
│ AI (reads observable state → emits Commands; behind IPlayer)  │
├─────────────────────────────────────────────────────────────┤
│ ★ Core Domain Engine ★  — pure, deterministic, zero I/O       │
│   Euchre rules + roguelike rules. (State, Command) → (State', Events) │
├─────────────────────────────────────────────────────────────┤
│ Content/Data (upgrade & card definitions, data-driven)        │
└─────────────────────────────────────────────────────────────┘
```

**The Core Domain Engine is the foundation everything rides on** (and the MVP):
a pure, UI-free, deterministic reducer. Same code runs on server (authority),
client (prediction), AI (lookahead), and tests.

### 7.2 Determinism (non-negotiable)

- Seedable RNG threaded through the engine; **no** ambient randomness.
- Engine is a pure reducer: `apply(State, Command) -> (State, Event[])`. No
  clocks, no I/O, no globals. This buys us: server authority, replays, rollback
  netcode, reproducible bugs, and trivially testable rules.

### 7.3 Hidden information & netcode

- **Server-authoritative.** Clients send Commands; the server validates against
  the full state and broadcasts each client only *their* view (their hand + public
  events). Never trust the client with opponents' cards or the kitty.
- Because the engine is deterministic, the server can ship Events/state-deltas
  and clients stay in sync; optional client-side prediction for snappy UI.

### 7.4 GoF patterns mapped to *real* needs (not pattern soup)

| Pattern | Where | Why it earns its place |
|---------|-------|------------------------|
| **State** | Hand phase FSM: Deal→Bid1→Bid2→Play→Score→Draft | Clean, explicit phase transitions; illegal actions rejected per-state. |
| **Command** | Every player action (Bid, OrderUp, PlayCard, GoAlone, Buy) | Serializable for netcode, replayable, server-validatable, drives AI search. |
| **Observer / Event bus** | Upgrades subscribe to game events | This *is* the Balatro joker hook system (onTrickWon, onCardPlayed, …). |
| **Chain of Responsibility / Pipeline** | Trick resolution & scoring | Upgrades intercept/modify in order: resolve winner → modify → award → multiply. |
| **Strategy** | Bot difficulty/personality, bid evaluation | Swap AI behavior without touching the engine. |
| **Decorator** | Card enhancements (bower-ness, seals, multipliers) | Wrap base cards with effects without subclass explosion. |
| **Factory / Abstract Factory** | Build upgrades, cards, players, modes | Centralized, data-driven construction. |
| **Builder** | Match configuration (mode, rules variants, deck mods) | Assemble complex match setup readably. |
| **Visitor** | "Effective rank/suit under current trump" over card types | Centralize trump logic (esp. Left Bower) in one operation. |
| **Memento** | State snapshots | Rollback netcode + AI lookahead nodes + replay scrubbing. |
| **Mediator** | GameSession coordinates players/deck/scoreboard | Players don't talk to each other directly. |
| **Flyweight** | Shared immutable card/upgrade definitions | Cheap instances; defs live once in the registry. |

*Used sparingly / with caution:* **Singleton** only for the content registry
(prefer dependency injection elsewhere — singletons hurt testability/determinism).

### 7.5 OOP pillars (APIE)

- **Abstraction** — interfaces: `IPlayer`, `IUpgrade`, `IGameRule`,
  `IBidStrategy`, `ICardEffect`. Engine depends on abstractions, not concretes.
- **Polymorphism** — humans and bots both implement `IPlayer`; all upgrade
  effects implement one interface and are invoked uniformly by the event bus.
- **Inheritance** — used sparingly; a thin `AbstractUpgrade` base, but **favor
  composition** (effects composed onto cards via Decorator) over deep hierarchies.
- **Encapsulation** — engine state is mutated *only* through Commands; hidden
  information is never exposed past the engine boundary to the wrong client.

### 7.6 Data-driven content

Upgrades and card definitions live as data (e.g., JSON/ScriptableObjects/records)
loaded into a registry at boot. Adding content = adding data + small effect
classes, not rewiring the engine.

---

## 8. Tech Stack — DECIDED: C# / .NET, two clients (web + Unity)

The same pure C# engine powers **both** target UIs. The deciding constraint:
keep the engine UI-agnostic so multiple front-ends are cheap.

- **Core engine:** a plain **.NET class library** (`YourLead.Engine`) with zero
  UI, networking, or platform-specific dependencies — pure, deterministic,
  unit-tested. Targets a **WASM-compatible TFM** so the web client can reuse it
  verbatim. This is the shared heart.
- **Server:** a headless **.NET** process referencing the *same* engine,
  authoritative over hidden state + the Marks economy. Transport is
  **WebSockets** (browser- and WebGL-compatible) — never raw TCP/UDP.
- **Web client:** **Blazor WebAssembly** — reuses the engine directly in C#,
  HTML/CSS card table, touch + mouse input.
- **Desktop client:** **Unity** (C#) — the richer/juicier UI (§4.6), same engine.
- **Why:** one deterministic engine compiled into every client, the server, and
  tests with no translation layer; first-class GoF/APIE; covers web, macOS,
  Windows.

### 8.1 Early-development sequencing (build mechanics first)

We do **not** build both clients at once. To playtest mechanics as fast as
possible:

1. **Headless CLI / sim harness** (`YourLead.Harness`) — runs many matches with
   bots, no UI. This is where rules correctness, bot behavior, and Marks
   snowball tuning (§4.1) are validated.
2. **Blazor web client first** — references the engine and runs it **in-process**
   for local single-player, *no server required yet*. Delivers the full
   hand → draft → next-hand loop for feel-testing fastest (instant hot reload,
   no Unity/editor overhead, card UI is trivial in HTML/CSS) — and it is one of
   the two real target UIs, so it is not throwaway.
3. **Authoritative server + WebSocket netcode** — added when moving to PvP.
4. **Unity desktop client** — the second UI, once mechanics are proven.

Project layout (target):

```
YourLead.sln
├── src/
│   ├── YourLead.Engine/        # pure deterministic core (no I/O, WASM-safe)
│   ├── YourLead.Engine.Tests/  # xUnit/NUnit, exhaustive rules coverage
│   ├── YourLead.AI/            # IPlayer bots (Strategy)
│   ├── YourLead.Content/       # data-driven upgrade/card definitions
│   ├── YourLead.Harness/       # headless CLI + simulation runner (early dev)
│   └── YourLead.Server/        # authoritative headless host (WebSockets)
├── client-web/                 # Blazor WASM client (early-dev UI)
└── client-unity/               # Unity client (second UI, later)
```

---

## 9. Build Roadmap

1. **Core engine** — deck, deal, full bidding, effective-suit/bower logic, trick
   resolution, scoring. Headless, deterministic, exhaustively unit-tested.
2. **Bots + CLI harness** — `IPlayer` for humans/bots; a Strategy-based competent
   bot; `YourLead.Harness` plays/simulates full matches with no UI (rules +
   balance validation).
3. **Roguelike layer** — event bus, ~12 upgrades across the three tiers, Marks
   economy, one shop/draft, single-player vertical slice with one campaign ladder.
   Tune the snowball via harness simulations.
4. **Blazor web client (in-process engine)** — first interactive UI; local
   single-player loop for feel-testing, no server yet.
5. **Authoritative server + WebSocket netcode** — per-client views, the Marks
   economy server-side, then 2v2 PvP.
6. **Unity desktop client** — second UI with full juice (§4.6).

---

## 10. Decision Log

### 2026-06-17 — design realignment after the roguelike vertical slice

The first roguelike slice (Marks, shop, upgrades, sabotage) shipped in the engine
but had drifted from this doc. Four calls were made to realign:

1. **Match format → fixed hands, cumulative.** Roguelike matches now play a fixed
   number of hands (default **12**), highest cumulative Points wins, with
   **sudden-death** extra hands to break a tie. Race-to-points is kept as a
   selectable `MatchFormat` for a future classic mode. *(Implemented:
   `MatchConfig.Format` / `HandsToPlay`.)*
2. **Shop offers → independently random per team** (not mirrored). See §4.1/§6.
3. **Sabotage → spice (minority of catalog), priced higher.** See §4.2. *(Catalog
   rebalanced so self-building upgrades outnumber opponent-targeting ones.)*
4. **Upgrade ownership → team-owned builds, plus a secret per-team chat** for
   table talk and strategy. See §5.1. The engine already models one build per
   team with a single team actor in the shop; coordination happens via the
   private chat. (Reverses the earlier "no coordination channel" stance.)

**Still open / next:** surface the roguelike layer in the **browser client**
(Marks HUD, shop screen, team chat) — currently only the harness shows it; a
human in the web client stalls at the shop phase. Marks tuning remains a
simulation task once more content exists.

> Note: the shipped web client is vanilla JS in `YourLead.Server/wwwroot`, not the
> Blazor client envisioned in §8 — fine for now (fast to iterate), revisit when the
> two-client plan matures.

---

## 10. Resolved Decisions & Open Questions

**Resolved this round:**

- **Tech stack:** C# / .NET + Unity (§8).
- **Match format:** fixed ~10–13 hands, cumulative Points; race-to-10 kept only
  as a no-upgrades "purist" mode (§4.5).
- **Deck-mod scope:** rare Deck Mods alter the *truly shared* deck — both teams
  feel them. Swingy by design, expensive, and visible so opponents can adapt.
- **Co-op upgrade ownership:** **per-player builds, shared Marks pool.** Forces
  coordination and leans into partnership synergy.
- **Stick-the-dealer:** ON by default in roguelike modes (keeps more hands
  "live"); a toggle in purist mode.
- **APIE** confirmed = the four OOP pillars (Abstraction, Polymorphism,
  Inheritance, Encapsulation).

**Still open (next passes):**

- Exact **Marks tuning** — validate the snowball gap with simulated matches once
  the engine + bots exist (this is a numbers problem, not a design-doc problem).
- **Upgrade catalog** — author the starter ~12 and define the event-hook surface
  precisely (this is the natural "design the upgrade system" session).
- **Matchmaking / ranking** model for PvP (out of scope until netcode).
- **Art / theme direction** (table, card faces, upgrade iconography).
