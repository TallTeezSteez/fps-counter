# FPS Counter - Design

## Short version

- Small box, top-left of the game's monitor. Simple view: FPS, 1% low, PC latency (ms). Advanced view adds frame time, GPU load and temp, CPU load, VRAM, RAM, and what is holding the game back.
- Fast, live, accurate: every frame counted; FPS and latency over the last 0.5 s; 1% low over the last 10 s; redraw 4 times a second.
- Frame data comes from Windows' own frame record through Intel PresentMon. The app never touches a game.
- Safe list: while a game with kernel anti-cheat is running, nothing is drawn over the game and nothing reads its frames. The counter becomes a PC-stats-only panel on another monitor. A settings switch (`FpsOnSidePanel`, off by default) can add FPS there.
- No network ping. No recording or tuning. Counter only.
- Target: under 1% CPU, under 50 MB RAM, no measuring when no game is open.

## Decisions made while building 

- Unknown games get nothing until the owner turns the counter on for them from the tray menu (`ApprovedGames`). Reason: if a new anti-cheat game is ever missing from the safe list, the counter still stays off for it.
- The PresentMon console exe is bundled instead of installing Intel's service.
- Time is built by adding up frame times, so the numbers do not depend on PresentMon's own clock column.
