using System.Drawing;
using DevExpress.XtraEditors;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Dialogs;

/// <summary>
/// Settings dialog configuring UI language (EN/TR), System/Dark/Light Crystal Charcoal mode, and BYOK AI credentials (DPAPI).
/// </summary>
public sealed class SettingsDialog : MicaDialogForm
{
    private sealed record LanguageOption(string Code, string Display)
    {
        public override string ToString() => Display;
    }

    private sealed record ThemeOption(MicaThemeMode Mode, string Display)
    {
        public override string ToString() => Display;
    }

    private readonly WorkspaceShellContext _context;
    private readonly MicaButton _btnNavAppearance;
    private readonly MicaButton _btnNavAi;
    private readonly Panel _pnlAppearance;
    private readonly Panel _pnlAi;
    private readonly ComboBoxEdit _cmbLanguage;
    private readonly ComboBoxEdit _cmbTheme;
    private readonly ComboBoxEdit _cmbProvider;
    private readonly TextEdit _txtModel;
    private readonly TextEdit _txtEndpoint;
    private readonly TextEdit _txtApiKey;
    private readonly MicaButton _btnClearKey;

    public SettingsDialog(WorkspaceShellContext context)
        : base(context.Theme)
    {
        _context = context;
        var loc = context.Localization;
        var pal = context.Theme.Current;

        Text = loc.GetString("Settings.Title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(640, 440);
        BackColor = pal.Canvas;

        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = pal.Canvas
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Left Category Navigation
        var navPane = new Panel { Dock = DockStyle.Fill, BackColor = pal.Sidebar, Padding = new Padding(12, 16, 12, 12) };
        _btnNavAppearance = new MicaButton
        {
            Dock = DockStyle.Top,
            Height = 34,
            Text = loc.CurrentLanguage == "tr" ? "Görünüm & Dil" : "Appearance",
            Glyph = MicaGlyph.ThemeLight,
            Kind = MicaButtonKind.Secondary,
            AlignLeft = true,
            CornerRadius = 7
        };
        var navSpacer = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = pal.Sidebar };
        _btnNavAi = new MicaButton
        {
            Dock = DockStyle.Top,
            Height = 34,
            Text = loc.GetString("Panel.AiTab"),
            Glyph = MicaGlyph.SparkleAi,
            Kind = MicaButtonKind.Ghost,
            AlignLeft = true,
            CornerRadius = 7
        };
        _btnNavAppearance.ApplyTheme(pal);
        _btnNavAi.ApplyTheme(pal);

        navPane.Controls.Add(_btnNavAi);
        navPane.Controls.Add(navSpacer);
        navPane.Controls.Add(_btnNavAppearance);

        var navDivider = new Panel { Dock = DockStyle.Fill, BackColor = pal.Border };

        // Right Content + Footer Shell
        var rightShell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(22, 18, 22, 16),
            BackColor = pal.Canvas
        };
        rightShell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        rightShell.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var contentHost = new Panel { Dock = DockStyle.Fill, BackColor = pal.Canvas };

        // --- Appearance & Language Page ---
        _pnlAppearance = new Panel { Dock = DockStyle.Fill, BackColor = pal.Canvas };
        var appTable = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 5, BackColor = pal.Canvas };
        var appHeader = new LabelControl { Text = loc.CurrentLanguage == "tr" ? "Görünüm ve Dil" : "Appearance & Language", Margin = new Padding(0, 0, 0, 14) };
        appHeader.Appearance.Font = new Font("Segoe UI Semibold", 12.5f);
        appHeader.Appearance.ForeColor = pal.Text;
        appHeader.Appearance.TextOptions.HotkeyPrefix = DevExpress.Utils.HKeyPrefix.None;
        appHeader.Appearance.Options.UseFont = true;
        appHeader.Appearance.Options.UseForeColor = true;
        appHeader.Appearance.Options.UseTextOptions = true;

        _cmbLanguage = CreateCombo([
            new LanguageOption("en", "English"),
            new LanguageOption("tr", "Türkçe")
        ], context.Theme);
        _cmbLanguage.SelectedItem = _cmbLanguage.Properties.Items.Cast<LanguageOption>()
            .FirstOrDefault(o => string.Equals(o.Code, context.Preferences.Language, StringComparison.OrdinalIgnoreCase));

        _cmbTheme = CreateCombo([
            new ThemeOption(MicaThemeMode.System, loc.GetString("Settings.ThemeSystem")),
            new ThemeOption(MicaThemeMode.Dark, loc.GetString("Settings.ThemeDark")),
            new ThemeOption(MicaThemeMode.Light, loc.GetString("Settings.ThemeLight"))
        ], context.Theme);
        _cmbTheme.SelectedItem = _cmbTheme.Properties.Items.Cast<ThemeOption>()
            .FirstOrDefault(o => o.Mode == context.Preferences.ThemeMode);

        appTable.Controls.Add(appHeader, 0, 0);
        appTable.Controls.Add(CreateFieldLabel(loc.GetString("Settings.Language"), pal.Muted), 0, 1);
        appTable.Controls.Add(new MicaRoundedBox(_cmbLanguage, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 30 }, 0, 2);
        appTable.Controls.Add(CreateFieldLabel(loc.GetString("Settings.Theme"), pal.Muted, topPad: 12), 0, 3);
        appTable.Controls.Add(new MicaRoundedBox(_cmbTheme, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 30 }, 0, 4);
        context.Theme.StyleComboBox(_cmbLanguage);
        context.Theme.StyleComboBox(_cmbTheme);
        _pnlAppearance.Controls.Add(appTable);

        // --- AI Assistant Page ---
        _pnlAi = new Panel { Dock = DockStyle.Fill, BackColor = pal.Canvas, Visible = false };
        var aiTable = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 9, BackColor = pal.Canvas };
        var aiHeader = new LabelControl { Text = loc.GetString("Ai.PanelTitle"), Margin = new Padding(0, 0, 0, 14) };
        aiHeader.Appearance.Font = new Font("Segoe UI Semibold", 12.5f);
        aiHeader.Appearance.ForeColor = pal.Text;
        aiHeader.Appearance.Options.UseFont = true;
        aiHeader.Appearance.Options.UseForeColor = true;

        _cmbProvider = CreateCombo([AiProviderKind.Gemini, AiProviderKind.OpenAiCompatible], context.Theme);
        _cmbProvider.SelectedItem = context.Preferences.AiProvider;

        _txtModel = new TextEdit { Dock = DockStyle.Fill, Text = context.Preferences.AiModel };
        _txtEndpoint = new TextEdit { Dock = DockStyle.Fill, Text = context.Preferences.AiCustomEndpoint ?? string.Empty };
        _txtApiKey = new TextEdit { Dock = DockStyle.Fill };
        _txtApiKey.Properties.UseSystemPasswordChar = true;
        _txtApiKey.Properties.NullValuePrompt = "Leave blank to keep existing key";

        context.Theme.StyleTextEdit(_txtModel);
        context.Theme.StyleTextEdit(_txtEndpoint);
        context.Theme.StyleTextEdit(_txtApiKey);

        _cmbProvider.SelectedIndexChanged += async (_, _) =>
        {
            if (_cmbProvider.SelectedItem is AiProviderKind kind)
            {
                _txtModel.Text = kind == AiProviderKind.Gemini ? "gemini-3.5-flash-lite" : "gpt-4o-mini";
                var saved = await _context.AiService.GetApiKeyAsync(kind);
                _txtApiKey.Properties.NullValuePrompt = string.IsNullOrWhiteSpace(saved)
                    ? "Enter API key..."
                    : "Saved (enter new key to replace)";
            }
        };

        _btnClearKey = new MicaButton
        {
            Text = loc.GetString("Settings.ClearKey"),
            Size = new Size(138, 28),
            Kind = MicaButtonKind.Secondary,
            CornerRadius = 6,
            Margin = new Padding(8, 0, 0, 0)
        };
        _btnClearKey.ApplyTheme(pal);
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

        var keyRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, BackColor = pal.Canvas };
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        keyRow.Controls.Add(new MicaRoundedBox(_txtApiKey, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 30 }, 0, 0);
        keyRow.Controls.Add(_btnClearKey, 1, 0);

        aiTable.Controls.Add(aiHeader, 0, 0);
        aiTable.Controls.Add(CreateFieldLabel(loc.GetString("Settings.AiProvider"), pal.Muted), 0, 1);
        aiTable.Controls.Add(new MicaRoundedBox(_cmbProvider, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 30 }, 0, 2);
        aiTable.Controls.Add(CreateFieldLabel(loc.GetString("Settings.AiModel"), pal.Muted, topPad: 10), 0, 3);
        aiTable.Controls.Add(new MicaRoundedBox(_txtModel, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 30 }, 0, 4);
        aiTable.Controls.Add(CreateFieldLabel(loc.GetString("Settings.AiEndpoint"), pal.Muted, topPad: 10), 0, 5);
        aiTable.Controls.Add(new MicaRoundedBox(_txtEndpoint, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 30 }, 0, 6);
        aiTable.Controls.Add(CreateFieldLabel(loc.GetString("Settings.ApiKey"), pal.Muted, topPad: 10), 0, 7);
        aiTable.Controls.Add(keyRow, 0, 8);
        context.Theme.StyleComboBox(_cmbProvider);
        context.Theme.StyleTextEdit(_txtModel);
        context.Theme.StyleTextEdit(_txtEndpoint);
        context.Theme.StyleTextEdit(_txtApiKey);
        _pnlAi.Controls.Add(aiTable);

        contentHost.Controls.Add(_pnlAppearance);
        contentHost.Controls.Add(_pnlAi);

        _btnNavAppearance.Click += (_, _) => SelectCategory(appearance: true);
        _btnNavAi.Click += (_, _) => SelectCategory(appearance: false);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 12, 0, 0),
            BackColor = pal.Canvas
        };
        var btnSave = new MicaButton { Text = loc.GetString("Action.Save"), Size = new Size(116, 32), Kind = MicaButtonKind.Primary, CornerRadius = 7 };
        var btnCancel = new MicaButton { Text = loc.GetString("Action.Cancel"), Size = new Size(92, 32), Kind = MicaButtonKind.Secondary, CornerRadius = 7, DialogResult = DialogResult.Cancel, Margin = new Padding(0, 0, 8, 0) };
        btnSave.ApplyTheme(pal);
        btnCancel.ApplyTheme(pal);
        btnSave.Click += async (_, _) => await SaveSettingsAsync();
        buttons.Controls.Add(btnSave);
        buttons.Controls.Add(btnCancel);

        rightShell.Controls.Add(contentHost, 0, 0);
        rightShell.Controls.Add(buttons, 0, 1);

        shell.Controls.Add(navPane, 0, 0);
        shell.Controls.Add(navDivider, 1, 0);
        shell.Controls.Add(rightShell, 2, 0);

        Controls.Add(shell);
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

    private void SelectCategory(bool appearance)
    {
        _pnlAppearance.Visible = appearance;
        _pnlAi.Visible = !appearance;
        _btnNavAppearance.Kind = appearance ? MicaButtonKind.Secondary : MicaButtonKind.Ghost;
        _btnNavAi.Kind = !appearance ? MicaButtonKind.Secondary : MicaButtonKind.Ghost;
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            var lang = (_cmbLanguage.SelectedItem as LanguageOption)?.Code ?? "en";
            var themeMode = (_cmbTheme.SelectedItem as ThemeOption)?.Mode ?? MicaThemeMode.System;
            var provider = _cmbProvider.SelectedItem is AiProviderKind kind ? kind : AiProviderKind.Gemini;

            _context.Preferences.Language = lang;
            _context.Preferences.ThemeMode = themeMode;
            _context.Preferences.AiProvider = provider;
            _context.Preferences.AiModel = string.IsNullOrWhiteSpace(_txtModel.Text)
                ? (provider == AiProviderKind.Gemini ? "gemini-3.5-flash-lite" : "gpt-4o-mini")
                : _txtModel.Text.Trim();
            _context.Preferences.AiCustomEndpoint = string.IsNullOrWhiteSpace(_txtEndpoint.Text)
                ? null
                : _txtEndpoint.Text.Trim();
            _context.Preferences.Save();

            if (!string.IsNullOrWhiteSpace(_txtApiKey.Text))
            {
                await _context.AiService.SaveApiKeyAsync(provider, _txtApiKey.Text.Trim());
            }

            _context.Theme.SetMode(themeMode);
            _context.Localization.SetLanguage(lang);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private static LabelControl CreateFieldLabel(string text, Color foreColor, int topPad = 0)
    {
        var lbl = new LabelControl { Text = text, Margin = new Padding(0, topPad, 0, 2) };
        lbl.Appearance.ForeColor = foreColor;
        lbl.Appearance.Options.UseForeColor = true;
        return lbl;
    }

    private static ComboBoxEdit CreateCombo<T>(IEnumerable<T> items, MicaThemeManager theme)
    {
        var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
        combo.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        theme.StyleComboBox(combo);
        foreach (var item in items)
        {
            combo.Properties.Items.Add(item!);
        }

        return combo;
    }
}
