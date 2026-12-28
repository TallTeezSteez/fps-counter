# FPS Counter

A lightweight FPS counter for Windows. Design: `docs/spec.md`.

## Rules that must never be broken (ban safety)

- Never touch a game: no injection, no graphics hooks, no reading game memory, no drivers of our own. Never call `OpenProcess` on a game. Process names and window rectangles only.
- Hotkeys use `RegisterHotKey` only. No keyboard hooks (`SetWindowsHookEx`) anywhere.
- The safe list wins over everything: while any safe-list process is running, nothing is drawn on the game's monitor and PresentMon is not running (unless the owner switched `FpsOnSidePanel` on himself).
- `ShowOverAntiCheatGames` is the owner's override (chosen after being told the ban risk). It is OFF by default and must stay off by default. Only he switches it on, from the tray menu. When on, anti-cheat games are treated like any other game. Never turn it on for him, never change its default, and never add another way around the safe list.
- `AlwaysOn` keeps the box up all the time on the game screen (Windows' main display). It does not follow focus to other monitors, and only apps on the game screen are looked at. By itself it only shows PC stats.
- `MeasureEverything` (default on, the owner's ask: "on all the time no matter what") counts whatever app is in front as approved, so it gets FPS without asking. With it off, only apps on `ApprovedGames` are measured. Either way the safe list still wins unless `ShowOverAntiCheatGames` is on.
- PresentMon is started only for one specific process id, only after the safe-list check passes, and only for an approved app: one on the `ApprovedGames` list, or any app in front when `MeasureEverything` is on. The single exception is `FpsOnSidePanel`, the owner's off-by-default opt-in, which measures the fullscreen game in front while a safe-list game runs.
- The side panel never goes on a monitor that has an anti-cheat game window on it. If that monitor cannot be identified, or there is only one monitor, the panel hides.
- The 1-second check fails closed: if it throws, the box is hidden and PresentMon is stopped.
- `ModeDecider.Decide` is the only place that decides whether measuring is allowed. Do not start PresentMon from anywhere else.
- Stopping must leave no `PresentMon.exe` and no `FpsCounter` trace session behind.
- This repo is public: write "the owner", never a name, and keep PC names, addresses and personal paths out.
- No network calls. No secrets in the repo. Free tools only.

## Budget

- Under 1% CPU and under 50 MB RAM while a game runs.
- FPS and latency: last 0.5 s of frames. 1% low: last 10 s. Screen refresh: every 250 ms. Every frame counted.

## Layout

- `src/FpsCounter.Core`: all logic, no Windows APIs, fully unit tested.
- `src/FpsCounter.App`: WinForms tray app. Thin: detector, PresentMon child process, hardware stats, the window.
- `tests/FpsCounter.Core.Tests`: xUnit.

## Working on it

- Run `dotnet test tests/FpsCounter.Core.Tests` before every commit.
- Write the failing test first for any Core change.
- The app only builds on Windows (`net10.0-windows`). CI builds it on every pull request.
- `tools/PresentMon.exe` is not in git. The Release workflow downloads Intel's signed console exe (version pinned in `release.yml`).
- When updating PresentMon, re-check the flags listed at the top of `PresentMonRunner.cs` and the column names in `CsvFrameParser.cs`.

## The box

- Slim layout (`Compact`, default on) packs the numbers onto as few lines as possible. The big stacked layout is still there (`Compact: false`).
- The box is click-through at all times except in move mode (tray menu > Move counter), where it takes mouse clicks so it can be dragged. Move mode only works over an approved game, never on the side panel, and it ends on its own if the box has to hide.
- `HotkeyMove` jumps the box to the next corner and clears any hand-placed spot.
