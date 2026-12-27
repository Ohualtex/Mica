using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Applies Windows DWM immersive dark mode and caption colors so native title bars match Mica's active theme.
/// </summary>
public static class MicaWindowChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void Apply(Form form, MicaPalette palette)
    {
        if (!OperatingSystem.IsWindows() || !form.IsHandleCreated)
        {
            return;
        }

        try
        {
            var dark = palette.IsDark ? 1 : 0;
            _ = DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

            var captionBgr = ColorTranslator.ToWin32(palette.Sidebar);
            _ = DwmSetWindowAttribute(form.Handle, DwmwaCaptionColor, ref captionBgr, sizeof(int));

            var textBgr = ColorTranslator.ToWin32(palette.Text);
            _ = DwmSetWindowAttribute(form.Handle, DwmwaTextColor, ref textBgr, sizeof(int));

            var borderBgr = ColorTranslator.ToWin32(palette.Border);
            _ = DwmSetWindowAttribute(form.Handle, DwmwaBorderColor, ref borderBgr, sizeof(int));
        }
        catch
        {
            // Ignore on Windows builds that do not support DWM caption color attributes.
        }
    }
}

/// <summary>
/// Shared anti-aliased rounded path helper for Crystal Charcoal custom-painted controls.
/// </summary>
internal static class RoundedDrawHelper
{
    public static GraphicsPath CreatePath(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        if (diameter <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// Custom-painted rounded pill button supporting crisp vector icons and optional right-aligned shortcut keycap badges.
/// </summary>
public sealed class MicaPillButton : Control
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private MicaGlyph? _glyph;
    private string _shortcutText = string.Empty;
    private bool _isPrimary;
    private bool _isHovered;
    private bool _isPressed;
    private int _iconSize = 18;
    private int _cornerRadius = 9;

    public MicaPillButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI", 10f);
        Size = new Size(340, 44);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MicaGlyph? Glyph
    {
        get => _glyph;
        set { _glyph = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string ShortcutText
    {
        get => _shortcutText;
        set { _shortcutText = value ?? string.Empty; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsPrimary
    {
        get => _isPrimary;
        set { _isPrimary = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int IconSize
    {
        get => _iconSize;
        set { _iconSize = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = value; Invalidate(); }
    }

    public void ApplyTheme(MicaPalette palette)
    {
        _palette = palette;
        BackColor = Parent?.BackColor ?? palette.Canvas;
        Invalidate();
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovered = false;
        _isPressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _isPressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _isPressed = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = Parent?.BackColor ?? _palette.Canvas;
        g.Clear(parentBg);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        Color fillColor;
        Color borderColor;
        Color textColor;
        Color iconColor;

        if (_isPrimary)
        {
            var baseAccentBg = _palette.IsDark
                ? Color.FromArgb(42, _palette.Accent)
                : Color.FromArgb(26, _palette.Accent);
            var hoverAccentBg = _palette.IsDark
                ? Color.FromArgb(62, _palette.Accent)
                : Color.FromArgb(42, _palette.Accent);

            fillColor = _isPressed || _isHovered ? hoverAccentBg : baseAccentBg;
            borderColor = _isHovered ? _palette.Accent : Color.FromArgb(145, _palette.Accent);
            textColor = _palette.Text;
            iconColor = _palette.Accent;
        }
        else
        {
            fillColor = _isPressed
                ? _palette.CardHover
                : _isHovered ? _palette.CardHover : _palette.Card;
            borderColor = _isHovered ? Color.FromArgb(170, _palette.Accent) : _palette.Border;
            textColor = _palette.Text;
            iconColor = _isHovered ? _palette.Accent : _palette.Muted;
        }

        using (var path = RoundedDrawHelper.CreatePath(rect, _cornerRadius))
        {
            using (var fill = new SolidBrush(fillColor))
            {
                g.FillPath(fill, path);
            }

            using (var pen = new Pen(borderColor, 1f))
            {
                g.DrawPath(pen, path);
            }
        }

        var xCursor = 14;
        if (_glyph.HasValue)
        {
            using var iconBmp = MicaIcons.Render(_glyph.Value, iconColor, _iconSize, _palette.Accent);
            var iconY = (Height - _iconSize) / 2;
            g.DrawImage(iconBmp, xCursor, iconY, _iconSize, _iconSize);
            xCursor += _iconSize + 11;
        }

        var rightReserved = 12;
        if (!string.IsNullOrWhiteSpace(_shortcutText))
        {
            using var keyFont = new Font("Segoe UI Semibold", 8.25f);
            var keySize = TextRenderer.MeasureText(_shortcutText, keyFont, Size.Empty, TextFormatFlags.NoPadding);
            var badgeW = keySize.Width + 14;
            var badgeH = 22;
            var badgeX = Width - badgeW - 10;
            var badgeY = (Height - badgeH) / 2;
            var badgeRect = new RectangleF(badgeX, badgeY, badgeW, badgeH);

            var badgeBg = _palette.IsDark ? _palette.Sidebar : _palette.Canvas;
            using (var badgePath = RoundedDrawHelper.CreatePath(badgeRect, 6f))
            {
                using (var badgeBrush = new SolidBrush(badgeBg))
                {
                    g.FillPath(badgeBrush, badgePath);
                }

                using (var badgePen = new Pen(_palette.Border, 1f))
                {
                    g.DrawPath(badgePen, badgePath);
                }
            }

            TextRenderer.DrawText(
                g,
                _shortcutText,
                keyFont,
                new Rectangle(badgeX, badgeY, badgeW, badgeH),
                _palette.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

            rightReserved = badgeW + 18;
        }

        var textBounds = new Rectangle(xCursor, 0, Math.Max(20, Width - xCursor - rightReserved), Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textBounds,
            textColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Custom-painted rounded square icon button with clear hover feedback and optional active indicator.
/// </summary>
public sealed class MicaIconButton : Control
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private MicaGlyph _glyph;
    private bool _isActive;
    private bool _isHovered;
    private bool _isPressed;
    private int _iconSize = 18;
    private string _badgeText = string.Empty;

    public MicaIconButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        Cursor = Cursors.Hand;
        Size = new Size(34, 32);
        Font = new Font("Segoe UI Semibold", 8.5f);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MicaGlyph Glyph
    {
        get => _glyph;
        set { _glyph = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsActive
    {
        get => _isActive;
        set { _isActive = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int IconSize
    {
        get => _iconSize;
        set { _iconSize = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string BadgeText
    {
        get => _badgeText;
        set { _badgeText = value ?? string.Empty; Invalidate(); }
    }

    public void ApplyTheme(MicaPalette palette)
    {
        _palette = palette;
        BackColor = Parent?.BackColor ?? palette.Sidebar;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovered = false;
        _isPressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _isPressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _isPressed = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var parentBg = Parent?.BackColor ?? _palette.Sidebar;
        g.Clear(parentBg);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (_isActive || _isHovered || _isPressed || !string.IsNullOrWhiteSpace(_badgeText))
        {
            var fillColor = _isActive
                ? _palette.CardHover
                : (_isHovered || _isPressed ? _palette.Card : Color.Transparent);
            var borderColor = _isActive
                ? Color.FromArgb(150, _palette.Accent)
                : (_isHovered ? _palette.Border : Color.Transparent);

            using var path = RoundedDrawHelper.CreatePath(rect, 7f);
            if (fillColor != Color.Transparent)
            {
                using var fill = new SolidBrush(fillColor);
                g.FillPath(fill, path);
            }

            if (borderColor != Color.Transparent)
            {
                using var pen = new Pen(borderColor, 1f);
                g.DrawPath(pen, path);
            }
        }

        if (!string.IsNullOrWhiteSpace(_badgeText))
        {
            TextRenderer.DrawText(
                g,
                _badgeText,
                Font,
                ClientRectangle,
                _isActive || _isHovered ? _palette.Accent : _palette.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        var iconColor = _isActive
            ? _palette.Accent
            : (_isHovered ? _palette.Text : _palette.Muted);

        using var bmp = MicaIcons.Render(_glyph, iconColor, _iconSize, _palette.Accent);
        var x = (Width - _iconSize) / 2;
        var y = (Height - _iconSize) / 2;
        g.DrawImage(bmp, x, y, _iconSize, _iconSize);
    }
}
