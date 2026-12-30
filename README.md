# FPS Counter

FPS Counter shows frame rate and PC performance in a small Windows overlay.

- See frames per second while you play.
- Check the slowest one percent of frames and the delay.
- Follow graphics load, temperature, processor use and memory.
- Fit the readings into a smaller box.

![FPS Counter with sample data](docs/showcase/1.jpg)

## Get started

- **Download:** [FpsCounter.zip](https://github.com/TallTeezSteez/fps-counter/releases/latest/download/FpsCounter.zip). Unzip it and run `FpsCounter.exe`. If Windows says "Windows protected your PC", click **More info**, then **Run anyway**.
- **It never touches a game.** It reads Windows' own frame record through Intel's free [PresentMon](https://github.com/GameTechDev/PresentMon) and draws in a window of its own. No injection, no hooks, no reading game memory.
- **Games with anti-cheat:** by default nothing is drawn while one is running. The tray menu can switch that off, at your own risk: some anti-cheat games may not allow a window drawn over them.

Windows 10 or 11. Right-click the icon by the clock for the settings.

## Build it

With the .NET 10 SDK:

```
dotnet test tests/FpsCounter.Core.Tests
dotnet publish src/FpsCounter.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

How it works: [docs/spec.md](docs/spec.md). Rules for coding agents: [AGENTS.md](AGENTS.md).

## License

[MIT](LICENSE). PresentMon is Intel's, also MIT.
