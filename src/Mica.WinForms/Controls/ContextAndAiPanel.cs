using System.Diagnostics;
using System.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraTab;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Services.CodeWorkspace;
using Mica.WinForms.Dialogs;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Controls;

/// <summary>
/// Collapsible right-hand inspector with Context/Files, live VS Code Codebase Explorer, BYOK AI Dev Planner, and Activity Log.
/// </summary>
public sealed class ContextAndAiPanel : XtraUserControl
{
    private sealed record SpaceChoice(Guid Id, string Name)
    {
        public override string ToString() => Name;
    }

    private sealed record LinkDisplay(FileLink Link, string StatusLabel)
    {
        public override string ToString() => $"[{StatusLabel}] {Link.DisplayName} — {Link.OriginalPath}";
    }

    private sealed record RelationDisplay(Guid TargetId, string Summary)
    {
        public override string ToString() => Summary;
    }

    private sealed record RepoFolderChoice(string RootPath, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    private readonly WorkspaceShellContext _context;
    private readonly XtraTabControl _tabs;
    private readonly XtraTabPage _tabContext;
    private readonly XtraTabPage _tabCodebase;
    private readonly XtraTabPage _tabAi;
    private readonly XtraTabPage _tabLogs;

    private readonly Panel _cardSpaces;
    private readonly Panel _cardFiles;
    private readonly Panel _cardRelations;
    private readonly Panel _cardSpaceRelations;

    private readonly LabelControl _lblSpacesCap;
    private readonly ListBoxControl _lstSpaces;
    private readonly ComboBoxEdit _cmbAvailableSpaces;
    private readonly SimpleButton _btnAssignSpace;
    private readonly SimpleButton _btnRemoveSpace;

    private readonly LabelControl _lblFilesCap;
    private readonly ListBoxControl _lstFiles;
    private readonly SimpleButton _btnAttachFile;
    private readonly SimpleButton _btnOpenFile;
    private readonly SimpleButton _btnRelinkFile;
    private readonly SimpleButton _btnVerifyLinks;

    private readonly LabelControl _lblRelationsCap;
    private readonly ListBoxControl _lstRelations;
    private readonly SimpleButton _btnAddRelation;

    private readonly LabelControl _lblSpaceRelationsCap;
    private readonly ListBoxControl _lstSpaceRelations;
    private readonly SimpleButton _btnAddSpaceRelation;

    // Codebase Explorer controls
    private readonly ComboBoxEdit _cmbRepoFolders;
    private readonly SimpleButton _btnAttachCodeFolder;
    private readonly SimpleButton _btnOpenVsCode;
    private readonly SimpleButton _btnCreateLinkedTask;
    private readonly SimpleButton _btnInsertRef;
    private readonly LabelControl _lblCodeHint;
    private readonly ListBoxControl _lstCodeTree;
    private readonly LabelControl _lblCodePreviewMeta;
    private readonly FlowLayoutPanel _codeSymbolsPanel;
    private readonly RichTextBox _rtfCodePreview;
    private IReadOnlyList<CodeSymbolEntry> _currentSymbols = [];
    private List<CodeTreeEntry> _codeEntries = [];
    private CodeTreeEntry? _selectedCodeEntry;
    private bool _suppressRepoSelection;

    private readonly LabelControl _lblAiHint;
    private readonly SimpleButton _btnSummarize;
    private readonly SimpleButton _btnSuggestTags;
    private readonly SimpleButton _btnDevPlan;
    private readonly TextEdit _txtAskPrompt;
    private readonly SimpleButton _btnAskWorkspace;
    private readonly CheckedListBoxControl _chkSuggestedTags;
    private readonly SimpleButton _btnApplyTags;
    private readonly MemoEdit _memoAiOutput;

    private readonly ListBoxControl _lstActivityLogs;

    private WorkspaceItem? _selectedItem;
    private Guid? _activeSpaceId;

    public ContextAndAiPanel(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        _tabs = new XtraTabControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
        _tabContext = new XtraTabPage();
        _tabCodebase = new XtraTabPage();
        _tabAi = new XtraTabPage();
        _tabLogs = new XtraTabPage();

        // --- Tab 1: Scrollable Cards for Context & Files ---
        var ctxScroll = new XtraScrollableControl { Dock = DockStyle.Fill, Padding = new Padding(10) };
        var ctxStack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 4
        };

        _lblSpacesCap = CreateSectionHeader();
        _lstSpaces = new ListBoxControl { Dock = DockStyle.Top, Height = 72 };
        _cmbAvailableSpaces = new ComboBoxEdit { Width = 140 };
        _cmbAvailableSpaces.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _btnAssignSpace = new SimpleButton { Size = new Size(96, 26) };
        _btnRemoveSpace = new SimpleButton { Size = new Size(74, 26) };
        _btnAssignSpace.Click += async (_, _) => await AssignSpaceAsync();
        _btnRemoveSpace.Click += async (_, _) => await RemoveSpaceAsync();
        _cardSpaces = WrapCard(_lblSpacesCap, _lstSpaces, WrapRow(_cmbAvailableSpaces, _btnAssignSpace, _btnRemoveSpace));

        _lblFilesCap = CreateSectionHeader();
        _lstFiles = new ListBoxControl { Dock = DockStyle.Top, Height = 86 };
        _btnAttachFile = new SimpleButton { Size = new Size(106, 26) };
        _btnOpenFile = new SimpleButton { Size = new Size(58, 26) };
        _btnRelinkFile = new SimpleButton { Size = new Size(82, 26) };
        _btnVerifyLinks = new SimpleButton { Size = new Size(92, 26) };
        _btnAttachFile.Click += async (_, _) => await AttachFileToCurrentItemAsync();
        _btnOpenFile.Click += (_, _) => OpenSelectedFile();
        _btnRelinkFile.Click += async (_, _) => await RelinkSelectedFileAsync();
        _btnVerifyLinks.Click += async (_, _) => await VerifyAllLinksAsync();
        _cardFiles = WrapCard(_lblFilesCap, _lstFiles, WrapRow(_btnAttachFile, _btnOpenFile, _btnRelinkFile, _btnVerifyLinks));

        _lblRelationsCap = CreateSectionHeader();
        _lstRelations = new ListBoxControl { Dock = DockStyle.Top, Height = 84 };
        _lstRelations.DoubleClick += (_, _) =>
        {
            if (_lstRelations.SelectedItem is RelationDisplay rel)
            {
                ItemNavigationRequested?.Invoke(this, rel.TargetId);
            }
        };
        _btnAddRelation = new SimpleButton { Size = new Size(105, 26) };
        _btnAddRelation.Click += async (_, _) => await AddRelationAsync();
        _cardRelations = WrapCard(_lblRelationsCap, _lstRelations, WrapRow(_btnAddRelation));

        _lblSpaceRelationsCap = CreateSectionHeader();
        _lstSpaceRelations = new ListBoxControl { Dock = DockStyle.Top, Height = 74 };
        _lstSpaceRelations.DoubleClick += (_, _) =>
        {
            if (_lstSpaceRelations.SelectedItem is RelationDisplay rel)
            {
                SpaceNavigationRequested?.Invoke(this, rel.TargetId);
            }
        };
        _btnAddSpaceRelation = new SimpleButton { Size = new Size(135, 26) };
        _btnAddSpaceRelation.Click += async (_, _) => await AddSpaceRelationAsync();
        _cardSpaceRelations = WrapCard(_lblSpaceRelationsCap, _lstSpaceRelations, WrapRow(_btnAddSpaceRelation));

        ctxStack.Controls.Add(_cardSpaces, 0, 0);
        ctxStack.Controls.Add(_cardFiles, 0, 1);
        ctxStack.Controls.Add(_cardRelations, 0, 2);
        ctxStack.Controls.Add(_cardSpaceRelations, 0, 3);
        ctxScroll.Controls.Add(ctxStack);
        _tabContext.Controls.Add(ctxScroll);

        // --- Tab 2: Codebase Explorer (VS Code Bridge) ---
        var codeLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10),
            ColumnCount = 1,
            RowCount = 7
        };
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));

        _cmbRepoFolders = new ComboBoxEdit { Dock = DockStyle.Fill };
        _cmbRepoFolders.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbRepoFolders.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressRepoSelection)
            {
                LoadSelectedRepoTree();
            }
        };

        _btnAttachCodeFolder = new SimpleButton { Size = new Size(92, 26) };
        _btnOpenVsCode = new SimpleButton { Size = new Size(68, 26) };
        _btnCreateLinkedTask = new SimpleButton { Size = new Size(104, 26), Enabled = false };
        _btnInsertRef = new SimpleButton { Size = new Size(84, 26), Enabled = false };
        _btnAttachCodeFolder.Click += async (_, _) => await AttachCodeFolderAsync();
        _btnOpenVsCode.Click += (_, _) => OpenCurrentCodeInVsCode();
        _btnCreateLinkedTask.Click += (_, _) => CreateLinkedTaskFromSelectedCodeFile();
        _btnInsertRef.Click += (_, _) =>
        {
            if (_selectedCodeEntry is not null && !_selectedCodeEntry.IsDirectory)
            {
                InsertCodeRefRequested?.Invoke(this, (_selectedCodeEntry.Name, _selectedCodeEntry.FullPath));
            }
        };

        _lblCodeHint = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 6) };
        _lstCodeTree = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 24, BorderStyle = BorderStyles.NoBorder };
        _lstCodeTree.DrawItem += OnDrawCodeTreeItem;
        _lstCodeTree.SelectedIndexChanged += (_, _) => PreviewSelectedCodeEntry();

        _lblCodePreviewMeta = new LabelControl { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 4) };
        _lblCodePreviewMeta.Appearance.Font = new Font("Segoe UI Semibold", 8.5f);
        _codeSymbolsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 4),
            Visible = false
        };
        _rtfCodePreview = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = System.Windows.Forms.BorderStyle.None,
            ReadOnly = true,
            WordWrap = false,
            Font = new Font("Consolas", 8.75f),
            ScrollBars = RichTextBoxScrollBars.Both
        };

        codeLayout.Controls.Add(new MicaRoundedBox(_cmbRepoFolders, 6, new Padding(8, 3, 6, 3)) { Dock = DockStyle.Fill, Height = 28 }, 0, 0);
        codeLayout.Controls.Add(WrapRow(_btnAttachCodeFolder, _btnOpenVsCode, _btnCreateLinkedTask, _btnInsertRef), 0, 1);
        codeLayout.Controls.Add(_lblCodeHint, 0, 2);
        codeLayout.Controls.Add(_lstCodeTree, 0, 3);
        codeLayout.Controls.Add(_lblCodePreviewMeta, 0, 4);
        codeLayout.Controls.Add(_codeSymbolsPanel, 0, 5);
        codeLayout.Controls.Add(_rtfCodePreview, 0, 6);
        _tabCodebase.Controls.Add(codeLayout);

        // --- Tab 3: AI Assistant (BYOK) ---
        var aiLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10),
            ColumnCount = 1,
            RowCount = 6
        };
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblAiHint = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
        _btnSummarize = new SimpleButton { Size = new Size(106, 28) };
        _btnSuggestTags = new SimpleButton { Size = new Size(106, 28) };
        _btnDevPlan = new SimpleButton { Size = new Size(92, 28) };
        _btnSummarize.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.Summarize);
        _btnSuggestTags.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.SuggestMetadata);
        _btnDevPlan.Click += async (_, _) => await RunDevPlanAiAsync();
        var aiActionRow = WrapRow(_btnSummarize, _btnSuggestTags, _btnDevPlan);

        _txtAskPrompt = new TextEdit { Dock = DockStyle.Fill };
        _btnAskWorkspace = new SimpleButton { Size = new Size(112, 26) };
        _btnAskWorkspace.Click += async (_, _) => await AskWorkspaceAsync();
        var askRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 4, 0, 6) };
        askRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        askRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        askRow.Controls.Add(new MicaRoundedBox(_txtAskPrompt, 6, new Padding(8, 3, 6, 3)) { Dock = DockStyle.Fill, Height = 28 }, 0, 0);
        askRow.Controls.Add(_btnAskWorkspace, 1, 0);

        _memoAiOutput = new MemoEdit { Dock = DockStyle.Fill };
        _memoAiOutput.Properties.ReadOnly = true;

        _chkSuggestedTags = new CheckedListBoxControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
        _btnApplyTags = new SimpleButton { Dock = DockStyle.Right, Size = new Size(155, 28), Enabled = false };
        _btnApplyTags.Click += async (_, _) => await ApplySelectedTagsAsync();

        aiLayout.Controls.Add(_lblAiHint, 0, 0);
        aiLayout.Controls.Add(aiActionRow, 0, 1);
        aiLayout.Controls.Add(askRow, 0, 2);
        aiLayout.Controls.Add(_memoAiOutput, 0, 3);
        aiLayout.Controls.Add(_chkSuggestedTags, 0, 4);
        aiLayout.Controls.Add(_btnApplyTags, 0, 5);
        _tabAi.Controls.Add(aiLayout);

        // --- Tab 4: Activity Log ---
        _lstActivityLogs = new ListBoxControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
        _tabLogs.Controls.Add(_lstActivityLogs);

        _tabs.TabPages.AddRange([_tabContext, _tabCodebase, _tabAi, _tabLogs]);
        Controls.Add(_tabs);
    }

    public event EventHandler? WorkspaceMutated;
    public event EventHandler<Guid>? ItemNavigationRequested;
    public event EventHandler<Guid>? SpaceNavigationRequested;
    public event EventHandler<string>? CreateTaskForFileRequested;
    public event EventHandler<(string FileName, string FullPath)>? InsertCodeRefRequested;

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Sidebar;
        _tabContext.BackColor = p.Sidebar;
        _tabCodebase.BackColor = p.Sidebar;
        _tabAi.BackColor = p.Sidebar;
        _tabLogs.BackColor = p.Sidebar;

        foreach (var card in new[] { _cardSpaces, _cardFiles, _cardRelations, _cardSpaceRelations })
        {
            card.BackColor = p.Canvas;
        }

        foreach (var lbl in new[] { _lblSpacesCap, _lblFilesCap, _lblRelationsCap, _lblSpaceRelationsCap, _lblAiHint, _lblCodeHint, _lblCodePreviewMeta })
        {
            lbl.Appearance.ForeColor = p.Muted;
            lbl.Appearance.Options.UseForeColor = true;
        }

        theme.StyleListBox(_lstSpaces, p.Canvas);
        theme.StyleListBox(_lstFiles, p.Canvas);
        theme.StyleListBox(_lstRelations, p.Canvas);
        theme.StyleListBox(_lstSpaceRelations, p.Canvas);
        theme.StyleListBox(_lstCodeTree, p.Canvas);
        theme.StyleListBox(_lstActivityLogs, p.Sidebar);
        theme.StyleListBox(_chkSuggestedTags, p.Canvas);

        theme.StyleRichTextBox(_rtfCodePreview, p.Canvas);
        _codeSymbolsPanel.BackColor = p.Sidebar;
        RenderCodeSymbols(_currentSymbols);

        theme.StyleComboBox(_cmbAvailableSpaces, p.Card);
        theme.StyleComboBox(_cmbRepoFolders, p.Card);
        theme.StyleTextEdit(_txtAskPrompt, p.Canvas);
        theme.StyleMemoEdit(_memoAiOutput, p.Canvas);

        foreach (var btn in new[]
                 {
                     _btnAssignSpace, _btnRemoveSpace, _btnAttachFile, _btnOpenFile,
                     _btnRelinkFile, _btnVerifyLinks, _btnAddRelation, _btnAddSpaceRelation,
                     _btnAttachCodeFolder, _btnOpenVsCode, _btnInsertRef,
                     _btnSummarize, _btnSuggestTags, _btnDevPlan, _btnAskWorkspace
                 })
        {
            theme.StyleFlatButton(btn);
        }

        theme.StyleFlatButton(_btnCreateLinkedTask, accent: true);
        theme.StyleFlatButton(_btnApplyTags, accent: true);
        _lstCodeTree.Invalidate();
    }

    public async Task RefreshAsync(WorkspaceItem? selectedItem, Guid? activeSpaceId)
    {
        _selectedItem = selectedItem;
        _activeSpaceId = activeSpaceId;

        var allSpaces = await _context.Spaces.ListAllAsync();
        var spaceMap = allSpaces.ToDictionary(s => s.Id, s => s.Name);

        _cmbAvailableSpaces.Properties.Items.Clear();
        foreach (var s in allSpaces.OrderBy(x => x.Name))
        {
            _cmbAvailableSpaces.Properties.Items.Add(new SpaceChoice(s.Id, s.Name));
        }

        if (_cmbAvailableSpaces.Properties.Items.Count > 0)
        {
            _cmbAvailableSpaces.SelectedIndex = 0;
        }

        _lstSpaces.Items.Clear();
        _lstFiles.Items.Clear();
        _lstRelations.Items.Clear();
        _lstSpaceRelations.Items.Clear();

        if (selectedItem is not null)
        {
            foreach (var membership in selectedItem.SpaceItems.Where(si => si.Space is not null))
            {
                _lstSpaces.Items.Add(new SpaceChoice(membership.SpaceId, membership.Space!.Name));
            }

            foreach (var link in selectedItem.FileLinks)
            {
                var statusKey = link.Status == FileLinkStatus.Detached ? "Status.Detached" : "Status.Active";
                _lstFiles.Items.Add(new LinkDisplay(link, _context.Localization.GetString(statusKey)));
            }

            foreach (var outRel in selectedItem.OutgoingRelations)
            {
                var targetName = outRel.TargetItem?.Title ?? outRel.TargetItemId.ToString();
                _lstRelations.Items.Add(new RelationDisplay(outRel.TargetItemId, $"-> [{outRel.RelationLabel}] {targetName}"));
            }

            foreach (var inRel in selectedItem.IncomingRelations)
            {
                var srcName = inRel.SourceItem?.Title ?? inRel.SourceItemId.ToString();
                _lstRelations.Items.Add(new RelationDisplay(inRel.SourceItemId, $"<- [{inRel.RelationLabel}] {srcName}"));
            }
        }

        _cardSpaceRelations.Visible = activeSpaceId.HasValue;
        if (activeSpaceId.HasValue)
        {
            var spaceRelations = await _context.Relations.GetSpaceRelationsAsync(activeSpaceId.Value);
            foreach (var sr in spaceRelations)
            {
                var isOutgoing = sr.SourceSpaceId == activeSpaceId.Value;
                var otherId = isOutgoing ? sr.TargetSpaceId : sr.SourceSpaceId;
                var otherName = spaceMap.GetValueOrDefault(otherId, otherId.ToString());
                var arrow = isOutgoing ? "->" : "<-";
                _lstSpaceRelations.Items.Add(new RelationDisplay(otherId, $"{arrow} [{sr.RelationLabel}] {otherName}"));
            }
        }

        var logs = await _context.Logs.GetRecentAsync(40);
        _lstActivityLogs.Items.Clear();
        foreach (var log in logs)
        {
            _lstActivityLogs.Items.Add($"{log.CreatedAtUtc.ToLocalTime():HH:mm:ss} [{log.ActionType}] {log.Summary}");
        }

        var hasItem = selectedItem is not null && !selectedItem.IsDeleted;
        _btnAssignSpace.Enabled = hasItem;
        _btnRemoveSpace.Enabled = hasItem;
        _btnAttachFile.Enabled = hasItem;
        _btnAddRelation.Enabled = hasItem;
        _btnSummarize.Enabled = hasItem;
        _btnSuggestTags.Enabled = hasItem;
        _btnAddSpaceRelation.Enabled = activeSpaceId.HasValue;

        await RefreshCodebaseFoldersAsync();
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        _tabContext.Text = loc.GetString("Panel.ContextTab").Replace("&", "&&");
        _tabCodebase.Text = loc.GetString("Panel.CodebaseTab");
        _tabAi.Text = loc.GetString("Panel.AiTab");
        _tabLogs.Text = loc.GetString("Panel.ActivityTab");

        _btnAttachCodeFolder.Text = loc.GetString("Code.AttachFolder");
        _btnOpenVsCode.Text = loc.GetString("Code.OpenVsCode");
        _btnCreateLinkedTask.Text = loc.GetString("Code.CreateLinkedTask");
        _btnInsertRef.Text = loc.GetString("Code.InsertRef");
        _lblCodeHint.Text = loc.GetString("Code.NoFolderHint");

        _lblSpacesCap.Text = loc.GetString("Panel.SpacesSection");
        _btnAssignSpace.Text = loc.GetString("Panel.AddToSpace");
        _btnRemoveSpace.Text = loc.GetString("Panel.RemoveFromSpace");

        _lblFilesCap.Text = loc.GetString("Panel.FilesSection");
        _btnAttachFile.Text = loc.GetString("Action.LinkFile");
        _btnOpenFile.Text = loc.GetString("Action.OpenFile");
        _btnRelinkFile.Text = loc.GetString("Action.Relink");
        _btnVerifyLinks.Text = loc.GetString("Action.VerifyLinks");

        _lblRelationsCap.Text = loc.GetString("Panel.RelationsSection");
        _btnAddRelation.Text = loc.GetString("Panel.AddRelation");

        _lblSpaceRelationsCap.Text = loc.GetString("Panel.SpaceRelationsSection");
        _btnAddSpaceRelation.Text = loc.GetString("Action.LinkRelatedSpace");

        _lblAiHint.Text = loc.GetString("Ai.NoKeyHint");
        _btnSummarize.Text = loc.GetString("Ai.Summarize");
        _btnSuggestTags.Text = loc.GetString("Ai.SuggestTags");
        _btnDevPlan.Text = loc.GetString("Ai.DevPlan");
        _txtAskPrompt.Properties.NullValuePrompt = loc.GetString("Ai.PromptPlaceholder");
        _btnAskWorkspace.Text = loc.GetString("Ai.Ask");
        _btnApplyTags.Text = loc.GetString("Ai.ApplySelected");
    }

    private async Task AssignSpaceAsync()
    {
        if (_selectedItem is null || _cmbAvailableSpaces.SelectedItem is not SpaceChoice choice)
        {
            return;
        }

        try
        {
            await _context.ItemService.AssignToSpaceAsync(_selectedItem.Id, choice.Id);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task RemoveSpaceAsync()
    {
        if (_selectedItem is null || _lstSpaces.SelectedItem is not SpaceChoice choice)
        {
            return;
        }

        try
        {
            await _context.ItemService.RemoveFromSpaceAsync(_selectedItem.Id, choice.Id);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task AttachFileToCurrentItemAsync()
    {
        if (_selectedItem is null)
        {
            return;
        }

        using var dialog = new OpenFileDialog { Title = _context.Localization.GetString("Action.LinkFile") };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            await _context.FileLinkService.AttachPhysicalPathAsync(dialog.FileName, _selectedItem.Id);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private void OpenSelectedFile()
    {
        if (_lstFiles.SelectedItem is not LinkDisplay display)
        {
            return;
        }

        var path = display.Link.OriginalPath;
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            MicaDialogs.ShowWarning(this, _context.Localization.GetString("Status.Detached"),
                $"Target path was not found:\n{path}\n\nUse '{_context.Localization.GetString("Action.Relink")}' to update its location.");
            return;
        }

        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private async Task RelinkSelectedFileAsync()
    {
        if (_lstFiles.SelectedItem is not LinkDisplay display)
        {
            return;
        }

        string? newPath = null;
        if (display.Link.IsDirectory)
        {
            using var folderDlg = new FolderBrowserDialog();
            if (folderDlg.ShowDialog(this) == DialogResult.OK)
            {
                newPath = folderDlg.SelectedPath;
            }
        }
        else
        {
            using var fileDlg = new OpenFileDialog { FileName = display.Link.DisplayName };
            if (fileDlg.ShowDialog(this) == DialogResult.OK)
            {
                newPath = fileDlg.FileName;
            }
        }

        if (string.IsNullOrWhiteSpace(newPath))
        {
            return;
        }

        try
        {
            await _context.FileLinkService.RelinkAsync(display.Link.Id, newPath);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task VerifyAllLinksAsync()
    {
        try
        {
            var detached = await _context.FileLinkService.VerifyAllLinksAsync();
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Action.VerifyLinks"),
                $"Verification complete. Detached links found: {detached}.");
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task AddRelationAsync()
    {
        if (_selectedItem is null)
        {
            return;
        }

        var allItems = await _context.Items.ListAllAsync();
        var candidates = allItems
            .Where(i => i.Id != _selectedItem.Id)
            .OrderBy(i => i.Title)
            .Select(i => (i.Id, i.Title))
            .ToList();
        if (candidates.Count == 0)
        {
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Panel.AddRelation"), "Create another item first to link.");
            return;
        }

        using var dlg = new LinkRelationDialog(
            candidates,
            _context.Localization.GetString("RelationDialog.Title"),
            _context.Localization.GetString("RelationDialog.Target"),
            _context.Localization,
            _context.Theme);
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            await _context.ItemService.AddRelationAsync(_selectedItem.Id, dlg.TargetId, dlg.RelationLabel);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task AddSpaceRelationAsync()
    {
        if (!_activeSpaceId.HasValue)
        {
            return;
        }

        var allSpaces = await _context.Spaces.ListAllAsync();
        var candidates = allSpaces
            .Where(s => s.Id != _activeSpaceId.Value)
            .OrderBy(s => s.Name)
            .Select(s => (s.Id, s.Name))
            .ToList();
        if (candidates.Count == 0)
        {
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Action.LinkRelatedSpace"), "Create another space first to link.");
            return;
        }

        using var dlg = new LinkRelationDialog(
            candidates,
            _context.Localization.GetString("SpaceRelationDialog.Title"),
            _context.Localization.GetString("SpaceRelationDialog.Target"),
            _context.Localization,
            _context.Theme);
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            await _context.SpaceService.AddSemanticRelationAsync(_activeSpaceId.Value, dlg.TargetId, dlg.RelationLabel);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task RefreshCodebaseFoldersAsync()
    {
        var allLinks = await _context.FileLinks.ListAllAsync();
        var dirs = allLinks
            .Where(f => f.IsDirectory)
            .GroupBy(f => f.OriginalPath, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(f => f.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var prevPath = (_cmbRepoFolders.SelectedItem as RepoFolderChoice)?.RootPath;

        _suppressRepoSelection = true;
        try
        {
            _cmbRepoFolders.Properties.Items.Clear();
            foreach (var d in dirs)
            {
                _cmbRepoFolders.Properties.Items.Add(new RepoFolderChoice(d.OriginalPath, $"{d.DisplayName}  ({d.OriginalPath})"));
            }

            if (dirs.Count > 0)
            {
                var idx = prevPath is not null
                    ? dirs.FindIndex(d => string.Equals(d.OriginalPath, prevPath, StringComparison.OrdinalIgnoreCase))
                    : 0;
                _cmbRepoFolders.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressRepoSelection = false;
        }

        LoadSelectedRepoTree();
    }

    private void LoadSelectedRepoTree()
    {
        _lstCodeTree.Items.Clear();
        _codeEntries = [];
        _selectedCodeEntry = null;
        _btnCreateLinkedTask.Enabled = false;
        _btnInsertRef.Enabled = false;
        RenderCodeSymbols([]);

        if (_cmbRepoFolders.SelectedItem is not RepoFolderChoice choice)
        {
            _lblCodeHint.Visible = true;
            _lblCodePreviewMeta.Text = string.Empty;
            _rtfCodePreview.Text = string.Empty;
            return;
        }

        _lblCodeHint.Visible = false;
        _codeEntries = _context.CodebaseInspector.ScanDirectoryTree(choice.RootPath).ToList();
        foreach (var entry in _codeEntries)
        {
            _lstCodeTree.Items.Add(entry);
        }

        _lblCodePreviewMeta.Text = $"{choice.RootPath} ({_codeEntries.Count} entries)";
        _rtfCodePreview.Text = _codeEntries.Count == 0
            ? "No readable source files found in this folder."
            : "Select a file above to inspect its contents without modifying or copying it.";
    }

    private void OnDrawCodeTreeItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _codeEntries.Count)
        {
            return;
        }

        var entry = _codeEntries[e.Index];
        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;

        e.Cache.FillRectangle(selected ? p.CardHover : p.Canvas, e.Bounds);

        var indent = entry.Depth * 14 + 6;
        var glyph = entry.IsDirectory ? MicaGlyph.CodeRepo : MicaGlyph.FileCode;
        var iconColor = entry.IsDirectory ? p.Accent : (selected ? p.Accent : p.Muted);

        using (var icon = MicaIcons.Render(glyph, iconColor, 14, p.Accent))
        {
            e.Graphics.DrawImage(icon, e.Bounds.X + indent, e.Bounds.Y + (e.Bounds.Height - 14) / 2, 14, 14);
        }

        using var font = new Font("Segoe UI", 8.75f, entry.IsDirectory ? FontStyle.Bold : FontStyle.Regular);
        var textRect = new Rectangle(e.Bounds.X + indent + 20, e.Bounds.Y, Math.Max(40, e.Bounds.Width - indent - 26), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            entry.Name,
            font,
            textRect,
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        e.Handled = true;
    }

    private void PreviewSelectedCodeEntry()
    {
        if (_lstCodeTree.SelectedItem is not CodeTreeEntry entry)
        {
            return;
        }

        _selectedCodeEntry = entry;
        _btnCreateLinkedTask.Enabled = !entry.IsDirectory;
        _btnInsertRef.Enabled = !entry.IsDirectory && _selectedItem is not null && !_selectedItem.IsDeleted;

        if (entry.IsDirectory)
        {
            _lblCodePreviewMeta.Text = $"{entry.RelativePath}/";
            RenderCodeSymbols([]);
            _rtfCodePreview.Text = $"Directory: {entry.FullPath}";
            return;
        }

        PreviewFileFromPath(entry.FullPath);
    }

    public void FocusCodeFile(string filePath, int? lineNumber = null)
    {
        _tabs.SelectedTabPage = _tabCodebase;

        for (var i = 0; i < _cmbRepoFolders.Properties.Items.Count; i++)
        {
            if (_cmbRepoFolders.Properties.Items[i] is RepoFolderChoice choice &&
                filePath.StartsWith(choice.RootPath, StringComparison.OrdinalIgnoreCase))
            {
                if (_cmbRepoFolders.SelectedIndex != i)
                {
                    _cmbRepoFolders.SelectedIndex = i;
                }
                break;
            }
        }

        var idx = _codeEntries.FindIndex(e => string.Equals(e.FullPath, filePath, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0)
        {
            _lstCodeTree.SelectedIndex = idx;
            _lstCodeTree.MakeItemVisible(idx);
        }
        else if (File.Exists(filePath))
        {
            PreviewFileFromPath(filePath);
        }

        if (lineNumber.HasValue)
        {
            JumpToCodeLine(lineNumber.Value);
        }
    }

    private void PreviewFileFromPath(string filePath)
    {
        var preview = _context.CodebaseInspector.ReadCodePreview(filePath);
        if (preview.IsBinary)
        {
            _lblCodePreviewMeta.Text = $"{preview.FileName} · Binary";
            RenderCodeSymbols([]);
            _rtfCodePreview.Text = "Binary file preview is skipped. Use 'VS Code' or 'Open' to launch externally.";
            return;
        }

        var symbols = _context.CodebaseInspector.ExtractSymbols(preview);
        RenderCodeSymbols(symbols);
        var symSuffix = symbols.Count > 0 ? $" · {symbols.Count} {_context.Localization.GetString("Code.Symbols")}" : string.Empty;
        var truncSuffix = preview.IsTruncated ? " (400 lines)" : string.Empty;
        _lblCodePreviewMeta.Text = $"{preview.FileName} · {preview.Language} · {preview.TotalLineCount}L{symSuffix}{truncSuffix}";
        _rtfCodePreview.Rtf = MarkdownRtfRenderer.RenderSyntaxRtf(preview.Lines, _context.Theme.Current);
    }

    private void RenderCodeSymbols(IReadOnlyList<CodeSymbolEntry> symbols)
    {
        _currentSymbols = symbols;
        _codeSymbolsPanel.SuspendLayout();
        try
        {
            foreach (Control ctrl in _codeSymbolsPanel.Controls)
            {
                ctrl.Dispose();
            }

            _codeSymbolsPanel.Controls.Clear();
            if (symbols.Count == 0)
            {
                _codeSymbolsPanel.Visible = false;
                return;
            }

            var p = _context.Theme.Current;
            _codeSymbolsPanel.Visible = true;
            foreach (var sym in symbols.Take(10))
            {
                var lineNo = sym.LineNumber;
                var chip = new Label
                {
                    AutoSize = true,
                    Text = $"{sym.Kind} {sym.Name} :{lineNo}",
                    Font = new Font("Segoe UI Semibold", 7.75f),
                    ForeColor = p.Accent,
                    BackColor = p.Card,
                    Padding = new Padding(6, 2, 6, 2),
                    Margin = new Padding(0, 0, 5, 4),
                    Cursor = Cursors.Hand
                };
                chip.Click += (_, _) => JumpToCodeLine(lineNo);
                _codeSymbolsPanel.Controls.Add(chip);
            }
        }
        finally
        {
            _codeSymbolsPanel.ResumeLayout();
        }
    }

    private void JumpToCodeLine(int lineNumber)
    {
        var lines = _rtfCodePreview.Lines;
        if (lines.Length == 0)
        {
            return;
        }

        var targetLine = Math.Clamp(lineNumber - 1, 0, lines.Length - 1);
        var charIdx = _rtfCodePreview.GetFirstCharIndexFromLine(targetLine);
        if (charIdx >= 0)
        {
            _rtfCodePreview.SelectionStart = charIdx;
            _rtfCodePreview.SelectionLength = lines[targetLine].Length;
            _rtfCodePreview.ScrollToCaret();
            _rtfCodePreview.Focus();
        }
    }

    private async Task AttachCodeFolderAsync()
    {
        using var dlg = new FolderBrowserDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            return;
        }

        try
        {
            await _context.FileLinkService.AttachPhysicalPathAsync(dlg.SelectedPath, _selectedItem?.Id, _activeSpaceId);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private void OpenCurrentCodeInVsCode()
    {
        var target = _selectedCodeEntry?.FullPath
            ?? (_cmbRepoFolders.SelectedItem as RepoFolderChoice)?.RootPath;
        if (string.IsNullOrWhiteSpace(target))
        {
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Code.OpenVsCode"), "Attach a project folder first.");
            return;
        }

        if (!CodebaseInspectorService.TryOpenInVsCode(target, out var msg))
        {
            MicaDialogs.ShowWarning(this, _context.Localization.GetString("Code.OpenVsCode"), msg);
        }
    }

    private void CreateLinkedTaskFromSelectedCodeFile()
    {
        if (_selectedCodeEntry is null || _selectedCodeEntry.IsDirectory)
        {
            return;
        }

        CreateTaskForFileRequested?.Invoke(this, _selectedCodeEntry.FullPath);
    }

    private async Task RunDevPlanAiAsync()
    {
        var codeSummary = _codeEntries.Count == 0
            ? "No codebase folder linked yet."
            : string.Join(", ", _codeEntries.Where(e => !e.IsDirectory).Take(25).Select(e => e.RelativePath));

        var prompt =
            $"Analyze the current workspace items, relations, and linked codebase files ({codeSummary}). " +
            "Propose a structured developer action plan with concrete next tasks and suggest tags or architectural links.";

        await ExecuteAiBusyAsync(async () =>
        {
            var response = await _context.AiService.AskWorkspaceAsync(
                _context.Preferences.AiProvider,
                prompt,
                _activeSpaceId,
                _context.Preferences.AiModel,
                _context.Preferences.AiCustomEndpoint);

            _memoAiOutput.Text = response.Content;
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

            _memoAiOutput.Text = response.Content;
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

            _memoAiOutput.Text = response.Content;
            PopulateSuggestedTags(response);
        });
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
            _memoAiOutput.Text += $"{Environment.NewLine}{Environment.NewLine}Suggested relations: {string.Join(", ", response.SuggestedRelations)}";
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

    private static Panel WrapCard(LabelControl header, Control list, Control footerRow)
    {
        var card = new Panel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            Padding = new Padding(10),
            Margin = new Padding(0, 0, 0, 10)
        };
        var inner = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 3 };
        inner.Controls.Add(header, 0, 0);
        inner.Controls.Add(list, 0, 1);
        inner.Controls.Add(footerRow, 0, 2);
        card.Controls.Add(inner);
        return card;
    }

    private static LabelControl CreateSectionHeader()
    {
        var lbl = new LabelControl { Margin = new Padding(0, 0, 0, 6) };
        lbl.Appearance.Font = new Font("Segoe UI Semibold", 8.75f);
        return lbl;
    }

    private static FlowLayoutPanel WrapRow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 6, 0, 0) };
        panel.Controls.AddRange(controls);
        return panel;
    }
}
