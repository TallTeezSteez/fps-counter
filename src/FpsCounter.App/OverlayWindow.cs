using System.Drawing.Drawing2D;
using FpsCounter.Core;

namespace FpsCounter.App;

/// <summary>
/// The box. An ordinary always-on-top window that belongs to this app: it never takes focus,
/// clicks pass straight through it, and it is not attached to any game.
/// In move mode (tray menu) it stops being click-through so it can be dragged to a new spot.
/// </summary>
internal sealed class OverlayWindow : Form
{
    private const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_NCHITTEST = 0x84, WM_MOUSEACTIVATE = 0x21, HTTRANSPARENT = -1, HTCAPTION = 2, MA_NOACTIVATE = 3;
    private const int GWL_EXSTYLE = -20;

    private static readonly Color Back = Color.FromArgb(18, 18, 20);
    private static readonly Color Accent = Color.FromArgb(0xFF, 0x9F, 0x1A);
    private static readonly Color TextNormal = Color.White;
    private static readonly Color TextWarn = Color.FromArgb(0xFF, 0xD2, 0x3F);
    private static readonly Color TextBad = Color.FromArgb(0xFF, 0x4D, 0x4D);

    private IReadOnlyList<Line> _lines = Array.Empty<Line>();
    private Font? _big, _small;
    private double _fontScale = -1;
    private bool _fontCompact;
    private int _pad, _bar;
    private Size _lastSize;

    /// <summary>True while the box can be dragged with the mouse.</summary>
    public bool MoveMode { get; private set; }

    public OverlayWindow()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        TopMost = true;
        BackColor = Back;
        Opacity = 0.88;
        DoubleBuffered = true;
        Text = "FPS Counter";
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_LAYERED | WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_NCHITTEST) { m.Result = (IntPtr)(MoveMode ? HTCAPTION : HTTRANSPARENT); return; }
        if (m.Msg == WM_MOUSEACTIVATE) { m.Result = (IntPtr)MA_NOACTIVATE; return; } // dragging must not pull focus off the game
        base.WndProc(ref m);
    }

    /// <summary>Turns dragging on or off. While on, the box takes mouse clicks instead of passing them through.</summary>
    public void SetMoveMode(bool on)
    {
        if (MoveMode == on) return;
        MoveMode = on;
        if (IsHandleCreated)
        {
            long ex = NativeMethods.GetWindowLongPtrW(Handle, GWL_EXSTYLE).ToInt64();
            ex = on ? ex & ~(long)WS_EX_TRANSPARENT : ex | WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLongPtrW(Handle, GWL_EXSTYLE, new IntPtr(ex));
        }
        Cursor = on ? Cursors.SizeAll : Cursors.Default;
        Invalidate();
    }

    /// <summary>
    /// Draws these lines on the given monitor area: at the hand-placed spot if there is one, otherwise in the corner.
    /// An empty list hides the box.
    /// </summary>
    public void SetContent(IReadOnlyList<Line> lines, Rectangle area, string corner, double scale, bool compact, Point? customSpot)
    {
        if (lines.Count == 0) { HideBox(); return; }

        EnsureFonts(scale, compact);
        _pad = (int)Math.Round((compact ? 6 : 10) * scale);
        _bar = (int)Math.Round((compact ? 3 : 4) * scale);
        int margin = (int)Math.Round((compact ? 10 : 16) * scale);

        int width = 0, height = _pad * 2;
        for (int i = 0; i < lines.Count; i++)
        {
            var size = TextRenderer.MeasureText(lines[i].Text, i == 0 ? _big! : _small!, Size.Empty, TextFormatFlags.NoPadding);
            width = Math.Max(width, size.Width);
            height += size.Height;
        }
        // Round the width up to steps so the box does not jitter as digits change.
        int step = (int)Math.Round((compact ? 10 : 20) * scale);
        width = ((width + _bar + _pad * 2) / step + 1) * step;

        Point location;
        if (MoveMode && Visible)
        {
            location = Location; // the user is dragging it: only the size may change
        }
        else if (customSpot is { } c)
        {
            var (x, y) = Display.ClampSpot(c.X, c.Y, area.Left, area.Top, area.Width, area.Height, width, height);
            location = new Point(x, y);
        }
        else
        {
            int x = corner.EndsWith("Right", StringComparison.Ordinal) ? area.Right - margin - width : area.Left + margin;
            int y = corner.StartsWith("Bottom", StringComparison.Ordinal) ? area.Bottom - margin - height : area.Top + margin;
            location = new Point(x, y);
        }
        var bounds = new Rectangle(location, new Size(width, height));

        _lines = lines;
        if (Bounds != bounds) Bounds = bounds;
        if (_lastSize != bounds.Size)
        {
            _lastSize = bounds.Size;
            using var path = Rounded(new Rectangle(Point.Empty, bounds.Size), (int)Math.Round((compact ? 5 : 8) * scale));
            Region?.Dispose();
            Region = new Region(path);
        }
        if (!Visible) Show();
        Invalidate();
    }

    public void HideBox()
    {
        if (Visible) Hide();
    }

    /// <summary>Games can push other windows down; put the box back on top without taking focus.</summary>
    public void KeepOnTop()
    {
        if (!Visible || !IsHandleCreated) return;
        NativeMethods.SetWindowPos(Handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER | NativeMethods.SWP_NOSENDCHANGING);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Back);
        if (_lines.Count == 0 || _big is null || _small is null) return;

        using (var accent = new SolidBrush(MoveMode ? TextWarn : Accent)) g.FillRectangle(accent, 0, 0, _bar, Height);

        int y = _pad;
        for (int i = 0; i < _lines.Count; i++)
        {
            var font = i == 0 ? _big : _small;
            var color = _lines[i].Level switch { Level.Bad => TextBad, Level.Warn => TextWarn, _ => TextNormal };
            var size = TextRenderer.MeasureText(_lines[i].Text, font, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, _lines[i].Text, font, new Point(_bar + _pad, y), color, Back, TextFormatFlags.NoPadding);
            y += size.Height;
        }
    }

    private void EnsureFonts(double scale, bool compact)
    {
        if (_big is not null && Math.Abs(scale - _fontScale) < 0.001 && compact == _fontCompact) return;
        _big?.Dispose();
        _small?.Dispose();
        _fontScale = scale;
        _fontCompact = compact;
        _big = new Font("Segoe UI", (float)((compact ? 15 : 26) * scale), FontStyle.Bold, GraphicsUnit.Pixel);
        _small = new Font("Segoe UI", (float)((compact ? 12 : 15) * scale), FontStyle.Bold, GraphicsUnit.Pixel);
        _lastSize = Size.Empty;
    }

    private static GraphicsPath Rounded(Rectangle r, int radius)
    {
        int d = Math.Max(2, radius * 2);
        var p = new GraphicsPath();
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _big?.Dispose(); _small?.Dispose(); }
        base.Dispose(disposing);
    }
}
