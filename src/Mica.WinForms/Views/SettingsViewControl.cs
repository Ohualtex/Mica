using System.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Contracts;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Views;

/// <summary>
/// Full-canvas inline Settings view embedded directly inside the workspace (VS Code style, never a modal popup).
/// </summary>
public sealed class SettingsViewControl : XtraUserControl
{
    private sealed record LanguageOption(string Code, string Display)
    {
        public override string ToString() => Display;
    }

    private sealed record ThemeOption(MicaThemeMode Mode, string Display)
    {
        public override string ToString() => Display;
    }

    private sealed record PermissionOption(WorkspacePermissionLevel Level, string Display)
    {
        public override string ToString() => Display;
    }

    private readonly WorkspaceShellContext _context;
    private readonly Panel _navPane;
    private readonly Panel _navDivider;
    private readonly XtraScrollableControl _contentScroll;
    private readonly LabelControl _lblSettingsTitle;
    private readonly MicaButton _btnNavAppearance;
    private readonly MicaButton _btnNavAi;
    private readonly MicaButton _btnBack;

    private readonly Panel _pnlAppearance;
    private readonly LabelControl _lblAppHeader;
    private readonly LabelControl _lblAppSub;
    private readonly LabelControl _lblLangCap;
    private readonly LabelControl _lblThemeCap;
    private readonly ComboBoxEdit _cmbLanguage;
    private readonly ComboBoxEdit _cmbTheme;

    private readonly Panel _pnlAi;
    private readonly LabelControl _lblAiHeader;
    private readonly LabelControl _lblAiSub;
    private readonly LabelControl _lblProviderCap;
    private readonly LabelControl _lblModelCap;
    private readonly LabelControl _lblEndpointCap;
    private readonly LabelControl _lblKeyCap;
    private readonly LabelControl _lblPermCap;
    private readonly ComboBoxEdit _cmbProvider;
    private readonly TextEdit _txtModel;
    private readonly TextEdit _txtEndpoint;
    private readonly TextEdit _txtApiKey;
    private readonly ComboBoxEdit _cmbPermission;
    private readonly MicaButton _btnClearKey;

    private readonly MicaButton _btnSave;
    private readonly LabelControl _lblSavedHint;
    private bool _showingAppearance = true;

    public SettingsViewControl(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        var shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1 };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 228));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 1));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Left Settings Categories Rail
        _navPane = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 20, 14, 16) };
        _lblSettingsTitle = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.Vertical, Padding = new Padding(6, 0, 0, 14) };
        _lblSettingsTitle.Appearance.Font = new Font("Segoe UI Semibold", 12f);

        _btnNavAppearance = new MicaButton
        {
            Dock = DockStyle.Top,
            Height = 36,
            Glyph = MicaGlyph.ThemeLight,
            Kind = MicaButtonKind.Secondary,
            AlignLeft = true,
            CornerRadius = 7
        };
        var spacer1 = new Panel { Dock = DockStyle.Top, Height = 6 };
        _btnNavAi = new MicaButton
        {
            Dock = DockStyle.Top,
            Height = 36,
            Glyph = MicaGlyph.SparkleAi,
            Kind = MicaButtonKind.Ghost,
            AlignLeft = true,
            CornerRadius = 7
        };
        _btnBack = new MicaButton
        {
            Dock = DockStyle.Bottom,
            Height = 34,
            Glyph = MicaGlyph.Backlink,
            Kind = MicaButtonKind.Ghost,
            AlignLeft = true,
            CornerRadius = 7
        };

        _btnNavAppearance.Click += (_, _) => SelectCategory(appearance: true);
        _btnNavAi.Click += (_, _) => SelectCategory(appearance: false);
        _btnBack.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);

        _navPane.Controls.Add(_btnNavAi);
        _navPane.Controls.Add(spacer1);
        _navPane.Controls.Add(_btnNavAppearance);
        _navPane.Controls.Add(_lblSettingsTitle);
        _navPane.Controls.Add(_btnBack);

        _navDivider = new Panel { Dock = DockStyle.Fill };

        // Right Scrollable Settings Canvas
        _contentScroll = new XtraScrollableControl { Dock = DockStyle.Fill, Padding = new Padding(44, 30, 44, 28), AutoScroll = true };
        _contentScroll.VerticalScroll.SmallChange = 18;
        var contentColumn = new Panel { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(640, 0), Width = 620 };

        // --- Appearance & Language Page ---
        _pnlAppearance = new Panel { Dock = DockStyle.Top, AutoSize = true };
        var appTable = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 6 };
        appTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _lblAppHeader = new LabelControl { Margin = new Padding(0, 0, 0, 4) };
        _lblAppHeader.Appearance.Font = new Font("Segoe UI Semibold", 15f);
        _lblAppHeader.Appearance.TextOptions.HotkeyPrefix = DevExpress.Utils.HKeyPrefix.None;
        _lblAppHeader.Appearance.Options.UseFont = true;
        _lblAppHeader.Appearance.Options.UseTextOptions = true;

        _lblAppSub = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 18) };
        _lblLangCap = CreateFieldLabel(0);
        _lblThemeCap = CreateFieldLabel(14);

        _cmbLanguage = CreateCombo();
        _cmbTheme = CreateCombo();

        appTable.Controls.Add(_lblAppHeader, 0, 0);
        appTable.Controls.Add(_lblAppSub, 0, 1);
        appTable.Controls.Add(_lblLangCap, 0, 2);
        appTable.Controls.Add(new MicaRoundedBox(_cmbLanguage, 6, new Padding(10, 5, 8, 4)) { Dock = DockStyle.Fill, Height = 34 }, 0, 3);
        appTable.Controls.Add(_lblThemeCap, 0, 4);
        appTable.Controls.Add(new MicaRoundedBox(_cmbTheme, 6, new Padding(10, 5, 8, 4)) { Dock = DockStyle.Fill, Height = 34 }, 0, 5);
        _pnlAppearance.Controls.Add(appTable);

        // --- AI Assistant Page ---
        _pnlAi = new Panel { Dock = DockStyle.Top, AutoSize = true, Visible = false };
        var aiTable = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 12 };
        aiTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _lblAiHeader = new LabelControl { Margin = new Padding(0, 0, 0, 4) };
        _lblAiHeader.Appearance.Font = new Font("Segoe UI Semibold", 15f);
        _lblAiHeader.Appearance.Options.UseFont = true;
        _lblAiSub = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 18) };

        _lblProviderCap = CreateFieldLabel(0);
        _lblModelCap = CreateFieldLabel(12);
        _lblEndpointCap = CreateFieldLabel(12);
        _lblKeyCap = CreateFieldLabel(12);
        _lblPermCap = CreateFieldLabel(12);

        _cmbProvider = CreateCombo();
        _cmbProvider.Properties.Items.AddRange(new object[] { AiProviderKind.Gemini, AiProviderKind.OpenAiCompatible });
        _txtModel = new TextEdit { Dock = DockStyle.Fill };
        _txtEndpoint = new TextEdit { Dock = DockStyle.Fill };
        _txtApiKey = new TextEdit { Dock = DockStyle.Fill };
        _txtApiKey.Properties.UseSystemPasswordChar = true;
        _cmbPermission = CreateCombo();

        _cmbProvider.SelectedIndexChanged += async (_, _) =>
        {
            if (_cmbProvider.SelectedItem is AiProviderKind kind)
            {
                _txtModel.Text = kind == AiProviderKind.Gemini ? "gemini-3.5-flash-lite" : "gpt-4o-mini";
                await UpdateKeyPromptAsync(kind);
            }
        };

        _btnClearKey = new MicaButton
        {
            Size = new Size(138, 34),
            Kind = MicaButtonKind.Secondary,
            CornerRadius = 6,
            Margin = new Padding(8, 0, 0, 0)
        };
        _btnClearKey.Click += async (_, _) =>
        {
            if (_cmbProvider.SelectedItem is AiProviderKind kind)
            {
                await _context.AiService.DeleteApiKeyAsync(kind);
                _txtApiKey.Text = string.Empty;
                await UpdateKeyPromptAsync(kind);
                ShowSavedHint(_context.Localization.CurrentLanguage == "tr" ? "API anahtarı silindi." : "Saved API key cleared.");
            }
        };

        var keyRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        keyRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        keyRow.Controls.Add(new MicaRoundedBox(_txtApiKey, 6, new Padding(10, 5, 8, 4)) { Dock = DockStyle.Fill, Height = 34 }, 0, 0);
        keyRow.Controls.Add(_btnClearKey, 1, 0);

        aiTable.Controls.Add(_lblAiHeader, 0, 0);
        aiTable.Controls.Add(_lblAiSub, 0, 1);
        aiTable.Controls.Add(_lblProviderCap, 0, 2);
        aiTable.Controls.Add(new MicaRoundedBox(_cmbProvider, 6, new Padding(10, 5, 8, 4)) { Dock = DockStyle.Fill, Height = 34 }, 0, 3);
        aiTable.Controls.Add(_lblModelCap, 0, 4);
        aiTable.Controls.Add(new MicaRoundedBox(_txtModel, 6, new Padding(10, 5, 8, 4)) { Dock = DockStyle.Fill, Height = 34 }, 0, 5);
        aiTable.Controls.Add(_lblEndpointCap, 0, 6);
        aiTable.Controls.Add(new MicaRoundedBox(_txtEndpoint, 6, new Padding(10, 5, 8, 4)) { Dock = DockStyle.Fill, Height = 34 }, 0, 7);
        aiTable.Controls.Add(_lblKeyCap, 0, 8);
        aiTable.Controls.Add(keyRow, 0, 9);
        aiTable.Controls.Add(_lblPermCap, 0, 10);
        aiTable.Controls.Add(new MicaRoundedBox(_cmbPermission, 6, new Padding(10, 5, 8, 4)) { Dock = DockStyle.Fill, Height = 34 }, 0, 11);
        _pnlAi.Controls.Add(aiTable);

        // Action Row (Save + Inline Confirmation)
        var actionRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(0, 22, 0, 0),
            WrapContents = false
        };
        _btnSave = new MicaButton
        {
            Size = new Size(176, 34),
            Kind = MicaButtonKind.Primary,
            CornerRadius = 7,
            Margin = new Padding(0, 0, 12, 0)
        };
        _btnSave.Click += async (_, _) => await SaveSettingsAsync();

        _lblSavedHint = new LabelControl { Padding = new Padding(0, 8, 0, 0), Visible = false };
        _lblSavedHint.Appearance.Font = new Font("Segoe UI Semibold", 8.75f);
        actionRow.Controls.Add(_btnSave);
        actionRow.Controls.Add(_lblSavedHint);

        contentColumn.Controls.Add(actionRow);
        contentColumn.Controls.Add(_pnlAi);
        contentColumn.Controls.Add(_pnlAppearance);
        _contentScroll.Controls.Add(contentColumn);

        shell.Controls.Add(_navPane, 0, 0);
        shell.Controls.Add(_navDivider, 1, 0);
        shell.Controls.Add(_contentScroll, 2, 0);
        Controls.Add(shell);
    }

    public event EventHandler? SettingsSaved;
    public event EventHandler? CloseRequested;

    public async Task LoadCurrentAsync()
    {
        _lblSavedHint.Visible = false;
        PopulateDropdowns();
        _cmbProvider.SelectedItem = _context.Preferences.AiProvider;
        _txtModel.Text = _context.Preferences.AiModel;
        _txtEndpoint.Text = _context.Preferences.AiCustomEndpoint ?? string.Empty;
        _txtApiKey.Text = string.Empty;
        await UpdateKeyPromptAsync(_context.Preferences.AiProvider);
    }

    public void SelectCategory(bool appearance)
    {
        _showingAppearance = appearance;
        _pnlAppearance.Visible = appearance;
        _pnlAi.Visible = !appearance;
        _btnNavAppearance.Kind = appearance ? MicaButtonKind.Secondary : MicaButtonKind.Ghost;
        _btnNavAi.Kind = !appearance ? MicaButtonKind.Secondary : MicaButtonKind.Ghost;
        _btnNavAppearance.Invalidate();
        _btnNavAi.Invalidate();
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Canvas;
        _navPane.BackColor = p.Sidebar;
        _navDivider.BackColor = p.Border;
        _contentScroll.BackColor = p.Canvas;
        _pnlAppearance.BackColor = p.Canvas;
        _pnlAi.BackColor = p.Canvas;

        foreach (var lbl in new[] { _lblSettingsTitle, _lblAppHeader, _lblAiHeader })
        {
            lbl.Appearance.ForeColor = p.Text;
            lbl.Appearance.Options.UseForeColor = true;
        }

        foreach (var lbl in new[] { _lblAppSub, _lblAiSub, _lblLangCap, _lblThemeCap, _lblProviderCap, _lblModelCap, _lblEndpointCap, _lblKeyCap, _lblPermCap })
        {
            lbl.Appearance.ForeColor = p.Muted;
            lbl.Appearance.Options.UseForeColor = true;
        }

        _lblSavedHint.Appearance.ForeColor = p.Success;
        _lblSavedHint.Appearance.Options.UseForeColor = true;

        theme.StyleComboBox(_cmbLanguage, p.Card);
        theme.StyleComboBox(_cmbTheme, p.Card);
        theme.StyleComboBox(_cmbProvider, p.Card);
        theme.StyleComboBox(_cmbPermission, p.Card);
        theme.StyleTextEdit(_txtModel, p.Card);
        theme.StyleTextEdit(_txtEndpoint, p.Card);
        theme.StyleTextEdit(_txtApiKey, p.Card);

        _btnNavAppearance.ApplyTheme(p);
        _btnNavAi.ApplyTheme(p);
        _btnBack.ApplyTheme(p);
        _btnClearKey.ApplyTheme(p);
        _btnSave.ApplyTheme(p);
        SelectCategory(_showingAppearance);
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        var tr = loc.CurrentLanguage == "tr";
        _lblSettingsTitle.Text = loc.GetString("Settings.Title");
        _btnNavAppearance.Text = tr ? "Görünüm & Dil" : "Appearance";
        _btnNavAi.Text = loc.GetString("Panel.AiTab");
        _btnBack.Text = tr ? "Çalışma Alanına Dön" : "Back to Workspace";

        _lblAppHeader.Text = tr ? "Görünüm ve Dil" : "Appearance & Language";
        _lblAppSub.Text = tr
            ? "Mica arayüz temasını ve çalışma dilini seç. Değişiklikler kaydedildiğinde anında uygulanır."
            : "Choose Mica's Crystal Charcoal theme and interface language. Changes apply immediately on save.";
        _lblLangCap.Text = loc.GetString("Settings.Language");
        _lblThemeCap.Text = loc.GetString("Settings.Theme");

        _lblAiHeader.Text = loc.GetString("Ai.PanelTitle");
        _lblAiSub.Text = tr
            ? "Kendi Gemini veya OpenAI uyumlu API anahtarını ekle. Anahtarlar yalnızca Windows DPAPI ile yerelde şifrelenir."
            : "Bring your own Gemini or OpenAI-compatible API key. Keys are encrypted locally via Windows DPAPI and never stored in SQLite.";
        _lblProviderCap.Text = loc.GetString("Settings.AiProvider");
        _lblModelCap.Text = loc.GetString("Settings.AiModel");
        _lblEndpointCap.Text = loc.GetString("Settings.AiEndpoint");
        _lblKeyCap.Text = loc.GetString("Settings.ApiKey");
        _lblPermCap.Text = tr ? "AI && CLI Güvenlik Yetki Düzeyi (Sandbox)" : "AI && CLI Security Permission Level (Sandbox)";
        _btnClearKey.Text = loc.GetString("Settings.ClearKey");
        _btnSave.Text = tr ? "Değişiklikleri Kaydet" : "Save Changes";

        PopulateDropdowns();
    }

    private void PopulateDropdowns()
    {
        var loc = _context.Localization;
        var currentLang = (_cmbLanguage.SelectedItem as LanguageOption)?.Code ?? _context.Preferences.Language;
        var currentTheme = (_cmbTheme.SelectedItem as ThemeOption)?.Mode ?? _context.Preferences.ThemeMode;
        var currentPerm = (_cmbPermission.SelectedItem as PermissionOption)?.Level ?? _context.Preferences.PermissionLevel;
        var tr = loc.CurrentLanguage == "tr";

        _cmbLanguage.Properties.Items.Clear();
        _cmbLanguage.Properties.Items.Add(new LanguageOption("en", "English"));
        _cmbLanguage.Properties.Items.Add(new LanguageOption("tr", "Türkçe"));
        _cmbLanguage.SelectedItem = _cmbLanguage.Properties.Items.Cast<LanguageOption>()
            .FirstOrDefault(o => string.Equals(o.Code, currentLang, StringComparison.OrdinalIgnoreCase)) ?? _cmbLanguage.Properties.Items[0];

        _cmbTheme.Properties.Items.Clear();
        _cmbTheme.Properties.Items.Add(new ThemeOption(MicaThemeMode.System, loc.GetString("Settings.ThemeSystem")));
        _cmbTheme.Properties.Items.Add(new ThemeOption(MicaThemeMode.Dark, loc.GetString("Settings.ThemeDark")));
        _cmbTheme.Properties.Items.Add(new ThemeOption(MicaThemeMode.Light, loc.GetString("Settings.ThemeLight")));
        _cmbTheme.SelectedItem = _cmbTheme.Properties.Items.Cast<ThemeOption>()
            .FirstOrDefault(o => o.Mode == currentTheme) ?? _cmbTheme.Properties.Items[0];

        _cmbPermission.Properties.Items.Clear();
        _cmbPermission.Properties.Items.Add(new PermissionOption(
            WorkspacePermissionLevel.ReadOnly,
            tr ? "Salt Okunur (Sadece oku, özetle, analiz et — yazma kapalı)" : "Read-Only (Read, summarize & analyze only — no writes)"));
        _cmbPermission.Properties.Items.Add(new PermissionOption(
            WorkspacePermissionLevel.WorkspaceScoped,
            tr ? "Çalışma Alanı Onaylı (Önerilen — sadece Mica DB içinde onaylı yazma)" : "Workspace Scoped (Recommended — confirmed Mica DB writes only)"));
        _cmbPermission.Properties.Items.Add(new PermissionOption(
            WorkspacePermissionLevel.SandboxExport,
            tr ? "İzole Sandbox Dışa Aktarma (Mica DB + yalnızca Sandbox klasörü)" : "Isolated Sandbox Export (Mica DB + Sandbox folder only)"));
        _cmbPermission.SelectedItem = _cmbPermission.Properties.Items.Cast<PermissionOption>()
            .FirstOrDefault(o => o.Level == currentPerm) ?? _cmbPermission.Properties.Items[1];
    }

    private async Task UpdateKeyPromptAsync(AiProviderKind kind)
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        var saved = await _context.AiService.GetApiKeyAsync(kind);
        _txtApiKey.Properties.NullValuePrompt = string.IsNullOrWhiteSpace(saved)
            ? (tr ? "API anahtarını gir..." : "Enter API key...")
            : (tr ? "Kayıtlı (değiştirmek için yeni anahtar gir)" : "Saved (enter new key to replace)");
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            var lang = (_cmbLanguage.SelectedItem as LanguageOption)?.Code ?? "en";
            var themeMode = (_cmbTheme.SelectedItem as ThemeOption)?.Mode ?? MicaThemeMode.System;
            var provider = _cmbProvider.SelectedItem is AiProviderKind kind ? kind : AiProviderKind.Gemini;
            var permission = (_cmbPermission.SelectedItem as PermissionOption)?.Level ?? WorkspacePermissionLevel.WorkspaceScoped;

            _context.Preferences.Language = lang;
            _context.Preferences.ThemeMode = themeMode;
            _context.Preferences.AiProvider = provider;
            _context.Preferences.PermissionLevel = permission;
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
                _txtApiKey.Text = string.Empty;
            }

            _context.Theme.SetMode(themeMode);
            _context.Localization.SetLanguage(lang);
            await UpdateKeyPromptAsync(provider);
            ShowSavedHint(lang == "tr" ? "✓ Ayarlar kaydedildi." : "✓ Settings saved.");
            SettingsSaved?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, _lblSettingsTitle.Text, ex);
        }
    }

    private void ShowSavedHint(string text)
    {
        _lblSavedHint.Text = text;
        _lblSavedHint.Visible = true;
    }

    private static LabelControl CreateFieldLabel(int topPad)
    {
        var lbl = new LabelControl { Margin = new Padding(0, topPad, 0, 4) };
        lbl.Appearance.Font = new Font("Segoe UI Semibold", 8.75f);
        lbl.Appearance.Options.UseFont = true;
        return lbl;
    }

    private static ComboBoxEdit CreateCombo()
    {
        var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
        combo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        return combo;
    }
}
