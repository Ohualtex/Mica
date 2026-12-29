using System.Drawing;
using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraGrid.Views.Tile;
using DevExpress.XtraTreeList;
using Microsoft.Win32;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Immutable Crystal Charcoal color tokens derived from Mica's crystal icon pigments.
/// </summary>
public sealed record MicaPalette(
    bool IsDark,
    Color Canvas,
    Color Sidebar,
    Color Card,
    Color CardHover,
    Color Border,
    Color Text,
    Color Muted,
    Color Accent,
    Color AccentText,
    Color Success,
    Color Warning,
    Color Danger)
{
    public static MicaPalette CrystalCharcoalDark { get; } = new(
        IsDark: true,
        Canvas: ColorTranslator.FromHtml("#191A20"),
        Sidebar: ColorTranslator.FromHtml("#1F2028"),
        Card: ColorTranslator.FromHtml("#282A36"),
        CardHover: ColorTranslator.FromHtml("#323544"),
        Border: ColorTranslator.FromHtml("#373B4C"),
        Text: ColorTranslator.FromHtml("#F1F3FA"),
        Muted: ColorTranslator.FromHtml("#9DA7BF"),
        Accent: ColorTranslator.FromHtml("#948EF0"),
        AccentText: ColorTranslator.FromHtml("#14162C"),
        Success: ColorTranslator.FromHtml("#5BB98C"),
        Warning: ColorTranslator.FromHtml("#E5A952"),
        Danger: ColorTranslator.FromHtml("#E06C75"));

    public static MicaPalette CrystalCharcoalLight { get; } = new(
        IsDark: false,
        Canvas: ColorTranslator.FromHtml("#F6F7FB"),
        Sidebar: ColorTranslator.FromHtml("#ECEFF7"),
        Card: ColorTranslator.FromHtml("#FFFFFF"),
        CardHover: ColorTranslator.FromHtml("#E3E7F3"),
        Border: ColorTranslator.FromHtml("#C9D0E2"),
        Text: ColorTranslator.FromHtml("#16192A"),
        Muted: ColorTranslator.FromHtml("#4F5973"),
        Accent: ColorTranslator.FromHtml("#5D5FA8"),
        AccentText: ColorTranslator.FromHtml("#FFFFFF"),
        Success: ColorTranslator.FromHtml("#2E8B57"),
        Warning: ColorTranslator.FromHtml("#C87D18"),
        Danger: ColorTranslator.FromHtml("#C94A56"));
}

/// <summary>
/// Resolves Windows System Dark/Light theme and applies Crystal Charcoal tokens consistently across DevExpress controls.
/// </summary>
public sealed class MicaThemeManager : IDisposable
{
    private MicaThemeMode _mode;

    public MicaThemeManager(MicaThemeMode initialMode)
    {
        _mode = initialMode;
        Current = ResolvePalette(initialMode);
        ApplyDevExpressBaseSkin(Current.IsDark);
        SystemEvents.UserPreferenceChanged += OnSystemPreferenceChanged;
    }

    public MicaPalette Current { get; private set; }

    public MicaThemeMode Mode => _mode;

    public event EventHandler? ThemeChanged;

    public void SetMode(MicaThemeMode mode)
    {
        _mode = mode;
        var resolved = ResolvePalette(mode);
        var changed = resolved.IsDark != Current.IsDark;
        Current = resolved;
        if (changed)
        {
            ApplyDevExpressBaseSkin(Current.IsDark);
        }

        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    public static bool IsWindowsDarkMode()
    {
        if (!OperatingSystem.IsWindows())
        {
            return true;
        }

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int value)
            {
                return value == 0;
            }
        }
        catch
        {
            // Fall back to dark mode if registry read is unavailable.
        }

        return true;
    }

    private static MicaPalette ResolvePalette(MicaThemeMode mode) => mode switch
    {
        MicaThemeMode.Dark => MicaPalette.CrystalCharcoalDark,
        MicaThemeMode.Light => MicaPalette.CrystalCharcoalLight,
        _ => IsWindowsDarkMode() ? MicaPalette.CrystalCharcoalDark : MicaPalette.CrystalCharcoalLight
    };

    private static void ApplyDevExpressBaseSkin(bool isDark)
    {
        UserLookAndFeel.Default.SetSkinStyle(isDark ? "Office 2019 Black" : "WXI");
    }

    private void OnSystemPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (_mode != MicaThemeMode.System)
        {
            return;
        }

        var next = ResolvePalette(MicaThemeMode.System);
        if (next.IsDark != Current.IsDark)
        {
            Current = next;
            ApplyDevExpressBaseSkin(Current.IsDark);
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void ApplyWindowChrome(Form form)
    {
        MicaWindowChrome.Apply(form, Current);
    }

    public void StyleRichTextBox(RichTextBox rtf, Color? backColor = null)
    {
        var p = Current;
        rtf.BackColor = backColor ?? p.Canvas;
        rtf.ForeColor = p.Text;
        if (rtf.IsHandleCreated)
        {
            MicaWindowChrome.ApplyScrollbarTheme(rtf, p.IsDark);
        }
        else if (rtf.Tag is not true)
        {
            rtf.Tag = true;
            rtf.HandleCreated += (_, _) => MicaWindowChrome.ApplyScrollbarTheme(rtf, Current.IsDark);
        }
    }

    public void StyleFlatButton(SimpleButton button, bool accent = false, bool subtle = false)
    {
        var p = Current;
        button.LookAndFeel.UseDefaultLookAndFeel = false;
        button.LookAndFeel.Style = LookAndFeelStyle.Flat;
        button.ButtonStyle = BorderStyles.NoBorder;
        button.AllowFocus = false;

        button.Appearance.BackColor = accent ? p.Accent : subtle ? Color.Transparent : p.Card;
        button.Appearance.ForeColor = accent ? p.AccentText : subtle ? p.Muted : p.Text;
        button.Appearance.Options.UseBackColor = true;
        button.Appearance.Options.UseForeColor = true;

        button.AppearanceHovered.BackColor = accent ? p.Accent : p.CardHover;
        button.AppearanceHovered.ForeColor = accent ? p.AccentText : p.Text;
        button.AppearanceHovered.Options.UseBackColor = true;
        button.AppearanceHovered.Options.UseForeColor = true;

        button.AppearancePressed.BackColor = accent ? p.Accent : p.Card;
        button.AppearancePressed.ForeColor = accent ? p.AccentText : p.Accent;
        button.AppearancePressed.Options.UseBackColor = true;
        button.AppearancePressed.Options.UseForeColor = true;
    }

    public void StyleDangerButton(SimpleButton button)
    {
        var p = Current;
        button.LookAndFeel.UseDefaultLookAndFeel = false;
        button.LookAndFeel.Style = LookAndFeelStyle.Flat;
        button.ButtonStyle = BorderStyles.NoBorder;
        button.AllowFocus = false;

        button.Appearance.BackColor = p.Danger;
        button.Appearance.ForeColor = p.AccentText;
        button.Appearance.Options.UseBackColor = true;
        button.Appearance.Options.UseForeColor = true;

        button.AppearanceHovered.BackColor = p.Danger;
        button.AppearanceHovered.ForeColor = p.AccentText;
        button.AppearanceHovered.Options.UseBackColor = true;
        button.AppearanceHovered.Options.UseForeColor = true;
    }

    public void StyleComboBox(ComboBoxEdit combo, Color? backColor = null)
    {
        StyleTextEdit(combo, backColor ?? Current.Card);
        combo.Properties.AppearanceDropDown.BackColor = Current.Sidebar;
        combo.Properties.AppearanceDropDown.ForeColor = Current.Text;
        combo.Properties.AppearanceDropDown.Options.UseBackColor = true;
        combo.Properties.AppearanceDropDown.Options.UseForeColor = true;
        combo.Properties.AllowFocused = false;
    }

    public void StyleDateEdit(DateEdit dateEdit, Color? backColor = null)
    {
        StyleTextEdit(dateEdit, backColor ?? Current.Card);
        dateEdit.Properties.AppearanceDropDown.BackColor = Current.Sidebar;
        dateEdit.Properties.AppearanceDropDown.ForeColor = Current.Text;
        dateEdit.Properties.AppearanceDropDown.Options.UseBackColor = true;
        dateEdit.Properties.AppearanceDropDown.Options.UseForeColor = true;
    }

    public void StyleToggleSwitch(ToggleSwitch toggle)
    {
        var p = Current;
        toggle.Properties.Appearance.ForeColor = p.Muted;
        toggle.Properties.Appearance.Options.UseForeColor = true;
    }

    public void StyleTextEdit(TextEdit edit, Color? backColor = null, bool framed = true)
    {
        var p = Current;
        var bg = backColor ?? p.Card;

        edit.Properties.LookAndFeel.UseDefaultLookAndFeel = false;
        edit.Properties.LookAndFeel.Style = LookAndFeelStyle.Flat;

        if (edit.Parent is MicaRoundedBox box)
        {
            box.FillOverride = bg;
            box.ApplyTheme(p);
            edit.Properties.AutoHeight = false;
            edit.Properties.BorderStyle = BorderStyles.NoBorder;
            edit.Properties.Appearance.BackColor = bg;
            edit.Properties.Appearance.ForeColor = p.Text;
            edit.Properties.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            edit.Properties.Appearance.Options.UseBackColor = true;
            edit.Properties.Appearance.Options.UseForeColor = true;
            edit.Properties.Appearance.Options.UseTextOptions = true;
            edit.Properties.Appearance.Options.UseBorderColor = false;
            edit.Properties.AppearanceFocused.BackColor = bg;
            edit.Properties.AppearanceFocused.ForeColor = p.Text;
            edit.Properties.AppearanceFocused.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
            edit.Properties.AppearanceFocused.Options.UseBackColor = true;
            edit.Properties.AppearanceFocused.Options.UseForeColor = true;
            edit.Properties.AppearanceFocused.Options.UseTextOptions = true;
            edit.Properties.AppearanceFocused.Options.UseBorderColor = false;
            edit.Properties.NullValuePromptShowForEmptyValue = true;
            return;
        }

        edit.Properties.BorderStyle = framed ? BorderStyles.Simple : BorderStyles.NoBorder;
        edit.Properties.Appearance.BackColor = bg;
        edit.Properties.Appearance.ForeColor = p.Text;
        edit.Properties.Appearance.BorderColor = p.Border;
        edit.Properties.Appearance.Options.UseBackColor = true;
        edit.Properties.Appearance.Options.UseForeColor = true;
        edit.Properties.Appearance.Options.UseBorderColor = framed;
        edit.Properties.AppearanceFocused.BackColor = bg;
        edit.Properties.AppearanceFocused.ForeColor = p.Text;
        edit.Properties.AppearanceFocused.BorderColor = p.Accent;
        edit.Properties.AppearanceFocused.Options.UseBackColor = true;
        edit.Properties.AppearanceFocused.Options.UseForeColor = true;
        edit.Properties.AppearanceFocused.Options.UseBorderColor = framed;
        edit.Properties.NullValuePromptShowForEmptyValue = true;
    }

    public void StyleMemoEdit(MemoEdit memo, Color? backColor = null)
    {
        var p = Current;
        var bg = backColor ?? p.Canvas;
        memo.Properties.LookAndFeel.UseDefaultLookAndFeel = false;
        memo.Properties.LookAndFeel.Style = LookAndFeelStyle.Flat;
        memo.Properties.BorderStyle = BorderStyles.NoBorder;
        memo.Properties.Appearance.BackColor = bg;
        memo.Properties.Appearance.ForeColor = p.Text;
        memo.Properties.Appearance.Options.UseBackColor = true;
        memo.Properties.Appearance.Options.UseForeColor = true;
        memo.Properties.Appearance.Options.UseBorderColor = false;
        memo.Properties.AppearanceFocused.BackColor = bg;
        memo.Properties.AppearanceFocused.ForeColor = p.Text;
        memo.Properties.AppearanceFocused.Options.UseBackColor = true;
        memo.Properties.AppearanceFocused.Options.UseForeColor = true;
        memo.Properties.AppearanceFocused.Options.UseBorderColor = false;
        memo.Properties.NullValuePromptShowForEmptyValue = true;

        if (memo.Parent is MicaRoundedBox box)
        {
            box.FillOverride = bg;
            box.ApplyTheme(p);
        }

        if (memo.MaskBox is Control maskBox)
        {
            if (maskBox.IsHandleCreated)
            {
                MicaWindowChrome.ApplyScrollbarTheme(maskBox, p.IsDark);
            }
            else if (maskBox.Tag is not true)
            {
                maskBox.Tag = true;
                maskBox.HandleCreated += (_, _) => MicaWindowChrome.ApplyScrollbarTheme(maskBox, Current.IsDark);
            }
        }
    }

    public void StyleListBox(BaseListBoxControl list, Color? backColor = null)
    {
        var p = Current;
        list.BorderStyle = BorderStyles.NoBorder;
        list.Appearance.BackColor = backColor ?? p.Sidebar;
        list.Appearance.ForeColor = p.Text;
        list.Appearance.Options.UseBackColor = true;
        list.Appearance.Options.UseForeColor = true;
    }

    public void StyleTreeList(TreeList tree)
    {
        var p = Current;
        tree.BorderStyle = BorderStyles.NoBorder;
        tree.OptionsBehavior.AllowPixelScrolling = DevExpress.Utils.DefaultBoolean.True;
        tree.OptionsView.ShowHorzLines = false;
        tree.OptionsView.ShowVertLines = false;
        tree.Appearance.Empty.BackColor = p.Sidebar;
        tree.Appearance.Empty.Options.UseBackColor = true;
        tree.Appearance.Row.BackColor = p.Sidebar;
        tree.Appearance.Row.ForeColor = p.Text;
        tree.Appearance.Row.Options.UseBackColor = true;
        tree.Appearance.Row.Options.UseForeColor = true;
        tree.Appearance.FocusedRow.BackColor = p.Card;
        tree.Appearance.FocusedRow.ForeColor = p.Accent;
        tree.Appearance.FocusedRow.Options.UseBackColor = true;
        tree.Appearance.FocusedRow.Options.UseForeColor = true;
        tree.Appearance.HideSelectionRow.BackColor = p.Card;
        tree.Appearance.HideSelectionRow.ForeColor = p.Accent;
        tree.Appearance.HideSelectionRow.Options.UseBackColor = true;
        tree.Appearance.HideSelectionRow.Options.UseForeColor = true;
    }

    public void StyleGridView(GridView view)
    {
        var p = Current;
        view.BorderStyle = BorderStyles.NoBorder;
        view.OptionsBehavior.AllowPixelScrolling = DevExpress.Utils.DefaultBoolean.True;
        view.OptionsView.ShowVerticalLines = DevExpress.Utils.DefaultBoolean.False;
        view.Appearance.Empty.BackColor = p.Canvas;
        view.Appearance.Empty.Options.UseBackColor = true;
        view.Appearance.Row.BackColor = p.Canvas;
        view.Appearance.Row.ForeColor = p.Text;
        view.Appearance.Row.Options.UseBackColor = true;
        view.Appearance.Row.Options.UseForeColor = true;
        view.Appearance.EvenRow.BackColor = p.Sidebar;
        view.Appearance.EvenRow.Options.UseBackColor = true;
        view.Appearance.HeaderPanel.BackColor = p.Sidebar;
        view.Appearance.HeaderPanel.ForeColor = p.Muted;
        view.Appearance.HeaderPanel.Options.UseBackColor = true;
        view.Appearance.HeaderPanel.Options.UseForeColor = true;
        view.Appearance.FocusedRow.BackColor = p.Card;
        view.Appearance.FocusedRow.ForeColor = p.Accent;
        view.Appearance.FocusedRow.Options.UseBackColor = true;
        view.Appearance.FocusedRow.Options.UseForeColor = true;
    }

    public void StyleTileView(TileView view)
    {
        var p = Current;
        view.BorderStyle = BorderStyles.NoBorder;
        view.Appearance.EmptySpace.BackColor = p.Canvas;
        view.Appearance.EmptySpace.Options.UseBackColor = true;
        view.Appearance.GroupText.ForeColor = p.Text;
        view.Appearance.GroupText.Options.UseForeColor = true;
        view.Appearance.ItemNormal.BackColor = p.IsDark ? p.Card : p.Sidebar;
        view.Appearance.ItemNormal.ForeColor = p.Text;
        view.Appearance.ItemNormal.BorderColor = p.Border;
        view.Appearance.ItemNormal.Options.UseBackColor = true;
        view.Appearance.ItemNormal.Options.UseForeColor = true;
        view.Appearance.ItemNormal.Options.UseBorderColor = true;
        view.Appearance.ItemHovered.BackColor = p.CardHover;
        view.Appearance.ItemHovered.BorderColor = Color.FromArgb(140, p.Accent);
        view.Appearance.ItemHovered.Options.UseBackColor = true;
        view.Appearance.ItemHovered.Options.UseBorderColor = true;
        view.Appearance.ItemFocused.BackColor = p.IsDark ? Color.FromArgb(40, 38, 56) : Color.FromArgb(241, 240, 254);
        view.Appearance.ItemFocused.BorderColor = p.Accent;
        view.Appearance.ItemFocused.Options.UseBackColor = true;
        view.Appearance.ItemFocused.Options.UseBorderColor = true;
    }

    public void Dispose()
    {
        SystemEvents.UserPreferenceChanged -= OnSystemPreferenceChanged;
    }
}
