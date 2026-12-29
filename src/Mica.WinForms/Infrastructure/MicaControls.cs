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
    private const int WmSetIcon = 0x0080;
    private const int IconSmall = 0;
    private const int IconBig = 1;
    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x0010;
    private const int SmCxIcon = 11;
    private const int SmCyIcon = 12;
    private const int SmCxSmIcon = 49;
    private const int SmCySmIcon = 50;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? pszSubAppName, string? pszSubIdList);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImage(IntPtr hInst, string lpszName, uint uType, int cxDesired, int cyDesired, uint fuLoad);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static (IntPtr SmallIcon, IntPtr BigIcon) ApplyTaskbarAndWindowIcons(Form form, string? iconPath)
    {
        if (!OperatingSystem.IsWindows() || !form.IsHandleCreated || string.IsNullOrWhiteSpace(iconPath) || !File.Exists(iconPath))
        {
            return (IntPtr.Zero, IntPtr.Zero);
        }

        try
        {
            var bigW = Math.Max(32, GetSystemMetrics(SmCxIcon));
            var bigH = Math.Max(32, GetSystemMetrics(SmCyIcon));
            var smW = Math.Max(16, GetSystemMetrics(SmCxSmIcon));
            var smH = Math.Max(16, GetSystemMetrics(SmCySmIcon));

            var hBig = LoadImage(IntPtr.Zero, iconPath, ImageIcon, bigW, bigH, LrLoadFromFile);
            var hSmall = LoadImage(IntPtr.Zero, iconPath, ImageIcon, smW, smH, LrLoadFromFile);

            if (hBig != IntPtr.Zero)
            {
                _ = SendMessage(form.Handle, WmSetIcon, (IntPtr)IconBig, hBig);
            }

            if (hSmall != IntPtr.Zero)
            {
                _ = SendMessage(form.Handle, WmSetIcon, (IntPtr)IconSmall, hSmall);
            }

            return (hSmall, hBig);
        }
        catch
        {
            return (IntPtr.Zero, IntPtr.Zero);
        }
    }

    public static void ReleaseNativeIcons(IntPtr smallIcon, IntPtr bigIcon)
    {
        if (smallIcon != IntPtr.Zero) _ = DestroyIcon(smallIcon);
        if (bigIcon != IntPtr.Zero) _ = DestroyIcon(bigIcon);
    }

    public static void ApplyScrollbarTheme(Control control, bool isDark)
    {
        if (!OperatingSystem.IsWindows() || !control.IsHandleCreated)
        {
            return;
        }

        try
        {
            _ = SetWindowTheme(control.Handle, isDark ? "DarkMode_Explorer" : "Explorer", null);
            var dark = isDark ? 1 : 0;
            _ = DwmSetWindowAttribute(control.Handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
        }
        catch
        {
            // Ignore on unsupported Windows shells.
        }
    }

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
    private bool _showFrame;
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
    public bool ShowFrame
    {
        get => _showFrame;
        set { _showFrame = value; Invalidate(); }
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
        if (_isActive || _isHovered || _isPressed || _showFrame || !string.IsNullOrWhiteSpace(_badgeText))
        {
            var fillColor = _isActive
                ? (_palette.IsDark ? Color.FromArgb(44, _palette.Accent) : Color.FromArgb(26, _palette.Accent))
                : (_isHovered || _isPressed
                    ? _palette.CardHover
                    : (_showFrame ? Color.FromArgb(_palette.IsDark ? 155 : 220, _palette.Card) : Color.Transparent));
            var borderColor = _isActive
                ? Color.FromArgb(175, _palette.Accent)
                : (_isHovered
                    ? Color.FromArgb(145, _palette.Accent)
                    : (_showFrame ? Color.FromArgb(_palette.IsDark ? 140 : 180, _palette.Border) : Color.Transparent));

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

public enum MicaButtonKind
{
    Secondary,
    Primary,
    Ghost,
    Danger
}

/// <summary>
/// Rounded custom-painted action button implementing IButtonControl so dialogs and forms get crisp rounded corners.
/// </summary>
public sealed class MicaButton : Control, IButtonControl
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private MicaButtonKind _kind = MicaButtonKind.Secondary;
    private MicaGlyph? _glyph;
    private bool _isHovered;
    private bool _isPressed;
    private bool _isDefault;
    private bool _alignLeft;
    private int _cornerRadius = 7;

    public MicaButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI Semibold", 9f);
        Size = new Size(104, 30);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MicaButtonKind Kind
    {
        get => _kind;
        set { _kind = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public MicaGlyph? Glyph
    {
        get => _glyph;
        set { _glyph = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool AlignLeft
    {
        get => _alignLeft;
        set { _alignLeft = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public DialogResult DialogResult { get; set; }

    public void NotifyDefault(bool value)
    {
        _isDefault = value;
        Invalidate();
    }

    public void PerformClick() => OnClick(EventArgs.Empty);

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
        g.Clear(Parent?.BackColor ?? _palette.Canvas);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        Color fill;
        Color border;
        Color fg;

        switch (_kind)
        {
            case MicaButtonKind.Primary:
                fill = _isPressed ? Color.FromArgb(215, _palette.Accent) : _palette.Accent;
                border = _isHovered ? _palette.Text : _palette.Accent;
                fg = _palette.AccentText;
                break;
            case MicaButtonKind.Danger:
                fill = _palette.Danger;
                border = _isHovered ? _palette.Text : _palette.Danger;
                fg = _palette.AccentText;
                break;
            case MicaButtonKind.Ghost:
                fill = _isPressed ? _palette.Card : _isHovered ? _palette.CardHover : Color.Transparent;
                border = _isHovered ? _palette.Border : Color.Transparent;
                fg = _isHovered ? _palette.Text : _palette.Muted;
                break;
            default:
                fill = _isPressed ? _palette.Card : _isHovered ? _palette.CardHover : _palette.Card;
                border = _isHovered || _isDefault ? Color.FromArgb(150, _palette.Accent) : _palette.Border;
                fg = _palette.Text;
                break;
        }

        if (!Enabled)
        {
            fill = _kind == MicaButtonKind.Ghost ? Color.Transparent : Color.FromArgb(115, _palette.Card);
            border = _kind == MicaButtonKind.Ghost ? Color.Transparent : Color.FromArgb(95, _palette.Border);
            fg = Color.FromArgb(120, _palette.Muted);
        }

        using (var path = RoundedDrawHelper.CreatePath(rect, _cornerRadius))
        {
            if (fill != Color.Transparent)
            {
                using var brush = new SolidBrush(fill);
                g.FillPath(brush, path);
            }

            if (border != Color.Transparent)
            {
                using var pen = new Pen(border, 1f);
                g.DrawPath(pen, path);
            }
        }

        const int iconSz = 14;
        if (_glyph.HasValue)
        {
            var textSize = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
            var totalW = iconSz + 6 + textSize.Width;
            var startX = _alignLeft ? 8 : Math.Max(8, (Width - totalW) / 2);
            using var iconBmp = MicaIcons.Render(_glyph.Value, fg, iconSz, _palette.Accent);
            g.DrawImage(iconBmp, startX, (Height - iconSz) / 2, iconSz, iconSz);
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(startX + iconSz + 6, 0, Math.Max(10, Width - startX - iconSz - 8), Height),
                fg,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            return;
        }

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            ClientRectangle,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>
/// Compact modern pill toggle switch replacing bulky default WinForms ToggleSwitch controls.
/// </summary>
public sealed class MicaTogglePill : Control
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private bool _isOn;
    private bool _isHovered;

    public MicaTogglePill()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor,
            true);

        Cursor = Cursors.Hand;
        Font = new Font("Segoe UI Semibold", 8.5f);
        Size = new Size(76, 26);
    }

    public event EventHandler? Toggled;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value)
            {
                return;
            }

            _isOn = value;
            Invalidate();
        }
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
        Invalidate();
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _isOn = !_isOn;
        Invalidate();
        Toggled?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? _palette.Canvas);

        const int pillW = 34;
        const int pillH = 18;
        var pillY = (Height - pillH) / 2f;
        var trackRect = new RectangleF(1f, pillY, pillW, pillH);

        var trackColor = _isOn ? _palette.Accent : _palette.Card;
        var borderColor = _isOn ? _palette.Accent : (_isHovered ? Color.FromArgb(140, _palette.Accent) : _palette.Border);

        using (var path = RoundedDrawHelper.CreatePath(trackRect, pillH / 2f))
        {
            using (var fill = new SolidBrush(trackColor))
            {
                g.FillPath(fill, path);
            }

            using (var pen = new Pen(borderColor, 1f))
            {
                g.DrawPath(pen, path);
            }
        }

        var thumbD = 12f;
        var thumbX = _isOn ? (1f + pillW - thumbD - 3f) : 4f;
        var thumbY = pillY + (pillH - thumbD) / 2f;
        using (var thumbBrush = new SolidBrush(_isOn ? _palette.AccentText : _palette.Muted))
        {
            g.FillEllipse(thumbBrush, thumbX, thumbY, thumbD, thumbD);
        }

        if (!string.IsNullOrWhiteSpace(Text))
        {
            TextRenderer.DrawText(
                g,
                Text,
                Font,
                new Rectangle(pillW + 8, 0, Math.Max(10, Width - pillW - 8), Height),
                _isOn ? _palette.Text : _palette.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>
/// Rounded 6px border host wrapping TextEdit/ComboBoxEdit/DateEdit inputs so DevExpress editors render without sharp 90-degree corners.
/// </summary>
public sealed class MicaRoundedBox : Panel
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private bool _focused;
    private int _cornerRadius = 6;
    private Color? _fillOverride;
    private Color? _borderOverride;

    public MicaRoundedBox()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        Padding = new Padding(8, 3, 6, 3);
    }

    public MicaRoundedBox(Control inner, int cornerRadius = 6, Padding? padding = null)
        : this()
    {
        _cornerRadius = cornerRadius;
        if (padding.HasValue)
        {
            Padding = padding.Value;
        }

        inner.Dock = DockStyle.Fill;
        inner.Enter += (_, _) => { _focused = true; Invalidate(); };
        inner.Leave += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(inner);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? FillOverride
    {
        get => _fillOverride;
        set { _fillOverride = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BorderOverride
    {
        get => _borderOverride;
        set { _borderOverride = value; Invalidate(); }
    }

    public void ApplyTheme(MicaPalette palette)
    {
        _palette = palette;
        BackColor = Parent?.BackColor ?? palette.Canvas;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? _palette.Canvas);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        var fill = _fillOverride ?? _palette.Card;
        var border = _focused ? _palette.Accent : (_borderOverride ?? _palette.Border);

        using var path = RoundedDrawHelper.CreatePath(rect, _cornerRadius);
        using (var brush = new SolidBrush(fill))
        {
            g.FillPath(brush, path);
        }

        using var pen = new Pen(border, _focused ? 1.5f : 1f);
        g.DrawPath(pen, path);
    }
}

/// <summary>
/// Rounded segmented track container wrapping mode switchers or floating toolbar groups cleanly.
/// </summary>
public sealed class MicaSegmentHost : FlowLayoutPanel
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private int _cornerRadius = 8;

    public MicaSegmentHost()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        AutoSize = true;
        WrapContents = false;
        Padding = new Padding(4);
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

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? _palette.Canvas);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        using var path = RoundedDrawHelper.CreatePath(rect, _cornerRadius);
        using (var brush = new SolidBrush(_palette.Sidebar))
        {
            g.FillPath(brush, path);
        }

        using var pen = new Pen(_palette.Border, 1f);
        g.DrawPath(pen, path);
    }
}

/// <summary>
/// Sleek Crystal Charcoal panel divider with violet hover glow and centered grip lines replacing plain WinForms splitters.
/// </summary>
public sealed class MicaSplitter : Splitter
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private bool _hovered;
    private bool _dragging;

    public MicaSplitter()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        Width = 5;
        Height = 5;
    }

    public void ApplyTheme(MicaPalette palette)
    {
        _palette = palette;
        BackColor = palette.Canvas;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _dragging = true;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(_palette.Canvas);

        var isHorizontal = Dock is DockStyle.Top or DockStyle.Bottom;
        var active = _hovered || _dragging;
        var lineColor = active ? _palette.Accent : Color.FromArgb(145, _palette.Border);

        if (isHorizontal)
        {
            var midY = Height / 2f;
            using var linePen = new Pen(lineColor, active ? 1.5f : 1f);
            g.DrawLine(linePen, 0, midY, Width, midY);

            var gripW = 28f;
            var gx = (Width - gripW) / 2f;
            using var gripPen = new Pen(active ? _palette.Accent : _palette.Muted, 1.25f);
            g.DrawLine(gripPen, gx, midY - 1.5f, gx + gripW, midY - 1.5f);
            g.DrawLine(gripPen, gx, midY + 1.5f, gx + gripW, midY + 1.5f);
        }
        else
        {
            var midX = Width / 2f;
            using var linePen = new Pen(lineColor, active ? 1.5f : 1f);
            g.DrawLine(linePen, midX, 0, midX, Height);

            var gripH = 28f;
            var gy = (Height - gripH) / 2f;
            using var gripPen = new Pen(active ? _palette.Accent : _palette.Muted, 1.25f);
            g.DrawLine(gripPen, midX - 1.5f, gy, midX - 1.5f, gy + gripH);
            g.DrawLine(gripPen, midX + 1.5f, gy, midX + 1.5f, gy + gripH);
        }
    }
}

/// <summary>
/// Rounded card container for inspector sections, detached banners, and dialog callouts.
/// </summary>
public sealed class MicaCardPanel : Panel
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private int _cornerRadius = 8;
    private Color? _fillOverride;
    private Color? _borderOverride;

    public MicaCardPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set { _cornerRadius = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? FillOverride
    {
        get => _fillOverride;
        set { _fillOverride = value; Invalidate(); }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Color? BorderOverride
    {
        get => _borderOverride;
        set { _borderOverride = value; Invalidate(); }
    }

    public void ApplyTheme(MicaPalette palette)
    {
        _palette = palette;
        BackColor = _fillOverride ?? palette.Card;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Parent?.BackColor ?? _palette.Sidebar);

        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 4 || rect.Height <= 4)
        {
            return;
        }

        using var path = RoundedDrawHelper.CreatePath(rect, _cornerRadius);
        using (var brush = new SolidBrush(_fillOverride ?? _palette.Card))
        {
            g.FillPath(brush, path);
        }

        using var pen = new Pen(_borderOverride ?? _palette.Border, 1f);
        g.DrawPath(pen, path);
    }
}

/// <summary>
/// Language-aware short date formatter so English UI never leaks Turkish OS month names (e.g. "Ara 28").
/// </summary>
public static class MicaFormat
{
    private static readonly System.Globalization.CultureInfo EnCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
    private static readonly System.Globalization.CultureInfo TrCulture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    public static string ShortDate(DateTime dateTime, string? language)
    {
        var local = dateTime.Kind == DateTimeKind.Utc ? dateTime.ToLocalTime() : dateTime;
        return string.Equals(language, "tr", StringComparison.OrdinalIgnoreCase)
            ? local.ToString("dd MMM", TrCulture)
            : local.ToString("MMM dd", EnCulture);
    }
}

/// <summary>
/// VS Code-style far-left Activity Bar icon button with a left-edge violet active indicator bar and borderless hover state.
/// </summary>
public sealed class MicaActivityButton : Control
{
    private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
    private MicaGlyph _glyph;
    private bool _isActive;
    private bool _isHovered;

    public MicaActivityButton()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        Cursor = Cursors.Hand;
        Size = new Size(48, 44);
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

    public void ApplyTheme(MicaPalette palette)
    {
        _palette = palette;
        BackColor = palette.IsDark ? ColorTranslator.FromHtml("#13141B") : ColorTranslator.FromHtml("#E4E8F2");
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
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bg = _palette.IsDark ? ColorTranslator.FromHtml("#13141B") : ColorTranslator.FromHtml("#E4E8F2");
        g.Clear(bg);

        if (_isActive)
        {
            using var barBrush = new SolidBrush(_palette.Accent);
            g.FillRectangle(barBrush, 0, 8, 2.5f, Height - 16);
        }
        else if (_isHovered)
        {
            using var hoverBrush = new SolidBrush(Color.FromArgb(_palette.IsDark ? 24 : 20, _palette.Text));
            using var hoverPath = RoundedDrawHelper.CreatePath(new RectangleF(6, 5, Width - 12, Height - 10), 7f);
            g.FillPath(hoverBrush, hoverPath);
        }

        var iconColor = _isActive
            ? _palette.Accent
            : (_isHovered ? _palette.Text : _palette.Muted);

        const int iconSz = 20;
        using var bmp = MicaIcons.Render(_glyph, iconColor, iconSz, _palette.Accent);
        g.DrawImage(bmp, (Width - iconSz) / 2, (Height - iconSz) / 2, iconSz, iconSz);
    }
}
