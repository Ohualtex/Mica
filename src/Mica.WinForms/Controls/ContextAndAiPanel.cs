using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Services.Security;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Controls;

/// <summary>
/// Dedicated right-hand BYOK AI Assistant panel with a modern VS Code Copilot / Cursor-style chat feed,
/// multi-line composer, copy/insert-into-note actions, and an auto-collapsing suggested-tags drawer.
/// </summary>
public sealed class ContextAndAiPanel : XtraUserControl
{
    private enum ChatRole
    {
        User,
        Assistant,
        Error
    }

    private sealed class ChatMessage
    {
        public ChatMessage(ChatRole role, string text, DateTime timestampLocal, IReadOnlyList<AiProposedAction>? proposedActions = null)
        {
            Role = role;
            Text = text;
            TimestampLocal = timestampLocal;
            ProposedActions = proposedActions;
        }

        public ChatRole Role { get; }
        public string Text { get; }
        public DateTime TimestampLocal { get; }
        public IReadOnlyList<AiProposedAction>? ProposedActions { get; }
        public bool ActionsApplied { get; set; }
    }

    private readonly WorkspaceShellContext _context;
    private readonly ToolTip _toolTip = new();

    private readonly Panel _leftBorder;
    private readonly Panel _headerBar;
    private readonly Panel _headerDivider;
    private readonly LabelControl _lblTitle;
    private readonly MicaIconButton _btnSummarize;
    private readonly MicaIconButton _btnRewrite;
    private readonly MicaIconButton _btnExtractTasks;
    private readonly MicaIconButton _btnSuggestTags;
    private readonly MicaIconButton _btnAnalyzeCode;
    private readonly MicaIconButton _btnClearChat;

    // Scrollable conversation stream (DevExpress XtraScrollableControl for thin Fluent scrollbars)
    private readonly XtraScrollableControl _chatScroll;
    private readonly FlowLayoutPanel _chatStack;
    private readonly List<ChatMessage> _messages = [];
    private bool _isThinking;

    // Auto-collapsing suggested tags & Kanban tasks drawer (only visible when AI returns suggestions)
    private readonly Panel _tagsDrawerHost;
    private readonly MicaCardPanel _cardSuggestedTags;
    private readonly LabelControl _lblSuggestedTagsCap;
    private readonly CheckedListBoxControl _chkSuggestedTags;
    private readonly MicaButton _btnApplyTags;
    private readonly MicaButton _btnDismissTags;
    private List<AiSuggestedTask> _pendingTasks = [];
    private bool _drawerShowsTasks;

    // Bottom multi-line chat composer
    private readonly Panel _composerDivider;
    private readonly Panel _composerHost;
    private readonly LabelControl _lblContextBadge;
    private readonly MemoEdit _txtPrompt;
    private readonly MicaRoundedBox _promptBox;
    private readonly MicaIconButton _btnSend;

    private WorkspaceItem? _selectedItem;
    private Guid? _activeSpaceId;
    private string? _activeFilePath;

    public ContextAndAiPanel(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        // Crisp 1px left edge border visually separating AI panel from center workspace
        _leftBorder = new Panel { Dock = DockStyle.Left, Width = 1 };

        // --- Header Bar ---
        _headerBar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(12, 5, 8, 5) };
        _headerDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        _lblTitle = new LabelControl { Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(0, 6, 0, 0) };
        _lblTitle.Appearance.Font = new Font("Segoe UI Semibold", 9.25f);

        var quickIcons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        _btnSummarize = CreateHeaderIcon(MicaGlyph.SparkleAi);
        _btnRewrite = CreateHeaderIcon(MicaGlyph.NewNote);
        _btnExtractTasks = CreateHeaderIcon(MicaGlyph.ViewBoard);
        _btnSuggestTags = CreateHeaderIcon(MicaGlyph.WikiLink);
        _btnAnalyzeCode = CreateHeaderIcon(MicaGlyph.CodeRepo);
        _btnClearChat = CreateHeaderIcon(MicaGlyph.Trash);

        _btnSummarize.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.Summarize);
        _btnRewrite.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.Rewrite);
        _btnExtractTasks.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.ExtractTasks);
        _btnSuggestTags.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.SuggestMetadata);
        _btnAnalyzeCode.Click += async (_, _) => await RunCodeOrPlanAiAsync();
        _btnClearChat.Click += (_, _) => ClearConversation();
        quickIcons.Controls.AddRange([_btnSummarize, _btnRewrite, _btnExtractTasks, _btnSuggestTags, _btnAnalyzeCode, _btnClearChat]);

        _headerBar.Controls.Add(_lblTitle);
        _headerBar.Controls.Add(quickIcons);

        // --- Scrollable Chat Stream (thin DevExpress Fluent scrollbar) ---
        _chatScroll = new XtraScrollableControl
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            Padding = new Padding(10, 10, 10, 10)
        };
        _chatScroll.VerticalScroll.SmallChange = 18;
        _chatStack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Location = new Point(10, 10),
            Margin = new Padding(0),
            Padding = new Padding(0, 0, 0, 8)
        };
        _chatScroll.Controls.Add(_chatStack);
        _chatScroll.SizeChanged += (_, _) => ResizeChatCards();

        // --- Auto-Collapsing Suggested Tags Drawer ---
        _tagsDrawerHost = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 142,
            Padding = new Padding(10, 4, 10, 6),
            Visible = false
        };
        _lblSuggestedTagsCap = new LabelControl { Dock = DockStyle.Top, Margin = new Padding(0, 0, 0, 4) };
        _lblSuggestedTagsCap.Appearance.Font = new Font("Segoe UI Semibold", 7.75f);
        _chkSuggestedTags = new CheckedListBoxControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };

        _btnApplyTags = new MicaButton
        {
            Dock = DockStyle.Right,
            Size = new Size(138, 26),
            Kind = MicaButtonKind.Primary,
            CornerRadius = 6,
            Font = new Font("Segoe UI Semibold", 8f),
            Enabled = false
        };
        _btnApplyTags.Click += async (_, _) => await ApplyDrawerSelectionsAsync();

        _btnDismissTags = new MicaButton
        {
            Dock = DockStyle.Left,
            Size = new Size(72, 26),
            Kind = MicaButtonKind.Ghost,
            CornerRadius = 6,
            Font = new Font("Segoe UI", 8f)
        };
        _btnDismissTags.Click += (_, _) =>
        {
            _chkSuggestedTags.Items.Clear();
            _tagsDrawerHost.Visible = false;
        };

        var tagsFooter = new Panel { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(0, 4, 0, 0) };
        tagsFooter.Controls.Add(_btnDismissTags);
        tagsFooter.Controls.Add(_btnApplyTags);

        _cardSuggestedTags = new MicaCardPanel { Dock = DockStyle.Fill, CornerRadius = 8, Padding = new Padding(9) };
        _cardSuggestedTags.Controls.Add(_chkSuggestedTags);
        _cardSuggestedTags.Controls.Add(tagsFooter);
        _cardSuggestedTags.Controls.Add(_lblSuggestedTagsCap);
        _tagsDrawerHost.Controls.Add(_cardSuggestedTags);

        // --- Bottom Modern Chat Composer (auto-grows upward to max height, then scrolls) ---
        _composerDivider = new Panel { Dock = DockStyle.Bottom, Height = 1 };
        _composerHost = new Panel { Dock = DockStyle.Bottom, Height = 76, Padding = new Padding(10, 7, 10, 10) };

        _lblContextBadge = new LabelControl
        {
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 18
        };
        _lblContextBadge.Appearance.Font = new Font("Segoe UI", 7.75f);
        _lblContextBadge.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
        _lblContextBadge.Appearance.Options.UseFont = true;
        _lblContextBadge.Appearance.Options.UseTextOptions = true;

        _txtPrompt = new MemoEdit { Dock = DockStyle.Fill };
        _txtPrompt.Properties.ScrollBars = ScrollBars.None;
        _txtPrompt.Properties.WordWrap = true;
        _txtPrompt.Properties.AcceptsReturn = true;
        _txtPrompt.TextChanged += (_, _) => AdjustPromptHeight();
        _txtPrompt.SizeChanged += (_, _) => AdjustPromptHeight();
        _txtPrompt.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                await AskWorkspaceAsync();
            }
        };
        _promptBox = new MicaRoundedBox(_txtPrompt, 8, new Padding(10, 8, 6, 6)) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };

        _btnSend = new MicaIconButton
        {
            Size = new Size(36, 36),
            Glyph = MicaGlyph.SendPlane,
            IconSize = 16,
            IsActive = true,
            Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
            Margin = new Padding(0)
        };
        _btnSend.Click += async (_, _) => await AskWorkspaceAsync();

        var inputRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0, 5, 0, 0)
        };
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36f));
        inputRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        inputRow.Controls.Add(_promptBox, 0, 0);
        inputRow.Controls.Add(_btnSend, 1, 0);

        _composerHost.Controls.Add(inputRow);
        _composerHost.Controls.Add(_lblContextBadge);

        // Dock assembly inside inner content container so _leftBorder spans full height
        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(_chatScroll);
        body.Controls.Add(_tagsDrawerHost);
        body.Controls.Add(_composerDivider);
        body.Controls.Add(_composerHost);
        body.Controls.Add(_headerDivider);
        body.Controls.Add(_headerBar);

        Controls.Add(body);
        Controls.Add(_leftBorder);
    }

    public event EventHandler? WorkspaceMutated;

    public void SetActiveFilePath(string? filePath)
    {
        _activeFilePath = filePath;
        UpdateContextBadge();
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Sidebar;
        _leftBorder.BackColor = p.Border;
        _headerBar.BackColor = p.Sidebar;
        _headerDivider.BackColor = p.Border;
        _chatScroll.BackColor = p.Sidebar;
        _chatStack.BackColor = p.Sidebar;
        _tagsDrawerHost.BackColor = p.Sidebar;
        _composerDivider.BackColor = p.Border;
        _composerHost.BackColor = p.Sidebar;

        _lblTitle.Appearance.ForeColor = p.Text;
        _lblTitle.Appearance.Options.UseForeColor = true;
        _lblContextBadge.Appearance.ForeColor = p.Muted;
        _lblContextBadge.Appearance.Options.UseForeColor = true;
        _lblSuggestedTagsCap.Appearance.ForeColor = p.Muted;
        _lblSuggestedTagsCap.Appearance.Options.UseForeColor = true;

        _btnSummarize.ApplyTheme(p);
        _btnRewrite.ApplyTheme(p);
        _btnExtractTasks.ApplyTheme(p);
        _btnSuggestTags.ApplyTheme(p);
        _btnAnalyzeCode.ApplyTheme(p);
        _btnClearChat.ApplyTheme(p);
        _btnSend.ApplyTheme(p);
        _btnApplyTags.ApplyTheme(p);
        _btnDismissTags.ApplyTheme(p);

        _promptBox.FillOverride = p.Canvas;
        _promptBox.ApplyTheme(p);
        theme.StyleMemoEdit(_txtPrompt, p.Canvas);

        _cardSuggestedTags.FillOverride = p.Canvas;
        _cardSuggestedTags.BorderOverride = p.Border;
        _cardSuggestedTags.ApplyTheme(p);
        theme.StyleListBox(_chkSuggestedTags, p.Canvas);

        RebuildChatVisuals();
    }

    public Task RefreshAsync(WorkspaceItem? selectedItem, Guid? activeSpaceId)
    {
        _selectedItem = selectedItem;
        _activeSpaceId = activeSpaceId;
        var hasItem = selectedItem is not null && !selectedItem.IsDeleted;
        _btnSummarize.Enabled = hasItem && !_isThinking;
        _btnRewrite.Enabled = hasItem && !_isThinking;
        _btnExtractTasks.Enabled = hasItem && !_isThinking;
        _btnSuggestTags.Enabled = hasItem && !_isThinking;
        UpdateContextBadge();
        return Task.CompletedTask;
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        var tr = loc.CurrentLanguage == "tr";
        _lblTitle.Text = tr ? "AI Asistanı" : "AI Assistant";
        _txtPrompt.Properties.NullValuePrompt = tr
            ? "Bir şey sor..."
            : "Ask anything...";
        _lblSuggestedTagsCap.Text = tr ? "ÖNERİLEN ETİKETLER" : "SUGGESTED TAGS";
        _btnApplyTags.Text = tr ? "Seçilenleri Uygula" : "Apply Selected";
        _btnDismissTags.Text = tr ? "Kapat" : "Dismiss";

        _toolTip.SetToolTip(_btnSummarize, tr ? "Aktif Notu Özetle" : "Summarize Current Note");
        _toolTip.SetToolTip(_btnRewrite, tr ? "Aktif Notu İyileştir / Yeniden Yaz" : "Rewrite & Polish Active Note");
        _toolTip.SetToolTip(_btnExtractTasks, tr ? "Notlardan Kanban Görevi Çıkar" : "Extract Kanban Tasks from Note");
        _toolTip.SetToolTip(_btnSuggestTags, tr ? "Etiket ve Bağlantı Öner" : "Suggest Tags & Links");
        _toolTip.SetToolTip(_btnAnalyzeCode, tr ? "Açık Kodu Analiz Et / Geliştirme Planı" : "Analyze Open Code / Dev Plan");
        _toolTip.SetToolTip(_btnClearChat, tr ? "Sohbeti Temizle" : "Clear Chat");
        _toolTip.SetToolTip(_btnSend, tr ? "Gönder (Enter)" : "Send (Enter)");

        UpdateContextBadge();
        RebuildChatVisuals();
    }

    private void UpdateContextBadge()
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        var permText = _context.Preferences.PermissionLevel switch
        {
            WorkspacePermissionLevel.ReadOnly => tr ? "Salt Okunur" : "Read-Only",
            WorkspacePermissionLevel.SandboxExport => tr ? "Sandbox" : "Sandbox",
            _ => tr ? "Onaylı DB" : "Scoped DB"
        };
        var itemLabel = !string.IsNullOrWhiteSpace(_activeFilePath) && File.Exists(_activeFilePath)
            ? Path.GetFileName(_activeFilePath)
            : (_selectedItem is not null && !_selectedItem.IsDeleted
                ? _selectedItem.Title
                : (tr ? "Tüm Çalışma Alanı" : "All Workspace"));
        _lblContextBadge.Text = $"{itemLabel}  ·  {permText}";
    }

    private string BuildConversationHistorySnippet()
    {
        if (_messages.Count == 0)
        {
            return string.Empty;
        }

        var recent = _messages.Where(m => m.Role != ChatRole.Error).TakeLast(8);
        return string.Join(Environment.NewLine, recent.Select(m =>
            $"{(m.Role == ChatRole.User ? "User" : "Assistant")}: {(m.Text.Length > 600 ? m.Text[..600] + "..." : m.Text)}"));
    }

    private async Task RunCodeOrPlanAiAsync()
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        if (!string.IsNullOrWhiteSpace(_activeFilePath) && File.Exists(_activeFilePath))
        {
            var fileName = Path.GetFileName(_activeFilePath);
            var displayPrompt = tr ? $"\"{fileName}\" kod dosyasını OOP, hata ve iyileştirme açısından analiz et." : $"Analyze \"{fileName}\" for OOP design, bugs, and improvements.";
            AppendMessage(ChatRole.User, displayPrompt);
            await ExecuteAiBusyAsync(async () =>
            {
                var response = await _context.AiService.AnalyzeCodeFileAsync(
                    _context.Preferences.AiProvider,
                    _activeFilePath,
                    displayPrompt,
                    _context.Preferences.AiModel,
                    _context.Preferences.AiCustomEndpoint);

                AppendAssistantResponse(response);
            });
            return;
        }

        var planDisplay = tr ? "Çalışma alanı ve kod tabanı için geliştirme planı oluştur." : "Generate a developer action plan for the current workspace.";
        var planPrompt = tr
            ? "Mevcut çalışma alanı notlarını, görevlerini, ilişkilerini ve bağlı kod tabanını analiz et. Somut sonraki adımlar içeren Türkçe bir geliştirme planı oluştur."
            : "Analyze the current workspace items, relations, and linked codebase. Propose a structured developer action plan with concrete next tasks.";

        AppendMessage(ChatRole.User, planDisplay);
        await ExecuteAiBusyAsync(async () =>
        {
            var response = await _context.AiService.AskWorkspaceAsync(
                _context.Preferences.AiProvider,
                planPrompt,
                _activeSpaceId,
                _context.Preferences.AiModel,
                _context.Preferences.AiCustomEndpoint,
                activeItemId: _selectedItem?.Id,
                activeCodeFilePath: _activeFilePath,
                conversationHistory: BuildConversationHistorySnippet());

            AppendAssistantResponse(response);
        });
    }

    private async Task RunAiTaskAsync(AiTaskKind taskKind)
    {
        if (_selectedItem is null)
        {
            return;
        }

        var tr = _context.Localization.CurrentLanguage == "tr";
        var (displayPrompt, prompt) = taskKind switch
        {
            AiTaskKind.Summarize => (
                tr ? $"\"{_selectedItem.Title}\" notunu özetle." : $"Summarize \"{_selectedItem.Title}\".",
                tr ? "Bu çalışma alanı notunu açık, özlü ve Türkçe olarak özetle." : "Summarize this workspace item clearly and concisely."),
            AiTaskKind.Rewrite => (
                tr ? $"\"{_selectedItem.Title}\" notunu iyileştir ve yeniden düzenle." : $"Rewrite and polish \"{_selectedItem.Title}\".",
                tr ? "Bu notun dilini, başlık yapısını ve Markdown düzenini profesyonel hale getir; tüm teknik bilgileri ve [[Wiki-Link]] bağlantılarını koru." : "Improve the clarity, structure, and Markdown formatting of this note while keeping all facts and [[Wiki-Link]] references."),
            AiTaskKind.ExtractTasks => (
                tr ? $"\"{_selectedItem.Title}\" notundan Kanban görevleri çıkar." : $"Extract Kanban tasks from \"{_selectedItem.Title}\".",
                tr ? "Bu nottan uygulanabilir, somut Kanban görevleri çıkar (başlık, öncelik, açıklama)." : "Extract actionable Kanban tasks with title, priority, and description from this note."),
            _ => (
                tr ? $"\"{_selectedItem.Title}\" için etiket ve bağlantı öner." : $"Suggest tags and links for \"{_selectedItem.Title}\".",
                tr ? "Bu not için kısa, alakalı Türkçe etiketler ve ilişkili kavramlar öner." : "Suggest concise tags and related concepts for this item.")
        };

        AppendMessage(ChatRole.User, displayPrompt);
        await ExecuteAiBusyAsync(async () =>
        {
            var response = await _context.AiService.RunOnItemAsync(
                _context.Preferences.AiProvider,
                taskKind,
                _selectedItem.Id,
                prompt,
                _context.Preferences.AiModel,
                _context.Preferences.AiCustomEndpoint);

            AppendAssistantResponse(response);
        });
    }

    private async Task AskWorkspaceAsync(string? presetPrompt = null)
    {
        var userText = (presetPrompt ?? _txtPrompt.Text)?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(userText))
        {
            return;
        }

        if (presetPrompt is null)
        {
            _txtPrompt.Text = string.Empty;
        }

        var history = BuildConversationHistorySnippet();
        AppendMessage(ChatRole.User, userText);
        await ExecuteAiBusyAsync(async () =>
        {
            var response = await _context.AiService.AskWorkspaceAsync(
                _context.Preferences.AiProvider,
                userText,
                _activeSpaceId,
                _context.Preferences.AiModel,
                _context.Preferences.AiCustomEndpoint,
                activeItemId: _selectedItem?.Id,
                activeCodeFilePath: _activeFilePath,
                conversationHistory: history);

            AppendAssistantResponse(response);
        });
    }

    private void AppendMessage(ChatRole role, string text, IReadOnlyList<AiProposedAction>? proposedActions = null)
    {
        _messages.Add(new ChatMessage(role, text.Trim(), DateTime.Now, proposedActions));
        RebuildChatVisuals();
        ScrollToBottom();
    }

    private void AppendAssistantResponse(AiResponse response)
    {
        var body = response.Content.Trim();
        if (response.SuggestedRelations.Count > 0)
        {
            var tr = _context.Localization.CurrentLanguage == "tr";
            var relLabel = tr ? "Önerilen bağlantılar" : "Suggested relations";
            body += $"{Environment.NewLine}{Environment.NewLine}{relLabel}: {string.Join(", ", response.SuggestedRelations)}";
        }

        AppendMessage(ChatRole.Assistant, body, response.ProposedActions);
        PopulateSuggestedTags(response);
    }

    private async Task ExecuteAiBusyAsync(Func<Task> action)
    {
        _isThinking = true;
        UseWaitCursor = true;
        _btnSummarize.Enabled = false;
        _btnRewrite.Enabled = false;
        _btnExtractTasks.Enabled = false;
        _btnSuggestTags.Enabled = false;
        _btnAnalyzeCode.Enabled = false;
        _btnSend.Enabled = false;
        _txtPrompt.Enabled = false;
        RebuildChatVisuals();
        ScrollToBottom();

        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppendMessage(ChatRole.Error, ex.Message);
        }
        finally
        {
            _isThinking = false;
            UseWaitCursor = false;
            var hasItem = _selectedItem is not null && !_selectedItem.IsDeleted;
            _btnSummarize.Enabled = hasItem;
            _btnRewrite.Enabled = hasItem;
            _btnExtractTasks.Enabled = hasItem;
            _btnSuggestTags.Enabled = hasItem;
            _btnAnalyzeCode.Enabled = true;
            _btnSend.Enabled = true;
            _txtPrompt.Enabled = true;
            RebuildChatVisuals();
            ScrollToBottom();
        }
    }

    private void ClearConversation()
    {
        _messages.Clear();
        _chkSuggestedTags.Items.Clear();
        _pendingTasks.Clear();
        _tagsDrawerHost.Visible = false;
        RebuildChatVisuals();
    }

    private void PopulateSuggestedTags(AiResponse response)
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        var canWrite = WorkspaceSandboxGuard.CanWriteWorkspace(_context.Preferences.PermissionLevel);

        _chkSuggestedTags.Items.Clear();
        _pendingTasks = response.SuggestedTasks?.ToList() ?? [];

        if (_pendingTasks.Count > 0)
        {
            _drawerShowsTasks = true;
            _lblSuggestedTagsCap.Text = tr ? "ÖNERİLEN KANBAN GÖREVLERİ" : "SUGGESTED KANBAN TASKS";
            _btnApplyTags.Text = tr ? "Kanban'a Ekle" : "Add to Kanban";
            foreach (var task in _pendingTasks)
            {
                _chkSuggestedTags.Items.Add($"[{task.Priority}] {task.Title}", true);
            }

            _btnApplyTags.Enabled = canWrite;
            _tagsDrawerHost.Visible = true;
            return;
        }

        _drawerShowsTasks = false;
        _lblSuggestedTagsCap.Text = tr ? "ÖNERİLEN ETİKETLER" : "SUGGESTED TAGS";
        _btnApplyTags.Text = tr ? "Seçilenleri Uygula" : "Apply Selected";
        foreach (var tag in response.SuggestedTags)
        {
            _chkSuggestedTags.Items.Add(tag, true);
        }

        var hasTags = _chkSuggestedTags.Items.Count > 0 && _selectedItem is not null;
        _btnApplyTags.Enabled = hasTags && canWrite;
        _tagsDrawerHost.Visible = hasTags;
    }

    private async Task ApplyDrawerSelectionsAsync()
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        if (!WorkspaceSandboxGuard.CanWriteWorkspace(_context.Preferences.PermissionLevel))
        {
            MicaDialogs.ShowWarning(this, _context.Localization.GetString("Ai.PanelTitle"),
                tr ? "Salt Okunur güvenlik modu aktif. Yazma izni için Ayarlar → Yapay Zeka yetki düzeyini değiştir." : "Read-Only security mode is active. Change Permission Level in Settings to allow writes.");
            return;
        }

        try
        {
            if (_drawerShowsTasks)
            {
                var selectedTasks = new List<AiSuggestedTask>();
                for (var i = 0; i < _chkSuggestedTags.ItemCount && i < _pendingTasks.Count; i++)
                {
                    if (_chkSuggestedTags.GetItemChecked(i))
                    {
                        selectedTasks.Add(_pendingTasks[i]);
                    }
                }

                if (selectedTasks.Count == 0)
                {
                    return;
                }

                await _context.AiService.ApplyApprovedTasksAsync(selectedTasks, _activeSpaceId, _context.Preferences.PermissionLevel);
                _pendingTasks.Clear();
                _chkSuggestedTags.Items.Clear();
                _tagsDrawerHost.Visible = false;
                WorkspaceMutated?.Invoke(this, EventArgs.Empty);
                return;
            }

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

            await _context.AiService.ApplyApprovedTagsAsync(_selectedItem.Id, approved);
            _chkSuggestedTags.Items.Clear();
            _btnApplyTags.Enabled = false;
            _tagsDrawerHost.Visible = false;
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, _context.Localization.GetString("Ai.PanelTitle"), ex);
        }
    }

    private int _lastCardWidth;

    private int GetCardWidth() => Math.Max(220, _chatScroll.ClientSize.Width - 26);

    private void ResizeChatCards()
    {
        var cardW = GetCardWidth();
        if (Math.Abs(cardW - _lastCardWidth) < 4)
        {
            return;
        }

        _lastCardWidth = cardW;
        RebuildChatVisuals();
    }

    private void RebuildChatVisuals()
    {
        var p = _context.Theme.Current;
        var tr = _context.Localization.CurrentLanguage == "tr";
        var cardW = GetCardWidth();

        _chatStack.SuspendLayout();
        try
        {
            foreach (Control old in _chatStack.Controls)
            {
                old.Dispose();
            }

            _chatStack.Controls.Clear();

            if (_messages.Count == 0 && !_isThinking)
            {
                _chatStack.Controls.Add(BuildWelcomeCard(p, tr, cardW));
                return;
            }

            foreach (var msg in _messages)
            {
                _chatStack.Controls.Add(BuildMessageCard(msg, p, tr, cardW));
            }

            if (_isThinking)
            {
                _chatStack.Controls.Add(BuildThinkingCard(p, tr, cardW));
            }
        }
        finally
        {
            _chatStack.ResumeLayout(true);
        }
    }

    private Control BuildWelcomeCard(MicaPalette p, bool tr, int cardW)
    {
        var card = new MicaCardPanel
        {
            Width = cardW,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = 9,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 0, 10),
            FillOverride = p.Canvas,
            BorderOverride = p.Border
        };
        card.ApplyTheme(p);

        var stack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        var title = new LabelControl
        {
            Text = tr ? "Mica Yapay Zeka Asistanı" : "Mica AI Assistant",
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Width = cardW - 26,
            Margin = new Padding(0, 0, 0, 6)
        };
        title.Appearance.Font = new Font("Segoe UI Semibold", 9.5f);
        title.Appearance.ForeColor = p.Text;
        title.Appearance.Options.UseFont = true;
        title.Appearance.Options.UseForeColor = true;

        var subtitle = new LabelControl
        {
            Text = tr
                ? "Aktif notlarını özetleyebilir, etiket önerebilir veya tüm çalışma alanın hakkında sorularını yanıtlayabilirim."
                : "I can summarize your active notes, suggest tags, or answer questions across your entire workspace.",
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Width = cardW - 26,
            Margin = new Padding(0, 0, 0, 10)
        };
        subtitle.Appearance.Font = new Font("Segoe UI", 8.5f);
        subtitle.Appearance.ForeColor = p.Muted;
        subtitle.Appearance.Options.UseFont = true;
        subtitle.Appearance.Options.UseForeColor = true;

        stack.Controls.Add(title);
        stack.Controls.Add(subtitle);

        card.Controls.Add(stack);
        return card;
    }

    private void AdjustPromptHeight()
    {
        const int minBoxHeight = 36;
        const int maxBoxHeight = 116;
        const int chromePadding = 40; // top/bottom padding + context badge + spacing

        var text = _txtPrompt.Text ?? string.Empty;
        var availWidth = Math.Max(140, _txtPrompt.ClientSize.Width - 8);
        var measured = string.IsNullOrEmpty(text)
            ? new Size(availWidth, 18)
            : TextRenderer.MeasureText(
                text + " ",
                _txtPrompt.Font,
                new Size(availWidth, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);

        var desiredBox = Math.Clamp(measured.Height + 16, minBoxHeight, maxBoxHeight);
        var needsScroll = (measured.Height + 16) > maxBoxHeight;
        var targetScroll = needsScroll ? ScrollBars.Vertical : ScrollBars.None;
        if (_txtPrompt.Properties.ScrollBars != targetScroll)
        {
            _txtPrompt.Properties.ScrollBars = targetScroll;
            if (needsScroll && _txtPrompt.MaskBox is Control mb && mb.IsHandleCreated)
            {
                MicaWindowChrome.ApplyScrollbarTheme(mb, _context.Theme.Current.IsDark);
            }
        }

        var desiredHostHeight = desiredBox + chromePadding;
        if (_composerHost.Height != desiredHostHeight)
        {
            _composerHost.Height = desiredHostHeight;
        }
    }

    private Control BuildMessageCard(ChatMessage msg, MicaPalette p, bool tr, int cardW)
    {
        var isUser = msg.Role == ChatRole.User;
        var isErr = msg.Role == ChatRole.Error;

        var fill = isUser
            ? (p.IsDark ? Color.FromArgb(42, 38, 64) : Color.FromArgb(234, 231, 252))
            : isErr
                ? (p.IsDark ? Color.FromArgb(58, 30, 34) : Color.FromArgb(253, 236, 238))
                : p.Canvas;

        var border = isUser
            ? Color.FromArgb(145, p.Accent)
            : isErr
                ? p.Danger
                : p.Border;

        var card = new MicaCardPanel
        {
            Width = cardW,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            CornerRadius = 9,
            Padding = new Padding(10, 8, 10, 8),
            Margin = new Padding(0, 0, 0, 8),
            FillOverride = fill,
            BorderOverride = border
        };
        card.ApplyTheme(p);

        var inner = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top,
            Margin = new Padding(0),
            Padding = new Padding(0)
        };

        var senderText = isUser
            ? (tr ? "Sen" : "You")
            : isErr
                ? (tr ? "Hata" : "Error")
                : "Mica AI";

        var meta = new LabelControl
        {
            Text = $"{senderText}  ·  {msg.TimestampLocal:HH:mm}",
            AutoSizeMode = LabelAutoSizeMode.Horizontal,
            Margin = new Padding(0, 0, 0, 4)
        };
        meta.Appearance.Font = new Font("Segoe UI Semibold", 7.75f);
        meta.Appearance.ForeColor = isUser ? p.Accent : (isErr ? p.Danger : p.Muted);
        meta.Appearance.Options.UseFont = true;
        meta.Appearance.Options.UseForeColor = true;

        var contentWidth = Math.Max(180, cardW - 24);
        var isAssistant = msg.Role == ChatRole.Assistant;
        var bodyLbl = new LabelControl
        {
            Text = isAssistant ? FormatMarkdownToHtml(msg.Text, p) : msg.Text,
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Width = contentWidth,
            AllowHtmlString = isAssistant,
            Margin = new Padding(0, 0, 0, isAssistant && msg.ProposedActions is { Count: > 0 } ? 8 : 2)
        };
        bodyLbl.Appearance.Font = new Font("Segoe UI", 8.75f);
        bodyLbl.Appearance.ForeColor = isErr ? p.Danger : p.Text;
        bodyLbl.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        bodyLbl.Appearance.Options.UseFont = true;
        bodyLbl.Appearance.Options.UseForeColor = true;
        bodyLbl.Appearance.Options.UseTextOptions = true;

        inner.Controls.Add(meta);
        inner.Controls.Add(bodyLbl);

        if (isAssistant && msg.ProposedActions is { Count: > 0 })
        {
            var actionBox = new MicaCardPanel
            {
                Width = contentWidth,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                CornerRadius = 7,
                Padding = new Padding(9, 7, 9, 8),
                Margin = new Padding(0, 2, 0, 2),
                FillOverride = p.IsDark ? Color.FromArgb(34, 38, 56) : Color.FromArgb(241, 240, 255),
                BorderOverride = Color.FromArgb(140, p.Accent)
            };
            actionBox.ApplyTheme(p);

            var aStack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Top,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            var aTitle = new LabelControl
            {
                Text = tr ? "ONAYLI MICA AKSİYONU" : "CONFIRMED MICA ACTION",
                AutoSizeMode = LabelAutoSizeMode.Horizontal,
                Margin = new Padding(0, 0, 0, 3)
            };
            aTitle.Appearance.Font = new Font("Segoe UI Semibold", 7.25f);
            aTitle.Appearance.ForeColor = p.Accent;
            aTitle.Appearance.Options.UseFont = true;
            aTitle.Appearance.Options.UseForeColor = true;
            aStack.Controls.Add(aTitle);

            foreach (var act in msg.ProposedActions)
            {
                var line = new LabelControl
                {
                    Text = $"• {act.Summary}",
                    AutoSizeMode = LabelAutoSizeMode.Vertical,
                    Width = Math.Max(150, contentWidth - 20),
                    Margin = new Padding(0, 0, 0, 3)
                };
                line.Appearance.Font = new Font("Segoe UI", 8.25f);
                line.Appearance.ForeColor = p.Text;
                line.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
                line.Appearance.Options.UseFont = true;
                line.Appearance.Options.UseForeColor = true;
                line.Appearance.Options.UseTextOptions = true;
                aStack.Controls.Add(line);
            }

            var btnApplyAction = new MicaButton
            {
                Text = msg.ActionsApplied
                    ? (tr ? "✓ Uygulandı" : "✓ Applied")
                    : (tr ? "▶ Onayla ve Uygula" : "▶ Approve & Apply"),
                Size = new Size(138, 26),
                Kind = msg.ActionsApplied ? MicaButtonKind.Secondary : MicaButtonKind.Primary,
                CornerRadius = 6,
                Font = new Font("Segoe UI Semibold", 8f),
                Enabled = !msg.ActionsApplied,
                Margin = new Padding(0, 3, 0, 0)
            };
            btnApplyAction.ApplyTheme(p);
            btnApplyAction.Click += async (_, _) => await ExecuteProposedActionsAsync(msg);
            aStack.Controls.Add(btnApplyAction);

            actionBox.Controls.Add(aStack);
            inner.Controls.Add(actionBox);
        }

        card.Controls.Add(inner);

        if (!isAssistant)
        {
            return card;
        }

        // Place clean Copy icon directly beneath the AI bubble (minimalist ChatGPT/Cursor style)
        card.Margin = new Padding(0, 0, 0, 2);
        var wrapper = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Width = cardW,
            Margin = new Padding(0, 0, 0, 8),
            Padding = new Padding(0),
            BackColor = p.Sidebar
        };

        var copyIcon = new MicaIconButton
        {
            Size = new Size(24, 24),
            Glyph = MicaGlyph.Copy,
            IconSize = 13,
            ShowFrame = false,
            Margin = new Padding(2, 0, 0, 0)
        };
        copyIcon.ApplyTheme(p);
        _toolTip.SetToolTip(copyIcon, tr ? "Yanıtı Kopyala" : "Copy response");
        copyIcon.Click += (_, _) =>
        {
            Clipboard.SetText(msg.Text);
            copyIcon.Glyph = MicaGlyph.Check;
            copyIcon.IsActive = true;
            copyIcon.ApplyTheme(p);
            _toolTip.SetToolTip(copyIcon, tr ? "Kopyalandı" : "Copied");
        };

        wrapper.Controls.Add(card);
        wrapper.Controls.Add(copyIcon);
        return wrapper;
    }

    private static string FormatMarkdownToHtml(string markdown, MicaPalette p)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var accentHex = ColorTranslator.ToHtml(p.Accent);
        var codeHex = ColorTranslator.ToHtml(p.IsDark ? Color.FromArgb(165, 214, 255) : Color.FromArgb(67, 56, 202));
        var mutedHex = ColorTranslator.ToHtml(p.Muted);

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder();
        var inCodeBlock = false;

        for (var i = 0; i < lines.Length; i++)
        {
            var rawLine = lines[i];
            var trimmed = rawLine.Trim();

            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inCodeBlock = !inCodeBlock;
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append("<br>");
            }

            if (inCodeBlock)
            {
                var safeCode = EscapeHtml(rawLine);
                sb.Append($"<color={codeHex}>  {safeCode}</color>");
                continue;
            }

            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                sb.Append($"<b><color={accentHex}>{FormatInlineMarkdown(trimmed[4..], codeHex)}</color></b>");
            }
            else if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                sb.Append($"<size=+1><b><color={accentHex}>{FormatInlineMarkdown(trimmed[3..], codeHex)}</color></b></size>");
            }
            else if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                sb.Append($"<size=+2><b>{FormatInlineMarkdown(trimmed[2..], codeHex)}</b></size>");
            }
            else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                sb.Append($"<color={accentHex}>•</color> {FormatInlineMarkdown(trimmed[2..], codeHex)}");
            }
            else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
            {
                sb.Append($"<i><color={mutedHex}>│ {FormatInlineMarkdown(trimmed[2..], codeHex)}</color></i>");
            }
            else
            {
                sb.Append(FormatInlineMarkdown(rawLine, codeHex));
            }
        }

        return sb.ToString();
    }

    private static string FormatInlineMarkdown(string line, string codeHex)
    {
        var safe = EscapeHtml(line);
        // Inline code `...`
        safe = Regex.Replace(safe, "`([^`]+)`", $"<color={codeHex}><b>$1</b></color>");
        // Bold **...**
        safe = Regex.Replace(safe, @"\*\*(.+?)\*\*", "<b>$1</b>");
        // Italic *...* (avoid matching inside bold/escaped)
        safe = Regex.Replace(safe, @"(?<!\*)\*([^*]+?)\*(?!\*)", "<i>$1</i>");
        return safe;
    }

    private static string EscapeHtml(string text)
        => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    private Control BuildThinkingCard(MicaPalette p, bool tr, int cardW)
    {
        var card = new MicaCardPanel
        {
            Width = cardW,
            Height = 40,
            CornerRadius = 9,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 8),
            FillOverride = p.Canvas,
            BorderOverride = Color.FromArgb(140, p.Accent)
        };
        card.ApplyTheme(p);

        var lbl = new LabelControl
        {
            Text = tr ? "✦  Mica AI düşünüyor..." : "✦  Mica AI is thinking...",
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None
        };
        lbl.Appearance.Font = new Font("Segoe UI Italic", 8.5f);
        lbl.Appearance.ForeColor = p.Accent;
        lbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        lbl.Appearance.Options.UseFont = true;
        lbl.Appearance.Options.UseForeColor = true;
        lbl.Appearance.Options.UseTextOptions = true;
        card.Controls.Add(lbl);
        return card;
    }

    private async Task ExecuteProposedActionsAsync(ChatMessage msg)
    {
        if (msg.ProposedActions is null || msg.ProposedActions.Count == 0 || msg.ActionsApplied)
        {
            return;
        }

        var tr = _context.Localization.CurrentLanguage == "tr";
        var needsWrite = msg.ProposedActions.Any(a => !string.Equals(a.ActionType, "verify_links", StringComparison.OrdinalIgnoreCase));
        if (needsWrite && !WorkspaceSandboxGuard.CanWriteWorkspace(_context.Preferences.PermissionLevel))
        {
            MicaDialogs.ShowWarning(
                this,
                _context.Localization.GetString("Ai.PanelTitle"),
                tr
                    ? "Salt Okunur (ReadOnly) güvenlik politikası aktif. AI aksiyonlarını uygulamak için Ayarlar → Yapay Zeka yetki düzeyini 'Onaylı DB' yap."
                    : "Read-Only security policy is active. Change Permission Level in Settings → AI to apply workspace actions.");
            return;
        }

        var results = new List<string>();
        try
        {
            var allSpaces = await _context.Spaces.ListAllAsync();
            var allItems = await _context.Items.ListAllAsync();

            foreach (var act in msg.ProposedActions)
            {
                string GetP(string k) => act.Parameters.TryGetValue(k, out var v) ? v.Trim() : string.Empty;

                switch (act.ActionType.ToLowerInvariant())
                {
                    case "create_note":
                    {
                        var title = GetP("title");
                        if (string.IsNullOrWhiteSpace(title)) title = tr ? "Yeni AI Notu" : "New AI Note";
                        var body = GetP("body");
                        var spName = GetP("space");
                        var sp = string.IsNullOrWhiteSpace(spName)
                            ? null
                            : allSpaces.FirstOrDefault(s => s.Name.Contains(spName, StringComparison.OrdinalIgnoreCase));
                        var created = await _context.ItemService.CreateItemAsync(title, body, sp?.Id ?? _activeSpaceId);
                        allItems = await _context.Items.ListAllAsync();
                        results.Add(tr ? $"Not oluşturuldu: {created.Title}" : $"Created note: {created.Title}");
                        break;
                    }
                    case "update_note":
                    {
                        var itemTitle = GetP("itemTitle");
                        var appendBody = GetP("appendBody");
                        var newBody = GetP("body");
                        var target = string.IsNullOrWhiteSpace(itemTitle)
                            ? _selectedItem
                            : allItems.FirstOrDefault(i => i.Title.Contains(itemTitle, StringComparison.OrdinalIgnoreCase));
                        if (target is null)
                        {
                            results.Add(tr ? $"Güncellenecek not bulunamadı: '{itemTitle}'" : $"Note to update not found: '{itemTitle}'");
                            break;
                        }
                        var updatedContent = !string.IsNullOrWhiteSpace(appendBody)
                            ? (string.IsNullOrWhiteSpace(target.ContentMarkdown) ? appendBody : $"{target.ContentMarkdown.TrimEnd()}\n\n{appendBody}")
                            : newBody;
                        await _context.ItemService.UpdateContentAsync(target.Id, target.Title, updatedContent);
                        allItems = await _context.Items.ListAllAsync();
                        results.Add(tr ? $"Not güncellendi: {target.Title}" : $"Updated note: {target.Title}");
                        break;
                    }
                    case "create_task":
                    {
                        var title = GetP("title");
                        if (string.IsNullOrWhiteSpace(title)) title = tr ? "Yeni AI Görevi" : "New AI Task";
                        var body = GetP("body");
                        var spName = GetP("space");
                        var sp = string.IsNullOrWhiteSpace(spName)
                            ? null
                            : allSpaces.FirstOrDefault(s => s.Name.Contains(spName, StringComparison.OrdinalIgnoreCase));
                        var prio = Enum.TryParse<WorkTaskPriority>(GetP("priority"), true, out var pr) ? pr : WorkTaskPriority.Medium;
                        var created = await _context.ItemService.CreateItemAsync(title, body, sp?.Id ?? _activeSpaceId);
                        await _context.ItemService.ConfigureTaskAsync(created.Id, true, WorkTaskStatus.Todo, prio, null);
                        allItems = await _context.Items.ListAllAsync();
                        results.Add(tr ? $"Kanban görevi oluşturuldu: {created.Title} [{prio}]" : $"Created task: {created.Title} [{prio}]");
                        break;
                    }
                    case "create_space":
                    {
                        var name = GetP("name");
                        if (string.IsNullOrWhiteSpace(name)) break;
                        var parentName = GetP("parentSpace");
                        var parent = string.IsNullOrWhiteSpace(parentName)
                            ? null
                            : allSpaces.FirstOrDefault(s => s.Name.Contains(parentName, StringComparison.OrdinalIgnoreCase));
                        var sp = await _context.SpaceService.CreateSpaceAsync(name, parent?.Id);
                        allSpaces = await _context.Spaces.ListAllAsync();
                        results.Add(tr ? $"Alan oluşturuldu: {sp.Name}" : $"Created space: {sp.Name}");
                        break;
                    }
                    case "add_relation":
                    {
                        var srcTitle = GetP("sourceTitle");
                        var tgtTitle = GetP("targetTitle");
                        var label = GetP("label");
                        if (string.IsNullOrWhiteSpace(label)) label = "related";
                        var src = string.IsNullOrWhiteSpace(srcTitle)
                            ? _selectedItem
                            : allItems.FirstOrDefault(i => i.Title.Contains(srcTitle, StringComparison.OrdinalIgnoreCase));
                        var tgt = allItems.FirstOrDefault(i => i.Title.Contains(tgtTitle, StringComparison.OrdinalIgnoreCase));
                        if (src is null || tgt is null || src.Id == tgt.Id)
                        {
                            results.Add(tr ? $"İlişki için hedef not bulunamadı: '{srcTitle}' → '{tgtTitle}'" : $"Relation targets not found: '{srcTitle}' -> '{tgtTitle}'");
                            break;
                        }
                        await _context.ItemService.AddRelationAsync(src.Id, tgt.Id, label);
                        results.Add(tr ? $"İlişki kuruldu: {src.Title} → [{label}] → {tgt.Title}" : $"Linked: {src.Title} -> [{label}] -> {tgt.Title}");
                        break;
                    }
                    case "add_tag":
                    {
                        var itemTitle = GetP("itemTitle");
                        var tag = GetP("tag").TrimStart('#');
                        var target = string.IsNullOrWhiteSpace(itemTitle)
                            ? _selectedItem
                            : allItems.FirstOrDefault(i => i.Title.Contains(itemTitle, StringComparison.OrdinalIgnoreCase));
                        if (target is not null && !string.IsNullOrWhiteSpace(tag))
                        {
                            await _context.ItemService.AddTagAsync(target.Id, tag);
                            results.Add(tr ? $"Etiket eklendi: #{tag} → {target.Title}" : $"Added tag #{tag} to {target.Title}");
                        }
                        break;
                    }
                    case "assign_space":
                    {
                        var itemTitle = GetP("itemTitle");
                        var spName = GetP("spaceName");
                        var target = string.IsNullOrWhiteSpace(itemTitle)
                            ? _selectedItem
                            : allItems.FirstOrDefault(i => i.Title.Contains(itemTitle, StringComparison.OrdinalIgnoreCase));
                        var sp = allSpaces.FirstOrDefault(s => s.Name.Contains(spName, StringComparison.OrdinalIgnoreCase));
                        if (target is not null && sp is not null)
                        {
                            await _context.ItemService.AssignToSpaceAsync(target.Id, sp.Id);
                            results.Add(tr ? $"Alana eklendi: {target.Title} → {sp.Name}" : $"Assigned {target.Title} to {sp.Name}");
                        }
                        break;
                    }
                    case "link_file":
                    {
                        var itemTitle = GetP("itemTitle");
                        var path = GetP("path");
                        var hint = GetP("fileNameHint");
                        var target = string.IsNullOrWhiteSpace(itemTitle)
                            ? _selectedItem
                            : allItems.FirstOrDefault(i => i.Title.Contains(itemTitle, StringComparison.OrdinalIgnoreCase));

                        if (string.IsNullOrWhiteSpace(path) || (!File.Exists(path) && !Directory.Exists(path)))
                        {
                            using var dlg = new OpenFileDialog
                            {
                                Title = tr
                                    ? $"Bağlanacak dosyayı seç ({target?.Title ?? "Aktif Not"})"
                                    : $"Select file to link ({target?.Title ?? "Active Note"})",
                                FileName = hint
                            };
                            if (dlg.ShowDialog(this) != DialogResult.OK)
                            {
                                results.Add(tr ? "Dosya seçimi iptal edildi." : "File selection cancelled.");
                                break;
                            }
                            path = dlg.FileName;
                        }

                        var linked = await _context.FileLinkService.AttachPhysicalPathAsync(path, target?.Id, _activeSpaceId);
                        results.Add(tr ? $"Dosya bağlandı: {linked.DisplayName} → {target?.Title ?? "Yeni Öğe"}" : $"Linked file: {linked.DisplayName}");
                        break;
                    }
                    case "verify_links":
                    {
                        var detached = await _context.FileLinkService.VerifyAllLinksAsync();
                        results.Add(tr ? $"Dosya bağları doğrulandı. Kopuk bağ sayısı: {detached}." : $"Verified links. Detached: {detached}.");
                        break;
                    }
                }
            }

            msg.ActionsApplied = true;
            if (results.Count > 0)
            {
                AppendMessage(ChatRole.Assistant, (tr ? "✓ Uygulanan işlemler:\n" : "✓ Applied actions:\n") + string.Join("\n", results.Select(r => "• " + r)));
            }
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            AppendMessage(ChatRole.Error, ex.Message);
        }
    }

    private void ScrollToBottom()
    {
        if (!_chatScroll.IsHandleCreated)
        {
            return;
        }

        _chatScroll.PerformLayout();
        _chatScroll.AutoScrollPosition = new Point(0, Math.Max(0, _chatStack.Height));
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
