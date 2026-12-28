using System.Diagnostics;
using FpsCounter.Core;

namespace FpsCounter.App;

/// <param name="SafeListRunning">A safe-list (anti-cheat) process is running somewhere on the PC.</param>
/// <param name="SafeWindows">Rectangles of every visible window that belongs to a safe-list process.</param>
/// <param name="GamePid">The current game: an app on the approved list that has been in front, kept while it stays alive.</param>
/// <param name="GameForeground">That game is the window in front right now.</param>
/// <param name="GameBounds">The game's window rectangle, in screen pixels.</param>
/// <param name="CandidateName">The last app that was in front and is not approved yet. Offered in the tray menu.</param>
/// <param name="CandidateLooksLikeGame">That app fills its monitor exactly, the way a fullscreen or borderless game does.</param>
internal readonly record struct DetectResult(
    bool SafeListRunning, IReadOnlyList<NativeMethods.RECT> SafeWindows,
    int? GamePid, string? GameName, bool GameForeground, NativeMethods.RECT? GameBounds,
    int? CandidatePid, string? CandidateName, bool CandidateLooksLikeGame, NativeMethods.RECT? CandidateBounds);

/// <summary>
/// Finds the game by looking at process names and window rectangles only.
/// It never opens a game process.
/// </summary>
internal sealed class GameDetector
{
    // Things that are never offered as a game.
    private static readonly SafeList NotGames = new(new[]
    {
        "explorer", "dwm", "Discord", "steam", "steamwebhelper",
        "ApplicationFrameHost", "SearchHost", "StartMenuExperienceHost", "LockApp",
        "TextInputHost", "ShellExperienceHost", "PowerToys*", "WindowsTerminal", "Code", "FpsCounter*",
        "EXCEL", "WINWORD", "POWERPNT", "OUTLOOK", "olk", "ms-teams", "Teams", "Obsidian", "claude", "Notepad",
        "Taskmgr", "SystemSettings", "EpicGamesLauncher", "Battle.net", "GalaxyClient", "EADesktop", "upc",
    });

    private static readonly IReadOnlyList<NativeMethods.RECT> NoWindows = Array.Empty<NativeMethods.RECT>();

    private readonly int _ownPid = Environment.ProcessId;
    private int? _gamePid, _candPid;
    private string? _gameName, _candName;
    private NativeMethods.RECT? _gameBounds, _candBounds;
    private bool _candFull;

    /// <param name="approved">Apps the user turned the counter on for.</param>
    /// <param name="screenBoundsFor">Gives the full bounds of the monitor a window is on.</param>
    /// <param name="onlyOnScreen">When set, only apps on this monitor are looked at; clicking into an app on another monitor changes nothing.</param>
    /// <param name="approveAll">the owner's "FPS for every app" setting: any app in front counts as approved.</param>
    /// <param name="ignoreSafeNames">The owner's override is on: a safe-list game can be approved like any other.</param>
    public DetectResult Poll(SafeList safeList, SafeList approved, Func<IntPtr, NativeMethods.RECT> screenBoundsFor, bool ignoreSafeNames = false, bool approveAll = false, NativeMethods.RECT? onlyOnScreen = null)
    {
        bool Blocked(string n) => !ignoreSafeNames && safeList.Matches(n);
        bool Approved(string n) => approveAll || approved.Matches(n);

        HashSet<uint>? safePids = null;
        bool gameAlive = false, candAlive = false;
        Process[] all;
        try { all = Process.GetProcesses(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // If we cannot see the process list we cannot prove no anti-cheat game is running: act as if one is.
            Log.Write("Could not list processes: " + e.Message);
            ForgetGame(); ForgetCandidate();
            return new DetectResult(true, NoWindows, null, null, false, null, null, null, false, null);
        }

        foreach (var p in all)
        {
            try
            {
                if (safeList.Matches(p.ProcessName)) (safePids ??= new()).Add((uint)p.Id);
                if (p.Id == _gamePid) gameAlive = true;
                if (p.Id == _candPid) candAlive = true;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { } // process exited while we looked
            finally { p.Dispose(); }
        }

        if (!gameAlive) ForgetGame();
        if (!candAlive) ForgetCandidate();
        // The approved list can change at any time (tray menu or settings file).
        if (_gameName is not null && (!Approved(_gameName) || Blocked(_gameName))) ForgetGame();
        if (_candName is not null && Approved(_candName) && !Blocked(_candName)) ForgetCandidate();

        IReadOnlyList<NativeMethods.RECT> safeWindows = safePids is null ? NoWindows : WindowsOf(safePids);

        bool foreground = false;
        IntPtr hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd != IntPtr.Zero && NativeMethods.IsWindowVisible(hwnd) && !NativeMethods.IsIconic(hwnd)
            && NativeMethods.GetWindowRect(hwnd, out var rect) && rect.Right > rect.Left && rect.Bottom > rect.Top)
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out uint pidRaw);
            int pid = (int)pidRaw;
            bool elsewhere = onlyOnScreen is { } only && pid != _gamePid && !SameRect(screenBoundsFor(hwnd), only);
            if (pid != 0 && pid != _ownPid && !elsewhere)
            {
                if (pid == _gamePid)
                {
                    foreground = true;
                    _gameBounds = rect;
                }
                else if (pid == _candPid)
                {
                    _candBounds = rect;
                    _candFull = FillsScreenExactly(rect, screenBoundsFor(hwnd));
                }
                else
                {
                    string? name = NameOf(pid);
                    if (name is not null && !NotGames.Matches(name))
                    {
                        var screen = screenBoundsFor(hwnd);
                        bool full = FillsScreenExactly(rect, screen);
                        if (Approved(name) && !Blocked(name))
                        {
                            _gamePid = pid; _gameName = name; _gameBounds = rect;
                            foreground = true;
                            Log.Write($"Game in front: {name}. Window {Show(rect)}, monitor {Show(screen)}.");
                        }
                        else
                        {
                            _candPid = pid; _candName = name; _candBounds = rect; _candFull = full;
                            Log.Write($"App in front (counter not turned on for it): {name}. Window {Show(rect)}, monitor {Show(screen)}, fills the monitor: {(full ? "yes" : "no")}.");
                        }
                    }
                }
            }
        }

        return new DetectResult(safePids is not null, safeWindows, _gamePid, _gameName, foreground, _gameBounds,
            _candPid, _candName, _candFull, _candBounds);
    }

    private void ForgetGame() { _gamePid = null; _gameName = null; _gameBounds = null; }
    private void ForgetCandidate() { _candPid = null; _candName = null; _candBounds = null; _candFull = false; }

    private static bool SameRect(NativeMethods.RECT a, NativeMethods.RECT b) =>
        a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

    private static string Show(NativeMethods.RECT r) => $"({r.Left},{r.Top})-({r.Right},{r.Bottom})";

    /// <summary>Rectangles of the visible top-level windows owned by these processes. Reads window positions only.</summary>
    private static List<NativeMethods.RECT> WindowsOf(HashSet<uint> pids)
    {
        var found = new List<NativeMethods.RECT>();
        NativeMethods.EnumWindows((h, _) =>
        {
            if (NativeMethods.IsWindowVisible(h) && !NativeMethods.IsIconic(h))
            {
                NativeMethods.GetWindowThreadProcessId(h, out uint pid);
                if (pids.Contains(pid) && NativeMethods.GetWindowRect(h, out var r) && r.Right > r.Left && r.Bottom > r.Top)
                    found.Add(r);
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    // A borderless or fullscreen game window matches its monitor exactly. A maximized desktop app
    // sticks out past the edges by its invisible border, so it does not count.
    private static bool FillsScreenExactly(NativeMethods.RECT w, NativeMethods.RECT s) =>
        s.Right > s.Left && Math.Abs(w.Left - s.Left) <= 1 && Math.Abs(w.Top - s.Top) <= 1
        && Math.Abs(w.Right - s.Right) <= 1 && Math.Abs(w.Bottom - s.Bottom) <= 1;

    private static string? NameOf(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return p.ProcessName; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
    }
}
