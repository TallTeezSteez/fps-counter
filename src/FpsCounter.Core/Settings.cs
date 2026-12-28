using System.Text.Json;
using System.Text.Json.Serialization;

namespace FpsCounter.Core;

/// <summary>User settings, stored as %AppData%\FpsCounter\settings.json. Safe to hand-edit.</summary>
public sealed class Settings
{
    public static readonly string[] Corners = { "TopLeft", "TopRight", "BottomLeft", "BottomRight" };

    /// <summary>
    /// Games with kernel anti-cheat. While any of these is running, nothing is drawn over the game
    /// and nothing reads the game's frames. Names are exe names without ".exe"; * is a wildcard.
    /// BEService / EasyAntiCheat / EAAntiCheat catch any game that uses those anti-cheats.
    /// </summary>
    public static readonly string[] DefaultSafeList =
    {
        "cod", "cod*-cod", "ModernWarfare*", "BlackOps*",
        "bf1", "bf4", "bfv", "bf2042", "bf6", "Battlefield*",
        "EscapeFromTarkov*", "RainbowSix*",
        "VALORANT*", "League of Legends", "LeagueClient*", "RiotClientServices",
        "BEService*", "EasyAntiCheat*", "EAAntiCheat*",
    };

    /// <summary>Corner of the game's monitor for the over-game box.</summary>
    public string Corner { get; set; } = "TopLeft";
    public double Scale { get; set; } = 1.0;

    /// <summary>Slim layout: everything on as few lines as possible. Set to false for the big stacked layout.</summary>
    public bool Compact { get; set; } = true;

    /// <summary>
    /// A hand-placed spot for the over-game box, as pixels from the monitor's top-left corner.
    /// Set by dragging the box (tray menu > Move counter). When both are set they win over Corner.
    /// </summary>
    public int? CustomX { get; set; }
    public int? CustomY { get; set; }

    /// <summary>Which monitor the side panel uses (0 = first). It never uses the game's monitor.</summary>
    public int SideMonitorIndex { get; set; } = 1;
    public string SideCorner { get; set; } = "TopLeft";

    public bool AdvancedView { get; set; }

    /// <summary>
    /// Keep the box up all the time, not only over games it is turned on for. Where no approved app is
    /// in front it shows PC stats; it still only reads frames for apps on ApprovedGames.
    /// </summary>
    public bool AlwaysOn { get; set; } = true;

    /// <summary>
    /// Show FPS for whatever app is in front without asking first.
    /// When off, an app only gets FPS after it is turned on from the tray menu (ApprovedGames).
    /// The safe list still applies either way unless ShowOverAntiCheatGames is on.
    /// </summary>
    public bool MeasureEverything { get; set; } = true;

    /// <summary>
    /// OFF by default. When on, anti-cheat games are treated like any other game: the box is drawn over
    /// them and, once the game is approved, its frames are read. This is the owner's choice to make from
    /// the tray menu. It can get an account banned, and nobody outside the game's maker can say how likely.
    /// </summary>
    public bool ShowOverAntiCheatGames { get; set; }

    /// <summary>
    /// Off by default. When on, the side panel also shows FPS in safe-list games, which means
    /// reading Windows' frame record for that game. Very low risk, but not zero.
    /// </summary>
    public bool FpsOnSidePanel { get; set; }

    public string HotkeyToggle { get; set; } = "Ctrl+Alt+F";
    public string HotkeyView { get; set; } = "Ctrl+Alt+G";
    /// <summary>Jumps the box to the next corner, for when the game's own HUD is in the way.</summary>
    public string HotkeyMove { get; set; } = "Ctrl+Alt+M";

    public List<string> SafeList { get; set; } = DefaultSafeList.ToList();

    /// <summary>
    /// Games the counter is allowed to draw over. A game that is not on this list gets nothing
    /// until it is turned on from the tray menu. Unknown games are never measured by default.
    /// </summary>
    public List<string> ApprovedGames { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FpsCounter", "settings.json");

    /// <summary>
    /// Never throws. A missing file is created. A file that is not valid JSON is kept as settings.bad.json
    /// and replaced with defaults. A file that is only busy (an editor is saving it) is left alone and
    /// defaults are used until the next reload.
    /// </summary>
    public static Settings Load(string path)
    {
        Settings? s = null;
        bool writeDefaults = false;
        try
        {
            if (File.Exists(path)) s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json);
            else writeDefaults = true;
        }
        catch (JsonException)
        {
            try
            {
                var bad = Path.Combine(Path.GetDirectoryName(path) ?? ".", "settings.bad.json");
                File.Copy(path, bad, overwrite: true);
                writeDefaults = true; // only replace the broken file once a copy of it is safely kept
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            // Busy or unreadable right now: do not touch the user's file.
        }

        s ??= new Settings();
        s.Repair();
        if (writeDefaults) s.Save(path);
        return s;
    }

    /// <summary>Never throws; a failed save just means the change is lost on restart.</summary>
    public bool Save(string path)
    {
        try
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>TopLeft, TopRight, BottomRight, BottomLeft, and round again.</summary>
    public static string NextCorner(string corner) => corner switch
    {
        "TopLeft" => "TopRight",
        "TopRight" => "BottomRight",
        "BottomRight" => "BottomLeft",
        _ => "TopLeft",
    };

    private void Repair()
    {
        if (CustomX is null || CustomY is null) { CustomX = null; CustomY = null; }
        if (string.IsNullOrWhiteSpace(HotkeyMove)) HotkeyMove = "Ctrl+Alt+M";
        if (!Corners.Contains(Corner)) Corner = "TopLeft";
        if (!Corners.Contains(SideCorner)) SideCorner = "TopLeft";
        if (!(Scale >= 0.5 && Scale <= 4.0)) Scale = 1.0;
        if (SideMonitorIndex < 0) SideMonitorIndex = 1;
        if (string.IsNullOrWhiteSpace(HotkeyToggle)) HotkeyToggle = "Ctrl+Alt+F";
        if (string.IsNullOrWhiteSpace(HotkeyView)) HotkeyView = "Ctrl+Alt+G";
        // An empty safe list is treated as a mistake, not a choice: the protection never switches off.
        if (SafeList is null || SafeList.Count(p => !string.IsNullOrWhiteSpace(p)) == 0) SafeList = DefaultSafeList.ToList();
        ApprovedGames ??= new();
    }
}
