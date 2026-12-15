using System.Drawing;
using DevExpress.XtraEditors;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Dialogs;

/// <summary>
/// Settings dialog configuring UI language (EN/TR), DevExpress skin, and BYOK AI credentials (DPAPI).
/// </summary>
public sealed class SettingsDialog : XtraForm
{
    private sealed record LanguageOption(string Code, string Display)
    {
        public override string ToString() => Display;
    }

    private readonly WorkspaceShellContext _context;
    private readonly ComboBoxEdit _cmbLanguage;
    private readonly ComboBoxEdit _cmbTheme;
    private readonly ComboBoxEdit _cmbProvider;
    private readonly TextEdit _txtModel;
    private readonly TextEdit _txtEndpoint;
    private readonly TextEdit _txtApiKey;
    private readonly SimpleButton _btnClearKey;

    public SettingsDialog(WorkspaceShellContext context)
    {
        _context = context;
        var loc = context.Localization;

        Text = loc.GetString("Settings.Title");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(490, 405);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 1,
            RowCount = 13
        };

        _cmbLanguage = CreateCombo([
            new LanguageOption("en", "English"),
            new LanguageOption("tr", "Türkçe")
        ]);
        _cmbLanguage.SelectedItem = _cmbLanguage.Properties.Items.Cast<LanguageOption>()
            .FirstOrDefault(o => string.Equals(o.Code, context.Preferences.Language, StringComparison.OrdinalIgnoreCase));

        _cmbTheme = CreateCombo([
            "WXI",
            "WXI Compact",
            "Office 2019 Colorful",
            "Office 2019 Black"
        ]);
        _cmbTheme.SelectedItem = context.Preferences.ThemeSkin;
        if (_cmbTheme.SelectedIndex < 0)
        {
            _cmbTheme.SelectedIndex = 0;
        }

        _cmbProvider = CreateCombo([AiProviderKind.Gemini, AiProviderKind.OpenAiCompatible]);
        _cmbProvider.SelectedItem = context.Preferences.AiProvider;

        _txtModel = new TextEdit { Dock = DockStyle.Fill, Text = context.Preferences.AiModel };
        _txtEndpoint = new TextEdit { Dock = DockStyle.Fill, Text = context.Preferences.AiCustomEndpoint ?? string.Empty };
        _txtApiKey = new TextEdit { Dock = DockStyle.Fill };
        _txtApiKey.Properties.UseSystemPasswordChar = true;
        _txtApiKey.Properties.NullValuePrompt = "Leave blank to keep existing key";

        _cmbProvider.SelectedIndexChanged += async (_, _) =>
        {
            if (_cmbProvider.SelectedItem is AiProviderKind kind)
            {
                _txtModel.Text = kind == AiProviderKind.Gemini ? "gemini-2.5-flash" : "gpt-4o-mini";
                var saved = await _context.AiService.GetApiKeyAsync(kind);
                _txtApiKey.Properties.NullValuePrompt = string.IsNullOrWhiteSpace(saved)
                    ? "Enter API key..."
                    : "Saved (enter new key to replace)";
            }
        };

        _btnClearKey = new SimpleButton { Text = loc.GetString("Settings.ClearKey"), Size = new Size(145, 28) };
        _btnClearKey.Click += async (_, _) =>
        {
            if (_cmbProvider.SelectedItem is AiProviderKind kind)
            {
                await _context.AiService.DeleteApiKeyAsync(kind);
                _txtApiKey.Text = string.Empty;
                _txtApiKey.Properties.NullValuePrompt = "Enter API key...";
                MicaDialogs.ShowInfo(this, Text, $"Saved API key cleared for {kind}.");
            }
        };

        var keyRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        keyRow.Controls.Add(_txtApiKey, 0, 0);
        keyRow.Controls.Add(_btnClearKey, 1, 0);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 10, 0, 0) };
        var btnSave = new SimpleButton { Text = loc.GetString("Action.Save"), Size = new Size(105, 32) };
        var btnCancel = new SimpleButton { Text = loc.GetString("Action.Cancel"), Size = new Size(100, 32), DialogResult = DialogResult.Cancel };
        btnSave.Click += async (_, _) => await SaveSettingsAsync();
        buttons.Controls.Add(btnSave);
        buttons.Controls.Add(btnCancel);

        root.Controls.Add(new LabelControl { Text = loc.GetString("Settings.Language") }, 0, 0);
        root.Controls.Add(_cmbLanguage, 0, 1);
        root.Controls.Add(new LabelControl { Text = loc.GetString("Settings.Theme"), Margin = new Padding(0, 6, 0, 0) }, 0, 2);
        root.Controls.Add(_cmbTheme, 0, 3);
        root.Controls.Add(new LabelControl { Text = loc.GetString("Settings.AiProvider"), Margin = new Padding(0, 6, 0, 0) }, 0, 4);
        root.Controls.Add(_cmbProvider, 0, 5);
        root.Controls.Add(new LabelControl { Text = loc.GetString("Settings.AiModel"), Margin = new Padding(0, 6, 0, 0) }, 0, 6);
        root.Controls.Add(_txtModel, 0, 7);
        root.Controls.Add(new LabelControl { Text = loc.GetString("Settings.AiEndpoint"), Margin = new Padding(0, 6, 0, 0) }, 0, 8);
        root.Controls.Add(_txtEndpoint, 0, 9);
        root.Controls.Add(new LabelControl { Text = loc.GetString("Settings.ApiKey"), Margin = new Padding(0, 6, 0, 0) }, 0, 10);
        root.Controls.Add(keyRow, 0, 11);
        root.Controls.Add(buttons, 0, 12);

        Controls.Add(root);
        AcceptButton = btnSave;
        CancelButton = btnCancel;
        Load += async (_, _) =>
        {
            var saved = await _context.AiService.GetApiKeyAsync(context.Preferences.AiProvider);
            if (!string.IsNullOrWhiteSpace(saved))
            {
                _txtApiKey.Properties.NullValuePrompt = "Saved (enter new key to replace)";
            }
        };
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            var lang = (_cmbLanguage.SelectedItem as LanguageOption)?.Code ?? "en";
            var skin = _cmbTheme.SelectedItem?.ToString() ?? "WXI";
            var provider = _cmbProvider.SelectedItem is AiProviderKind kind ? kind : AiProviderKind.Gemini;

            _context.Preferences.Language = lang;
            _context.Preferences.ThemeSkin = skin;
            _context.Preferences.AiProvider = provider;
            _context.Preferences.AiModel = string.IsNullOrWhiteSpace(_txtModel.Text)
                ? (provider == AiProviderKind.Gemini ? "gemini-2.5-flash" : "gpt-4o-mini")
                : _txtModel.Text.Trim();
            _context.Preferences.AiCustomEndpoint = string.IsNullOrWhiteSpace(_txtEndpoint.Text)
                ? null
                : _txtEndpoint.Text.Trim();
            _context.Preferences.Save();

            if (!string.IsNullOrWhiteSpace(_txtApiKey.Text))
            {
                await _context.AiService.SaveApiKeyAsync(provider, _txtApiKey.Text.Trim());
            }

            _context.Localization.SetLanguage(lang);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private static ComboBoxEdit CreateCombo<T>(IEnumerable<T> items)
    {
        var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
        combo.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        foreach (var item in items)
        {
            combo.Properties.Items.Add(item!);
        }

        return combo;
    }
}
