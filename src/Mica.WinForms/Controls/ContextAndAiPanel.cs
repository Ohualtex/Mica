using System.Diagnostics;
using System.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraTab;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.WinForms.Dialogs;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Controls;

/// <summary>
/// Collapsible right-hand inspector providing space memberships, physical file links, semantic relations, BYOK AI, and activity logs.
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

    private sealed record RelationDisplay(ItemRelation Relation, string Summary)
    {
        public override string ToString() => Summary;
    }

    private readonly WorkspaceShellContext _context;
    private readonly XtraTabControl _tabs;
    private readonly XtraTabPage _tabContext;
    private readonly XtraTabPage _tabAi;
    private readonly XtraTabPage _tabLogs;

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

    private readonly LabelControl _lblAiHint;
    private readonly SimpleButton _btnSummarize;
    private readonly SimpleButton _btnSuggestTags;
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

        _tabs = new XtraTabControl { Dock = DockStyle.Fill };
        _tabContext = new XtraTabPage();
        _tabAi = new XtraTabPage();
        _tabLogs = new XtraTabPage();

        // --- Tab 1: Context & Files ---
        var ctxLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            ColumnCount = 1,
            RowCount = 9
        };
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 28f));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 38f));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 34f));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblSpacesCap = CreateSectionHeader();
        _lstSpaces = new ListBoxControl { Dock = DockStyle.Fill };
        _cmbAvailableSpaces = new ComboBoxEdit { Width = 140 };
        _cmbAvailableSpaces.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _btnAssignSpace = new SimpleButton { Size = new Size(95, 26) };
        _btnRemoveSpace = new SimpleButton { Size = new Size(78, 26) };
        _btnAssignSpace.Click += async (_, _) => await AssignSpaceAsync();
        _btnRemoveSpace.Click += async (_, _) => await RemoveSpaceAsync();
        var spaceBtnRow = WrapRow(_cmbAvailableSpaces, _btnAssignSpace, _btnRemoveSpace);

        _lblFilesCap = CreateSectionHeader();
        _lstFiles = new ListBoxControl { Dock = DockStyle.Fill };
        _btnAttachFile = new SimpleButton { Size = new Size(85, 26) };
        _btnOpenFile = new SimpleButton { Size = new Size(60, 26) };
        _btnRelinkFile = new SimpleButton { Size = new Size(80, 26) };
        _btnVerifyLinks = new SimpleButton { Size = new Size(90, 26) };
        _btnAttachFile.Click += async (_, _) => await AttachFileToCurrentItemAsync();
        _btnOpenFile.Click += (_, _) => OpenSelectedFile();
        _btnRelinkFile.Click += async (_, _) => await RelinkSelectedFileAsync();
        _btnVerifyLinks.Click += async (_, _) => await VerifyAllLinksAsync();
        var fileBtnRow = WrapRow(_btnAttachFile, _btnOpenFile, _btnRelinkFile, _btnVerifyLinks);

        _lblRelationsCap = CreateSectionHeader();
        _lstRelations = new ListBoxControl { Dock = DockStyle.Fill };
        _btnAddRelation = new SimpleButton { Size = new Size(105, 26) };
        _btnAddRelation.Click += async (_, _) => await AddRelationAsync();
        var relBtnRow = WrapRow(_btnAddRelation);

        ctxLayout.Controls.Add(_lblSpacesCap, 0, 0);
        ctxLayout.Controls.Add(_lstSpaces, 0, 1);
        ctxLayout.Controls.Add(spaceBtnRow, 0, 2);
        ctxLayout.Controls.Add(_lblFilesCap, 0, 3);
        ctxLayout.Controls.Add(_lstFiles, 0, 4);
        ctxLayout.Controls.Add(fileBtnRow, 0, 5);
        ctxLayout.Controls.Add(_lblRelationsCap, 0, 6);
        ctxLayout.Controls.Add(_lstRelations, 0, 7);
        ctxLayout.Controls.Add(relBtnRow, 0, 8);
        _tabContext.Controls.Add(ctxLayout);

        // --- Tab 2: AI Assistant (BYOK) ---
        var aiLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            ColumnCount = 1,
            RowCount = 6
        };
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 55f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblAiHint = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill };
        _btnSummarize = new SimpleButton { Size = new Size(125, 28) };
        _btnSuggestTags = new SimpleButton { Size = new Size(125, 28) };
        _btnSummarize.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.Summarize);
        _btnSuggestTags.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.SuggestMetadata);
        var aiActionRow = WrapRow(_btnSummarize, _btnSuggestTags);

        _txtAskPrompt = new TextEdit { Dock = DockStyle.Fill };
        _btnAskWorkspace = new SimpleButton { Size = new Size(115, 26) };
        _btnAskWorkspace.Click += async (_, _) => await AskWorkspaceAsync();
        var askRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        askRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        askRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        askRow.Controls.Add(_txtAskPrompt, 0, 0);
        askRow.Controls.Add(_btnAskWorkspace, 1, 0);

        _memoAiOutput = new MemoEdit { Dock = DockStyle.Fill };
        _memoAiOutput.Properties.ReadOnly = true;

        _chkSuggestedTags = new CheckedListBoxControl { Dock = DockStyle.Fill };
        _btnApplyTags = new SimpleButton { Dock = DockStyle.Right, Size = new Size(155, 28), Enabled = false };
        _btnApplyTags.Click += async (_, _) => await ApplySelectedTagsAsync();

        aiLayout.Controls.Add(_lblAiHint, 0, 0);
        aiLayout.Controls.Add(aiActionRow, 0, 1);
        aiLayout.Controls.Add(askRow, 0, 2);
        aiLayout.Controls.Add(_memoAiOutput, 0, 3);
        aiLayout.Controls.Add(_chkSuggestedTags, 0, 4);
        aiLayout.Controls.Add(_btnApplyTags, 0, 5);
        _tabAi.Controls.Add(aiLayout);

        // --- Tab 3: Activity Log ---
        _lstActivityLogs = new ListBoxControl { Dock = DockStyle.Fill };
        _tabLogs.Controls.Add(_lstActivityLogs);

        _tabs.TabPages.AddRange([_tabContext, _tabAi, _tabLogs]);
        Controls.Add(_tabs);
    }

    public event EventHandler? WorkspaceMutated;

    public async Task RefreshAsync(WorkspaceItem? selectedItem, Guid? activeSpaceId)
    {
        _selectedItem = selectedItem;
        _activeSpaceId = activeSpaceId;

        var allSpaces = await _context.Spaces.ListAllAsync();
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
                _lstRelations.Items.Add(new RelationDisplay(outRel, $"→ [{outRel.RelationLabel}] {targetName}"));
            }

            foreach (var inRel in selectedItem.IncomingRelations)
            {
                var srcName = inRel.SourceItem?.Title ?? inRel.SourceItemId.ToString();
                _lstRelations.Items.Add(new RelationDisplay(inRel, $"← [{inRel.RelationLabel}] {srcName}"));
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
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        _tabContext.Text = loc.GetString("Panel.ContextTab");
        _tabAi.Text = loc.GetString("Panel.AiTab");
        _tabLogs.Text = loc.GetString("Panel.ActivityTab");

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

        _lblAiHint.Text = loc.GetString("Ai.NoKeyHint");
        _btnSummarize.Text = loc.GetString("Ai.Summarize");
        _btnSuggestTags.Text = loc.GetString("Ai.SuggestTags");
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
        var candidates = allItems.Where(i => i.Id != _selectedItem.Id).OrderBy(i => i.Title).ToList();
        if (candidates.Count == 0)
        {
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Panel.AddRelation"), "Create another item first to link.");
            return;
        }

        using var dlg = new LinkRelationDialog(candidates, _context.Localization);
        if (dlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            await _context.ItemService.AddRelationAsync(_selectedItem.Id, dlg.TargetItemId, dlg.RelationLabel);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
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

    private static LabelControl CreateSectionHeader()
    {
        var lbl = new LabelControl { Margin = new Padding(0, 4, 0, 2) };
        lbl.Appearance.Font = new Font("Segoe UI Semibold", 9f);
        return lbl;
    }

    private static FlowLayoutPanel WrapRow(params Control[] controls)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        panel.Controls.AddRange(controls);
        return panel;
    }
}
