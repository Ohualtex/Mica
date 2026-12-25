using System.Drawing;
using DevExpress.Utils;
using DevExpress.XtraBars;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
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
/// Primary DevExpress XtraForm hosting Mica's tab strip, live-counted navigator, drag-drop TreeList, polymorphic views, and Context/AI inspector.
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

    private sealed record NavFilterEntry(NavScope Scope, string Key, string Label, int Count, bool IsWarning)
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
    private readonly ToolTip _toolTip = new();

    // Top Bar + Open Tabs
    private readonly Panel _topBar;
    private readonly Panel _topDivider;
    private readonly SimpleButton _btnToggleLeft;
    private readonly PictureBox _picBrandCrystal;
    private readonly LabelControl _lblBreadcrumb;
    private readonly FlowLayoutPanel _tabStrip;
    private readonly SimpleButton _btnSearchPill;
    private readonly SimpleButton _btnViewEditor;
    private readonly SimpleButton _btnViewGrid;
    private readonly SimpleButton _btnViewBoard;
    private readonly SimpleButton _btnToggleRight;
    private readonly SimpleButton _btnSettings;

    // Left Sidebar
    private readonly Panel _leftSidebar;
    private readonly Panel _leftDivider;
    private readonly Panel _leftIconsDivider;
    private readonly SimpleButton _btnMiniNewNote;
    private readonly SimpleButton _btnMiniNewSpace;
    private readonly SimpleButton _btnMiniLinkFile;
    private readonly SimpleButton _btnMiniVerifyLinks;
    private readonly SimpleButton _btnMiniImportMd;
    private readonly ListBoxControl _navFilters;
    private readonly Panel _spacesHeaderDivider;
    private readonly LabelControl _lblSpacesHeader;
    private readonly TreeList _spaceTree;
    private readonly Panel _leftFooterDivider;
    private readonly LabelControl _lblFooterBrand;
    private readonly SimpleButton _btnLangToggle;

    // Space Right-Click Popup Menu (DevExpress BarManager)
    private readonly BarManager _barManager;
    private readonly PopupMenu _spacePopupMenu;
    private readonly BarButtonItem _mnuNewRootSpace;
    private readonly BarButtonItem _mnuNewSubspace;
    private readonly BarButtonItem _mnuRenameSpace;
    private readonly BarButtonItem _mnuLinkSpaceRelation;
    private readonly BarButtonItem _mnuMoveToRoot;
    private readonly BarButtonItem _mnuDeleteSpace;

    // Center & Collapsible Right Inspector
    private readonly Panel _viewHost;
    private readonly EditorViewControl _editorView;
    private readonly GridViewControl _gridView;
    private readonly BoardViewControl _boardView;
    private readonly IWorkspaceView[] _allViews;

    private readonly Panel _rightDivider;
    private readonly Panel _rightInspectorHost;
    private readonly ContextAndAiPanel _contextPanel;

    private readonly List<Guid> _openTabIds = [];
    private readonly List<Guid> _backStack = [];
    private readonly List<Guid> _forwardStack = [];

    private NavScope _activeScope = NavScope.AllItems;
    private Guid? _activeSpaceId;
    private Guid? _selectedItemId;
    private WorkspaceViewMode _activeViewMode = WorkspaceViewMode.Editor;
    private bool _suppressNavEvents;
    private Guid? _contextMenuSpaceId;
    private Guid? _draggingSpaceId;
    private Point _treeDragStart;

    public MainForm(WorkspaceShellContext context)
    {
        _context = context;

        Icon = WorkspaceShellContext.LoadAppIcon();
        Size = new Size(1380, 840);
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        DragEnter += OnWorkspaceDragEnter;
        DragDrop += OnWorkspaceDragDrop;
        FormClosing += (_, _) => _editorView?.FlushPendingSave();

        // --- DevExpress BarManager for Space Context Menu ---
        _barManager = new BarManager { Form = this };
        _spacePopupMenu = new PopupMenu(_barManager);
        _mnuNewRootSpace = new BarButtonItem(_barManager, "New Space");
        _mnuNewSubspace = new BarButtonItem(_barManager, "New Subspace");
        _mnuRenameSpace = new BarButtonItem(_barManager, "Rename");
        _mnuLinkSpaceRelation = new BarButtonItem(_barManager, "Link Related Space");
        _mnuMoveToRoot = new BarButtonItem(_barManager, "Move to Top Level");
        _mnuDeleteSpace = new BarButtonItem(_barManager, "Delete Space");

        _mnuNewRootSpace.ItemClick += async (_, _) => await CreateSpaceAsync(null);
        _mnuNewSubspace.ItemClick += async (_, _) => await CreateSpaceAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuRenameSpace.ItemClick += async (_, _) => await RenameSpaceByIdAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuLinkSpaceRelation.ItemClick += async (_, _) => await LinkSpaceRelationByIdAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuMoveToRoot.ItemClick += async (_, _) => await MoveSpaceToRootAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuDeleteSpace.ItemClick += async (_, _) => await DeleteSpaceByIdAsync(_contextMenuSpaceId ?? _activeSpaceId);

        _spacePopupMenu.AddItems([_mnuNewRootSpace, _mnuNewSubspace, _mnuRenameSpace, _mnuLinkSpaceRelation, _mnuMoveToRoot, _mnuDeleteSpace]);

        // --- 44px Minimal Top Bar with Open Tabs ---
        _topBar = new Panel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(10, 5, 10, 5) };
        _topDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var topLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 2, 0, 0)
        };
        _btnToggleLeft = CreateTopIconButton(28, 28);
        _btnToggleLeft.Click += (_, _) => ToggleLeftSidebar();

        _picBrandCrystal = new PictureBox
        {
            Size = new Size(18, 28),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Margin = new Padding(6, 0, 4, 0)
        };
        _lblBreadcrumb = new LabelControl { Text = "All Items", Margin = new Padding(2, 6, 8, 0) };
        _lblBreadcrumb.Appearance.Font = new Font("Segoe UI Semibold", 9f);

        _tabStrip = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(4, 0, 0, 0)
        };

        topLeft.Controls.AddRange(new Control[] { _btnToggleLeft, _picBrandCrystal, _lblBreadcrumb, _tabStrip });

        var topRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 2, 0, 0)
        };

        _btnSearchPill = new SimpleButton { Size = new Size(205, 28), Margin = new Padding(0, 0, 10, 0), ImageToTextAlignment = ImageAlignToText.LeftCenter };
        _btnSearchPill.Appearance.Font = new Font("Segoe UI", 8.5f);
        _btnSearchPill.Appearance.TextOptions.HAlignment = HorzAlignment.Near;
        _btnSearchPill.Click += async (_, _) => await OpenQuickSwitcherAsync();

        _btnViewEditor = CreateTopIconButton(28, 28);
        _btnViewGrid = CreateTopIconButton(28, 28);
        _btnViewBoard = CreateTopIconButton(28, 28);
        _btnViewEditor.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Editor);
        _btnViewGrid.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Grid);
        _btnViewBoard.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Board);

        _btnToggleRight = CreateTopIconButton(28, 28);
        _btnToggleRight.Margin = new Padding(8, 0, 4, 0);
        _btnToggleRight.Click += (_, _) => ToggleRightInspector();

        _btnSettings = CreateTopIconButton(28, 28);
        _btnSettings.Click += async (_, _) => await OpenSettingsAsync();

        topRight.Controls.AddRange(new Control[]
        {
            _btnSearchPill, _btnViewEditor, _btnViewGrid, _btnViewBoard, _btnToggleRight, _btnSettings
        });

        _topBar.Controls.Add(topLeft);
        _topBar.Controls.Add(topRight);

        // --- 236px Calm Left Sidebar ---
        _leftSidebar = new Panel { Dock = DockStyle.Left, Width = 236, Padding = new Padding(10, 8, 10, 8) };
        _leftDivider = new Panel { Dock = DockStyle.Left, Width = 1 };

        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 7 };
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 9));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 122));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 9));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var miniIconBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        _btnMiniNewNote = CreateTopIconButton(30, 28);
        _btnMiniNewSpace = CreateTopIconButton(30, 28);
        _btnMiniLinkFile = CreateTopIconButton(30, 28);
        _btnMiniVerifyLinks = CreateTopIconButton(30, 28);
        _btnMiniImportMd = CreateTopIconButton(30, 28);

        _btnMiniNewNote.Click += async (_, _) => await CreateNewItemAsync();
        _btnMiniNewSpace.Click += async (_, _) => await CreateSpaceAsync(null);
        _btnMiniLinkFile.Click += async (_, _) => await LinkPhysicalFileAsync();
        _btnMiniVerifyLinks.Click += async (_, _) => await VerifyAllLinksAsync();
        _btnMiniImportMd.Click += async (_, _) => await ImportMarkdownAsync();
        miniIconBar.Controls.AddRange(new Control[]
        {
            _btnMiniNewNote, _btnMiniNewSpace, _btnMiniLinkFile, _btnMiniVerifyLinks, _btnMiniImportMd
        });

        _leftIconsDivider = new Panel { Dock = DockStyle.Top, Height = 1, Margin = new Padding(0, 4, 0, 4) };

        _navFilters = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 28, BorderStyle = BorderStyles.NoBorder };
        _navFilters.DrawItem += OnDrawNavFilterItem;

        var spacesHeaderHost = new Panel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(2, 6, 2, 4) };
        _spacesHeaderDivider = new Panel { Dock = DockStyle.Top, Height = 1 };
        _lblSpacesHeader = new LabelControl { Dock = DockStyle.Bottom, Padding = new Padding(2, 8, 0, 2) };
        _lblSpacesHeader.Appearance.Font = new Font("Segoe UI Semibold", 8f);
        spacesHeaderHost.Controls.Add(_lblSpacesHeader);
        spacesHeaderHost.Controls.Add(_spacesHeaderDivider);

        _spaceTree = new TreeList
        {
            Dock = DockStyle.Fill,
            AllowDrop = true,
            KeyFieldName = nameof(SpaceFlatNode.Id),
            ParentFieldName = nameof(SpaceFlatNode.ParentSpaceId)
        };
        _spaceTree.OptionsBehavior.Editable = false;
        _spaceTree.OptionsView.ShowColumns = false;
        _spaceTree.OptionsView.ShowIndicator = false;
        _spaceTree.RowHeight = 26;
        _spaceTree.Columns.Add(new TreeListColumn { FieldName = nameof(SpaceFlatNode.Name), Visible = true });

        _navFilters.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressNavEvents || _navFilters.SelectedItem is not NavFilterEntry entry)
            {
                return;
            }

            _editorView?.FlushPendingSave();
            _activeScope = entry.Scope;
            _activeSpaceId = null;
            _spaceTree.FocusedNode = null;
            await RefreshWorkspaceAsync();
        };

        _spaceTree.FocusedNodeChanged += async (_, _) =>
        {
            if (_suppressNavEvents || _spaceTree.FocusedNode is null)
            {
                return;
            }

            if (_spaceTree.GetDataRecordByNode(_spaceTree.FocusedNode) is SpaceFlatNode node)
            {
                _editorView?.FlushPendingSave();
                _activeScope = NavScope.Space;
                _activeSpaceId = node.Id;
                _suppressNavEvents = true;
                _navFilters.SelectedIndex = -1;
                _suppressNavEvents = false;
                await RefreshWorkspaceAsync();
            }
        };

        // Space Tree Drag-and-Drop Reparenting
        _spaceTree.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            var hit = _spaceTree.CalcHitInfo(e.Location);
            if (hit.Node is not null && _spaceTree.GetDataRecordByNode(hit.Node) is SpaceFlatNode node)
            {
                _draggingSpaceId = node.Id;
                _treeDragStart = e.Location;
            }
            else
            {
                _draggingSpaceId = null;
            }
        };

        _spaceTree.MouseMove += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && _draggingSpaceId.HasValue &&
                (Math.Abs(e.X - _treeDragStart.X) > 6 || Math.Abs(e.Y - _treeDragStart.Y) > 6))
            {
                _spaceTree.DoDragDrop(_draggingSpaceId.Value, DragDropEffects.Move);
                _draggingSpaceId = null;
            }
        };

        _spaceTree.DragOver += (_, e) =>
        {
            e.Effect = e.Data?.GetDataPresent(typeof(Guid)) == true ? DragDropEffects.Move : DragDropEffects.None;
        };

        _spaceTree.DragDrop += async (_, e) =>
        {
            if (e.Data?.GetData(typeof(Guid)) is not Guid sourceId)
            {
                return;
            }

            var clientPt = _spaceTree.PointToClient(new Point(e.X, e.Y));
            var hit = _spaceTree.CalcHitInfo(clientPt);
            Guid? targetParentId = hit.Node is not null && _spaceTree.GetDataRecordByNode(hit.Node) is SpaceFlatNode targetNode
                ? targetNode.Id
                : null;

            if (targetParentId == sourceId)
            {
                return;
            }

            try
            {
                await _context.SpaceService.MoveSpaceAsync(sourceId, targetParentId);
                await RefreshWorkspaceAsync();
            }
            catch (Exception ex)
            {
                MicaDialogs.ShowWarning(this, Text, ex.Message);
            }
        };

        _spaceTree.MouseUp += (_, e) =>
        {
            if (e.Button != MouseButtons.Right)
            {
                return;
            }

            var hit = _spaceTree.CalcHitInfo(e.Location);
            if (hit.Node is not null && _spaceTree.GetDataRecordByNode(hit.Node) is SpaceFlatNode node)
            {
                _spaceTree.FocusedNode = hit.Node;
                _contextMenuSpaceId = node.Id;
                _mnuNewSubspace.Enabled = true;
                _mnuRenameSpace.Enabled = true;
                _mnuLinkSpaceRelation.Enabled = true;
                _mnuMoveToRoot.Enabled = node.ParentSpaceId.HasValue;
                _mnuDeleteSpace.Enabled = true;
            }
            else
            {
                _contextMenuSpaceId = null;
                _mnuNewSubspace.Enabled = false;
                _mnuRenameSpace.Enabled = false;
                _mnuLinkSpaceRelation.Enabled = false;
                _mnuMoveToRoot.Enabled = false;
                _mnuDeleteSpace.Enabled = false;
            }

            _spacePopupMenu.ShowPopup(_spaceTree.PointToScreen(e.Location));
        };

        _leftFooterDivider = new Panel { Dock = DockStyle.Top, Height = 1, Margin = new Padding(0, 4, 0, 4) };
        var footerRow = new Panel { Dock = DockStyle.Fill, Height = 26 };
        _lblFooterBrand = new LabelControl { Dock = DockStyle.Left, Text = "Mica Workspace", Padding = new Padding(2, 5, 0, 0) };
        _lblFooterBrand.Appearance.Font = new Font("Segoe UI", 8f);
        _btnLangToggle = new SimpleButton { Dock = DockStyle.Right, Size = new Size(46, 22), Text = "EN" };
        _btnLangToggle.Appearance.Font = new Font("Segoe UI Semibold", 7.5f);
        _btnLangToggle.Click += (_, _) =>
        {
            var next = _context.Localization.CurrentLanguage == "en" ? "tr" : "en";
            _context.Preferences.Language = next;
            _context.Preferences.Save();
            _context.Localization.SetLanguage(next);
        };
        footerRow.Controls.Add(_lblFooterBrand);
        footerRow.Controls.Add(_btnLangToggle);

        leftLayout.Controls.Add(miniIconBar, 0, 0);
        leftLayout.Controls.Add(_leftIconsDivider, 0, 1);
        leftLayout.Controls.Add(_navFilters, 0, 2);
        leftLayout.Controls.Add(spacesHeaderHost, 0, 3);
        leftLayout.Controls.Add(_spaceTree, 0, 4);
        leftLayout.Controls.Add(_leftFooterDivider, 0, 5);
        leftLayout.Controls.Add(footerRow, 0, 6);
        _leftSidebar.Controls.Add(leftLayout);

        // --- Center View Host ---
        _viewHost = new Panel { Dock = DockStyle.Fill };
        _editorView = new EditorViewControl();
        _gridView = new GridViewControl();
        _boardView = new BoardViewControl();
        _allViews = [_editorView, _gridView, _boardView];

        foreach (var v in _allViews)
        {
            WireViewEvents(v);
        }

        _editorView.CreateNoteRequested += async (_, _) => await CreateNewItemAsync();
        _editorView.LinkFileRequested += async (_, _) => await LinkPhysicalFileAsync();
        _editorView.ImportMarkdownRequested += async (_, _) => await ImportMarkdownAsync();
        _editorView.QuickSwitchRequested += async (_, _) => await OpenQuickSwitcherAsync();
        _editorView.SaveRequested += async (_, payload) => await SaveItemAsync(payload);
        _editorView.AddTagRequested += async (_, payload) => await AddTagAsync(payload.ItemId, payload.TagName);
        _editorView.RemoveTagRequested += async (_, payload) => await RemoveTagAsync(payload.ItemId, payload.TagId);
        _editorView.ExportMarkdownRequested += async (_, itemId) => await ExportItemMarkdownAsync(itemId);
        _editorView.DeleteRequested += async (_, payload) => await DeleteItemAsync(payload.ItemId, payload.Permanent);
        _editorView.RestoreRequested += async (_, itemId) => await RestoreItemAsync(itemId);
        _editorView.RelinkFileRequested += async (_, link) => await RelinkFileDirectlyAsync(link);

        _viewHost.Controls.Add(_editorView);

        // --- Right Collapsible Inspector (HIDDEN BY DEFAULT!) ---
        _rightDivider = new Panel { Dock = DockStyle.Right, Width = 1, Visible = false };
        _rightInspectorHost = new Panel { Dock = DockStyle.Right, Width = 350, Visible = false };
        _contextPanel = new ContextAndAiPanel(_context);
        _contextPanel.WorkspaceMutated += async (_, _) => await RefreshWorkspaceAsync();
        _contextPanel.ItemNavigationRequested += async (_, targetItemId) =>
        {
            await NavigateToItemAsync(targetItemId, recordHistory: true);
        };
        _contextPanel.SpaceNavigationRequested += async (_, targetSpaceId) =>
        {
            _editorView.FlushPendingSave();
            _activeScope = NavScope.Space;
            _activeSpaceId = targetSpaceId;
            await RefreshWorkspaceAsync();
        };
        _rightInspectorHost.Controls.Add(_contextPanel);

        Controls.Add(_viewHost);
        Controls.Add(_rightDivider);
        Controls.Add(_rightInspectorHost);
        Controls.Add(_leftDivider);
        Controls.Add(_leftSidebar);
        Controls.Add(_topDivider);
        Controls.Add(_topBar);

        _context.Localization.LanguageChanged += (_, _) => ApplyLocalization();
        _context.Theme.ThemeChanged += (_, _) => ApplyTheme();

        ApplyTheme();
        ApplyLocalization();

        Load += async (_, _) =>
        {
            await _context.FileLinkService.VerifyAllLinksAsync();
            await RefreshWorkspaceAsync();
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.K))
        {
            _ = OpenQuickSwitcherAsync();
            return true;
        }

        if (keyData == (Keys.Control | Keys.N))
        {
            _ = CreateNewItemAsync();
            return true;
        }

        if (keyData == (Keys.Control | Keys.O))
        {
            _ = LinkPhysicalFileAsync();
            return true;
        }

        if (keyData == (Keys.Control | Keys.I))
        {
            _ = ImportMarkdownAsync();
            return true;
        }

        if (keyData == (Keys.Control | Keys.S) && _activeViewMode == WorkspaceViewMode.Editor)
        {
            _editorView.SaveCurrent();
            return true;
        }

        if (keyData == (Keys.Control | Keys.OemPipe))
        {
            ToggleLeftSidebar();
            return true;
        }

        if (keyData == (Keys.Alt | Keys.Left))
        {
            _ = NavigateHistoryAsync(back: true);
            return true;
        }

        if (keyData == (Keys.Alt | Keys.Right))
        {
            _ = NavigateHistoryAsync(back: false);
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void OnWorkspaceDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
        {
            e.Effect = DragDropEffects.Link;
        }
    }

    private async void OnWorkspaceDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] paths || paths.Length == 0)
        {
            return;
        }

        try
        {
            Guid? lastItemId = null;
            foreach (var path in paths)
            {
                var link = await _context.FileLinkService.AttachPhysicalPathAsync(path, null, _activeSpaceId);
                lastItemId = link.WorkspaceItemId;
            }

            if (lastItemId.HasValue)
            {
                await NavigateToItemAsync(lastItemId.Value, recordHistory: true);
            }
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private void WireViewEvents(IWorkspaceView view)
    {
        view.ItemSelected += async (_, itemId) =>
        {
            await SelectItemWithHistoryAsync(itemId, recordHistory: true);
            await BindSelectedItemDetailsAsync();
        };

        view.ItemActivated += async (_, itemId) =>
        {
            await SelectItemWithHistoryAsync(itemId, recordHistory: true);
            await SwitchViewAsync(WorkspaceViewMode.Editor);
        };
    }

    private Task SelectItemWithHistoryAsync(Guid itemId, bool recordHistory)
    {
        if (recordHistory && _selectedItemId.HasValue && _selectedItemId.Value != itemId)
        {
            _backStack.Add(_selectedItemId.Value);
            _forwardStack.Clear();
        }

        _selectedItemId = itemId;
        if (!_openTabIds.Contains(itemId))
        {
            _openTabIds.Add(itemId);
            if (_openTabIds.Count > 5)
            {
                _openTabIds.RemoveAt(0);
            }
        }

        return Task.CompletedTask;
    }

    private async Task NavigateToItemAsync(Guid itemId, bool recordHistory)
    {
        _editorView.FlushPendingSave();
        await SelectItemWithHistoryAsync(itemId, recordHistory);
        _activeScope = NavScope.AllItems;
        _activeSpaceId = null;
        await SwitchViewAsync(WorkspaceViewMode.Editor);
    }

    private async Task NavigateHistoryAsync(bool back)
    {
        var source = back ? _backStack : _forwardStack;
        var target = back ? _forwardStack : _backStack;
        if (source.Count == 0)
        {
            return;
        }

        var nextId = source[^1];
        source.RemoveAt(source.Count - 1);
        if (_selectedItemId.HasValue)
        {
            target.Add(_selectedItemId.Value);
        }

        _selectedItemId = nextId;
        await SwitchViewAsync(WorkspaceViewMode.Editor);
    }

    private async Task SwitchViewAsync(WorkspaceViewMode mode)
    {
        _editorView.FlushPendingSave();
        _activeViewMode = mode;
        var targetView = _allViews.First(v => v.ViewMode == mode);
        _viewHost.Controls.Clear();
        _viewHost.Controls.Add(targetView.AsControl);
        UpdateViewToggleIcons();
        await RefreshWorkspaceAsync();
    }

    private void ToggleLeftSidebar()
    {
        var show = !_leftSidebar.Visible;
        _leftSidebar.Visible = show;
        _leftDivider.Visible = show;
    }

    private void ToggleRightInspector()
    {
        var show = !_rightInspectorHost.Visible;
        _rightInspectorHost.Visible = show;
        _rightDivider.Visible = show;
        UpdateViewToggleIcons();
        if (show)
        {
            _ = BindSelectedItemDetailsAsync();
        }
    }

    private async Task OpenQuickSwitcherAsync()
    {
        _editorView.FlushPendingSave();
        var items = await _context.Items.ListAllAsync();
        var spaces = await _context.Spaces.ListAllAsync();
        using var dlg = new QuickSwitcherDialog(
            items,
            spaces,
            _context.Theme,
            _context.Localization.GetString("Action.SearchPlaceholder"));

        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.SelectedEntry is null)
        {
            return;
        }

        switch (dlg.SelectedEntry.Kind)
        {
            case QuickSwitcherDialog.QuickActionKind.OpenItem when dlg.SelectedEntry.TargetId.HasValue:
                await NavigateToItemAsync(dlg.SelectedEntry.TargetId.Value, recordHistory: true);
                break;

            case QuickSwitcherDialog.QuickActionKind.OpenSpace when dlg.SelectedEntry.TargetId.HasValue:
                _activeScope = NavScope.Space;
                _activeSpaceId = dlg.SelectedEntry.TargetId;
                await RefreshWorkspaceAsync();
                break;

            case QuickSwitcherDialog.QuickActionKind.CreateNote:
                await CreateNewItemAsync();
                break;

            case QuickSwitcherDialog.QuickActionKind.LinkFile:
                await LinkPhysicalFileAsync();
                break;

            case QuickSwitcherDialog.QuickActionKind.VerifyLinks:
                await VerifyAllLinksAsync();
                break;
        }
    }

    private async Task RefreshWorkspaceAsync()
    {
        await RefreshNavCountsAsync();
        await RefreshSpacesTreeAsync();

        var items = await QueryCurrentScopeItemsAsync();
        if (_selectedItemId.HasValue && items.All(i => i.Id != _selectedItemId.Value))
        {
            _selectedItemId = items.FirstOrDefault()?.Id;
        }
        else if (!_selectedItemId.HasValue && items.Count > 0)
        {
            _selectedItemId = items[0].Id;
        }

        if (_selectedItemId.HasValue && !_openTabIds.Contains(_selectedItemId.Value) && _activeScope != NavScope.Trash)
        {
            _openTabIds.Add(_selectedItemId.Value);
            if (_openTabIds.Count > 5)
            {
                _openTabIds.RemoveAt(0);
            }
        }

        var rows = items.Select(WorkspaceItemRow.FromEntity).ToList();
        var selectedDetailed = await LoadSelectedDetailedAsync();

        _editorView.SetTrashMode(_activeScope == NavScope.Trash);
        _editorView.ApplyLocalization(_context.Localization);

        var activeView = _allViews.First(v => v.ViewMode == _activeViewMode);
        activeView.BindItems(rows, selectedDetailed);
        await UpdateBreadcrumbAsync();
        await RenderTabStripAsync();

        if (_rightInspectorHost.Visible)
        {
            await _contextPanel.RefreshAsync(selectedDetailed, _activeSpaceId);
        }
    }

    private async Task RenderTabStripAsync()
    {
        var allItems = (await _context.Items.ListAllAsync()).ToDictionary(i => i.Id);
        _openTabIds.RemoveAll(id => !allItems.ContainsKey(id));

        _tabStrip.SuspendLayout();
        try
        {
            _tabStrip.Controls.Clear();
            var p = _context.Theme.Current;

            foreach (var tabId in _openTabIds)
            {
                if (!allItems.TryGetValue(tabId, out var item))
                {
                    continue;
                }

                var isActive = _selectedItemId == tabId;
                var pill = new Panel
                {
                    Height = 28,
                    AutoSize = true,
                    Padding = new Padding(8, 3, 6, 3),
                    Margin = new Padding(0, 0, 4, 0),
                    BackColor = isActive ? p.Canvas : p.Sidebar,
                    Cursor = Cursors.Hand
                };

                var titleText = item.Title.Length > 20 ? item.Title[..18] + ".." : item.Title;
                var lblTitle = new LabelControl
                {
                    Text = titleText,
                    Dock = DockStyle.Left,
                    Padding = new Padding(0, 2, 6, 0),
                    Cursor = Cursors.Hand
                };
                lblTitle.Appearance.Font = new Font("Segoe UI", 8.5f, isActive ? FontStyle.Bold : FontStyle.Regular);
                lblTitle.Appearance.ForeColor = isActive ? p.Text : p.Muted;
                lblTitle.Appearance.Options.UseForeColor = true;
                lblTitle.Click += async (_, _) => await NavigateToItemAsync(tabId, recordHistory: true);

                var lblClose = new LabelControl
                {
                    Text = "×",
                    Dock = DockStyle.Right,
                    Padding = new Padding(2, 2, 2, 0),
                    Cursor = Cursors.Hand
                };
                lblClose.Appearance.ForeColor = p.Muted;
                lblClose.Appearance.Options.UseForeColor = true;
                lblClose.Click += async (_, _) =>
                {
                    _openTabIds.Remove(tabId);
                    if (_selectedItemId == tabId)
                    {
                        _selectedItemId = _openTabIds.LastOrDefault() == Guid.Empty ? null : _openTabIds.LastOrDefault();
                    }

                    await RefreshWorkspaceAsync();
                };

                pill.Controls.Add(lblTitle);
                pill.Controls.Add(lblClose);
                _tabStrip.Controls.Add(pill);
            }

            var btnNewTab = new SimpleButton { Size = new Size(26, 26), Text = "+", Margin = new Padding(2, 1, 0, 0) };
            _context.Theme.StyleFlatButton(btnNewTab, subtle: true);
            btnNewTab.Click += async (_, _) => await CreateNewItemAsync();
            _tabStrip.Controls.Add(btnNewTab);
        }
        finally
        {
            _tabStrip.ResumeLayout();
        }
    }

    private async Task RefreshNavCountsAsync()
    {
        var allCount = (await _context.Items.ListAllAsync()).Count;
        var unassignedCount = (await _context.Items.GetUnassignedAsync()).Count;
        var detachedCount = (await QueryItemsWithDetachedLinksAsync()).Count;
        var trashCount = (await _context.Items.ListDeletedAsync()).Count;
        var loc = _context.Localization;

        _suppressNavEvents = true;
        try
        {
            var selectedScope = _activeScope;
            _navFilters.Items.Clear();
            _navFilters.Items.AddRange(new object[]
            {
                new NavFilterEntry(NavScope.AllItems, "Nav.AllItems", loc.GetString("Nav.AllItems"), allCount, false),
                new NavFilterEntry(NavScope.Unassigned, "Nav.Unassigned", loc.GetString("Nav.Unassigned"), unassignedCount, false),
                new NavFilterEntry(NavScope.DetachedLinks, "Nav.DetachedLinks", loc.GetString("Nav.DetachedLinks"), detachedCount, detachedCount > 0),
                new NavFilterEntry(NavScope.Trash, "Nav.Trash", loc.GetString("Nav.Trash"), trashCount, false)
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
    }

    private void OnDrawNavFilterItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _navFilters.Items.Count || _navFilters.Items[e.Index] is not NavFilterEntry entry)
        {
            return;
        }

        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;

        e.Cache.FillRectangle(selected ? p.Card : p.Sidebar, e.Bounds);

        using var labelFont = new Font("Segoe UI", 9f, selected ? FontStyle.Bold : FontStyle.Regular);
        using var countFont = new Font("Segoe UI Semibold", 8f);

        var labelColor = selected ? p.Accent : (entry.IsWarning ? p.Warning : p.Text);
        TextRenderer.DrawText(
            e.Graphics,
            entry.Label,
            labelFont,
            new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 46, e.Bounds.Height),
            labelColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var countColor = entry.IsWarning ? p.Warning : p.Muted;
        TextRenderer.DrawText(
            e.Graphics,
            entry.Count.ToString(),
            countFont,
            new Rectangle(e.Bounds.Right - 40, e.Bounds.Y, 32, e.Bounds.Height),
            countColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.NoPrefix);

        e.Handled = true;
    }

    private async Task UpdateBreadcrumbAsync()
    {
        var loc = _context.Localization;
        if (_activeScope == NavScope.Space && _activeSpaceId.HasValue)
        {
            var space = await _context.Spaces.GetByIdAsync(_activeSpaceId.Value);
            _lblBreadcrumb.Text = space is not null ? space.Name : "Space";
            return;
        }

        var key = _activeScope switch
        {
            NavScope.Unassigned => "Nav.Unassigned",
            NavScope.DetachedLinks => "Nav.DetachedLinks",
            NavScope.Trash => "Nav.Trash",
            _ => "Nav.AllItems"
        };
        _lblBreadcrumb.Text = loc.GetString(key);
    }

    private async Task BindSelectedItemDetailsAsync()
    {
        var selectedDetailed = await LoadSelectedDetailedAsync();
        if (_activeViewMode == WorkspaceViewMode.Editor)
        {
            var items = await QueryCurrentScopeItemsAsync();
            _editorView.BindItems(items.Select(WorkspaceItemRow.FromEntity).ToList(), selectedDetailed);
        }

        await RenderTabStripAsync();
        if (_rightInspectorHost.Visible)
        {
            await _contextPanel.RefreshAsync(selectedDetailed, _activeSpaceId);
        }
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
            _spaceTree.FocusedNode = _activeSpaceId.HasValue
                ? _spaceTree.FindNodeByKeyID(_activeSpaceId.Value)
                : null;
        }
        finally
        {
            _suppressNavEvents = false;
        }
    }

    private async Task CreateNewItemAsync()
    {
        try
        {
            _editorView.FlushPendingSave();
            var title = _context.Localization.CurrentLanguage == "tr" ? "Başlıksız Not" : "Untitled Note";
            var item = await _context.ItemService.CreateItemAsync(title, string.Empty, _activeSpaceId);
            await SelectItemWithHistoryAsync(item.Id, recordHistory: true);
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
            await SelectItemWithHistoryAsync(link.WorkspaceItemId, recordHistory: true);
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task RelinkFileDirectlyAsync(FileLink link)
    {
        using var fileDlg = new OpenFileDialog { FileName = link.DisplayName };
        if (fileDlg.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            await _context.FileLinkService.RelinkAsync(link.Id, fileDlg.FileName);
            await RefreshWorkspaceAsync();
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
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task ImportMarkdownAsync()
    {
        using var dialog = new OpenFileDialog { Filter = "Markdown Files (*.md)|*.md|All Files (*.*)|*.*" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var content = await File.ReadAllTextAsync(dialog.FileName);
            var fallbackTitle = Path.GetFileNameWithoutExtension(dialog.FileName);
            var imported = await _context.MarkdownImporter.ImportMarkdownTextAsync(content, fallbackTitle, _activeSpaceId);
            await SelectItemWithHistoryAsync(imported.Id, recordHistory: true);
            await SwitchViewAsync(WorkspaceViewMode.Editor);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task SaveItemAsync(
        (Guid ItemId, string Title, string Markdown, bool IsTask, WorkTaskStatus Status, WorkTaskPriority Priority, DateTime? DueDate, bool IsSilent) payload)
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
            if (!payload.IsSilent)
            {
                MicaDialogs.ShowWarning(this, Text, ex.Message);
            }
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

            _openTabIds.Remove(itemId);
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
        using var dialog = new SpaceEditDialog(_context.Localization, _context.Theme);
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

    private async Task RenameSpaceByIdAsync(Guid? spaceId)
    {
        if (!spaceId.HasValue)
        {
            return;
        }

        var space = await _context.Spaces.GetByIdAsync(spaceId.Value);
        if (space is null)
        {
            return;
        }

        using var dialog = new SpaceEditDialog(_context.Localization, _context.Theme, space.Name, space.Description, isRename: true);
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

    private async Task LinkSpaceRelationByIdAsync(Guid? spaceId)
    {
        if (!spaceId.HasValue)
        {
            return;
        }

        var allSpaces = await _context.Spaces.ListAllAsync();
        var candidates = allSpaces
            .Where(s => s.Id != spaceId.Value)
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
            await _context.SpaceService.AddSemanticRelationAsync(spaceId.Value, dlg.TargetId, dlg.RelationLabel);
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task MoveSpaceToRootAsync(Guid? spaceId)
    {
        if (!spaceId.HasValue)
        {
            return;
        }

        try
        {
            await _context.SpaceService.MoveSpaceAsync(spaceId.Value, null);
            await RefreshWorkspaceAsync();
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowWarning(this, Text, ex.Message);
        }
    }

    private async Task DeleteSpaceByIdAsync(Guid? spaceId)
    {
        if (!spaceId.HasValue)
        {
            return;
        }

        try
        {
            var preview = await _context.SpaceService.BuildDeletePreviewAsync(spaceId.Value);
            var allSpaces = await _context.Spaces.ListAllAsync();
            var excluded = CollectDescendantIds(preview.SpaceId, allSpaces);
            var candidates = allSpaces.Where(s => !excluded.Contains(s.Id)).OrderBy(s => s.Name).ToList();

            using var dialog = new DeleteSpaceDialog(preview, candidates, _context.Localization, _context.Theme);
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            await _context.SpaceService.DeleteSpaceWithPlanAsync(dialog.BuildPlan());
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
            ApplyTheme();
            ApplyLocalization();
            await RefreshWorkspaceAsync();
        }
    }

    private void ApplyTheme()
    {
        var theme = _context.Theme;
        var p = theme.Current;

        BackColor = p.Canvas;
        ForeColor = p.Text;
        _topBar.BackColor = p.Sidebar;
        _leftSidebar.BackColor = p.Sidebar;
        _viewHost.BackColor = p.Canvas;
        _rightInspectorHost.BackColor = p.Sidebar;

        foreach (var div in new[] { _topDivider, _leftDivider, _leftIconsDivider, _spacesHeaderDivider, _leftFooterDivider, _rightDivider })
        {
            div.BackColor = p.Border;
        }

        _picBrandCrystal.Image?.Dispose();
        _picBrandCrystal.Image = MicaIcons.Render(MicaGlyph.CrystalLogo, p.Accent, 18, p.Accent);

        _lblBreadcrumb.Appearance.ForeColor = p.Text;
        _lblBreadcrumb.Appearance.Options.UseForeColor = true;
        _lblSpacesHeader.Appearance.ForeColor = p.Muted;
        _lblSpacesHeader.Appearance.Options.UseForeColor = true;
        _lblFooterBrand.Appearance.ForeColor = p.Muted;
        _lblFooterBrand.Appearance.Options.UseForeColor = true;

        theme.StyleFlatButton(_btnSearchPill);
        _btnSearchPill.ImageOptions.Image?.Dispose();
        _btnSearchPill.ImageOptions.Image = MicaIcons.Render(MicaGlyph.Search, p.Muted, 14);

        theme.StyleFlatButton(_btnLangToggle);
        theme.StyleListBox(_navFilters, p.Sidebar);
        theme.StyleTreeList(_spaceTree);

        SetIconButton(_btnToggleLeft, MicaGlyph.SidebarLeft, p.Muted);
        SetIconButton(_btnSettings, MicaGlyph.Settings, p.Muted);
        SetIconButton(_btnMiniNewNote, MicaGlyph.NewNote, p.Muted);
        SetIconButton(_btnMiniNewSpace, MicaGlyph.NewSpace, p.Muted);
        SetIconButton(_btnMiniLinkFile, MicaGlyph.LinkFile, p.Muted);
        SetIconButton(_btnMiniVerifyLinks, MicaGlyph.VerifyLinks, p.Muted);
        SetIconButton(_btnMiniImportMd, MicaGlyph.ImportMarkdown, p.Muted);

        UpdateViewToggleIcons();

        foreach (var v in _allViews)
        {
            v.ApplyTheme(theme);
        }

        _contextPanel.ApplyTheme(theme);
        _ = RenderTabStripAsync();
    }

    private void UpdateViewToggleIcons()
    {
        var p = _context.Theme.Current;
        SetIconButton(_btnViewEditor, MicaGlyph.ViewEditor, _activeViewMode == WorkspaceViewMode.Editor ? p.Accent : p.Muted, _activeViewMode == WorkspaceViewMode.Editor);
        SetIconButton(_btnViewGrid, MicaGlyph.ViewTable, _activeViewMode == WorkspaceViewMode.Grid ? p.Accent : p.Muted, _activeViewMode == WorkspaceViewMode.Grid);
        SetIconButton(_btnViewBoard, MicaGlyph.ViewBoard, _activeViewMode == WorkspaceViewMode.Board ? p.Accent : p.Muted, _activeViewMode == WorkspaceViewMode.Board);
        SetIconButton(_btnToggleRight, MicaGlyph.SidebarRight, _rightInspectorHost.Visible ? p.Accent : p.Muted, _rightInspectorHost.Visible);
    }

    private void SetIconButton(SimpleButton button, MicaGlyph glyph, Color strokeColor, bool highlightCard = false)
    {
        _context.Theme.StyleFlatButton(button, accent: false, subtle: !highlightCard);
        button.ImageOptions.Image?.Dispose();
        button.ImageOptions.Image = MicaIcons.Render(glyph, strokeColor, 16);
    }

    private void ApplyLocalization()
    {
        var loc = _context.Localization;
        Text = loc.GetString("App.Title");

        _btnSearchPill.Text = $"  {loc.GetString("Action.SearchPlaceholder")}  (Ctrl+K)";
        _lblSpacesHeader.Text = loc.GetString("Nav.Spaces").ToUpperInvariant();
        _btnLangToggle.Text = loc.CurrentLanguage.ToUpperInvariant();

        _toolTip.SetToolTip(_btnToggleLeft, loc.GetString("Nav.Workspace"));
        _toolTip.SetToolTip(_btnViewEditor, loc.GetString("View.Editor"));
        _toolTip.SetToolTip(_btnViewGrid, loc.GetString("View.Grid"));
        _toolTip.SetToolTip(_btnViewBoard, loc.GetString("View.Board"));
        _toolTip.SetToolTip(_btnToggleRight, loc.GetString("Action.ToggleContextPanel"));
        _toolTip.SetToolTip(_btnSettings, loc.GetString("Action.Settings"));
        _toolTip.SetToolTip(_btnMiniNewNote, $"{loc.GetString("Action.NewItem")} (Ctrl+N)");
        _toolTip.SetToolTip(_btnMiniNewSpace, loc.GetString("Action.NewSpace"));
        _toolTip.SetToolTip(_btnMiniLinkFile, $"{loc.GetString("Action.LinkFile")} (Ctrl+O)");
        _toolTip.SetToolTip(_btnMiniVerifyLinks, loc.GetString("Action.VerifyLinks"));
        _toolTip.SetToolTip(_btnMiniImportMd, $"{loc.GetString("Action.ImportMarkdown")} (Ctrl+I)");

        _mnuNewRootSpace.Caption = loc.GetString("Action.NewSpace");
        _mnuNewSubspace.Caption = loc.GetString("Action.NewSubspace");
        _mnuRenameSpace.Caption = loc.GetString("Action.RenameSpace");
        _mnuLinkSpaceRelation.Caption = loc.GetString("Action.LinkRelatedSpace");
        _mnuMoveToRoot.Caption = loc.GetString("Action.MoveToRoot");
        _mnuDeleteSpace.Caption = loc.GetString("Action.DeleteSpace");

        foreach (var v in _allViews)
        {
            v.ApplyLocalization(loc);
        }

        _contextPanel.ApplyLocalization(loc);
        _ = RefreshNavCountsAsync();
        _ = UpdateBreadcrumbAsync();
    }

    private static SimpleButton CreateTopIconButton(int width, int height) => new()
    {
        Size = new Size(width, height),
        Margin = new Padding(2, 0, 2, 0),
        ImageOptions = { Location = ImageLocation.MiddleCenter }
    };

    private static HashSet<Guid> CollectDescendantIds(Guid rootId, IReadOnlyList<Space> allSpaces)
    {
        var result = new HashSet<Guid> { rootId };
        var added = true;
        while (added)
        {
            added = false;
            foreach (var space in allSpaces)
            {
                if (space.ParentSpaceId.HasValue && result.Contains(space.ParentSpaceId.Value) && result.Add(space.Id))
                {
                    added = true;
                }
            }
        }

        return result;
    }

    private static string SanitizeFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(title.Select(c => invalid.Contains(c) ? '_' : c));
    }
}
