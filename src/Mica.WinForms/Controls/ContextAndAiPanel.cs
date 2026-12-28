using System.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Controls;

/// <summary>
/// Dedicated right-hand BYOK AI Assistant panel (VS Code Copilot / Cursor layout).
/// </summary>
public sealed class ContextAndAiPanel : XtraUserControl
{
    private readonly WorkspaceShellContext _context;
    private readonly ToolTip _toolTip = new();

    private readonly Panel _headerBar;
    private readonly Panel _headerDivider;
    private readonly LabelControl _lblTitle;
    private readonly MicaIconButton _btnSummarize;
    private readonly MicaIconButton _btnSuggestTags;
    private readonly MicaIconButton _btnDevPlan;

    private readonly LabelControl _lblAiHint;
    private readonly TextEdit _txtAskPrompt;
    private readonly MicaRoundedBox _askPromptBox;
    private readonly MicaIconButton _btnAskWorkspace;
    private readonly RichTextBox _rtfAiOutput;
    private readonly MicaRoundedBox _aiOutputBox;

    private readonly MicaCardPanel _cardSuggestedTags;
    private readonly LabelControl _lblSuggestedTagsCap;
    private readonly CheckedListBoxControl _chkSuggestedTags;
    private readonly MicaButton _btnApplyTags;

    private WorkspaceItem? _selectedItem;
    private Guid? _activeSpaceId;
    private bool _aiHasOutput;

    public ContextAndAiPanel(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        // Clean AI Header with Icon-First Quick Actions
        _headerBar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(12, 5, 10, 5) };
        _headerDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        _lblTitle = new LabelControl { Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(0, 6, 0, 0) };
        _lblTitle.Appearance.Font = new Font("Segoe UI Semibold", 9.25f);

        var quickIcons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        _btnSummarize = CreateHeaderIcon(MicaGlyph.SparkleAi);
        _btnSuggestTags = CreateHeaderIcon(MicaGlyph.WikiLink);
        _btnDevPlan = CreateHeaderIcon(MicaGlyph.CodeRepo);
        _btnSummarize.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.Summarize);
        _btnSuggestTags.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.SuggestMetadata);
        _btnDevPlan.Click += async (_, _) => await RunDevPlanAiAsync();
        quickIcons.Controls.AddRange([_btnSummarize, _btnSuggestTags, _btnDevPlan]);

        _headerBar.Controls.Add(_lblTitle);
        _headerBar.Controls.Add(quickIcons);

        // Main AI Body
        var aiLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(12),
            ColumnCount = 1,
            RowCount = 4
        };
        aiLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 64f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));

        _lblAiHint = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
        _lblAiHint.Appearance.Font = new Font("Segoe UI", 8.25f);

        _txtAskPrompt = new TextEdit { Dock = DockStyle.Fill };
        _txtAskPrompt.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                await AskWorkspaceAsync();
            }
        };
        _askPromptBox = new MicaRoundedBox(_txtAskPrompt, 7, new Padding(9, 5, 6, 4)) { Dock = DockStyle.Fill, Height = 32, Margin = new Padding(0, 0, 6, 0) };
        _btnAskWorkspace = new MicaIconButton { Size = new Size(32, 32), Glyph = MicaGlyph.SparkleAi, IconSize = 16, IsActive = true, Margin = new Padding(0) };
        _btnAskWorkspace.Click += async (_, _) => await AskWorkspaceAsync();

        var askRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 10) };
        askRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        askRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        askRow.Controls.Add(_askPromptBox, 0, 0);
        askRow.Controls.Add(_btnAskWorkspace, 1, 0);

        _rtfAiOutput = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = System.Windows.Forms.BorderStyle.None,
            ReadOnly = true,
            WordWrap = true,
            DetectUrls = false,
            Font = new Font("Segoe UI", 9.25f),
            ScrollBars = RichTextBoxScrollBars.Vertical
        };
        _aiOutputBox = new MicaRoundedBox(_rtfAiOutput, 8, new Padding(10, 8, 6, 8)) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };

        _lblSuggestedTagsCap = new LabelControl { Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 6) };
        _lblSuggestedTagsCap.Appearance.Font = new Font("Segoe UI Semibold", 7.75f);
        _chkSuggestedTags = new CheckedListBoxControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
        _btnApplyTags = new MicaButton
        {
            Dock = DockStyle.Right,
            Size = new Size(164, 28),
            Kind = MicaButtonKind.Primary,
            CornerRadius = 6,
            Font = new Font("Segoe UI Semibold", 8.25f),
            Enabled = false
        };
        _btnApplyTags.Click += async (_, _) => await ApplySelectedTagsAsync();
        var tagsFooter = new Panel { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(0, 6, 0, 0) };
        tagsFooter.Controls.Add(_btnApplyTags);

        _cardSuggestedTags = new MicaCardPanel { Dock = DockStyle.Fill, CornerRadius = 8, Padding = new Padding(10), Margin = new Padding(0) };
        _cardSuggestedTags.Controls.Add(_chkSuggestedTags);
        _cardSuggestedTags.Controls.Add(tagsFooter);
        _cardSuggestedTags.Controls.Add(_lblSuggestedTagsCap);

        aiLayout.Controls.Add(_lblAiHint, 0, 0);
        aiLayout.Controls.Add(askRow, 0, 1);
        aiLayout.Controls.Add(_aiOutputBox, 0, 2);
        aiLayout.Controls.Add(_cardSuggestedTags, 0, 3);

        Controls.Add(aiLayout);
        Controls.Add(_headerDivider);
        Controls.Add(_headerBar);
    }

    public event EventHandler? WorkspaceMutated;

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Sidebar;
        _headerBar.BackColor = p.Sidebar;
        _headerDivider.BackColor = p.Border;

        _lblTitle.Appearance.ForeColor = p.Text;
        _lblTitle.Appearance.Options.UseForeColor = true;
        _lblAiHint.Appearance.ForeColor = p.Muted;
        _lblAiHint.Appearance.Options.UseForeColor = true;
        _lblSuggestedTagsCap.Appearance.ForeColor = p.Muted;
        _lblSuggestedTagsCap.Appearance.Options.UseForeColor = true;

        _btnSummarize.ApplyTheme(p);
        _btnSuggestTags.ApplyTheme(p);
        _btnDevPlan.ApplyTheme(p);
        _btnAskWorkspace.ApplyTheme(p);
        _btnApplyTags.ApplyTheme(p);

        theme.StyleTextEdit(_txtAskPrompt, p.Card);
        _aiOutputBox.FillOverride = p.Canvas;
        _aiOutputBox.ApplyTheme(p);
        theme.StyleRichTextBox(_rtfAiOutput, p.Canvas);
        if (!_aiHasOutput)
        {
            _rtfAiOutput.ForeColor = p.Muted;
        }

        _cardSuggestedTags.FillOverride = p.Canvas;
        _cardSuggestedTags.BorderOverride = p.Border;
        _cardSuggestedTags.ApplyTheme(p);
        theme.StyleListBox(_chkSuggestedTags, p.Canvas);
    }

    public Task RefreshAsync(WorkspaceItem? selectedItem, Guid? activeSpaceId)
    {
        _selectedItem = selectedItem;
        _activeSpaceId = activeSpaceId;
        var hasItem = selectedItem is not null && !selectedItem.IsDeleted;
        _btnSummarize.Enabled = hasItem;
        _btnSuggestTags.Enabled = hasItem;
        return Task.CompletedTask;
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        var tr = loc.CurrentLanguage == "tr";
        _lblTitle.Text = loc.GetString("Ai.PanelTitle");
        _lblAiHint.Text = loc.GetString("Ai.NoKeyHint");
        _txtAskPrompt.Properties.NullValuePrompt = loc.GetString("Ai.PromptPlaceholder");
        _lblSuggestedTagsCap.Text = tr ? "ÖNERİLEN ETİKETLER" : "SUGGESTED TAGS";
        _btnApplyTags.Text = loc.GetString("Ai.ApplySelected");

        _toolTip.SetToolTip(_btnSummarize, tr ? "Aktif Notu Özetle" : "Summarize Current Note");
        _toolTip.SetToolTip(_btnSuggestTags, tr ? "Etiket ve Bağlantı Öner" : "Suggest Tags & Links");
        _toolTip.SetToolTip(_btnDevPlan, tr ? "Geliştirme Planı Oluştur" : "Generate Developer Plan");
        _toolTip.SetToolTip(_btnAskWorkspace, tr ? "Çalışma Alanına Sor (Enter)" : "Ask Workspace (Enter)");

        if (!_aiHasOutput)
        {
            _rtfAiOutput.Text = tr
                ? "Üstteki ikonlarla aktif notu özetleyebilir, etiket önerisi alabilir veya geliştirme planı üretebilirsin. Aşağıya doğrudan kendi sorunu yazıp Enter'a basabilirsin."
                : "Use the toolbar icons above to summarize the active note, suggest tags, or generate a dev plan — or type a question above and press Enter.";
            _rtfAiOutput.ForeColor = _context.Theme.Current.Muted;
        }
    }

    private async Task RunDevPlanAiAsync()
    {
        var prompt =
            "Analyze the current workspace items, relations, and linked codebase. " +
            "Propose a structured developer action plan with concrete next tasks and suggest tags or architectural links.";

        await ExecuteAiBusyAsync(async () =>
        {
            var response = await _context.AiService.AskWorkspaceAsync(
                _context.Preferences.AiProvider,
                prompt,
                _activeSpaceId,
                _context.Preferences.AiModel,
                _context.Preferences.AiCustomEndpoint);

            SetAiOutputText(response.Content);
            PopulateSuggestedTags(response);
        });
    }

    private async Task RunAiTaskAsync(AiTaskKind taskKind)
    {
        if (_selectedItem is null)
        {
            return;
        }

        await ExecuteAiBusyAsync(async () =>
        {
            var prompt = taskKind == AiTaskKind.Summarize
                ? "Summarize this workspace item clearly."
                : "Suggest concise tags and related concepts for this item.";

            var response = await _context.AiService.RunOnItemAsync(
                _context.Preferences.AiProvider,
                taskKind,
                _selectedItem.Id,
                prompt,
                _context.Preferences.AiModel,
                _context.Preferences.AiCustomEndpoint);

            SetAiOutputText(response.Content);
            PopulateSuggestedTags(response);
        });
    }

    private async Task AskWorkspaceAsync()
    {
        if (string.IsNullOrWhiteSpace(_txtAskPrompt.Text))
        {
            return;
        }

        await ExecuteAiBusyAsync(async () =>
        {
            var response = await _context.AiService.AskWorkspaceAsync(
                _context.Preferences.AiProvider,
                _txtAskPrompt.Text.Trim(),
                _activeSpaceId,
                _context.Preferences.AiModel,
                _context.Preferences.AiCustomEndpoint);

            SetAiOutputText(response.Content);
            PopulateSuggestedTags(response);
        });
    }

    private void SetAiOutputText(string content)
    {
        _aiHasOutput = true;
        _rtfAiOutput.ForeColor = _context.Theme.Current.Text;
        _rtfAiOutput.Text = content;
    }

    private async Task ExecuteAiBusyAsync(Func<Task> action)
    {
        UseWaitCursor = true;
        _btnSummarize.Enabled = false;
        _btnSuggestTags.Enabled = false;
        _btnDevPlan.Enabled = false;
        _btnAskWorkspace.Enabled = false;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, _context.Localization.GetString("Ai.PanelTitle"), ex.Message);
        }
        finally
        {
            UseWaitCursor = false;
            var hasItem = _selectedItem is not null && !_selectedItem.IsDeleted;
            _btnSummarize.Enabled = hasItem;
            _btnSuggestTags.Enabled = hasItem;
            _btnDevPlan.Enabled = true;
            _btnAskWorkspace.Enabled = true;
        }
    }

    private void PopulateSuggestedTags(AiResponse response)
    {
        _chkSuggestedTags.Items.Clear();
        foreach (var tag in response.SuggestedTags)
        {
            _chkSuggestedTags.Items.Add(tag, true);
        }

        if (response.SuggestedRelations.Count > 0)
        {
            _rtfAiOutput.Text += $"{Environment.NewLine}{Environment.NewLine}Suggested relations: {string.Join(", ", response.SuggestedRelations)}";
        }

        _btnApplyTags.Enabled = _chkSuggestedTags.Items.Count > 0 && _selectedItem is not null;
    }

    private async Task ApplySelectedTagsAsync()
    {
        if (_selectedItem is null)
        {
            return;
        }

        var approved = _chkSuggestedTags.CheckedItems.Cast<object>()
            .Select(x => x.ToString() ?? string.Empty)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        if (approved.Count == 0)
        {
            return;
        }

        try
        {
            await _context.AiService.ApplyApprovedTagsAsync(_selectedItem.Id, approved);
            _chkSuggestedTags.Items.Clear();
            _btnApplyTags.Enabled = false;
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, _context.Localization.GetString("Ai.PanelTitle"), ex);
        }
    }

    private static MicaIconButton CreateHeaderIcon(MicaGlyph glyph) => new()
    {
        Size = new Size(28, 28),
        Glyph = glyph,
        IconSize = 15,
        ShowFrame = false,
        Margin = new Padding(2, 0, 2, 0)
    };
}
