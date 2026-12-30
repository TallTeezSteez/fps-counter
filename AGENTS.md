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

<!-- app-team:begin -->
## App team
This app uses the shared app team (repo app-team). This app's own rules win over the team's files, except on the owner's firm rules for all his apps: one family look, every feature free forever, nothing private in the code, and what waits for his go. An older rule here that says otherwise? Follow the firm rule and tell the Lead, who gets the old line fixed.
- "The owner" is the person this app belongs to. In the thread they talk to, you're the Lead: follow `.team/lead.md`. With a job card, you're a helper: follow `.team/rules.md` and the role it names, and skip the Lead's files.
- **All of this app's rules count for both Claude and Codex.** If `CLAUDE.md` holds more than a line that points here, those are rules too. Codex: read it, and when it's long, search it for the parts your job touches. New rules go in this file.
- **Team scripts** run as `.team/run.cmd X.py`, in PowerShell or Git Bash. It finds a Python even when `python` isn't there.
- **Start by getting the latest,** work on a branch, and push before you stop. The owner works from several computers.
- **Every agent keeps the board true.** New thread: read it with `.team/run.cmd board.py`. Before starting, find or create its issue and `--take "Job (#12)"`. Pick one up from another chat: `--take` with `--from`. Changed or stopping: `--update`. Finished: `--done`, in the same turn. Helpers only use `--note`. The exact lines are in `.team/board.md`. Only `docs/milestones.md` may also track goals. Follow `.team/showcase.md` for visible changes, proven milestones and screenshots.
- **One repo per app.** The board, directions and job issues are in this app's own repo, and that can be public: nothing private on them, no open security hole, nothing about money. The business page and server plan go in the owner's own notes, never on GitHub.
- **He never waits for tests.** A change goes to a preview link he can try within minutes, then you start his next job. Full checks run later, in one batch, before the main version: `.team/previews.md`.
- **Stop and ask first:** database changes, deleting data, sign-in, payments, who can see what, anything public, anything that costs money.
- **The owner's newest direction wins** over older docs, screens and your own memory. Before you change how something looks or works, run `.team/run.cmd directions.py WORD`. A new one? The Lead writes it there in the same turn (`.team/directions.md`).
- **One family look for every app:** `.team/family-look.md`. No fonts, text sizes or colors written by hand.
- **No personal info or keys** in code, commits, pull requests or sample data. Write "the owner", never a name.
- **Use the team's skills.** They are our set ways of doing a job, the same for Claude and Codex: a wish or change `brief`, a new app idea `team-idea-check`, building a new app `team-new-app`, one feature from screen to data `team-feature`, a bug `team-fix`, going public `team-launch`, servers and costs `team-scale`, a check or a messy app `team-review`, junk files `team-cleanup`. No skill button? Read `.agents/skills/<name>/SKILL.md`. Where a general add-on skill covers the same thing, like brainstorming, planning, branches or reviews, the team's way wins.
- No favourites between Claude and Codex. The Lead picks with `.team/lead.md`, `.team/models.md` and `.team/scoreboard.md`, and hands work over with `.team/handoff.md`.
- Plain words to app words: search `.team/word-book.md` and `.team/my-words.md`.
- Don't edit the team's files here. Change them in the app-team repo, then run its installer. `.team/my-words.md`, `.team/scoreboard.md` and `.team/app.json` are the exceptions.
<!-- app-team:end -->
