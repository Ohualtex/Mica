using DevExpress.XtraEditors;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        WindowsFormsSettings.LoadApplicationSettings();
        WindowsFormsSettings.ScrollUIMode = ScrollUIMode.Fluent;
        WindowsFormsSettings.ShowTouchScrollBarOnMouseMove = true;

        Application.ThreadException += (_, args) =>
        {
            XtraMessageBox.Show(
                args.Exception.Message,
                "Mica — Unexpected Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        };

        using var shellContext = WorkspaceShellContext.CreateDefault();
        using var mainForm = new MainForm(shellContext);
        Application.Run(mainForm);
    }
}
