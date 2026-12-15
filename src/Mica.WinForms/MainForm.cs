using System.Drawing;
using DevExpress.LookAndFeel;
using DevExpress.XtraEditors;
using DevExpress.XtraTreeList;
using DevExpress.XtraTreeList.Columns;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.WinForms.Controls;
using Mica.WinForms.Dialogs;
using Mica.WinForms.Infrastructure;
using Mica.WinForms.Views;

namespace Mica.WinForms;

/// <summary>
/// Primary DevExpress XtraForm hosting Mica's workspace navigator, polymorphic views, and collapsible Context/AI inspector.
/// </summary>
public sealed class MainForm : XtraForm
{
    private enum NavScope
    {
        AllItems = 0,
        Unassigned = 1,
        DetachedLinks = 2,
        Trash = 3,
        Space = 4
    }

    private sealed record NavFilterEntry(NavScope Scope, string Key, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed class SpaceFlatNode
    {
        public Guid Id { get; init; }
        public Guid? ParentSpaceId { get; init; }
        public string Name { get; init; } = string.Empty;
    }

    private readonly WorkspaceShellContext _context;

    private readonly TextEdit _txtSearch;
    private readonly SimpleButton _btnNewItem;
    private readonly SimpleButton _btnLinkFile;
    private readonly SimpleButton _btnLinkFolder;
    private readonly SimpleButton _btnImportMd;
    private readonly SimpleButton _btnViewEditor;
    private readonly SimpleButton _btnViewGrid;
    private readonly SimpleButton _btnViewBoard;
    private readonly SimpleButton _btnToggleContext;
    private readonly SimpleButton _btnSettings;

    private readonly SplitContainerControl _outerSplit;
    private readonly SplitContainerControl _centerSplit;
    private readonly ListBoxControl _navFilters;
    private readonly LabelControl _lblNavHeader;
    private readonly LabelControl _lblSpacesHeader;
    private readonly TreeList _spaceTree;
    private readonly SimpleButton _btnNewSpace;
    private readonly SimpleButton _btnNewSubspace;
    private readonly SimpleButton _btnRenameSpace;
    private readonly SimpleButton _btnDeleteSpace;

    private readonly PanelControl _viewHost;
    private readonly EditorViewControl _editorView;
    private readonly GridViewControl _gridView;
    private readonly BoardViewControl _boardView;
    private readonly ContextAndAiPanel _contextPanel;

    private NavScope _activeScope = NavScope.AllItems;
    private Guid? _activeSpaceId;
    private Guid? _selectedItemId;
    private WorkspaceViewMode _activeViewMode = WorkspaceViewMode.Editor;
    private bool _suppressNavEvents;

    public MainForm(WorkspaceShellContext context)
    {
        _context = context;

        Icon = WorkspaceShellContext.LoadAppIcon();
        Size = new Size(1380, 840);
        MinimumSize = new Size(1024, 660);
        StartPosition = FormStartPosition.CenterScreen;
        UserLookAndFeel.Default.SetSkinStyle(_context.Preferences.ThemeSkin);

        // --- Top Bar ---
        var topBar = new PanelControl
        {
            Dock = DockStyle.Top,
            Height = 52,
            Padding = new Padding(10, 8, 10, 8)
        };

        var topFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false
        };

        _txtSearch = new TextEdit { Width = 230, Margin = new Padding(0, 4, 8, 0) };
        _txtSearch.TextChanged += async (_, _) => await RefreshWorkspaceAsync();

        _btnNewItem = new SimpleButton { Size = new Size(125, 32), Margin = new Padding(0, 1, 6, 0) };
        _btnLinkFile = new SimpleButton { Size = new Size(125, 32), Margin = new Padding(0, 1, 6, 0) };
        _btnLinkFolder = new SimpleButton { Size = new Size(105, 32), Margin = new Padding(0, 1, 6, 0) };
        _btnImportMd = new SimpleButton { Size = new Size(125, 32), Margin = new Padding(0, 1, 14, 0) };

        _btnNewItem.Click += async (_, _) => await CreateNewItemAsync();
        _btnLinkFile.Click += async (_, _) => await LinkPhysicalFileAsync();
        _btnLinkFolder.Click += async (_, _) => await LinkPhysicalFolderAsync();
        _btnImportMd.Click += async (_, _) => await ImportMarkdownAsync();

        _btnViewEditor = new SimpleButton { Size = new Size(98, 32), Margin = new Padding(0, 1, 4, 0) };
        _btnViewGrid = new SimpleButton { Size = new Size(98, 32), Margin = new Padding(0, 1, 4, 0) };
        _btnViewBoard = new SimpleButton { Size = new Size(98, 32), Margin = new Padding(0, 1, 10, 0) };
        _btnViewEditor.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Editor);
        _btnViewGrid.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Grid);
        _btnViewBoard.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Board);

        topFlow.Controls.AddRange(new Control[]
        {
            _txtSearch, _btnNewItem, _btnLinkFile, _btnLinkFolder, _btnImportMd,
            _btnViewEditor, _btnViewGrid, _btnViewBoard
        });

        var rightTopFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        _btnSettings = new SimpleButton { Size = new Size(92, 32), Margin = new Padding(6, 1, 0, 0) };
        _btnToggleContext = new SimpleButton { Size = new Size(110, 32), Margin = new Padding(6, 1, 0, 0) };
        _btnSettings.Click += async (_, _) => await OpenSettingsAsync();
        _btnToggleContext.Click += (_, _) => ToggleContextPanel();
        rightTopFlow.Controls.Add(_btnSettings);
        rightTopFlow.Controls.Add(_btnToggleContext);

        topBar.Controls.Add(topFlow);
        topBar.Controls.Add(rightTopFlow);

        // --- Split Layout ---
        _outerSplit = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            SplitterPosition = 245,
            FixedPanel = SplitFixedPanel.Panel1
        };

        _centerSplit = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            FixedPanel = SplitFixedPanel.Panel2,
            SplitterPosition = 335
        };

        // --- Left Navigator ---
        var leftLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            ColumnCount = 1,
            RowCount = 5
        };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 125));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblNavHeader = CreateHeaderLabel();
        _navFilters = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 26 };

        _lblSpacesHeader = CreateHeaderLabel();
        _lblSpacesHeader.Padding = new Padding(0, 8, 0, 2);

        _spaceTree = new TreeList
        {
            Dock = DockStyle.Fill,
            KeyFieldName = nameof(SpaceFlatNode.Id),
            ParentFieldName = nameof(SpaceFlatNode.ParentSpaceId)
        };

        _navFilters.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressNavEvents || _navFilters.SelectedItem is not NavFilterEntry entry)
            {
                return;
            }

            _activeScope = entry.Scope;
            _activeSpaceId = null;
            _spaceTree.FocusedNode = null;
            await RefreshWorkspaceAsync();
        };
        _spaceTree.OptionsBehavior.Editable = false;
        _spaceTree.OptionsView.ShowColumns = false;
        _spaceTree.OptionsView.ShowIndicator = false;
        _spaceTree.Columns.Add(new TreeListColumn { FieldName = nameof(SpaceFlatNode.Name), Visible = true });
        _spaceTree.FocusedNodeChanged += async (_, _) =>
        {
            if (_suppressNavEvents || _spaceTree.FocusedNode is null)
            {
                return;
            }

            if (_spaceTree.GetDataRecordByNode(_spaceTree.FocusedNode) is SpaceFlatNode node)
            {
                _activeScope = NavScope.Space;
                _activeSpaceId = node.Id;
                _suppressNavEvents = true;
                _navFilters.SelectedIndex = -1;
                _suppressNavEvents = false;
                await RefreshWorkspaceAsync();
            }
        };

        var spaceActions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(0, 6, 0, 0) };
        _btnNewSpace = new SimpleButton { Size = new Size(106, 26) };
        _btnNewSubspace = new SimpleButton { Size = new Size(106, 26) };
        _btnRenameSpace = new SimpleButton { Size = new Size(106, 26) };
        _btnDeleteSpace = new SimpleButton { Size = new Size(106, 26) };

        _btnNewSpace.Click += async (_, _) => await CreateSpaceAsync(null);
        _btnNewSubspace.Click += async (_, _) => await CreateSpaceAsync(_activeSpaceId);
        _btnRenameSpace.Click += async (_, _) => await RenameSelectedSpaceAsync();
        _btnDeleteSpace.Click += async (_, _) => await DeleteSelectedSpaceAsync();
        spaceActions.Controls.AddRange(new Control[] { _btnNewSpace, _btnNewSubspace, _btnRenameSpace, _btnDeleteSpace });

        leftLayout.Controls.Add(_lblNavHeader, 0, 0);
        leftLayout.Controls.Add(_navFilters, 0, 1);
        leftLayout.Controls.Add(_lblSpacesHeader, 0, 2);
        leftLayout.Controls.Add(_spaceTree, 0, 3);
        leftLayout.Controls.Add(spaceActions, 0, 4);
        _outerSplit.Panel1.Controls.Add(leftLayout);

        // --- Center View Host ---
        _viewHost = new PanelControl { Dock = DockStyle.Fill, BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder };
        _editorView = new EditorViewControl();
        _gridView = new GridViewControl();
        _boardView = new BoardViewControl();

        WireViewEvents(_editorView);
        WireViewEvents(_gridView);
        WireViewEvents(_boardView);

        _editorView.CreateNoteRequested += async (_, _) => await CreateNewItemAsync();
        _editorView.LinkFileRequested += async (_, _) => await LinkPhysicalFileAsync();
        _editorView.SaveRequested += async (_, payload) => await SaveItemAsync(payload);
        _editorView.AddTagRequested += async (_, payload) => await AddTagAsync(payload.ItemId, payload.TagName);
        _editorView.RemoveTagRequested += async (_, payload) => await RemoveTagAsync(payload.ItemId, payload.TagId);
        _editorView.ExportMarkdownRequested += async (_, itemId) => await ExportItemMarkdownAsync(itemId);
        _editorView.DeleteRequested += async (_, payload) => await DeleteItemAsync(payload.ItemId, payload.Permanent);
        _editorView.RestoreRequested += async (_, itemId) => await RestoreItemAsync(itemId);

        _viewHost.Controls.Add(_editorView);
        _centerSplit.Panel1.Controls.Add(_viewHost);

        // --- Right Context & AI Panel ---
        _contextPanel = new ContextAndAiPanel(_context);
        _contextPanel.WorkspaceMutated += async (_, _) => await RefreshWorkspaceAsync();
        _centerSplit.Panel2.Controls.Add(_contextPanel);

        _outerSplit.Panel2.Controls.Add(_centerSplit);

        Controls.Add(_outerSplit);
        Controls.Add(topBar);

        _context.Localization.LanguageChanged += (_, _) => ApplyLocalization();
        ApplyLocalization();

        Load += async (_, _) =>
        {
            await _context.FileLinkService.VerifyAllLinksAsync();
            await RefreshWorkspaceAsync();
        };
    }

    private void WireViewEvents(IWorkspaceView view)
    {
        view.ItemSelected += async (_, itemId) =>
        {
            _selectedItemId = itemId;
            await BindSelectedItemDetailsAsync();
        };

        view.ItemActivated += async (_, itemId) =>
        {
            _selectedItemId = itemId;
            await SwitchViewAsync(WorkspaceViewMode.Editor);
        };
    }

    private async Task SwitchViewAsync(WorkspaceViewMode mode)
    {
        _activeViewMode = mode;
        IWorkspaceView targetView = mode switch
        {
            WorkspaceViewMode.Grid => _gridView,
            WorkspaceViewMode.Board => _boardView,
            _ => _editorView
        };

        _viewHost.Controls.Clear();
        _viewHost.Controls.Add(targetView.AsControl);
        await RefreshWorkspaceAsync();
    }

    private void ToggleContextPanel()
    {
        _centerSplit.PanelVisibility = _centerSplit.PanelVisibility == SplitPanelVisibility.Both
            ? SplitPanelVisibility.Panel1
            : SplitPanelVisibility.Both;
    }

    private async Task RefreshWorkspaceAsync()
    {
        await RefreshSpacesTreeAsync();

        var items = await QueryCurrentScopeItemsAsync();
        var query = _txtSearch.Text.Trim();
        if (!string.IsNullOrWhiteSpace(query))
        {
            items = items.Where(i =>
                i.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                i.ContentMarkdown.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        if (_selectedItemId.HasValue && items.All(i => i.Id != _selectedItemId.Value))
        {
            _selectedItemId = items.FirstOrDefault()?.Id;
        }
        else if (!_selectedItemId.HasValue && items.Count > 0)
        {
            _selectedItemId = items[0].Id;
        }

        var rows = items.Select(WorkspaceItemRow.FromEntity).ToList();
        var selectedDetailed = await LoadSelectedDetailedAsync();

        _editorView.SetTrashMode(_activeScope == NavScope.Trash);
        _editorView.ApplyLocalization(_context.Localization);

        IWorkspaceView activeView = _activeViewMode switch
        {
            WorkspaceViewMode.Grid => _gridView,
            WorkspaceViewMode.Board => _boardView,
            _ => _editorView
        };
        activeView.BindItems(rows, selectedDetailed);
        await _contextPanel.RefreshAsync(selectedDetailed, _activeSpaceId);
    }

    private async Task BindSelectedItemDetailsAsync()
    {
        var selectedDetailed = await LoadSelectedDetailedAsync();
        if (_activeViewMode == WorkspaceViewMode.Editor)
        {
            var items = await QueryCurrentScopeItemsAsync();
            _editorView.BindItems(items.Select(WorkspaceItemRow.FromEntity).ToList(), selectedDetailed);
        }

        await _contextPanel.RefreshAsync(selectedDetailed, _activeSpaceId);
    }

    private async Task<WorkspaceItem?> LoadSelectedDetailedAsync()
    {
        if (!_selectedItemId.HasValue)
        {
            return null;
        }

        return _activeScope == NavScope.Trash
            ? await _context.Items.GetByIdIncludingDeletedAsync(_selectedItemId.Value)
            : await _context.Items.GetDetailedByIdAsync(_selectedItemId.Value);
    }

    private async Task<IReadOnlyList<WorkspaceItem>> QueryCurrentScopeItemsAsync()
    {
        return _activeScope switch
        {
            NavScope.Unassigned => await _context.Items.GetUnassignedAsync(),
            NavScope.Trash => await _context.Items.ListDeletedAsync(),
            NavScope.DetachedLinks => await QueryItemsWithDetachedLinksAsync(),
            NavScope.Space when _activeSpaceId.HasValue => await _context.Items.GetBySpaceIdAsync(_activeSpaceId.Value),
            _ => await _context.Items.ListAllAsync()
        };
    }

    private async Task<IReadOnlyList<WorkspaceItem>> QueryItemsWithDetachedLinksAsync()
    {
        var detached = await _context.FileLinks.GetDetachedLinksAsync();
        var itemIds = detached.Select(d => d.WorkspaceItemId).Distinct().ToHashSet();
        var all = await _context.Items.ListAllAsync();
        return all.Where(i => itemIds.Contains(i.Id)).ToList();
    }

    private async Task RefreshSpacesTreeAsync()
    {
        var allSpaces = await _context.Spaces.ListAllAsync();
        var flatNodes = allSpaces
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(s => new SpaceFlatNode { Id = s.Id, ParentSpaceId = s.ParentSpaceId, Name = s.Name })
            .ToList();

        _suppressNavEvents = true;
        try
        {
            _spaceTree.DataSource = flatNodes;
            _spaceTree.ExpandAll();

            if (_activeSpaceId.HasValue)
            {
                var node = _spaceTree.FindNodeByKeyID(_activeSpaceId.Value);
                _spaceTree.FocusedNode = node;
            }
            else
            {
                _spaceTree.FocusedNode = null;
            }
        }
        finally
        {
            _suppressNavEvents = false;
        }

        var hasSpace = _activeScope == NavScope.Space && _activeSpaceId.HasValue;
        _btnNewSubspace.Enabled = hasSpace;
        _btnRenameSpace.Enabled = hasSpace;
        _btnDeleteSpace.Enabled = hasSpace;
    }

    private async Task CreateNewItemAsync()
    {
        try
        {
            var title = _context.Localization.CurrentLanguage == "tr" ? "Başlıksız Not" : "Untitled Note";
            var item = await _context.ItemService.CreateItemAsync(title, string.Empty, _activeSpaceId);
            _selectedItemId = item.Id;
            await SwitchViewAsync(WorkspaceViewMode.Editor);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task LinkPhysicalFileAsync()
    {
        using var dialog = new OpenFileDialog { Title = _context.Localization.GetString("Action.LinkFile") };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var link = await _context.FileLinkService.AttachPhysicalPathAsync(dialog.FileName, null, _activeSpaceId);
            _selectedItemId = link.WorkspaceItemId;
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task LinkPhysicalFolderAsync()
    {
        using var dialog = new FolderBrowserDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var link = await _context.FileLinkService.AttachPhysicalPathAsync(dialog.SelectedPath, null, _activeSpaceId);
            _selectedItemId = link.WorkspaceItemId;
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task ImportMarkdownAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Filter = "Markdown Files (*.md)|*.md|All Files (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var content = await File.ReadAllTextAsync(dialog.FileName);
            var fallbackTitle = Path.GetFileNameWithoutExtension(dialog.FileName);
            var imported = await _context.MarkdownImporter.ImportMarkdownTextAsync(content, fallbackTitle, _activeSpaceId);
            _selectedItemId = imported.Id;
            await SwitchViewAsync(WorkspaceViewMode.Editor);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task SaveItemAsync(
        (Guid ItemId, string Title, string Markdown, bool IsTask, WorkTaskStatus Status, WorkTaskPriority Priority, DateTime? DueDate) payload)
    {
        try
        {
            await _context.ItemService.UpdateContentAsync(payload.ItemId, payload.Title, payload.Markdown);
            await _context.ItemService.ConfigureTaskAsync(
                payload.ItemId,
                payload.IsTask,
                payload.Status,
                payload.Priority,
                payload.DueDate);
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task AddTagAsync(Guid itemId, string tagName)
    {
        try
        {
            await _context.ItemService.AddTagAsync(itemId, tagName);
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task RemoveTagAsync(Guid itemId, Guid tagId)
    {
        try
        {
            await _context.ItemService.RemoveTagAsync(itemId, tagId);
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task ExportItemMarkdownAsync(Guid itemId)
    {
        var detailed = await _context.Items.GetDetailedByIdAsync(itemId);
        if (detailed is null)
        {
            return;
        }

        using var saveDialog = new SaveFileDialog
        {
            Filter = "Markdown File (*.md)|*.md",
            FileName = $"{SanitizeFileName(detailed.Title)}.md"
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var tagNames = detailed.ItemTags.Where(t => t.Tag is not null).Select(t => t.Tag!.Name).ToList();
            var md = _context.MarkdownExporter.ExportItem(detailed, tagNames);
            await File.WriteAllTextAsync(saveDialog.FileName, md);
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Action.ExportMarkdown"), $"Exported to:\n{saveDialog.FileName}");
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task DeleteItemAsync(Guid itemId, bool permanent)
    {
        var prompt = permanent
            ? "Permanently delete this item? This cannot be undone."
            : "Move this item to Trash?";

        if (!MicaDialogs.Confirm(this, Text, prompt))
        {
            return;
        }

        try
        {
            if (permanent)
            {
                await _context.ItemService.PermanentlyDeleteItemAsync(itemId);
            }
            else
            {
                await _context.ItemService.SoftDeleteItemAsync(itemId);
            }

            _selectedItemId = null;
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task RestoreItemAsync(Guid itemId)
    {
        try
        {
            await _context.ItemService.RestoreItemAsync(itemId);
            _selectedItemId = null;
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task CreateSpaceAsync(Guid? parentSpaceId)
    {
        using var dialog = new SpaceEditDialog(_context.Localization);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var created = await _context.SpaceService.CreateSpaceAsync(dialog.SpaceName, parentSpaceId, dialog.SpaceDescription);
            _activeScope = NavScope.Space;
            _activeSpaceId = created.Id;
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task RenameSelectedSpaceAsync()
    {
        if (!_activeSpaceId.HasValue)
        {
            return;
        }

        var space = await _context.Spaces.GetByIdAsync(_activeSpaceId.Value);
        if (space is null)
        {
            return;
        }

        using var dialog = new SpaceEditDialog(_context.Localization, space.Name, space.Description, isRename: true);
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            await _context.SpaceService.RenameSpaceAsync(space.Id, dialog.SpaceName);
            await _context.SpaceService.UpdateAppearanceAsync(space.Id, dialog.SpaceDescription, space.ColorHex, space.IconKey);
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task DeleteSelectedSpaceAsync()
    {
        if (!_activeSpaceId.HasValue)
        {
            return;
        }

        try
        {
            var preview = await _context.SpaceService.BuildDeletePreviewAsync(_activeSpaceId.Value);
            var allSpaces = await _context.Spaces.ListAllAsync();
            var excluded = CollectDescendantIds(preview.SpaceId, allSpaces);
            var candidates = allSpaces.Where(s => !excluded.Contains(s.Id)).OrderBy(s => s.Name).ToList();

            using var dialog = new DeleteSpaceDialog(preview, candidates, _context.Localization);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            var plan = dialog.BuildPlan();
            await _context.SpaceService.DeleteSpaceWithPlanAsync(plan);
            _activeSpaceId = null;
            _activeScope = NavScope.AllItems;
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task OpenSettingsAsync()
    {
        using var dialog = new SettingsDialog(_context);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            UserLookAndFeel.Default.SetSkinStyle(_context.Preferences.ThemeSkin);
            ApplyLocalization();
            await RefreshWorkspaceAsync();
        }
    }

    private void ApplyLocalization()
    {
        var loc = _context.Localization;
        Text = loc.GetString("App.Title");

        _txtSearch.Properties.NullValuePrompt = loc.GetString("Action.SearchPlaceholder");
        _btnNewItem.Text = loc.GetString("Action.NewItem");
        _btnLinkFile.Text = loc.GetString("Action.LinkFile");
        _btnLinkFolder.Text = loc.GetString("Action.LinkFolder");
        _btnImportMd.Text = loc.GetString("Action.ImportMarkdown");
        _btnViewEditor.Text = loc.GetString("View.Editor");
        _btnViewGrid.Text = loc.GetString("View.Grid");
        _btnViewBoard.Text = loc.GetString("View.Board");
        _btnToggleContext.Text = loc.GetString("Action.ToggleContextPanel");
        _btnSettings.Text = loc.GetString("Action.Settings");

        _lblNavHeader.Text = loc.GetString("Nav.Workspace");
        _lblSpacesHeader.Text = loc.GetString("Nav.Spaces");
        _btnNewSpace.Text = loc.GetString("Action.NewSpace");
        _btnNewSubspace.Text = loc.GetString("Action.NewSubspace");
        _btnRenameSpace.Text = loc.GetString("Action.RenameSpace");
        _btnDeleteSpace.Text = loc.GetString("Action.DeleteSpace");

        _suppressNavEvents = true;
        try
        {
            var selectedScope = _activeScope;
            _navFilters.Items.Clear();
            _navFilters.Items.AddRange(new object[]
            {
                new NavFilterEntry(NavScope.AllItems, "Nav.AllItems", loc.GetString("Nav.AllItems")),
                new NavFilterEntry(NavScope.Unassigned, "Nav.Unassigned", loc.GetString("Nav.Unassigned")),
                new NavFilterEntry(NavScope.DetachedLinks, "Nav.DetachedLinks", loc.GetString("Nav.DetachedLinks")),
                new NavFilterEntry(NavScope.Trash, "Nav.Trash", loc.GetString("Nav.Trash"))
            });

            if (selectedScope != NavScope.Space)
            {
                var idx = _navFilters.Items.Cast<NavFilterEntry>().ToList().FindIndex(e => e.Scope == selectedScope);
                _navFilters.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressNavEvents = false;
        }

        _editorView.ApplyLocalization(loc);
        _gridView.ApplyLocalization(loc);
        _boardView.ApplyLocalization(loc);
        _contextPanel.ApplyLocalization(loc);
    }

    private static HashSet<Guid> CollectDescendantIds(Guid rootId, IReadOnlyList<Space> allSpaces)
    {
        var result = new HashSet<Guid> { rootId };
        var added = true;
        while (added)
        {
            added = false;
            foreach (var space in allSpaces)
            {
                if (space.ParentSpaceId.HasValue && result.Contains(space.ParentSpaceId.Value))
                {
                    if (result.Add(space.Id))
                    {
                        added = true;
                    }
                }
            }
        }

        return result;
    }

    private static LabelControl CreateHeaderLabel()
    {
        var lbl = new LabelControl();
        lbl.Appearance.Font = new Font("Segoe UI Semibold", 9.5f);
        return lbl;
    }

    private static string SanitizeFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(title.Select(c => invalid.Contains(c) ? '_' : c));
    }
}
