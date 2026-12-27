using System.Drawing;
using DevExpress.XtraEditors;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Dialogs;

/// <summary>
/// Abstract base class for all Mica modal dialogs, centralizing Crystal Charcoal theming, icon setup, and DWM title bars.
/// </summary>
public abstract class MicaDialogForm : XtraForm
{
    protected MicaDialogForm(MicaThemeManager theme, bool useSidebarBackground = false)
    {
        ThemeManager = theme;
        UseSidebarBackground = useSidebarBackground;

        Icon = WorkspaceShellContext.LoadAppIcon();
        StartPosition = FormStartPosition.CenterParent;
        ApplyDialogChrome();
        HandleCreated += (_, _) => ThemeManager.ApplyWindowChrome(this);
    }

    protected MicaThemeManager ThemeManager { get; }

    protected bool UseSidebarBackground { get; }

    protected virtual void ApplyDialogChrome()
    {
        var p = ThemeManager.Current;
        BackColor = UseSidebarBackground ? p.Sidebar : p.Canvas;
        ForeColor = p.Text;
        if (IsHandleCreated)
        {
            ThemeManager.ApplyWindowChrome(this);
        }
    }

    protected static LabelControl CreateMutedLabel(string text, Color foreColor)
    {
        var lbl = new LabelControl { Text = text };
        lbl.Appearance.ForeColor = foreColor;
        lbl.Appearance.Options.UseForeColor = true;
        return lbl;
    }
}
