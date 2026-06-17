# Intro

This repository is development environment for a new game I want to create, codenamed "Your Lead". It will be a singleplayer and multiplayer online card game with rougelike elements not too disimilar (but also not too similiar) to Balatro. THe difference is two fold: this game will be based off of the card game Euchre, and it will support 2v2 PvP multiplayer, as well as 1 and 2 person gamemodes versus bots.

I need help brainstorming from here.

---

## Status (2026-06-17)

Implemented a first vertical slice of the roguelike layer (DESIGN.md §9 step 3) on top
of the existing pure-reducer engine:

- **Marks economy** in `GameEngine.cs`, matching the DESIGN.md §4.1 table (trick win,
  bower-trick bonus, march, alone-succeeded, euchre, losing-side consolation), emitted
  as `MarksAwarded` events.
- **`Phase.Shop`** between hands: North acts for NorthSouth, then East acts for
  EastWest, each picking one of 3 random offers or skipping. New `BuyUpgrade` command.
- **5-upgrade catalog** (`Upgrades.cs`) spanning self vs. opponent and permanent vs.
  one-round: `BowerBonus`, `TrickHoarder` (permanent self trinkets), `KittyPeek`
  (one-round self), `Silence`, `BlindDiscard` (one-round sabotage on the opponent).
  Permanent sabotage was deliberately left out of scope — too hard to balance.
- `HeuristicBot` has a placeholder shop strategy (buy cheapest affordable).
- Harness (`YourLead.Harness/Program.cs`) now paces the verbose sample game: pauses
  after every hand with a score/Marks/owned-upgrades summary panel, to fix "too fast to
  follow." `dotnet run -- fast` skips pausing; `dotnet run -- sim N` is unchanged.
- Reviewed `YourLead.Server` for breakage from the new `Phase.Shop`/`BuyUpgrade`
  command — added a minimal `CommandDto` case for it, but the shop is **not** wired
  into the server's per-player netcode yet (still a per-team, harness-only mechanic).

**Blocked on:** local toolchain. This Mac had only the .NET 10 SDK (via
`brew install --cask dotnet-sdk`); the project targets `net8.0`, so a build succeeds
(SDK can target older TFMs) but running/testing needs the net8.0 *runtime* too. We
installed it via `dotnet-install.sh --channel 8.0 --runtime dotnet`, which appears to
have overwritten the main `dotnet` launcher with something that now crashes
immediately (exit 137) on every invocation, including `dotnet --version`. Fix in
progress: `brew reinstall --cask dotnet-sdk --force` to restore the launcher while
keeping the newly-installed 8.0 runtime files (`/usr/local/share/dotnet/shared/Microsoft.NETCore.App/8.0.28`
is present).

**Next steps once the toolchain is fixed:**
1. Confirm `dotnet build` / `dotnet test` pass (engine code was reviewed line-by-line
   but never actually compiled in this environment).
2. Run `dotnet run` in `src/YourLead.Harness` and play through a few hands to sanity
   check the shop pacing and upgrade effects (Silence, Blind Discard, Kitty Peek) feel
   right, and that the bots' "always buy cheapest" strategy isn't degenerate.
3. Decide whether to tune costs/values once a feel-test has happened.