using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

internal static class UiTheme
{
    public static readonly Color TitleBar = Color.FromArgb(27, 29, 36);
    public static readonly Color Sidebar = Color.FromArgb(18, 20, 26);
    public static readonly Color Background = Color.FromArgb(23, 25, 32);
    public static readonly Color Surface = Color.FromArgb(31, 34, 44);
    public static readonly Color SurfaceHover = Color.FromArgb(40, 44, 57);
    public static readonly Color SurfaceAlt = Color.FromArgb(40, 44, 58);
    public static readonly Color Input = Color.FromArgb(24, 27, 35);
    public static readonly Color Terminal = Color.FromArgb(15, 17, 23);
    public static readonly Color RowSelected = Color.FromArgb(43, 42, 84);
    public static readonly Color Border = Color.FromArgb(48, 52, 67);
    public static readonly Color BorderSoft = Color.FromArgb(38, 42, 54);
    public static readonly Color Text = Color.FromArgb(240, 242, 248);
    public static readonly Color TextSoft = Color.FromArgb(203, 208, 222);
    public static readonly Color Muted = Color.FromArgb(139, 146, 164);
    public static readonly Color Accent = Color.FromArgb(124, 108, 255);
    public static readonly Color AccentBright = Color.FromArgb(152, 138, 255);
    public static readonly Color AccentSoft = Color.FromArgb(42, 39, 82);
    public static readonly Color Cyan = Color.FromArgb(76, 201, 240);
    public static readonly Color Blue = Color.FromArgb(96, 165, 250);
    public static readonly Color Pink = Color.FromArgb(236, 123, 190);
    public static readonly Color Success = Color.FromArgb(63, 207, 142);
    public static readonly Color Warning = Color.FromArgb(233, 168, 82);
    public static readonly Color Danger = Color.FromArgb(235, 98, 98);
    public static readonly Color SidebarText = Color.FromArgb(168, 175, 192);

    public static readonly Font Regular9 = new("Segoe UI", 9f);
    public static readonly Font Regular95 = new("Segoe UI", 9.5f);
    public static readonly Font Regular10 = new("Segoe UI", 10f);
    public static readonly Font Small8 = new("Segoe UI", 8f);
    public static readonly Font Small85 = new("Segoe UI", 8.5f);
    public static readonly Font Bold8 = new("Segoe UI", 8f, FontStyle.Bold);
    public static readonly Font Bold85 = new("Segoe UI", 8.5f, FontStyle.Bold);
    public static readonly Font Bold9 = new("Segoe UI", 9f, FontStyle.Bold);
    public static readonly Font Bold95 = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static readonly Font Bold105 = new("Segoe UI", 10.5f, FontStyle.Bold);
    public static readonly Font Bold11 = new("Segoe UI", 11f, FontStyle.Bold);
    public static readonly Font Bold12 = new("Segoe UI", 12f, FontStyle.Bold);
    public static readonly Font Bold13 = new("Segoe UI", 13f, FontStyle.Bold);
    public static readonly Font Bold16 = new("Segoe UI", 16f, FontStyle.Bold);
    public static readonly Font Bold19 = new("Segoe UI", 19f, FontStyle.Bold);
    public static readonly Font Bold20 = new("Segoe UI", 20f, FontStyle.Bold);
    public static readonly Font Mono95 = new("Consolas", 9.5f);
    public static readonly Font Mono10 = new("Consolas", 10f);
    public static readonly Font Mono105 = new("Consolas", 10.5f);

    public static Color Blend(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return Color.FromArgb(
            (int)(a.A + (b.A - a.A) * t),
            (int)(a.R + (b.R - a.R) * t),
            (int)(a.G + (b.G - a.G) * t),
            (int)(a.B + (b.B - a.B) * t));
    }

    public static Color WithAlpha(Color c, int alpha) => Color.FromArgb(Math.Clamp(alpha, 0, 255), c);

    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        radius = Math.Max(0f, Math.Min(radius, Math.Min(r.Width, r.Height) / 2f));
        if (radius <= 0.1f)
        {
            path.AddRectangle(r);
            return path;
        }

        var d = radius * 2f;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr windowHandle, string? subAppName, string? subIdList);

    public static void UseDarkScrollbars(Control control)
    {
        control.HandleCreated += (_, _) =>
        {
            try
            {
                SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
            }
            catch (Exception)
            {
            }
        };
    }

    public static ContextMenuStrip CreateMenu()
    {
        return new ContextMenuStrip
        {
            BackColor = Surface,
            ForeColor = Text,
            Renderer = new DarkMenuRenderer(),
            ShowImageMargin = false,
            Font = Regular95,
            Padding = new Padding(4, 6, 4, 6),
            DropShadowEnabled = true
        };
    }

    public static ToolStripMenuItem CreateMenuItem(string text, bool selected)
    {
        return new ToolStripMenuItem(text)
        {
            ForeColor = selected ? AccentBright : Text,
            Font = selected ? Bold95 : Regular95,
            Padding = new Padding(6, 5, 12, 5)
        };
    }
}

internal enum UiIcon
{
    None,
    Dashboard,
    Servers,
    Console,
    Files,
    Settings,
    Play,
    Stop,
    Restart,
    FolderOpen,
    Folder,
    File,
    Plus,
    ChevronDown,
    ArrowLeft,
    ArrowUp,
    ArrowRight,
    Refresh,
    Check,
    Close,
    Users,
    Activity,
    Chip,
    Clock,
    Globe,
    Copy
}

internal static class UiIcons
{
    public static void Draw(Graphics g, RectangleF bounds, UiIcon icon, Color color, float stroke = 1.7f)
    {
        if (icon == UiIcon.None) return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var s = Math.Min(bounds.Width, bounds.Height);
        var ox = bounds.X + (bounds.Width - s) / 2f;
        var oy = bounds.Y + (bounds.Height - s) / 2f;
        PointF P(float x, float y) => new(ox + x * s, oy + y * s);
        using var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var brush = new SolidBrush(color);

        switch (icon)
        {
            case UiIcon.Dashboard:
                foreach (var (x, y) in new[] { (0.12f, 0.12f), (0.56f, 0.12f), (0.12f, 0.56f), (0.56f, 0.56f) })
                {
                    using var tile = UiTheme.Rounded(new RectangleF(ox + x * s, oy + y * s, 0.32f * s, 0.32f * s), 0.09f * s);
                    g.FillPath(brush, tile);
                }
                break;
            case UiIcon.Servers:
                using (var rack1 = UiTheme.Rounded(new RectangleF(ox + 0.10f * s, oy + 0.16f * s, 0.80f * s, 0.28f * s), 0.09f * s)) g.DrawPath(pen, rack1);
                using (var rack2 = UiTheme.Rounded(new RectangleF(ox + 0.10f * s, oy + 0.56f * s, 0.80f * s, 0.28f * s), 0.09f * s)) g.DrawPath(pen, rack2);
                g.FillEllipse(brush, ox + 0.23f * s - stroke, oy + 0.30f * s - stroke, stroke * 2, stroke * 2);
                g.FillEllipse(brush, ox + 0.23f * s - stroke, oy + 0.70f * s - stroke, stroke * 2, stroke * 2);
                g.DrawLine(pen, P(0.48f, 0.30f), P(0.72f, 0.30f));
                g.DrawLine(pen, P(0.48f, 0.70f), P(0.72f, 0.70f));
                break;
            case UiIcon.Console:
                using (var term = UiTheme.Rounded(new RectangleF(ox + 0.08f * s, oy + 0.12f * s, 0.84f * s, 0.76f * s), 0.14f * s)) g.DrawPath(pen, term);
                g.DrawLines(pen, new[] { P(0.28f, 0.36f), P(0.43f, 0.50f), P(0.28f, 0.64f) });
                g.DrawLine(pen, P(0.54f, 0.66f), P(0.73f, 0.66f));
                break;
            case UiIcon.Files:
            case UiIcon.FolderOpen:
                using (var folder = new GraphicsPath())
                {
                    folder.AddLine(P(0.10f, 0.82f), P(0.10f, 0.28f));
                    folder.AddLine(P(0.10f, 0.28f), P(0.38f, 0.28f));
                    folder.AddLine(P(0.38f, 0.28f), P(0.47f, 0.40f));
                    folder.AddLine(P(0.47f, 0.40f), P(0.90f, 0.40f));
                    folder.AddLine(P(0.90f, 0.40f), P(0.90f, 0.82f));
                    folder.CloseFigure();
                    g.DrawPath(pen, folder);
                }
                break;
            case UiIcon.Folder:
                using (var filled = new GraphicsPath())
                {
                    filled.AddLine(P(0.08f, 0.84f), P(0.08f, 0.24f));
                    filled.AddLine(P(0.08f, 0.24f), P(0.38f, 0.24f));
                    filled.AddLine(P(0.38f, 0.24f), P(0.48f, 0.38f));
                    filled.AddLine(P(0.48f, 0.38f), P(0.92f, 0.38f));
                    filled.AddLine(P(0.92f, 0.38f), P(0.92f, 0.84f));
                    filled.CloseFigure();
                    g.FillPath(brush, filled);
                }
                break;
            case UiIcon.File:
                using (var doc = new GraphicsPath())
                {
                    doc.AddLine(P(0.20f, 0.10f), P(0.60f, 0.10f));
                    doc.AddLine(P(0.60f, 0.10f), P(0.82f, 0.32f));
                    doc.AddLine(P(0.82f, 0.32f), P(0.82f, 0.90f));
                    doc.AddLine(P(0.82f, 0.90f), P(0.20f, 0.90f));
                    doc.CloseFigure();
                    using var docPen = new Pen(color, stroke) { LineJoin = LineJoin.Round };
                    g.DrawPath(docPen, doc);
                    g.DrawLines(docPen, new[] { P(0.60f, 0.10f), P(0.60f, 0.32f), P(0.82f, 0.32f) });
                }
                break;
            case UiIcon.Settings:
                foreach (var (y, kx) in new[] { (0.26f, 0.36f), (0.50f, 0.66f), (0.74f, 0.46f) })
                {
                    g.DrawLine(pen, P(0.12f, y), P(0.88f, y));
                    g.FillEllipse(brush, ox + kx * s - 0.085f * s, oy + y * s - 0.085f * s, 0.17f * s, 0.17f * s);
                }
                break;
            case UiIcon.Play:
                g.FillPolygon(brush, new[] { P(0.28f, 0.16f), P(0.86f, 0.50f), P(0.28f, 0.84f) });
                break;
            case UiIcon.Stop:
                using (var stop = UiTheme.Rounded(new RectangleF(ox + 0.24f * s, oy + 0.24f * s, 0.52f * s, 0.52f * s), 0.10f * s)) g.FillPath(brush, stop);
                break;
            case UiIcon.Restart:
                float cx = 0.5f, cy = 0.5f, r = 0.32f, start = -55f, sweep = 285f;
                g.DrawArc(pen, ox + (cx - r) * s, oy + (cy - r) * s, 2 * r * s, 2 * r * s, start, sweep);
                var endAng = (start + sweep) * MathF.PI / 180f;
                var ex = ox + (cx + r * MathF.Cos(endAng)) * s;
                var ey = oy + (cy + r * MathF.Sin(endAng)) * s;
                var tx = -MathF.Sin(endAng);
                var ty = MathF.Cos(endAng);
                var nx = -ty;
                var ny = tx;
                var ah = 0.15f * s;
                var aw = 0.085f * s;
                g.FillPolygon(brush, new[]
                {
                    new PointF(ex + tx * ah, ey + ty * ah),
                    new PointF(ex + nx * aw, ey + ny * aw),
                    new PointF(ex - nx * aw, ey - ny * aw)
                });
                break;
            case UiIcon.Plus:
                g.DrawLine(pen, P(0.5f, 0.18f), P(0.5f, 0.82f));
                g.DrawLine(pen, P(0.18f, 0.5f), P(0.82f, 0.5f));
                break;
            case UiIcon.ChevronDown:
                g.DrawLines(pen, new[] { P(0.22f, 0.36f), P(0.5f, 0.64f), P(0.78f, 0.36f) });
                break;
            case UiIcon.ArrowLeft:
                g.DrawLines(pen, new[] { P(0.64f, 0.16f), P(0.30f, 0.50f), P(0.64f, 0.84f) });
                break;
            case UiIcon.ArrowRight:
                g.DrawLines(pen, new[] { P(0.36f, 0.16f), P(0.70f, 0.50f), P(0.36f, 0.84f) });
                break;
            case UiIcon.ArrowUp:
                g.DrawLine(pen, P(0.5f, 0.84f), P(0.5f, 0.18f));
                g.DrawLines(pen, new[] { P(0.22f, 0.46f), P(0.5f, 0.18f), P(0.78f, 0.46f) });
                break;
            case UiIcon.Refresh:
                g.DrawArc(pen, ox + 0.16f * s, oy + 0.16f * s, 0.68f * s, 0.68f * s, -50f, 290f);
                g.DrawLines(pen, new[] { P(0.60f, 0.14f), P(0.84f, 0.14f), P(0.84f, 0.38f) });
                break;
            case UiIcon.Check:
                g.DrawLines(pen, new[] { P(0.18f, 0.54f), P(0.42f, 0.78f), P(0.84f, 0.26f) });
                break;
            case UiIcon.Close:
                g.DrawLine(pen, P(0.2f, 0.2f), P(0.8f, 0.8f));
                g.DrawLine(pen, P(0.8f, 0.2f), P(0.2f, 0.8f));
                break;
            case UiIcon.Users:
                g.DrawEllipse(pen, ox + 0.28f * s, oy + 0.16f * s, 0.26f * s, 0.26f * s);
                g.DrawArc(pen, ox + 0.14f * s, oy + 0.52f * s, 0.54f * s, 0.48f * s, 180, 180);
                g.DrawEllipse(pen, ox + 0.62f * s, oy + 0.22f * s, 0.20f * s, 0.20f * s);
                g.DrawArc(pen, ox + 0.60f * s, oy + 0.56f * s, 0.34f * s, 0.34f * s, 200, 140);
                break;
            case UiIcon.Activity:
                g.DrawLines(pen, new[] { P(0.08f, 0.56f), P(0.32f, 0.56f), P(0.44f, 0.24f), P(0.58f, 0.80f), P(0.70f, 0.52f), P(0.92f, 0.52f) });
                break;
            case UiIcon.Chip:
                using (var chip = UiTheme.Rounded(new RectangleF(ox + 0.22f * s, oy + 0.22f * s, 0.56f * s, 0.56f * s), 0.10f * s)) g.DrawPath(pen, chip);
                using (var chipCore = UiTheme.Rounded(new RectangleF(ox + 0.38f * s, oy + 0.38f * s, 0.24f * s, 0.24f * s), 0.04f * s)) g.FillPath(brush, chipCore);
                foreach (var p in new[] { 0.34f, 0.5f, 0.66f })
                {
                    g.DrawLine(pen, P(p, 0.06f), P(p, 0.22f));
                    g.DrawLine(pen, P(p, 0.78f), P(p, 0.94f));
                    g.DrawLine(pen, P(0.06f, p), P(0.22f, p));
                    g.DrawLine(pen, P(0.78f, p), P(0.94f, p));
                }
                break;
            case UiIcon.Clock:
                g.DrawEllipse(pen, ox + 0.12f * s, oy + 0.12f * s, 0.76f * s, 0.76f * s);
                g.DrawLines(pen, new[] { P(0.5f, 0.30f), P(0.5f, 0.52f), P(0.66f, 0.62f) });
                break;
            case UiIcon.Globe:
                g.DrawEllipse(pen, ox + 0.10f * s, oy + 0.10f * s, 0.80f * s, 0.80f * s);
                g.DrawEllipse(pen, ox + 0.31f * s, oy + 0.10f * s, 0.38f * s, 0.80f * s);
                g.DrawLine(pen, P(0.10f, 0.50f), P(0.90f, 0.50f));
                g.DrawArc(pen, ox + 0.14f * s, oy + 0.06f * s, 0.72f * s, 0.52f * s, 200, 140);
                g.DrawArc(pen, ox + 0.14f * s, oy + 0.42f * s, 0.72f * s, 0.52f * s, 20, 140);
                break;
            case UiIcon.Copy:
                using (var front = UiTheme.Rounded(new RectangleF(ox + 0.12f * s, oy + 0.30f * s, 0.52f * s, 0.54f * s), 0.10f * s)) g.DrawPath(pen, front);
                g.DrawLines(pen, new[] { P(0.34f, 0.30f), P(0.34f, 0.16f), P(0.62f, 0.16f), P(0.88f, 0.16f), P(0.88f, 0.42f), P(0.88f, 0.66f), P(0.72f, 0.66f), P(0.64f, 0.66f) });
                break;
        }

        g.Restore(state);
    }
}

internal sealed class DarkMenuColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => UiTheme.Surface;
    public override Color MenuBorder => UiTheme.Border;
    public override Color MenuItemBorder => UiTheme.SurfaceHover;
    public override Color MenuItemSelected => UiTheme.SurfaceHover;
    public override Color MenuItemSelectedGradientBegin => UiTheme.SurfaceHover;
    public override Color MenuItemSelectedGradientEnd => UiTheme.SurfaceHover;
    public override Color ImageMarginGradientBegin => UiTheme.Surface;
    public override Color ImageMarginGradientMiddle => UiTheme.Surface;
    public override Color ImageMarginGradientEnd => UiTheme.Surface;
    public override Color SeparatorDark => UiTheme.Border;
    public override Color SeparatorLight => UiTheme.Border;
}

internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkMenuColorTable())
    {
        RoundedEdges = false;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var brush = new SolidBrush(UiTheme.Surface);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var pen = new Pen(UiTheme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = UiTheme.Rounded(new RectangleF(2, 0, e.Item.Width - 4, e.Item.Height - 1), 6);
        using var brush = new SolidBrush(UiTheme.SurfaceHover);
        g.FillPath(brush, path);
    }
}
internal enum ButtonStyle
{
    Primary,
    Secondary,
    Success,
    Danger,
    Warning,
    Ghost
}

internal sealed class ModernButton : Button
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private bool _hover;
    private bool _pressed;
    private float _hoverAmount;

    public ButtonStyle Style { get; set; } = ButtonStyle.Secondary;
    public UiIcon IconKind { get; set; } = UiIcon.None;
    public int CornerRadius { get; set; } = 10;
    public Color ContainerColor { get; set; } = UiTheme.Background;

    public ModernButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = UiTheme.Bold95;
        Cursor = Cursors.Hand;
        TabStop = false;
        _anim.Tick += (_, _) =>
        {
            var target = _hover ? 1f : 0f;
            _hoverAmount += (target - _hoverAmount) * 0.35f;
            if (Math.Abs(target - _hoverAmount) < 0.01f)
            {
                _hoverAmount = target;
                _anim.Stop();
            }
            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        _anim.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _pressed = false;
        _anim.Start();
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (mevent.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        _pressed = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    private (Color Base, Color Hover, Color Fore, bool Border) Palette()
    {
        return Style switch
        {
            ButtonStyle.Primary => (UiTheme.Accent, UiTheme.AccentBright, Color.White, false),
            ButtonStyle.Success => (Color.FromArgb(35, 153, 105), Color.FromArgb(46, 177, 123), Color.White, false),
            ButtonStyle.Danger => (Color.FromArgb(205, 76, 76), Color.FromArgb(228, 94, 94), Color.White, false),
            ButtonStyle.Warning => (Color.FromArgb(214, 156, 50), Color.FromArgb(238, 178, 66), Color.FromArgb(28, 24, 16), false),
            ButtonStyle.Secondary => (UiTheme.SurfaceAlt, Color.FromArgb(52, 57, 74), UiTheme.Text, true),
            _ => (ContainerColor, UiTheme.Blend(ContainerColor, Color.White, 0.09f), UiTheme.Text, false)
        };
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        var (baseColor, hoverColor, foreColor, hasBorder) = Palette();
        var amount = Enabled ? _hoverAmount : 0f;
        var backColor = UiTheme.Blend(baseColor, hoverColor, amount);
        if (_pressed && Enabled) backColor = UiTheme.Blend(backColor, Color.Black, 0.14f);
        if (!Enabled)
        {
            backColor = UiTheme.Blend(baseColor, ContainerColor, 0.55f);
            foreColor = UiTheme.Blend(foreColor, ContainerColor, 0.6f);
        }

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = UiTheme.Rounded(rect, CornerRadius))
        {
            using (var brush = new SolidBrush(backColor)) g.FillPath(brush, path);
            if (hasBorder)
            {
                using var pen = new Pen(UiTheme.Blend(UiTheme.Border, UiTheme.Accent, amount * 0.6f), 1f);
                g.DrawPath(pen, path);
            }
        }

        var hasIcon = IconKind != UiIcon.None;
        var textSize = TextRenderer.MeasureText(g, Text, Font, new Size(Width, Height), TextFormatFlags.NoPrefix);
        const float iconSize = 15f;
        const float gap = 8f;
        var total = (hasIcon ? iconSize + gap : 0f) + textSize.Width;
        var startX = (Width - total) / 2f;
        if (hasIcon)
        {
            UiIcons.Draw(g, new RectangleF(startX, (Height - iconSize) / 2f, iconSize, iconSize), IconKind, foreColor, 1.7f);
            startX += iconSize + gap;
        }
        TextRenderer.DrawText(g, Text, Font, new Rectangle((int)startX, 0, Width - (int)startX, Height), foreColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class IconButton : Button
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private bool _hover;
    private float _hoverAmount;

    public UiIcon IconKind { get; set; } = UiIcon.None;
    public Color ContainerColor { get; set; } = UiTheme.Surface;
    public int CornerRadius { get; set; } = 8;

    public IconButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Size = new Size(32, 32);
        Cursor = Cursors.Hand;
        TabStop = false;
        _anim.Tick += (_, _) =>
        {
            var target = _hover ? 1f : 0f;
            _hoverAmount += (target - _hoverAmount) * 0.35f;
            if (Math.Abs(target - _hoverAmount) < 0.01f)
            {
                _hoverAmount = target;
                _anim.Stop();
            }
            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        _anim.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _anim.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        using (var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), CornerRadius))
        using (var brush = new SolidBrush(UiTheme.Blend(ContainerColor, UiTheme.SurfaceHover, _hoverAmount)))
            g.FillPath(brush, path);
        var color = Enabled ? UiTheme.Blend(UiTheme.Muted, UiTheme.Text, _hoverAmount) : UiTheme.Blend(UiTheme.Muted, ContainerColor, 0.5f);
        var iconSize = Math.Min(Width, Height) * 0.46f;
        UiIcons.Draw(g, new RectangleF((Width - iconSize) / 2f, (Height - iconSize) / 2f, iconSize, iconSize), IconKind, color, 1.6f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class CardPanel : Panel
{
    public int CornerRadius { get; set; } = 14;
    public Color BorderColor { get; set; } = UiTheme.Border;
    public bool ShowBorder { get; set; } = true;
    public Color BackdropColor { get; set; } = UiTheme.Background;
    public bool ClipToRounded { get; set; }

    public CardPanel()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateRegion();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateRegion();
    }

    private void UpdateRegion()
    {
        if (!ClipToRounded || Width <= 0 || Height <= 0) return;
        using var path = UiTheme.Rounded(new RectangleF(0, 0, Width, Height), CornerRadius);
        var previous = Region;
        Region = new Region(path);
        previous?.Dispose();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackdropColor);
        using var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), CornerRadius);
        using (var brush = new SolidBrush(BackColor)) g.FillPath(brush, path);
        if (ShowBorder)
        {
            using var pen = new Pen(BorderColor, 1f);
            g.DrawPath(pen, path);
        }
        base.OnPaint(e);
    }
}

internal sealed class FieldHost : Panel
{
    private bool _focused;

    public TextBox Input { get; }
    public Color FillColor { get; set; } = UiTheme.Input;
    public int CornerRadius { get; set; } = 10;
    public string Prompt { get; set; } = string.Empty;

    public FieldHost(TextBox input, Color containerColor)
    {
        Input = input;
        BackColor = containerColor;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        input.BorderStyle = BorderStyle.None;
        input.BackColor = FillColor;
        input.ForeColor = UiTheme.Text;
        Controls.Add(input);
        input.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        input.LostFocus += (_, _) => { _focused = false; Invalidate(); };
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInput();
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        LayoutInput();
    }

    private void LayoutInput()
    {
        var left = string.IsNullOrEmpty(Prompt) ? 12 : 36;
        Input.Left = left;
        Input.Width = Math.Max(10, Width - left - 12);
        Input.Top = Math.Max(0, (Height - Input.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        using var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), CornerRadius);
        using (var brush = new SolidBrush(FillColor)) g.FillPath(brush, path);
        using (var pen = new Pen(_focused ? UiTheme.Accent : UiTheme.Border, _focused ? 1.5f : 1f)) g.DrawPath(pen, path);
        if (!string.IsNullOrEmpty(Prompt))
        {
            TextRenderer.DrawText(g, Prompt, UiTheme.Bold13, new Rectangle(14, 0, 24, Height), UiTheme.AccentBright, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

internal sealed class ToggleSwitch : Control
{
    private bool _checked;

    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(46, 26);
        Cursor = Cursors.Hand;
        BackColor = UiTheme.Surface;
        TabStop = false;
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Checked = !Checked;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        var track = new RectangleF(1, (Height - 22) / 2f, Width - 2, 22);
        using (var path = UiTheme.Rounded(track, 11))
        using (var brush = new SolidBrush(_checked ? UiTheme.Accent : Color.FromArgb(52, 58, 74)))
            g.FillPath(brush, path);
        const float knob = 16f;
        var kx = _checked ? Width - 4 - knob : 4f;
        var ky = (Height - knob) / 2f;
        using var knobBrush = new SolidBrush(Color.White);
        g.FillEllipse(knobBrush, kx, ky, knob, knob);
    }
}

internal sealed class ModernProgressBar : Control
{
    private float _value;

    public float Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(value, 0f, 1f);
            Invalidate();
        }
    }

    public ModernProgressBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Surface;
        Height = 8;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        using (var track = UiTheme.Rounded(new RectangleF(0, 0, Width, Height), Height / 2f))
        using (var brush = new SolidBrush(Color.FromArgb(42, 46, 60))) g.FillPath(brush, track);
        var w = Width * _value;
        if (w > 0.5f)
        {
            using var fill = UiTheme.Rounded(new RectangleF(0, 0, Math.Max(w, Height), Height), Height / 2f);
            using var brush = new SolidBrush(UiTheme.Accent);
            g.FillPath(brush, fill);
        }
    }
}

internal sealed class PickerButton : Button
{
    private bool _hover;
    private bool _open;

    public Color ContainerColor { get; set; } = UiTheme.Background;
    public Color FillColor { get; set; } = UiTheme.Surface;
    public string Placeholder { get; set; } = "Select…";

    public PickerButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = UiTheme.Regular95;
        Cursor = Cursors.Hand;
        TabStop = false;
        Size = new Size(220, 40);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        var fill = Enabled ? FillColor : UiTheme.Blend(FillColor, ContainerColor, 0.45f);
        var border = !Enabled ? UiTheme.BorderSoft : _open ? UiTheme.Accent : _hover ? UiTheme.Blend(UiTheme.Border, UiTheme.Accent, 0.45f) : UiTheme.Border;
        using var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 10);
        using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
        using (var pen = new Pen(border, _open ? 1.5f : 1f)) g.DrawPath(pen, path);
        var hasText = !string.IsNullOrWhiteSpace(Text);
        var textColor = hasText && Enabled ? UiTheme.Text : UiTheme.Muted;
        TextRenderer.DrawText(g, hasText ? Text : Placeholder, Font, new Rectangle(14, 0, Width - 46, Height), textColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        UiIcons.Draw(g, new RectangleF(Width - 30, (Height - 14) / 2f, 14, 14), UiIcon.ChevronDown, Enabled ? (_open || _hover ? UiTheme.AccentBright : UiTheme.Muted) : UiTheme.Muted, 1.6f);
    }

    public void ShowMenu(IReadOnlyList<string> items, int selectedIndex, Action<int> onSelected)
    {
        var menu = UiTheme.CreateMenu();
        for (var i = 0; i < items.Count; i++)
        {
            var index = i;
            var item = UiTheme.CreateMenuItem(items[i], index == selectedIndex);
            item.Click += (_, _) => onSelected(index);
            menu.Items.Add(item);
        }
        if (items.Count == 0)
        {
            menu.Items.Add(new ToolStripMenuItem("No options") { Enabled = false, ForeColor = UiTheme.Muted, Padding = new Padding(6, 5, 12, 5) });
        }
        _open = true;
        Invalidate();
        menu.Closed += (_, _) =>
        {
            _open = false;
            Invalidate();
        };
        menu.Show(this, new Point(0, Height + 4));
    }
}

internal sealed class StatCard : Control
{
    private string _caption = string.Empty;
    private string _value = "—";
    private string _subText = string.Empty;
    private Color _accent = UiTheme.Accent;

    public string Caption { get => _caption; set { _caption = value; Invalidate(); } }
    public string Value { get => _value; set { _value = value; Invalidate(); } }
    public string SubText { get => _subText; set { _subText = value; Invalidate(); } }
    public Color AccentColor { get => _accent; set { _accent = value; Invalidate(); } }
    public UiIcon IconKind { get; set; } = UiIcon.None;
    public Color ContainerColor { get; set; } = UiTheme.Background;

    public StatCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Background;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        using (var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 14))
        {
            using (var brush = new SolidBrush(UiTheme.Surface)) g.FillPath(brush, path);
            using (var pen = new Pen(UiTheme.BorderSoft, 1f)) g.DrawPath(pen, path);
        }

        var tileRect = new RectangleF(16, 16, 36, 36);
        using (var tile = UiTheme.Rounded(tileRect, 10))
        using (var tileBrush = new SolidBrush(UiTheme.WithAlpha(_accent, 36)))
            g.FillPath(tileBrush, tile);
        UiIcons.Draw(g, new RectangleF(25, 25, 18, 18), IconKind, _accent, 1.7f);

        TextRenderer.DrawText(g, _caption, UiTheme.Bold8, new Rectangle(62, 16, Width - 76, 18), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _value, UiTheme.Bold16, new Rectangle(16, 56, Width - 32, 32), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _subText, UiTheme.Small85, new Rectangle(16, 90, Width - 32, 18), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class HeroCard : Control
{
    public static readonly Color FillColor = Color.FromArgb(35, 38, 60);

    public string TitleText { get; set; } = string.Empty;
    public string MetaText { get; set; } = string.Empty;
    public string AddressText { get; set; } = string.Empty;
    public string StatusText { get; set; } = "Offline";
    public Color StatusColor { get; set; } = UiTheme.Warning;

    public HeroCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = FillColor;
        Height = 196;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutChildren();
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        LayoutChildren();
    }

    private void LayoutChildren()
    {
        var x = 28;
        var y = Height - 16 - 40;
        foreach (Control child in Controls)
        {
            child.Location = new Point(x, y);
            x += child.Width + 10;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiTheme.Background);
        using var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 18);
        using (var brush = new SolidBrush(FillColor)) g.FillPath(brush, path);
        var state = g.Save();
        g.SetClip(path);
        using (var glow = new SolidBrush(UiTheme.WithAlpha(UiTheme.Accent, 34))) g.FillEllipse(glow, Width - 190, -110, 290, 290);
        using (var glow2 = new SolidBrush(UiTheme.WithAlpha(UiTheme.Cyan, 20))) g.FillEllipse(glow2, Width - 90, 60, 190, 190);
        using (var ring = new Pen(UiTheme.WithAlpha(UiTheme.AccentBright, 36), 1.2f)) g.DrawEllipse(ring, Width - 250, -150, 390, 390);
        g.Restore(state);
        using (var border = new Pen(Color.FromArgb(58, 62, 92), 1f)) g.DrawPath(border, path);

        var titleWidth = Math.Max(120, Width - 300);
        var titleSize = TextRenderer.MeasureText(g, TitleText, UiTheme.Bold19, new Size(titleWidth, 40), TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, TitleText, UiTheme.Bold19, new Rectangle(28, 20, titleWidth, 38), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        var pillTextSize = TextRenderer.MeasureText(g, StatusText, UiTheme.Bold85, new Size(200, 26), TextFormatFlags.NoPrefix);
        var pillWidth = pillTextSize.Width + 34;
        var pillX = 28 + Math.Min(titleSize.Width, titleWidth) + 14;
        if (pillX + pillWidth > Width - 24) pillX = Math.Max(28, Width - 24 - pillWidth);
        using (var pillPath = UiTheme.Rounded(new RectangleF(pillX, 28, pillWidth, 26), 13))
        using (var pillBrush = new SolidBrush(UiTheme.WithAlpha(StatusColor, 46)))
            g.FillPath(pillBrush, pillPath);
        using (var dotBrush = new SolidBrush(StatusColor)) g.FillEllipse(dotBrush, pillX + 12, 37, 8, 8);
        TextRenderer.DrawText(g, StatusText, UiTheme.Bold85, new Rectangle((int)pillX + 26, 28, pillWidth, 26), StatusColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(g, MetaText, UiTheme.Regular95, new Rectangle(28, 64, Width - 340, 22), Color.FromArgb(172, 180, 204), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        var addressSize = TextRenderer.MeasureText(g, AddressText, UiTheme.Mono105, new Size(400, 26), TextFormatFlags.NoPrefix);
        var chipWidth = 44 + addressSize.Width + 8;
        using (var chipPath = UiTheme.Rounded(new RectangleF(28, 94, chipWidth, 30), 9))
        using (var chipBrush = new SolidBrush(Color.FromArgb(120, 14, 16, 24)))
            g.FillPath(chipBrush, chipPath);
        UiIcons.Draw(g, new RectangleF(38, 102, 14, 14), UiIcon.Servers, UiTheme.AccentBright, 1.4f);
        TextRenderer.DrawText(g, AddressText, UiTheme.Mono105, new Rectangle(58, 94, addressSize.Width + 12, 30), Color.FromArgb(228, 222, 255), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

internal sealed class InfoCard : Control
{
    public string Title { get; set; } = string.Empty;
    public IReadOnlyList<(string Label, string Value)> Rows { get; set; } = Array.Empty<(string, string)>();
    public Color ContainerColor { get; set; } = UiTheme.Background;

    public InfoCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Background;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        using (var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 16))
        {
            using (var brush = new SolidBrush(UiTheme.Surface)) g.FillPath(brush, path);
            using (var pen = new Pen(UiTheme.BorderSoft, 1f)) g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Title, UiTheme.Bold11, new Rectangle(22, 18, Width - 44, 24), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        using (var pen = new Pen(UiTheme.BorderSoft)) g.DrawLine(pen, 22, 54, Width - 22, 54);
        var compact = Rows.Count > 6;
        var y = compact ? 62 : 68;
        var step = compact ? 25 : 29;
        foreach (var row in Rows)
        {
            TextRenderer.DrawText(g, row.Label, UiTheme.Regular9, new Rectangle(22, y, Width / 2 - 10, 22), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, row.Value, UiTheme.Regular9, new Rectangle(Width / 2, y, Width / 2 - 22, 22), UiTheme.TextSoft, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            y += step;
        }
    }
}

internal sealed class ChecklistCard : Control
{
    public string Title { get; set; } = string.Empty;
    public IReadOnlyList<(string Text, bool Done, string Detail)> Items { get; set; } = Array.Empty<(string, bool, string)>();
    public string Footer { get; set; } = string.Empty;
    public Color ContainerColor { get; set; } = UiTheme.Background;

    public ChecklistCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Background;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        using (var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 16))
        {
            using (var brush = new SolidBrush(UiTheme.Surface)) g.FillPath(brush, path);
            using (var pen = new Pen(UiTheme.BorderSoft, 1f)) g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Title, UiTheme.Bold11, new Rectangle(22, 18, Width - 44, 24), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        using (var pen = new Pen(UiTheme.BorderSoft)) g.DrawLine(pen, 22, 54, Width - 22, 54);
        var y = 62;
        foreach (var item in Items)
        {
            var color = item.Done ? UiTheme.Success : UiTheme.Warning;
            using (var circle = new SolidBrush(UiTheme.WithAlpha(color, 46))) g.FillEllipse(circle, 22, y + 1, 18, 18);
            if (item.Done)
            {
                UiIcons.Draw(g, new RectangleF(26, y + 5, 10, 10), UiIcon.Check, UiTheme.Success, 1.7f);
            }
            else
            {
                using var warnPen = new Pen(UiTheme.Warning, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(warnPen, 31, y + 5, 31, y + 10);
                using var warnBrush = new SolidBrush(UiTheme.Warning);
                g.FillEllipse(warnBrush, 30, y + 13, 2.2f, 2.2f);
            }
            TextRenderer.DrawText(g, item.Text, UiTheme.Regular9, new Rectangle(50, y - 1, Width - 70, 19), UiTheme.TextSoft, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, item.Detail, UiTheme.Small8, new Rectangle(50, y + 15, Width - 70, 16), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            y += 35;
        }
        if (!string.IsNullOrEmpty(Footer))
        {
            using var pen = new Pen(UiTheme.BorderSoft);
            g.DrawLine(pen, 22, Height - 42, Width - 22, Height - 42);
            TextRenderer.DrawText(g, Footer, UiTheme.Small8, new Rectangle(22, Height - 36, Width - 44, 30), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }
}

internal sealed class ServerCard : Control
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private bool _hover;
    private float _hoverAmount;

    public string TitleText { get; set; } = string.Empty;
    public string MetaText { get; set; } = string.Empty;
    public string PortText { get; set; } = string.Empty;
    public string MemoryText { get; set; } = string.Empty;
    public string PathText { get; set; } = string.Empty;
    public string StatusText { get; set; } = "Offline";
    public Color StatusColor { get; set; } = UiTheme.Warning;

    public ServerCard()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Size = new Size(320, 178);
        Margin = new Padding(0, 0, 16, 16);
        Cursor = Cursors.Hand;
        BackColor = UiTheme.Background;
        _anim.Tick += (_, _) =>
        {
            var target = _hover ? 1f : 0f;
            _hoverAmount += (target - _hoverAmount) * 0.3f;
            if (Math.Abs(target - _hoverAmount) < 0.01f)
            {
                _hoverAmount = target;
                _anim.Stop();
            }
            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        _anim.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _anim.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(UiTheme.Background);
        using var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 14);
        using (var brush = new SolidBrush(UiTheme.Blend(UiTheme.Surface, UiTheme.SurfaceHover, _hoverAmount * 0.9f))) g.FillPath(brush, path);
        using (var pen = new Pen(UiTheme.Blend(UiTheme.Border, UiTheme.Accent, _hoverAmount * 0.85f), 1.1f)) g.DrawPath(pen, path);

        TextRenderer.DrawText(g, TitleText, UiTheme.Bold12, new Rectangle(20, 16, Width - 136, 28), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        var pillTextSize = TextRenderer.MeasureText(g, StatusText, UiTheme.Bold8, new Size(160, 22), TextFormatFlags.NoPrefix);
        var pillWidth = pillTextSize.Width + 28;
        var pillX = Width - 20 - pillWidth;
        using (var pillPath = UiTheme.Rounded(new RectangleF(pillX, 19, pillWidth, 24), 12))
        using (var pillBrush = new SolidBrush(UiTheme.WithAlpha(StatusColor, 40)))
            g.FillPath(pillBrush, pillPath);
        using (var dotBrush = new SolidBrush(StatusColor)) g.FillEllipse(dotBrush, pillX + 10, 27, 7, 7);
        TextRenderer.DrawText(g, StatusText, UiTheme.Bold8, new Rectangle(pillX + 20, 19, pillWidth, 24), StatusColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(g, MetaText, UiTheme.Regular9, new Rectangle(20, 48, Width - 40, 20), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        var x = 20;
        foreach (var chip in new[] { $"Port {PortText}", $"RAM {MemoryText}" })
        {
            var size = TextRenderer.MeasureText(g, chip, UiTheme.Mono95, new Size(200, 26), TextFormatFlags.NoPrefix);
            var chipWidth = size.Width + 22;
            using (var chipPath = UiTheme.Rounded(new RectangleF(x, 82, chipWidth, 28), 8))
            using (var chipBrush = new SolidBrush(UiTheme.SurfaceAlt))
                g.FillPath(chipBrush, chipPath);
            TextRenderer.DrawText(g, chip, UiTheme.Mono95, new Rectangle(x + 11, 82, chipWidth - 16, 28), UiTheme.TextSoft, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            x += chipWidth + 8;
        }

        TextRenderer.DrawText(g, PathText, UiTheme.Small85, new Rectangle(20, 124, Width - 40, 18), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, "Open dashboard", UiTheme.Bold9, new Rectangle(20, Height - 38, 200, 22), UiTheme.AccentBright, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        UiIcons.Draw(g, new RectangleF(Width - 36, Height - 34, 14, 14), UiIcon.ArrowRight, UiTheme.Blend(UiTheme.Muted, UiTheme.AccentBright, _hoverAmount), 1.7f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class SidebarNavButton : Button
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private bool _active;
    private bool _hover;
    private float _hoverAmount;

    public UiIcon IconKind { get; set; } = UiIcon.None;
    public Color ContainerColor { get; set; } = UiTheme.Sidebar;

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            _active = value;
            Invalidate();
        }
    }

    public SidebarNavButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = UiTheme.Bold95;
        Cursor = Cursors.Hand;
        Size = new Size(212, 44);
        Margin = new Padding(0, 2, 0, 2);
        TabStop = false;
        _anim.Tick += (_, _) =>
        {
            var target = _hover ? 1f : 0f;
            _hoverAmount += (target - _hoverAmount) * 0.35f;
            if (Math.Abs(target - _hoverAmount) < 0.01f)
            {
                _hoverAmount = target;
                _anim.Stop();
            }
            Invalidate();
        };
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        _anim.Start();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        _anim.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        var baseBg = _active ? UiTheme.AccentSoft : ContainerColor;
        var hoverBg = _active ? UiTheme.AccentSoft : Color.FromArgb(28, 31, 41);
        using (var path = UiTheme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 10))
        using (var brush = new SolidBrush(UiTheme.Blend(baseBg, hoverBg, _hoverAmount)))
            g.FillPath(brush, path);
        if (_active)
        {
            using var bar = new SolidBrush(UiTheme.Accent);
            using var barPath = UiTheme.Rounded(new RectangleF(0, (Height - 20) / 2f, 3.5f, 20), 2);
            g.FillPath(bar, barPath);
        }
        var iconColor = _active ? UiTheme.AccentBright : UiTheme.Blend(UiTheme.SidebarText, UiTheme.Text, _hoverAmount);
        UiIcons.Draw(g, new RectangleF(18, (Height - 18) / 2f, 18, 18), IconKind, iconColor, 1.6f);
        var textColor = _active ? UiTheme.Text : UiTheme.Blend(UiTheme.SidebarText, UiTheme.Text, _hoverAmount);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(48, 0, Width - 54, Height), textColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

internal sealed class SidebarStatus : Control
{
    private string _statusText = "No server selected";
    private string _detail = "Add a server to begin";
    private Color _statusColor = UiTheme.Warning;

    public string StatusText { get => _statusText; set { _statusText = value; Invalidate(); } }
    public string Detail { get => _detail; set { _detail = value; Invalidate(); } }
    public Color StatusColor { get => _statusColor; set { _statusColor = value; Invalidate(); } }
    public Color ContainerColor { get; set; } = UiTheme.Sidebar;

    public SidebarStatus()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Sidebar;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(ContainerColor);
        using (var divider = new Pen(UiTheme.BorderSoft)) g.DrawLine(divider, 0, 0, Width, 0);
        var card = new RectangleF(14, 14, Width - 28, 66);
        using (var path = UiTheme.Rounded(card, 12))
        {
            using (var brush = new SolidBrush(Color.FromArgb(28, 31, 42))) g.FillPath(brush, path);
            using (var pen = new Pen(Color.FromArgb(40, 44, 58), 1f)) g.DrawPath(pen, path);
        }
        using (var glow = new SolidBrush(UiTheme.WithAlpha(StatusColor, 46))) g.FillEllipse(glow, card.X + 12, card.Y + 16, 16, 16);
        using (var dot = new SolidBrush(StatusColor)) g.FillEllipse(dot, card.X + 16, card.Y + 20, 8, 8);
        TextRenderer.DrawText(g, StatusText, UiTheme.Bold95, new Rectangle((int)card.X + 36, (int)card.Y + 11, (int)card.Width - 46, 22), UiTheme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Detail, UiTheme.Small8, new Rectangle((int)card.X + 36, (int)card.Y + 33, (int)card.Width - 46, 20), UiTheme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

