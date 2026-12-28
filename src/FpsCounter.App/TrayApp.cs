using System.Diagnostics;
using FpsCounter.Core;
using Microsoft.Win32;

namespace FpsCounter.App;

/// <summary>The app: a tray icon, a 1-second "what should I be doing" check, and a 4-times-a-second redraw.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "FpsCounter";
    private const int HotkeyToggleId = 1, HotkeyViewId = 2, HotkeyMoveId = 3;

    private readonly string _settingsPath = Settings.DefaultPath;
    private Settings _settings;
    private DateTime _settingsStamp;
    private SafeList _safeList;
    private SafeList _approved;

    private readonly GameDetector _detector = new();
    private readonly FrameFeed _feed = new();
    private readonly PresentMonRunner _runner;
    private readonly HardwareStats _hardware = new();
    private readonly OverlayWindow _overlay = new();
    private readonly NotifyIcon _icon;
    private readonly HotkeyWindow _hotkeys = new();
    private readonly System.Windows.Forms.Timer _poll = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _redraw = new() { Interval = 250 };
    private readonly HashSet<string> _prompted = new(StringComparer.OrdinalIgnoreCase);

    private bool _userHidden;
    private DetectResult _detect;
    private Decision _decision = new(Mode.Idle, null, false);
    private bool _showFps;
    private Rectangle? _area;
    private string _corner = "TopLeft";
    private HardwareSnapshot _hw;

    public TrayApp()
    {
        _settings = Settings.Load(_settingsPath);
        _settingsStamp = Stamp();
        _safeList = new SafeList(_settings.SafeList);
        _approved = new SafeList(_settings.ApprovedGames);

        _runner = new PresentMonRunner(_feed);
        _runner.CleanStart();

        _icon = new NotifyIcon { Icon = LoadIcon(), Text = "FPS Counter", Visible = true, ContextMenuStrip = new ContextMenuStrip() };
        _icon.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        BuildMenu();

        _hotkeys.Pressed += OnHotkey;
        RegisterHotkeys();

        _poll.Tick += (_, _) => PollSafely();
        _redraw.Tick += (_, _) => Guard(Redraw);
        _poll.Start();
        PollSafely();
    }

    // ---- the 1-second check ----

    /// <summary>
    /// Fails closed. If the check itself breaks, we can no longer prove that measuring is allowed,
    /// so the box is hidden and PresentMon is stopped until a later check succeeds.
    /// </summary>
    private void PollSafely()
    {
        try { Poll(); }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log.Write($"Check failed, counter switched off until it works again: {e.GetType().Name}: {e.Message}");
            _decision = new Decision(Mode.Idle, null, false);
            _area = null;
            try { _redraw.Stop(); _overlay.HideBox(); } catch (Exception e2) when (e2 is not OutOfMemoryException) { }
            try { _runner.Stop(); } catch (Exception e2) when (e2 is not OutOfMemoryException) { }
        }
    }

    private void Poll()
    {
        ReloadSettingsIfChanged();

        bool overrideOn = _settings.ShowOverAntiCheatGames; // The owner's switch, off by default
        _detect = _detector.Poll(_safeList, _approved, hwnd => ToRect(Screen.FromHandle(hwnd).Bounds), overrideOn, _settings.MeasureEverything,
            _settings.AlwaysOn ? ToRect(GameScreen().Bounds) : null);
        // The detector only reports a "game" for an app that is on the approved list and not on the safe list.
        string? game = _detect.GameName;
        bool approved = _detect.GamePid is not null;
        // The app that was last in front and is not turned on yet. It is offered in the tray menu.
        string? candidate = _detect.CandidateName;
        bool candidateSafeListed = candidate is not null && !overrideOn && _safeList.Matches(candidate);

        // While an anti-cheat game runs, the only thing that may ever be measured is the fullscreen app
        // in front, and only if the owner switched FpsOnSidePanel on. ModeDecider enforces that.
        int? pidForDecision = _detect.GamePid;
        if (_detect.SafeListRunning && !overrideOn && pidForDecision is null && _detect.CandidateLooksLikeGame) pidForDecision = _detect.CandidatePid;

        var decision = _userHidden
            ? new Decision(Mode.Idle, null, false)
            : ModeDecider.Decide(_detect.SafeListRunning, pidForDecision, approved, _settings.FpsOnSidePanel,
                _settings.AlwaysOn, overrideOn);

        // Work out where the box goes. Null means "hide".
        Rectangle? area = null;
        string corner = _settings.Corner;
        bool showFps = decision.ShowFps;
        if (decision.Mode == Mode.Overlay && _settings.AlwaysOn)
        {
            // Always on: the box stays put on the game screen (the main monitor). It does not follow the
            // mouse to other monitors, and the game there keeps being measured while you click elsewhere.
            area = GameScreen().Bounds;
        }
        else if (decision.Mode == Mode.Overlay && decision.MeasurePid is not null && _detect.GameForeground && _detect.GameBounds is { } gb)
        {
            area = Screen.FromRectangle(ToRectangle(gb)).Bounds;
        }
        else if (decision.Mode == Mode.SidePanel)
        {
            // Every monitor that has a window of an anti-cheat game on it is off limits, and so is the
            // monitor of the fullscreen app in front. If none can be identified, the panel hides.
            var screens = Screen.AllScreens;
            var blocked = new HashSet<int>();
            foreach (var w in _detect.SafeWindows)
                if (IndexOf(screens, Screen.FromRectangle(ToRectangle(w))) is int wi) blocked.Add(wi);
            if (_detect.GameBounds is { } b && IndexOf(screens, Screen.FromRectangle(ToRectangle(b))) is int gi) blocked.Add(gi);
            if (_detect.CandidateLooksLikeGame && _detect.CandidateBounds is { } cb && IndexOf(screens, Screen.FromRectangle(ToRectangle(cb))) is int ci) blocked.Add(ci);
            int primary = Math.Max(0, Array.FindIndex(screens, s => s.Primary));
            int? pick = Display.PickSideMonitor(_settings.SideMonitorIndex, screens.Length, blocked, primary);
            if (pick is int i) { area = screens[i].Bounds; corner = _settings.SideCorner; }
        }

        // Hide first, then stop measuring: whenever the box has to go away or move, it is gone
        // before PresentMon is shut down (shutting down can take a moment).
        bool moved = area != _area || decision.Mode != _decision.Mode;
        _decision = decision;
        _showFps = showFps;
        _area = area;
        _corner = corner;
        if (moved)
        {
            _overlay.SetMoveMode(false); // a half-finished drag is dropped if the box has to go away or change monitors
            _overlay.HideBox();
        }
        if (area is null && _redraw.Enabled) _redraw.Stop();

        if (decision.MeasurePid is int pid) _runner.EnsureRunningFor(pid); else _runner.Stop();

        if (area is not null)
        {
            _hw = _hardware.Read();
            if (moved || !_redraw.Enabled) Redraw();
            if (!_redraw.Enabled) _redraw.Start();
            _overlay.KeepOnTop();
        }

        if (_detect.CandidateLooksLikeGame) PromptForNewGame(candidate, candidateSafeListed);
        _icon.Text = Tooltip(game, candidate, candidateSafeListed);
    }

    // ---- 4 times a second, only while the box is showing ----

    private void Redraw()
    {
        if (_area is not { } area) { _overlay.HideBox(); return; }
        var stats = _showFps ? _feed.Snapshot(_runner.SecondsSinceLastLine) : default;
        var lines = Display.Build(_decision.Mode, _settings.AdvancedView, _showFps, stats, _hw, _settings.Compact);
        if (_overlay.MoveMode)
        {
            var withHint = new List<Line>(lines) { new("Drag me, then tray menu: Done moving", Level.Warn) };
            lines = withHint;
        }
        // A hand-placed spot only applies to the box over a game, never to the side panel.
        Point? spot = _decision.Mode == Mode.Overlay && _settings.CustomX is int cx && _settings.CustomY is int cy ? new Point(cx, cy) : null;
        _overlay.SetContent(lines, area, _corner, _settings.Scale, _settings.Compact, spot);
    }

    // ---- tray ----

    private void BuildMenu()
    {
        var menu = _icon.ContextMenuStrip!;
        menu.Items.Clear();

        string? game = _detect.GameName;
        string? candidate = _detect.CandidateName;
        if (candidate is not null)
        {
            if (!_settings.ShowOverAntiCheatGames && _safeList.Matches(candidate))
                menu.Items.Add(new ToolStripMenuItem($"{candidate} is on the safe list (no counter over it)") { Enabled = false });
            else
                menu.Items.Add($"Turn counter ON for {candidate}", null, (_, _) => SetApproved(candidate, true));
        }
        if (game is not null && !_settings.MeasureEverything)
            menu.Items.Add($"Turn counter OFF for {game}", null, (_, _) => SetApproved(game, false));
        if (candidate is null && game is null && !_settings.MeasureEverything)
            menu.Items.Add(new ToolStripMenuItem("No game seen yet: click into your game, then open this menu again") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add(_userHidden ? "Show counter" : "Hide counter", null, (_, _) => ToggleHidden());
        menu.Items.Add(new ToolStripMenuItem("Advanced view", null, (_, _) => ToggleAdvanced()) { Checked = _settings.AdvancedView });
        menu.Items.Add(new ToolStripMenuItem("Slim layout", null, (_, _) => ToggleCompact()) { Checked = _settings.Compact });
        menu.Items.Add(new ToolStripMenuItem("Always on", null, (_, _) => ToggleAlwaysOn()) { Checked = _settings.AlwaysOn });
        menu.Items.Add(new ToolStripMenuItem("FPS for every app (no asking)", null, (_, _) => ToggleMeasureEverything()) { Checked = _settings.MeasureEverything });
        menu.Items.Add(new ToolStripMenuItem("Show over anti-cheat games (BAN RISK)", null, (_, _) => ToggleOverride()) { Checked = _settings.ShowOverAntiCheatGames });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_overlay.MoveMode ? "Done moving (save this spot)" : "Move counter (drag it)", null, (_, _) => ToggleMove());
        menu.Items.Add($"Jump to next corner ({_settings.HotkeyMove})", null, (_, _) => NextCorner());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Open settings file", null, (_, _) => OpenInNotepad(_settingsPath));
        menu.Items.Add("Open log", null, (_, _) => OpenInNotepad(Log.PathOnDisk));
        menu.Items.Add(new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartWithWindows()) { Checked = StartsWithWindows() });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
    }

    private string Tooltip(string? game, string? candidate, bool candidateSafeListed)
    {
        string text = _userHidden ? "FPS Counter: hidden"
            : _decision.Mode == Mode.SidePanel ? "FPS Counter: anti-cheat game running, PC stats only"
            : _decision.Mode == Mode.Overlay && _showFps ? $"FPS Counter: on for {game}"
            : candidate is not null && !candidateSafeListed ? $"FPS Counter: off for {candidate} (right-click to turn on)"
            : "FPS Counter: waiting for a game";
        if (_decision.MeasurePid is not null && _runner.LastError is string err) text = "FPS Counter: " + err;
        return text.Length > 120 ? text[..120] : text; // tray tooltips have a length limit
    }

    private void PromptForNewGame(string? candidate, bool safeListed)
    {
        if (candidate is null || safeListed || _userHidden || _detect.SafeListRunning) return;
        if (!_prompted.Add(candidate)) return;
        _icon.ShowBalloonTip(6000, "FPS Counter", $"New game: {candidate}. Right-click the tray icon to turn the counter on for it.", ToolTipIcon.Info);
    }

    private void SetApproved(string game, bool on)
    {
        _settings.ApprovedGames.RemoveAll(g => string.Equals(SafeList.Normalize(g), SafeList.Normalize(game), StringComparison.OrdinalIgnoreCase));
        if (on) _settings.ApprovedGames.Add(SafeList.Normalize(game));
        SaveSettings();
        _approved = new SafeList(_settings.ApprovedGames);
        PollSafely();
    }

    private void ToggleHidden()
    {
        _userHidden = !_userHidden;
        PollSafely();
    }

    private void ToggleAdvanced()
    {
        _settings.AdvancedView = !_settings.AdvancedView;
        SaveSettings();
        if (_redraw.Enabled) Guard(Redraw);
    }

    private void ToggleAlwaysOn()
    {
        _settings.AlwaysOn = !_settings.AlwaysOn;
        SaveSettings();
        PollSafely();
    }

    private void ToggleMeasureEverything()
    {
        _settings.MeasureEverything = !_settings.MeasureEverything;
        SaveSettings();
        PollSafely();
    }

    private void ToggleOverride()
    {
        _settings.ShowOverAntiCheatGames = !_settings.ShowOverAntiCheatGames;
        Log.Write(_settings.ShowOverAntiCheatGames
            ? "Switched ON: show over anti-cheat games. The safe list no longer hides the counter."
            : "Switched OFF: show over anti-cheat games. The safe list protects again.");
        SaveSettings();
        PollSafely();
    }

    private void ToggleCompact()
    {
        _settings.Compact = !_settings.Compact;
        SaveSettings();
        if (_redraw.Enabled) Guard(Redraw);
    }

    /// <summary>Jumps the box to the next corner and forgets any hand-placed spot.</summary>
    private void NextCorner()
    {
        _overlay.SetMoveMode(false);
        if (_decision.Mode == Mode.SidePanel)
            _settings.SideCorner = Settings.NextCorner(_settings.SideCorner);
        else
        {
            _settings.Corner = Settings.NextCorner(_settings.Corner);
            _settings.CustomX = null;
            _settings.CustomY = null;
        }
        SaveSettings();
        PollSafely();
        if (_redraw.Enabled) Guard(Redraw);
    }

    /// <summary>First click: the box becomes draggable. Second click: its spot is saved and it is click-through again.</summary>
    private void ToggleMove()
    {
        if (_overlay.MoveMode)
        {
            if (_area is { } area && _overlay.Visible)
            {
                _settings.CustomX = _overlay.Left - area.Left;
                _settings.CustomY = _overlay.Top - area.Top;
                SaveSettings();
            }
            _overlay.SetMoveMode(false);
        }
        else if (_decision.Mode == Mode.Overlay && _area is not null && _overlay.Visible)
        {
            _overlay.SetMoveMode(true);
        }
        else
        {
            _icon.ShowBalloonTip(6000, "FPS Counter", "The counter has to be showing over a game before you can drag it. Click into your game first, or use Jump to next corner.", ToolTipIcon.Info);
            return;
        }
        if (_redraw.Enabled) Guard(Redraw);
    }

    // ---- hotkeys ----

    private void RegisterHotkeys()
    {
        _hotkeys.Clear();
        TryRegister(HotkeyToggleId, _settings.HotkeyToggle, "show/hide");
        TryRegister(HotkeyViewId, _settings.HotkeyView, "simple/advanced");
        TryRegister(HotkeyMoveId, _settings.HotkeyMove, "next corner");
    }

    private void TryRegister(int id, string text, string what)
    {
        if (!Hotkey.TryParse(text, out uint mods, out uint vk))
        {
            Log.Write($"Hotkey for {what} is not valid: \"{text}\". Use something like Ctrl+Alt+F.");
            return;
        }
        if (!_hotkeys.Register(id, mods, vk))
        {
            Log.Write($"Hotkey {text} ({what}) is already used by another app.");
            _icon.ShowBalloonTip(6000, "FPS Counter", $"The hotkey {text} ({what}) is taken by another app. Change it in the settings file.", ToolTipIcon.Warning);
        }
    }

    private void OnHotkey(int id)
    {
        if (id == HotkeyToggleId) ToggleHidden();
        else if (id == HotkeyViewId) ToggleAdvanced();
        else if (id == HotkeyMoveId) NextCorner();
    }

    // ---- settings ----

    private DateTime Stamp()
    {
        try { return File.GetLastWriteTimeUtc(_settingsPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    private void SaveSettings()
    {
        if (!_settings.Save(_settingsPath)) Log.Write("Could not save the settings file.");
        _settingsStamp = Stamp();
    }

    private void ReloadSettingsIfChanged()
    {
        var stamp = Stamp();
        if (stamp == _settingsStamp) return;
        _settings = Settings.Load(_settingsPath);
        _settingsStamp = Stamp();
        _safeList = new SafeList(_settings.SafeList);
        _approved = new SafeList(_settings.ApprovedGames);
        RegisterHotkeys();
        Log.Write("Settings reloaded.");
    }

    private static void OpenInNotepad(string path)
    {
        try { Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = false, ArgumentList = { path } })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { Log.Write("Could not open Notepad: " + e.Message); }
    }

    private static bool StartsWithWindows()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunValue) is not null; }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    private void ToggleStartWithWindows()
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (k.GetValue(RunValue) is not null) k.DeleteValue(RunValue, false);
            else if (Environment.ProcessPath is string exe) k.SetValue(RunValue, $"\"{exe}\"");
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            Log.Write("Could not change Start with Windows: " + e.Message);
        }
    }

    // ---- helpers ----

    /// <summary>One bad tick must never take the app down mid-game. Log it and carry on.</summary>
    private static void Guard(Action a)
    {
        try { a(); }
        catch (Exception e) when (e is not OutOfMemoryException) { Log.Write($"Unexpected error: {e.GetType().Name}: {e.Message}"); }
    }

    /// <summary>The app's own icon at tray size. Falls back to the plain Windows icon if it cannot be read.</summary>
    private static Icon LoadIcon()
    {
        try
        {
            using var stream = typeof(TrayApp).Assembly.GetManifestResourceStream("app.ico");
            if (stream is not null) return new Icon(stream, SystemInformation.SmallIconSize);
        }
        catch (Exception e) when (e is ArgumentException or IOException or System.ComponentModel.Win32Exception)
        {
            Log.Write("Could not load the app icon: " + e.Message);
        }
        return SystemIcons.Application;
    }

    /// <summary>The monitor games run on: Windows' main display.</summary>
    private static Screen GameScreen() => Screen.PrimaryScreen ?? Screen.AllScreens[0];

    private static NativeMethods.RECT ToRect(Rectangle r) => new() { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
    private static Rectangle ToRectangle(NativeMethods.RECT r) => Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
    private static int? IndexOf(Screen[] screens, Screen s)
    {
        int i = Array.FindIndex(screens, x => x.DeviceName == s.DeviceName);
        return i >= 0 ? i : null;
    }

    protected override void ExitThreadCore()
    {
        _poll.Stop();
        _redraw.Stop();
        _hotkeys.Dispose();
        _runner.Dispose();
        _hardware.Dispose();
        _overlay.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        base.ExitThreadCore();
    }

    /// <summary>A message-only style window whose one job is to receive WM_HOTKEY.</summary>
    private sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private readonly List<int> _ids = new();
        public event Action<int>? Pressed;

        public HotkeyWindow() => CreateHandle(new CreateParams());

        public bool Register(int id, uint mods, uint vk)
        {
            if (!NativeMethods.RegisterHotKey(Handle, id, mods | NativeMethods.MOD_NOREPEAT, vk)) return false;
            _ids.Add(id);
            return true;
        }

        public void Clear()
        {
            foreach (int id in _ids) NativeMethods.UnregisterHotKey(Handle, id);
            _ids.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_HOTKEY) Pressed?.Invoke((int)m.WParam);
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Clear();
            DestroyHandle();
        }
    }
}
