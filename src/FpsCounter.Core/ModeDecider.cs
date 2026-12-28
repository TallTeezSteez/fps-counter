namespace FpsCounter.Core;

public enum Mode
{
    /// <summary>Nothing shown, nothing measured.</summary>
    Idle,
    /// <summary>Box over the game with frame numbers.</summary>
    Overlay,
    /// <summary>Panel on another monitor. PC stats only unless the user switched FPS on.</summary>
    SidePanel,
}

/// <param name="MeasurePid">The process PresentMon may watch, or null for "PresentMon must not run".</param>
public readonly record struct Decision(Mode Mode, int? MeasurePid, bool ShowFps);

public static class ModeDecider
{
    /// <summary>
    /// The one place that decides what the counter may do. The safe list wins over everything.
    /// </summary>
    /// <param name="safeListRunning">Any safe-list process is running anywhere on the PC.</param>
    /// <param name="gamePid">The fullscreen foreground app, if there is one.</param>
    /// <param name="gameApproved">That app is on the user's approved list.</param>
    /// <param name="fpsOnSidePanel">The user's opt-in to measure FPS in safe-list games.</param>
    /// <param name="alwaysOn">Keep the box up even when there is no approved game. Never measures anything by itself.</param>
    /// <param name="showOverSafeList">
    /// The owner's own override, off by default: treat anti-cheat games like any other game.
    /// Only the owner switches this on, from the tray menu, knowing it risks a ban.
    /// </param>
    public static Decision Decide(bool safeListRunning, int? gamePid, bool gameApproved, bool fpsOnSidePanel,
        bool alwaysOn = false, bool showOverSafeList = false)
    {
        if (safeListRunning && !showOverSafeList)
        {
            return fpsOnSidePanel && gamePid is int pid
                ? new Decision(Mode.SidePanel, pid, true)
                : new Decision(Mode.SidePanel, null, false);
        }

        if (gamePid is int g && gameApproved) return new Decision(Mode.Overlay, g, true);

        // Always on: the box stays up with PC stats, but an app that was never approved is never measured.
        if (alwaysOn) return new Decision(Mode.Overlay, null, false);

        return new Decision(Mode.Idle, null, false);
    }
}
