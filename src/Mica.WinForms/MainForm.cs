using System.Drawing;
using DevExpress.Utils;
using DevExpress.XtraBars;
using DevExpress.XtraBars.Alerter;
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
    private enum LeftSidebarMode
    {
        Explorer,
        Codebase,
        Context
    }

    private readonly Panel _topBar;
    private readonly Panel _topDivider;
    private readonly Panel _topTabSep;
    private readonly MicaIconButton _btnToggleLeft;
    private readonly MicaIconButton _btnToggleRight;
    private readonly FlowLayoutPanel _tabStrip;
    private string _activeScopeTitle = "All Items";

    // Far-Left VS Code Activity Bar
    private readonly Panel _activityBar;
    private readonly Panel _activityDivider;
    private readonly Panel _activityViewsSep;
    private readonly Panel _activitySettingsSep;
    private readonly MicaActivityButton _btnViewEditor;
    private readonly MicaActivityButton _btnSideCodebase;
    private readonly MicaActivityButton _btnSideContext;
    private readonly MicaActivityButton _btnViewGrid;
    private readonly MicaActivityButton _btnViewBoard;
    private readonly MicaActivityButton _btnViewGraph;
    private readonly MicaActivityButton _btnActivitySearch;
    private readonly MicaActivityButton _btnSettings;

    // Bottom VS Code 24px Status Bar
    private readonly Panel _statusDivider;
    private readonly Panel _statusBar;
    private readonly LabelControl _lblStatusLeft;
    private readonly LabelControl _lblStatusWords;
    private readonly LabelControl _lblStatusSave;

    // Left Sidebar (hosts Explorer, Codebase Tree, or Context/Activity)
    private readonly Panel _leftSidebar;
    private readonly Panel _leftExplorerHost;
    private readonly LeftCodebasePanel _leftCodebasePanel;
    private readonly LeftContextPanel _leftContextPanel;
    private LeftSidebarMode _activeLeftPane = LeftSidebarMode.Explorer;
    private readonly MicaSplitter _leftDivider;
    private readonly Panel _leftIconsDivider;
    private readonly MicaIconButton _btnMiniNewNote;
    private readonly MicaIconButton _btnMiniNewSpace;
    private readonly MicaIconButton _btnMiniLinkFile;
    private readonly MicaIconButton _btnMiniLinkFolder;
    private readonly MicaIconButton _btnMiniVerifyLinks;
    private readonly MicaIconButton _btnMiniImportMd;
    private readonly MicaIconButton _btnMiniExportPdf;
    private readonly ListBoxControl _navFilters;
    private readonly Panel _spacesHeaderDivider;
    private readonly LabelControl _lblSpacesHeader;
    private readonly TreeList _spaceTree;

    // Space Right-Click Popup Menu (DevExpress BarManager) & Toast AlertControl
    private readonly BarManager _barManager;
    private readonly AlertControl _alertControl;
    private readonly PopupMenu _spacePopupMenu;
    private readonly BarButtonItem _mnuNewRootSpace;
    private readonly BarButtonItem _mnuNewSubspace;
    private readonly BarButtonItem _mnuRenameSpace;
    private readonly BarButtonItem _mnuLinkSpaceRelation;
    private readonly BarButtonItem _mnuLinkCodeFolder;
    private readonly BarButtonItem _mnuMoveToRoot;
    private readonly BarButtonItem _mnuDeleteSpace;

    // Workspace Body (isolates Dock layout from DevExpress BarManager) & Center/Right Panes
    private readonly Panel _workspaceBody;
    private readonly Panel _viewHost;
    private readonly EditorViewControl _editorView;
    private readonly GridViewControl _gridView;
    private readonly BoardViewControl _boardView;
    private readonly GraphViewControl _graphView;
    private readonly SettingsViewControl _settingsView;
    private readonly FileViewerControl _fileViewer;
    private readonly IWorkspaceView[] _allViews;
    private readonly List<string> _openFileTabs = [];
    private string? _activeFilePath;
    private bool _isSettingsOpen;

    private readonly MicaSplitter _rightDivider;
    private readonly Panel _rightInspectorHost;
    private readonly ContextAndAiPanel _contextPanel;

    private readonly List<Guid> _openTabIds = [];
    private readonly List<Guid> _backStack = [];
    private readonly List<Guid> _forwardStack = [];
    private int _tabRenderVersion;
    private bool _isLoaded;

    private NavScope _activeScope = NavScope.AllItems;
    private Guid? _activeSpaceId;
    private Guid? _selectedItemId;
    private bool _allTabsClosed;
    private WorkspaceViewMode _activeViewMode = WorkspaceViewMode.Editor;
    private bool _suppressNavEvents;
    private Guid? _contextMenuSpaceId;
    private Guid? _draggingSpaceId;
    private Point _treeDragStart;
    private IntPtr _nativeSmallIcon;
    private IntPtr _nativeBigIcon;

    public MainForm(WorkspaceShellContext context)
    {
        _context = context;

        var appIcon = WorkspaceShellContext.LoadAppIcon();
        if (appIcon is not null)
        {
            Icon = appIcon;
            IconOptions.Icon = appIcon;
            IconOptions.ShowIcon = true;
        }
        ShowIcon = true;
        ShowInTaskbar = true;
        Size = new Size(1380, 840);
        MinimumSize = new Size(1000, 640);
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        DragEnter += OnWorkspaceDragEnter;
        DragDrop += OnWorkspaceDragDrop;
        HandleCreated += (_, _) =>
        {
            _context.Theme.ApplyWindowChrome(this);
            MicaWindowChrome.ReleaseNativeIcons(_nativeSmallIcon, _nativeBigIcon);
            (_nativeSmallIcon, _nativeBigIcon) = MicaWindowChrome.ApplyTaskbarAndWindowIcons(this, WorkspaceShellContext.ResolveAppIconPath());
        };
        FormClosed += (_, _) =>
        {
            MicaWindowChrome.ReleaseNativeIcons(_nativeSmallIcon, _nativeBigIcon);
            _nativeSmallIcon = IntPtr.Zero;
            _nativeBigIcon = IntPtr.Zero;
        };
        FormClosing += (_, _) =>
        {
            _editorView?.FlushPendingSave();
            SaveSessionState();
        };

        // --- DevExpress BarManager for Space Context Menu & AlertControl Toasts ---
        _barManager = new BarManager { Form = this };
        _alertControl = new AlertControl { AutoFormDelay = 3500 };
        _spacePopupMenu = new PopupMenu(_barManager);
        _mnuNewRootSpace = new BarButtonItem(_barManager, "New Space");
        _mnuNewSubspace = new BarButtonItem(_barManager, "New Subspace");
        _mnuRenameSpace = new BarButtonItem(_barManager, "Rename");
        _mnuLinkSpaceRelation = new BarButtonItem(_barManager, "Link Related Space");
        _mnuLinkCodeFolder = new BarButtonItem(_barManager, "Attach Code Folder");
        _mnuMoveToRoot = new BarButtonItem(_barManager, "Move to Top Level");
        _mnuDeleteSpace = new BarButtonItem(_barManager, "Delete Space");

        _mnuNewRootSpace.ItemClick += async (_, _) => await CreateSpaceAsync(null);
        _mnuNewSubspace.ItemClick += async (_, _) => await CreateSpaceAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuRenameSpace.ItemClick += async (_, _) => await RenameSpaceByIdAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuLinkSpaceRelation.ItemClick += async (_, _) => await LinkSpaceRelationByIdAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuLinkCodeFolder.ItemClick += async (_, _) => await LinkCodeFolderAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuMoveToRoot.ItemClick += async (_, _) => await MoveSpaceToRootAsync(_contextMenuSpaceId ?? _activeSpaceId);
        _mnuDeleteSpace.ItemClick += async (_, _) => await DeleteSpaceByIdAsync(_contextMenuSpaceId ?? _activeSpaceId);

        _spacePopupMenu.AddItems([_mnuNewRootSpace, _mnuNewSubspace, _mnuRenameSpace, _mnuLinkSpaceRelation, _mnuLinkCodeFolder, _mnuMoveToRoot, _mnuDeleteSpace]);

        // --- 42px Symmetrical VS Code Top Tab Bar ([LeftToggle] | [Tabs +] ... [RightAiToggle]) ---
        _topBar = new Panel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(8, 4, 10, 4) };
        _topDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var topLeft = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 1, 0, 0)
        };
        _btnToggleLeft = CreateTopIconButton(MicaGlyph.SidebarLeft, 30, 30);
        _btnToggleLeft.Click += (_, _) => ToggleLeftSidebar();

        _topTabSep = new Panel { Size = new Size(1, 20), Margin = new Padding(8, 5, 10, 0) };

        _tabStrip = new FlowLayoutPanel
        {
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 1, 0, 0)
        };

        topLeft.Controls.AddRange(new Control[] { _btnToggleLeft, _topTabSep, _tabStrip });

        var topRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 1, 0, 0)
        };

        _btnToggleRight = CreateTopIconButton(MicaGlyph.SidebarRight, 30, 30);
        _btnToggleRight.Click += (_, _) => ToggleRightInspector();
        topRight.Controls.Add(_btnToggleRight);

        _topBar.Controls.Add(topLeft);
        _topBar.Controls.Add(topRight);

        // --- 48px Far-Left VS Code Activity Bar ---
        _activityBar = new Panel { Dock = DockStyle.Left, Width = 48, Padding = new Padding(0, 6, 0, 8) };
        _activityDivider = new Panel { Dock = DockStyle.Left, Width = 1 };

        _btnViewEditor = new MicaActivityButton { Dock = DockStyle.Bottom, Glyph = MicaGlyph.ViewEditor, IsActive = true };
        _btnSideCodebase = new MicaActivityButton { Dock = DockStyle.Top, Glyph = MicaGlyph.CodeRepo };
        _btnSideContext = new MicaActivityButton { Dock = DockStyle.Top, Glyph = MicaGlyph.ContextActivity };
        _btnViewGrid = new MicaActivityButton { Dock = DockStyle.Bottom, Glyph = MicaGlyph.ViewTable };
        _btnViewBoard = new MicaActivityButton { Dock = DockStyle.Bottom, Glyph = MicaGlyph.ViewBoard };
        _btnViewGraph = new MicaActivityButton { Dock = DockStyle.Bottom, Glyph = MicaGlyph.ViewGraph };
        _btnActivitySearch = new MicaActivityButton { Dock = DockStyle.Top, Glyph = MicaGlyph.Search };
        _btnSettings = new MicaActivityButton { Dock = DockStyle.Bottom, Glyph = MicaGlyph.Settings };

        _activityViewsSep = new Panel { Dock = DockStyle.Bottom, Height = 1 };
        _activitySettingsSep = new Panel { Dock = DockStyle.Bottom, Height = 1 };

        _btnViewEditor.Click += async (_, _) =>
        {
            SwitchLeftSidebarMode(LeftSidebarMode.Explorer);
            await SwitchViewAsync(WorkspaceViewMode.Editor);
        };
        _btnSideCodebase.Click += async (_, _) =>
        {
            SwitchLeftSidebarMode(LeftSidebarMode.Codebase);
            if (_leftCodebasePanel is not null) await _leftCodebasePanel.RefreshAsync(_selectedItemId, _activeSpaceId);
        };
        _btnSideContext.Click += async (_, _) =>
        {
            SwitchLeftSidebarMode(LeftSidebarMode.Context);
            if (_leftContextPanel is not null) await _leftContextPanel.RefreshAsync(await LoadSelectedDetailedAsync());
        };
        _btnViewGrid.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Grid);
        _btnViewBoard.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Board);
        _btnViewGraph.Click += async (_, _) => await SwitchViewAsync(WorkspaceViewMode.Graph);
        _btnActivitySearch.Click += async (_, _) => await OpenQuickSwitcherAsync();
        _btnSettings.Click += async (_, _) => await OpenSettingsAsync();

        // Top group (Sidebar & Search): reverse add order -> Search, Codebase, Context
        _activityBar.Controls.Add(_btnSideContext);
        _activityBar.Controls.Add(_btnSideCodebase);
        _activityBar.Controls.Add(_btnActivitySearch);

        // Bottom group (Views separated by thin 1px dividers above Settings):
        // DockStyle.Bottom stacks from bottom up in reverse add order
        _activityBar.Controls.Add(_activityViewsSep);
        _activityBar.Controls.Add(_btnViewEditor);
        _activityBar.Controls.Add(_btnViewGrid);
        _activityBar.Controls.Add(_btnViewBoard);
        _activityBar.Controls.Add(_btnViewGraph);
        _activityBar.Controls.Add(_activitySettingsSep);
        _activityBar.Controls.Add(_btnSettings);

        // --- 24px Bottom VS Code Status Bar ---
        _statusDivider = new Panel { Dock = DockStyle.Bottom, Height = 1 };
        _statusBar = new Panel { Dock = DockStyle.Bottom, Height = 24, Padding = new Padding(12, 0, 14, 0) };
        _lblStatusLeft = new LabelControl { Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal };
        _lblStatusLeft.Appearance.Font = new Font("Segoe UI", 8f);
        _lblStatusLeft.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _lblStatusLeft.Appearance.Options.UseFont = true;
        _lblStatusLeft.Appearance.Options.UseTextOptions = true;

        var statusRight = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 0)
        };
        _lblStatusWords = new LabelControl { Margin = new Padding(0, 0, 14, 0) };
        _lblStatusWords.Appearance.Font = new Font("Segoe UI", 8f);
        _lblStatusSave = new LabelControl { Cursor = Cursors.Hand, Margin = new Padding(0) };
        _lblStatusSave.Appearance.Font = new Font("Segoe UI Semibold", 8f);
        _lblStatusSave.Click += (_, _) => _editorView?.SaveCurrent();
        statusRight.Controls.AddRange([_lblStatusWords, _lblStatusSave]);
        _statusBar.Controls.Add(_lblStatusLeft);
        _statusBar.Controls.Add(statusRight);

        // --- 248px Calm Left Explorer Sidebar ---
        _leftSidebar = new Panel { Dock = DockStyle.Left, Width = 248, Padding = new Padding(8, 8, 8, 8) };
        _leftDivider = new MicaSplitter { Dock = DockStyle.Left, Width = 5, MinSize = 180, MinExtra = 320 };

        var leftLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        leftLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 9));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 148));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        leftLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var miniIconBar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        _btnMiniNewNote = CreateMiniIconButton(MicaGlyph.NewNote);
        _btnMiniNewSpace = CreateMiniIconButton(MicaGlyph.NewSpace);
        _btnMiniLinkFile = CreateMiniIconButton(MicaGlyph.LinkFile);
        _btnMiniLinkFolder = CreateMiniIconButton(MicaGlyph.LinkFolder);
        _btnMiniVerifyLinks = CreateMiniIconButton(MicaGlyph.VerifyLinks);
        _btnMiniImportMd = CreateMiniIconButton(MicaGlyph.ImportMarkdown);
        _btnMiniExportPdf = CreateMiniIconButton(MicaGlyph.PdfExport);

        _btnMiniNewNote.Click += async (_, _) => await CreateNewItemAsync();
        _btnMiniNewSpace.Click += async (_, _) => await CreateSpaceAsync(null);
        _btnMiniLinkFile.Click += async (_, _) => await LinkPhysicalFileAsync();
        _btnMiniLinkFolder.Click += async (_, _) => await LinkCodeFolderAsync(_activeSpaceId);
        _btnMiniVerifyLinks.Click += async (_, _) => await VerifyAllLinksAsync();
        _btnMiniImportMd.Click += async (_, _) => await ImportMarkdownAsync();
        _btnMiniExportPdf.Click += async (_, _) => await ExportCurrentScopePdfAsync();
        miniIconBar.Controls.AddRange(new Control[]
        {
            _btnMiniNewNote, _btnMiniNewSpace, _btnMiniLinkFile, _btnMiniLinkFolder, _btnMiniVerifyLinks, _btnMiniImportMd, _btnMiniExportPdf
        });

        _leftIconsDivider = new Panel { Dock = DockStyle.Top, Height = 1, Margin = new Padding(0, 5, 0, 5) };

        _navFilters = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 35, BorderStyle = BorderStyles.NoBorder };
        _navFilters.DrawItem += OnDrawNavFilterItem;

        var spacesHeaderHost = new Panel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(2, 6, 2, 4) };
        _spacesHeaderDivider = new Panel { Dock = DockStyle.Top, Height = 1 };
        _lblSpacesHeader = new LabelControl { Dock = DockStyle.Bottom, Padding = new Padding(4, 8, 0, 2) };
        _lblSpacesHeader.Appearance.Font = new Font("Segoe UI Semibold", 8.5f);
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
        _spaceTree.RowHeight = 28;
        _spaceTree.Appearance.Row.Font = new Font("Segoe UI", 9.5f);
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

        leftLayout.Controls.Add(miniIconBar, 0, 0);
        leftLayout.Controls.Add(_leftIconsDivider, 0, 1);
        leftLayout.Controls.Add(_navFilters, 0, 2);
        leftLayout.Controls.Add(spacesHeaderHost, 0, 3);
        leftLayout.Controls.Add(_spaceTree, 0, 4);

        _leftExplorerHost = new Panel { Dock = DockStyle.Fill };
        _leftExplorerHost.Controls.Add(leftLayout);

        _leftCodebasePanel = new LeftCodebasePanel(_context) { Visible = false };
        _leftCodebasePanel.WorkspaceMutated += async (_, _) => await RefreshWorkspaceAsync();
        _leftCodebasePanel.FileOpenRequested += (_, filePath) => OpenFileInCenterTab(filePath);
        _leftCodebasePanel.CreateTaskForFileRequested += async (_, filePath) => await CreateLinkedTaskForCodeFileAsync(filePath);

        _leftContextPanel = new LeftContextPanel(_context) { Visible = false };
        _leftContextPanel.WorkspaceMutated += async (_, _) => await RefreshWorkspaceAsync();
        _leftContextPanel.ItemNavigationRequested += async (_, targetId) => await NavigateToItemAsync(targetId, recordHistory: true);
        _leftContextPanel.FileOpenRequested += (_, filePath) => OpenFileInCenterTab(filePath);

        _leftSidebar.Controls.Add(_leftExplorerHost);
        _leftSidebar.Controls.Add(_leftCodebasePanel);
        _leftSidebar.Controls.Add(_leftContextPanel);

        // --- Center View Host ---
        _viewHost = new Panel { Dock = DockStyle.Fill };
        _editorView = new EditorViewControl();
        _gridView = new GridViewControl();
        _boardView = new BoardViewControl();
        _graphView = new GraphViewControl();
        _settingsView = new SettingsViewControl(_context);
        _settingsView.SettingsSaved += async (_, _) =>
        {
            ApplyTheme();
            ApplyLocalization();
            await RefreshWorkspaceAsync();
        };
        _settingsView.CloseRequested += async (_, _) => await CloseInlineSettingsAsync();

        _fileViewer = new FileViewerControl(_context);
        _fileViewer.CreateTaskForFileRequested += async (_, filePath) => await CreateLinkedTaskForCodeFileAsync(filePath);
        _fileViewer.InsertCodeRefRequested += (_, payload) =>
        {
            _editorView.AppendTextToEditor($"- Code reference: `{payload.FileName}` (`{payload.FullPath}`)");
            ShowToast(_context.Localization.GetString("Code.InsertRef"), payload.FileName, MicaGlyph.FileCode);
        };
        _fileViewer.FileSaved += (_, path) => ShowToast(_context.Localization.GetString("Action.Save"), Path.GetFileName(path), MicaGlyph.FileCode);

        _allViews = [_editorView, _gridView, _boardView, _graphView];

        foreach (var v in _allViews)
        {
            WireViewEvents(v);
        }

        _graphView.SpaceActivated += async (_, spaceId) =>
        {
            _activeScope = NavScope.Space;
            _activeSpaceId = spaceId;
            await SwitchViewAsync(WorkspaceViewMode.Editor);
        };
        _graphView.FileOpenRequested += (_, path) =>
        {
            if (File.Exists(path))
            {
                OpenFileInCenterTab(path);
            }
            else if (Directory.Exists(path))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
            }
        };
        _graphView.ItemDeleteRequested += async (_, itemId) => await DeleteItemAsync(itemId, permanent: false);
        _graphView.SpaceDeleteRequested += async (_, spaceId) => await DeleteSpaceByIdAsync(spaceId);
        _graphView.FileLinkRemoveRequested += async (_, linkId) => await RemoveFileLinkByIdAsync(linkId);
        _graphView.QuickLinkRequested += async (_, req) => await HandleGraphQuickLinkAsync(req);

        _editorView.CreateNoteRequested += async (_, _) => await CreateNewItemAsync();
        _editorView.LinkFileRequested += async (_, _) => await LinkPhysicalFileAsync();
        _editorView.ImportMarkdownRequested += async (_, _) => await ImportMarkdownAsync();
        _editorView.QuickSwitchRequested += async (_, _) => await OpenQuickSwitcherAsync();
        _editorView.SaveRequested += async (_, payload) => await SaveItemAsync(payload);
        _editorView.AddTagRequested += async (_, payload) => await AddTagAsync(payload.ItemId, payload.TagName);
        _editorView.RemoveTagRequested += async (_, payload) => await RemoveTagAsync(payload.ItemId, payload.TagId);
        _editorView.ExportMarkdownRequested += async (_, itemId) => await ExportItemMarkdownAsync(itemId);
        _editorView.ExportPdfRequested += async (_, itemId) => await ExportItemPdfAsync(itemId);
        _editorView.DeleteRequested += async (_, payload) => await DeleteItemAsync(payload.ItemId, payload.Permanent);
        _editorView.RestoreRequested += async (_, itemId) => await RestoreItemAsync(itemId);
        _editorView.RelinkFileRequested += async (_, link) => await RelinkFileDirectlyAsync(link);
        _editorView.WikiLinkActivated += async (_, payload) => await HandleWikiLinkActivatedAsync(payload.SourceItemId, payload.TargetTitle);
        _editorView.StatusChanged += (_, status) => UpdateEditorStatusBar(status.WordStats, status.SaveLabel, status.IsDirty);

        _boardView.TaskStatusChanged += async (_, payload) => await UpdateBoardTaskStatusAsync(payload.ItemId, payload.NewStatus);

        _viewHost.Controls.Add(_editorView);

        // --- Right Collapsible AI Assistant Panel (DEDICATED TO AI ONLY!) ---
        _rightDivider = new MicaSplitter { Dock = DockStyle.Right, Width = 5, MinSize = 280, MinExtra = 360, Visible = false };
        _rightInspectorHost = new Panel { Dock = DockStyle.Right, Width = 340, Visible = false };
        _contextPanel = new ContextAndAiPanel(_context);
        _contextPanel.WorkspaceMutated += async (_, _) => await RefreshWorkspaceAsync();
        _contextPanel.InsertIntoNoteRequested += (_, text) =>
        {
            _editorView.AppendTextToEditor(text);
            ShowToast(_context.Localization.GetString("Ai.PanelTitle"), _context.Localization.CurrentLanguage == "tr" ? "AI yanıtı aktif nota eklendi." : "AI response appended to active note.", MicaGlyph.SparkleAi);
        };
        _contextPanel.CreateNoteFromAiRequested += async (_, payload) =>
        {
            try
            {
                var created = await _context.AiService.CreateNoteFromAiAsync(payload.Title, payload.Content, _activeSpaceId, _context.Preferences.PermissionLevel);
                await NavigateToItemAsync(created.Id, recordHistory: true);
                ShowToast(_context.Localization.GetString("Ai.PanelTitle"), created.Title, MicaGlyph.NewNote);
            }
            catch (Exception ex)
            {
                MicaDialogs.ShowWarning(this, _context.Localization.GetString("Ai.PanelTitle"), ex.Message);
            }
        };
        _rightInspectorHost.Controls.Add(_contextPanel);

        // Isolate workspace docking inside _workspaceBody so DevExpress BarManager dock controls never overlap _viewHost
        _workspaceBody = new Panel { Dock = DockStyle.Fill };
        _workspaceBody.Controls.Add(_viewHost);
        _workspaceBody.Controls.Add(_rightDivider);
        _workspaceBody.Controls.Add(_rightInspectorHost);
        _workspaceBody.Controls.Add(_leftDivider);
        _workspaceBody.Controls.Add(_leftSidebar);
        _workspaceBody.Controls.Add(_activityDivider);
        _workspaceBody.Controls.Add(_activityBar);

        Controls.Add(_workspaceBody);
        Controls.Add(_topDivider);
        Controls.Add(_topBar);
        Controls.Add(_statusDivider);
        Controls.Add(_statusBar);

        _context.Localization.LanguageChanged += OnLanguageChanged;
        _context.Theme.ThemeChanged += OnThemeChanged;
        FormClosed += (_, _) =>
        {
            _context.Localization.LanguageChanged -= OnLanguageChanged;
            _context.Theme.ThemeChanged -= OnThemeChanged;
        };

        ApplyTheme();
        ApplyLocalization();

        var savedSession = WorkspaceSessionState.Load();
        if (savedSession is not null)
        {
            RestoreWindowAndPanelLayout(savedSession);
        }

        Load += async (_, _) =>
        {
            await _context.FileLinkService.VerifyAllLinksAsync();
            await RestoreWorkspaceSessionAsync(savedSession);
            _isLoaded = true;
        };
    }

    private void SaveSessionState()
    {
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        var state = new WorkspaceSessionState
        {
            WindowX = bounds.X,
            WindowY = bounds.Y,
            WindowWidth = bounds.Width,
            WindowHeight = bounds.Height,
            IsMaximized = WindowState == FormWindowState.Maximized,
            LeftSidebarVisible = _leftSidebar.Visible,
            LeftSidebarWidth = _leftSidebar.Width,
            LeftSidebarMode = (int)_activeLeftPane,
            RightAiPanelVisible = _rightInspectorHost.Visible,
            RightAiPanelWidth = _rightInspectorHost.Width,
            ActiveViewMode = (int)_activeViewMode,
            ActiveScope = (int)_activeScope,
            ActiveSpaceId = _activeSpaceId,
            SelectedItemId = _selectedItemId,
            AllTabsClosed = _allTabsClosed,
            OpenTabIds = [.. _openTabIds],
            OpenFileTabs = [.. _openFileTabs],
            ActiveFilePath = _activeFilePath,
            EditorDisplayMode = (int)_editorView.CurrentDisplayMode,
            EditorFocusMode = _editorView.IsFocusMode
        };
        state.Save();
    }

    private void RestoreWindowAndPanelLayout(WorkspaceSessionState state)
    {
        if (state.WindowWidth is >= 1000 and <= 7680 && state.WindowHeight is >= 640 and <= 4320)
        {
            Size = new Size(state.WindowWidth.Value, state.WindowHeight.Value);
            if (state.WindowX.HasValue && state.WindowY.HasValue)
            {
                var candidate = new Rectangle(state.WindowX.Value, state.WindowY.Value, Size.Width, Size.Height);
                var visibleOnAnyScreen = Screen.AllScreens.Any(s =>
                {
                    var inter = Rectangle.Intersect(s.WorkingArea, candidate);
                    return inter.Width >= 200 && inter.Height >= 120;
                });

                if (visibleOnAnyScreen)
                {
                    StartPosition = FormStartPosition.Manual;
                    Location = new Point(state.WindowX.Value, state.WindowY.Value);
                }
            }
        }

        if (state.IsMaximized)
        {
            WindowState = FormWindowState.Maximized;
        }

        _workspaceBody.SuspendLayout();
        _leftSidebar.Width = Math.Clamp(state.LeftSidebarWidth, 180, 480);
        _leftSidebar.Visible = state.LeftSidebarVisible;
        _leftDivider.Visible = state.LeftSidebarVisible;

        if (Enum.IsDefined(typeof(LeftSidebarMode), state.LeftSidebarMode))
        {
            _activeLeftPane = (LeftSidebarMode)state.LeftSidebarMode;
            _leftExplorerHost.Visible = _activeLeftPane == LeftSidebarMode.Explorer;
            _leftCodebasePanel.Visible = _activeLeftPane == LeftSidebarMode.Codebase;
            _leftContextPanel.Visible = _activeLeftPane == LeftSidebarMode.Context;
        }

        _rightInspectorHost.Width = Math.Clamp(state.RightAiPanelWidth, 280, 540);
        _rightInspectorHost.Visible = state.RightAiPanelVisible;
        _rightDivider.Visible = state.RightAiPanelVisible;
        if (state.RightAiPanelVisible)
        {
            _workspaceBody.Controls.SetChildIndex(_rightInspectorHost, _workspaceBody.Controls.Count - 1);
            _workspaceBody.Controls.SetChildIndex(_rightDivider, _workspaceBody.Controls.Count - 2);
        }

        _viewHost.BringToFront();
        _workspaceBody.ResumeLayout(true);

        var editorMode = Enum.IsDefined(typeof(MarkdownDisplayMode), state.EditorDisplayMode)
            ? (MarkdownDisplayMode)state.EditorDisplayMode
            : MarkdownDisplayMode.Split;
        _editorView.RestoreEditorState(editorMode, state.EditorFocusMode);
        UpdateViewToggleIcons();
    }

    private async Task RestoreWorkspaceSessionAsync(WorkspaceSessionState? state)
    {
        if (state is null)
        {
            await RefreshWorkspaceAsync();
            return;
        }

        if (Enum.IsDefined(typeof(NavScope), state.ActiveScope))
        {
            _activeScope = (NavScope)state.ActiveScope;
        }

        if (_activeScope == NavScope.Space && state.ActiveSpaceId.HasValue)
        {
            var existingSpace = await _context.Spaces.GetByIdAsync(state.ActiveSpaceId.Value);
            if (existingSpace is not null && !existingSpace.IsDeleted)
            {
                _activeSpaceId = existingSpace.Id;
            }
            else
            {
                _activeScope = NavScope.AllItems;
                _activeSpaceId = null;
            }
        }

        var existingItemIds = (await _context.Items.ListAllAsync()).Select(i => i.Id).ToHashSet();
        _openTabIds.Clear();
        foreach (var id in state.OpenTabIds.Distinct())
        {
            if (existingItemIds.Contains(id))
            {
                _openTabIds.Add(id);
            }
        }

        _openFileTabs.Clear();
        foreach (var fp in state.OpenFileTabs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(fp) && File.Exists(fp))
            {
                _openFileTabs.Add(fp);
            }
        }

        _allTabsClosed = state.AllTabsClosed;
        _selectedItemId = state.SelectedItemId.HasValue && existingItemIds.Contains(state.SelectedItemId.Value)
            ? state.SelectedItemId
            : _openTabIds.LastOrDefault() is var fallback && fallback != Guid.Empty ? fallback : null;

        var restoredViewMode = Enum.IsDefined(typeof(WorkspaceViewMode), state.ActiveViewMode)
            ? (WorkspaceViewMode)state.ActiveViewMode
            : WorkspaceViewMode.Editor;
        _activeViewMode = restoredViewMode;

        var targetView = _allViews.First(v => v.ViewMode == _activeViewMode);
        _viewHost.Controls.Clear();
        _viewHost.Controls.Add(targetView.AsControl);
        UpdateViewToggleIcons();

        await RefreshWorkspaceAsync();

        if (!string.IsNullOrWhiteSpace(state.ActiveFilePath) && File.Exists(state.ActiveFilePath))
        {
            OpenFileInCenterTab(state.ActiveFilePath);
        }
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Oemcomma))
        {
            _ = OpenSettingsAsync();
            return true;
        }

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
            var attachToExisting = _selectedItemId;
            foreach (var path in paths)
            {
                var link = await _context.FileLinkService.AttachPhysicalPathAsync(path, attachToExisting, _activeSpaceId);
                lastItemId = link.WorkspaceItemId;
            }

            if (_activeViewMode == WorkspaceViewMode.Graph || _activeViewMode == WorkspaceViewMode.Board || _activeViewMode == WorkspaceViewMode.Grid)
            {
                await RefreshWorkspaceAsync();
                var tr = _context.Localization.CurrentLanguage == "tr";
                ShowToast(
                    tr ? "Dosya Bağlandı" : "File Linked",
                    tr ? $"{paths.Length} dosya mevcut görünümde bağlandı." : $"Linked {paths.Length} file(s).",
                    MicaGlyph.LinkFile);
            }
            else if (lastItemId.HasValue)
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

        _allTabsClosed = false;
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

        _allTabsClosed = false;
        _selectedItemId = nextId;
        await SwitchViewAsync(WorkspaceViewMode.Editor);
    }

    private async Task SwitchViewAsync(WorkspaceViewMode mode)
    {
        _editorView.FlushPendingSave();
        _isSettingsOpen = false;
        _activeFilePath = null;
        _contextPanel.SetActiveFilePath(null);
        _activeViewMode = mode;
        var targetView = _allViews.First(v => v.ViewMode == mode);
        _viewHost.Controls.Clear();
        _viewHost.Controls.Add(targetView.AsControl);
        UpdateViewToggleIcons();
        await RefreshWorkspaceAsync();
    }

    private void SwitchLeftSidebarMode(LeftSidebarMode mode)
    {
        _activeLeftPane = mode;
        if (!_leftSidebar.Visible)
        {
            _leftSidebar.Visible = true;
            _leftDivider.Visible = true;
        }

        _leftExplorerHost.Visible = mode == LeftSidebarMode.Explorer;
        _leftCodebasePanel.Visible = mode == LeftSidebarMode.Codebase;
        _leftContextPanel.Visible = mode == LeftSidebarMode.Context;
        UpdateViewToggleIcons();
    }

    private void OpenFileInCenterTab(string filePath, int? lineNumber = null)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        _editorView.FlushPendingSave();
        _isSettingsOpen = false;
        _activeFilePath = filePath;
        _contextPanel.SetActiveFilePath(filePath);

        if (!_openFileTabs.Any(p => string.Equals(p, filePath, StringComparison.OrdinalIgnoreCase)))
        {
            _openFileTabs.Add(filePath);
            while (_openFileTabs.Count > 5)
            {
                _openFileTabs.RemoveAt(0);
            }
        }

        _fileViewer.ApplyTheme(_context.Theme);
        _fileViewer.ApplyLocalization(_context.Localization);
        _fileViewer.OpenFile(filePath, lineNumber);
        _viewHost.Controls.Clear();
        _viewHost.Controls.Add(_fileViewer);
        UpdateViewToggleIcons();
        _ = RenderTabStripAsync();
    }

    private void ToggleLeftSidebar()
    {
        var show = !_leftSidebar.Visible;
        _workspaceBody.SuspendLayout();
        _leftSidebar.Visible = show;
        _leftDivider.Visible = show;
        _viewHost.BringToFront();
        _workspaceBody.ResumeLayout(true);
        _viewHost.PerformLayout();
        UpdateViewToggleIcons();
    }

    private void ToggleRightInspector()
    {
        var show = !_rightInspectorHost.Visible;
        _workspaceBody.SuspendLayout();
        _rightInspectorHost.Visible = show;
        _rightDivider.Visible = show;
        if (show)
        {
            // Keep _rightInspectorHost outermost on the right edge and _rightDivider directly to its left
            _workspaceBody.Controls.SetChildIndex(_rightInspectorHost, _workspaceBody.Controls.Count - 1);
            _workspaceBody.Controls.SetChildIndex(_rightDivider, _workspaceBody.Controls.Count - 2);
        }

        _viewHost.BringToFront();
        _workspaceBody.ResumeLayout(true);
        _viewHost.PerformLayout();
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
        var extraEntries = await BuildCodeQuickEntriesAsync();
        using var dlg = new QuickSwitcherDialog(
            items,
            spaces,
            _context.Theme,
            _context.Localization.GetString("Action.SearchPlaceholder"),
            extraEntries,
            isTurkish: _context.Localization.CurrentLanguage == "tr");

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

            case QuickSwitcherDialog.QuickActionKind.OpenCodeFile or QuickSwitcherDialog.QuickActionKind.OpenCodeSymbol
                when !string.IsNullOrWhiteSpace(dlg.SelectedEntry.TargetPath):
                OpenFileInCenterTab(dlg.SelectedEntry.TargetPath, dlg.SelectedEntry.LineNumber);
                break;

            case QuickSwitcherDialog.QuickActionKind.CreateNote:
                await CreateNewItemAsync();
                break;

            case QuickSwitcherDialog.QuickActionKind.LinkFile:
                await LinkPhysicalFileAsync();
                break;

            case QuickSwitcherDialog.QuickActionKind.LinkFolder:
                await LinkCodeFolderAsync(_activeSpaceId);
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
        if (!_allTabsClosed)
        {
            if (_selectedItemId.HasValue && items.All(i => i.Id != _selectedItemId.Value))
            {
                _selectedItemId = items.FirstOrDefault()?.Id;
            }
            else if (!_selectedItemId.HasValue && items.Count > 0)
            {
                _selectedItemId = items[0].Id;
            }

            // Only seed the initial tab automatically when no tabs are open yet;
            // never re-add a tab that the user explicitly closed.
            if (_openTabIds.Count == 0 && _selectedItemId.HasValue && _activeScope != NavScope.Trash)
            {
                _openTabIds.Add(_selectedItemId.Value);
            }
        }

        var rows = items.Select(WorkspaceItemRow.FromEntity).ToList();
        var selectedDetailed = await LoadSelectedDetailedAsync();

        _editorView.SetTrashMode(_activeScope == NavScope.Trash);
        _editorView.ApplyLocalization(_context.Localization);

        var activeView = _allViews.First(v => v.ViewMode == _activeViewMode);
        if (activeView == _graphView)
        {
            var allSpaces = await _context.Spaces.ListAllAsync();
            var allSpaceRels = await _context.Relations.ListAllSpaceRelationsAsync();
            var allDetailedItems = await _context.Items.ListDetailedAllAsync();
            _graphView.BindWorkspaceGraph(allSpaces, allSpaceRels, allDetailedItems, rows, selectedDetailed);
        }
        else
        {
            activeView.BindItems(rows, selectedDetailed);
            if (activeView == _editorView)
            {
                var allWorkspaceItems = await _context.Items.ListAllAsync();
                _editorView.SetBacklinks(ComputeBacklinks(allWorkspaceItems, selectedDetailed));
            }
        }

        await UpdateBreadcrumbAsync();
        await RenderTabStripAsync();
        UpdateScopeStatusBar(rows);

        if (_rightInspectorHost.Visible)
        {
            await _contextPanel.RefreshAsync(selectedDetailed, _activeSpaceId);
        }

        if (_activeLeftPane == LeftSidebarMode.Codebase)
        {
            await _leftCodebasePanel.RefreshAsync(_selectedItemId, _activeSpaceId);
        }
        else if (_activeLeftPane == LeftSidebarMode.Context)
        {
            await _leftContextPanel.RefreshAsync(selectedDetailed);
        }
    }

    private async Task RenderTabStripAsync()
    {
        var renderVersion = ++_tabRenderVersion;
        var allItems = (await _context.Items.ListAllAsync()).ToDictionary(i => i.Id);
        if (renderVersion != _tabRenderVersion)
        {
            return;
        }

        _openTabIds.RemoveAll(id => !allItems.ContainsKey(id));

        _tabStrip.SuspendLayout();
        try
        {
            _tabStrip.Controls.Clear();
            var p = _context.Theme.Current;

            foreach (var tabId in _openTabIds.ToList())
            {
                var closedTabId = tabId;
                if (!allItems.TryGetValue(closedTabId, out var item))
                {
                    continue;
                }

                var isActive = !_isSettingsOpen && string.IsNullOrWhiteSpace(_activeFilePath) && _selectedItemId == closedTabId;
                var titleText = item.Title.Length > 18 ? item.Title[..16] + ".." : item.Title;
                using var tabFont = new Font("Segoe UI", 8.5f, isActive ? FontStyle.Bold : FontStyle.Regular);
                var measuredWidth = TextRenderer.MeasureText(titleText, tabFont, Size.Empty, TextFormatFlags.NoPadding).Width;

                var pill = new Panel
                {
                    Size = new Size(Math.Clamp(measuredWidth + 42, 80, 166), 28),
                    Padding = new Padding(10, 0, 4, 0),
                    Margin = new Padding(0, 1, 5, 0),
                    BackColor = isActive ? p.Canvas : p.Card,
                    Cursor = Cursors.Hand
                };
                pill.Paint += (_, e) =>
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var rect = new RectangleF(0.5f, 0.5f, pill.Width - 1.5f, pill.Height - 1.5f);
                    using var path = RoundedDrawHelper.CreatePath(rect, 7f);
                    using var borderPen = new Pen(isActive ? Color.FromArgb(180, p.Accent) : p.Border, 1f);
                    e.Graphics.DrawPath(borderPen, path);
                };

                var lblTitle = new LabelControl
                {
                    Text = titleText,
                    Dock = DockStyle.Fill,
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Cursor = Cursors.Hand
                };
                lblTitle.Appearance.Font = new Font("Segoe UI", 8.5f, isActive ? FontStyle.Bold : FontStyle.Regular);
                lblTitle.Appearance.ForeColor = isActive ? p.Text : p.Muted;
                lblTitle.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
                lblTitle.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
                lblTitle.Appearance.Options.UseFont = true;
                lblTitle.Appearance.Options.UseForeColor = true;
                lblTitle.Appearance.Options.UseTextOptions = true;
                lblTitle.Click += async (_, _) => await NavigateToItemAsync(closedTabId, recordHistory: true);

                var lblClose = new LabelControl
                {
                    Text = "×",
                    Dock = DockStyle.Right,
                    Width = 22,
                    AutoSizeMode = LabelAutoSizeMode.None,
                    Cursor = Cursors.Hand
                };
                lblClose.Appearance.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                lblClose.Appearance.ForeColor = p.Muted;
                lblClose.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
                lblClose.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
                lblClose.Appearance.Options.UseFont = true;
                lblClose.Appearance.Options.UseForeColor = true;
                lblClose.Appearance.Options.UseTextOptions = true;
                lblClose.MouseEnter += (_, _) => lblClose.Appearance.ForeColor = p.Danger;
                lblClose.MouseLeave += (_, _) => lblClose.Appearance.ForeColor = p.Muted;
                lblClose.Click += async (_, _) =>
                {
                    _editorView.FlushPendingSave();
                    _openTabIds.Remove(closedTabId);
                    if (_openTabIds.Count == 0)
                    {
                        _selectedItemId = null;
                        _allTabsClosed = true;
                    }
                    else if (_selectedItemId == closedTabId)
                    {
                        _selectedItemId = _openTabIds[^1];
                    }

                    await RefreshWorkspaceAsync();
                };

                pill.Controls.Add(lblTitle);
                pill.Controls.Add(lblClose);
                _tabStrip.Controls.Add(pill);
            }

            foreach (var filePath in _openFileTabs.ToList())
            {
                var fp = filePath;
                var fileName = Path.GetFileName(fp);
                var isActiveFile = !_isSettingsOpen && string.Equals(_activeFilePath, fp, StringComparison.OrdinalIgnoreCase);
                var display = fileName.Length > 20 ? fileName[..18] + ".." : fileName;
                using var fFont = new Font("Segoe UI", 8.5f, isActiveFile ? FontStyle.Bold : FontStyle.Regular);
                var mw = TextRenderer.MeasureText(display, fFont, Size.Empty, TextFormatFlags.NoPadding).Width;

                var fPill = new Panel
                {
                    Size = new Size(Math.Clamp(mw + 44, 84, 176), 28),
                    Padding = new Padding(10, 0, 4, 0),
                    Margin = new Padding(0, 1, 5, 0),
                    BackColor = isActiveFile ? p.Canvas : p.Card,
                    Cursor = Cursors.Hand
                };
                fPill.Paint += (_, e) =>
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var rect = new RectangleF(0.5f, 0.5f, fPill.Width - 1.5f, fPill.Height - 1.5f);
                    using var path = RoundedDrawHelper.CreatePath(rect, 7f);
                    using var borderPen = new Pen(isActiveFile ? Color.FromArgb(180, p.Success) : p.Border, 1f);
                    e.Graphics.DrawPath(borderPen, path);
                };
                var fLbl = new LabelControl { Text = display, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None, Cursor = Cursors.Hand };
                fLbl.Appearance.Font = new Font("Segoe UI", 8.5f, isActiveFile ? FontStyle.Bold : FontStyle.Regular);
                fLbl.Appearance.ForeColor = isActiveFile ? p.Text : p.Muted;
                fLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
                fLbl.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
                fLbl.Appearance.Options.UseFont = true;
                fLbl.Appearance.Options.UseForeColor = true;
                fLbl.Appearance.Options.UseTextOptions = true;
                fLbl.Click += (_, _) => OpenFileInCenterTab(fp);

                var fClose = new LabelControl { Text = "×", Dock = DockStyle.Right, Width = 22, AutoSizeMode = LabelAutoSizeMode.None, Cursor = Cursors.Hand };
                fClose.Appearance.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                fClose.Appearance.ForeColor = p.Muted;
                fClose.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
                fClose.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
                fClose.Appearance.Options.UseFont = true;
                fClose.Appearance.Options.UseForeColor = true;
                fClose.Appearance.Options.UseTextOptions = true;
                fClose.MouseEnter += (_, _) => fClose.Appearance.ForeColor = p.Danger;
                fClose.MouseLeave += (_, _) => fClose.Appearance.ForeColor = p.Muted;
                fClose.Click += async (_, _) =>
                {
                    _openFileTabs.RemoveAll(x => string.Equals(x, fp, StringComparison.OrdinalIgnoreCase));
                    if (string.Equals(_activeFilePath, fp, StringComparison.OrdinalIgnoreCase))
                    {
                        var nextFile = _openFileTabs.LastOrDefault();
                        if (nextFile is not null)
                        {
                            OpenFileInCenterTab(nextFile);
                        }
                        else
                        {
                            _activeFilePath = null;
                            await SwitchViewAsync(_activeViewMode);
                        }
                    }
                    else
                    {
                        await RenderTabStripAsync();
                    }
                };
                fPill.Controls.Add(fLbl);
                fPill.Controls.Add(fClose);
                _tabStrip.Controls.Add(fPill);
            }

            if (_isSettingsOpen)
            {
                var settingsTitle = _context.Localization.GetString("Settings.Title");
                var sPill = new Panel
                {
                    Size = new Size(132, 28),
                    Padding = new Padding(10, 0, 4, 0),
                    Margin = new Padding(0, 1, 5, 0),
                    BackColor = p.Canvas,
                    Cursor = Cursors.Hand
                };
                sPill.Paint += (_, e) =>
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var rect = new RectangleF(0.5f, 0.5f, sPill.Width - 1.5f, sPill.Height - 1.5f);
                    using var path = RoundedDrawHelper.CreatePath(rect, 7f);
                    using var borderPen = new Pen(Color.FromArgb(180, p.Accent), 1f);
                    e.Graphics.DrawPath(borderPen, path);
                };
                var sLbl = new LabelControl { Text = settingsTitle, Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
                sLbl.Appearance.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                sLbl.Appearance.ForeColor = p.Text;
                sLbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
                sLbl.Appearance.Options.UseFont = true;
                sLbl.Appearance.Options.UseForeColor = true;
                sLbl.Appearance.Options.UseTextOptions = true;
                var sClose = new LabelControl { Text = "×", Dock = DockStyle.Right, Width = 22, AutoSizeMode = LabelAutoSizeMode.None, Cursor = Cursors.Hand };
                sClose.Appearance.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
                sClose.Appearance.ForeColor = p.Muted;
                sClose.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
                sClose.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
                sClose.Appearance.Options.UseFont = true;
                sClose.Appearance.Options.UseForeColor = true;
                sClose.Appearance.Options.UseTextOptions = true;
                sClose.MouseEnter += (_, _) => sClose.Appearance.ForeColor = p.Danger;
                sClose.MouseLeave += (_, _) => sClose.Appearance.ForeColor = p.Muted;
                sClose.Click += async (_, _) => await CloseInlineSettingsAsync();
                sPill.Controls.Add(sLbl);
                sPill.Controls.Add(sClose);
                _tabStrip.Controls.Add(sPill);
            }

            var btnNewTab = new MicaButton
            {
                Size = new Size(28, 28),
                Text = "+",
                Kind = MicaButtonKind.Ghost,
                CornerRadius = 6,
                Margin = new Padding(2, 1, 0, 0),
                Font = new Font("Segoe UI Semibold", 10.5f)
            };
            btnNewTab.ApplyTheme(p);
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

        using var clearBrush = new SolidBrush(p.Sidebar);
        e.Graphics.FillRectangle(clearBrush, e.Bounds);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        var pillRect = new RectangleF(e.Bounds.X + 2f, e.Bounds.Y + 2f, e.Bounds.Width - 5f, e.Bounds.Height - 4f);
        if (selected)
        {
            using var pillPath = RoundedDrawHelper.CreatePath(pillRect, 7f);
            using var pillBrush = new SolidBrush(p.Card);
            using var pillPen = new Pen(p.Border, 1f);
            e.Graphics.FillPath(pillBrush, pillPath);
            e.Graphics.DrawPath(pillPen, pillPath);
        }

        var glyph = entry.Scope switch
        {
            NavScope.Unassigned => MicaGlyph.Unassigned,
            NavScope.DetachedLinks => MicaGlyph.Detached,
            NavScope.Trash => MicaGlyph.Trash,
            _ => MicaGlyph.AllItems
        };

        var labelColor = selected ? p.Accent : (entry.IsWarning ? p.Warning : p.Text);
        var iconColor = selected ? p.Accent : (entry.IsWarning ? p.Warning : p.Muted);

        using (var bmp = MicaIcons.Render(glyph, iconColor, 16, p.Accent))
        {
            var iconY = e.Bounds.Y + (e.Bounds.Height - 16) / 2;
            e.Graphics.DrawImage(bmp, e.Bounds.X + 10, iconY, 16, 16);
        }

        using var labelFont = new Font("Segoe UI", 9.5f, selected ? FontStyle.Bold : FontStyle.Regular);
        using var countFont = new Font("Segoe UI Semibold", 8.25f);

        TextRenderer.DrawText(
            e.Graphics,
            entry.Label,
            labelFont,
            new Rectangle(e.Bounds.X + 33, e.Bounds.Y, Math.Max(40, e.Bounds.Width - 82), e.Bounds.Height),
            labelColor,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var countText = entry.Count.ToString();
        var countSize = TextRenderer.MeasureText(countText, countFont, Size.Empty, TextFormatFlags.NoPadding);
        var badgeW = Math.Max(22, countSize.Width + 10);
        var badgeRect = new RectangleF(e.Bounds.Right - badgeW - 8, e.Bounds.Y + (e.Bounds.Height - 20) / 2f, badgeW, 20f);
        using (var badgePath = RoundedDrawHelper.CreatePath(badgeRect, 6f))
        {
            using var badgeBg = new SolidBrush(selected ? p.Sidebar : p.Card);
            e.Graphics.FillPath(badgeBg, badgePath);
        }

        var countColor = entry.IsWarning ? p.Warning : (selected ? p.Text : p.Muted);
        TextRenderer.DrawText(
            e.Graphics,
            countText,
            countFont,
            Rectangle.Round(badgeRect),
            countColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        e.Handled = true;
    }

    private async Task UpdateBreadcrumbAsync()
    {
        var loc = _context.Localization;
        if (_activeScope == NavScope.Space && _activeSpaceId.HasValue)
        {
            var space = await _context.Spaces.GetByIdAsync(_activeSpaceId.Value);
            _activeScopeTitle = space is not null ? space.Name : "Space";
            return;
        }

        var key = _activeScope switch
        {
            NavScope.Unassigned => "Nav.Unassigned",
            NavScope.DetachedLinks => "Nav.DetachedLinks",
            NavScope.Trash => "Nav.Trash",
            _ => "Nav.AllItems"
        };
        _activeScopeTitle = loc.GetString(key);
    }

    private async Task BindSelectedItemDetailsAsync()
    {
        var selectedDetailed = await LoadSelectedDetailedAsync();
        if (_activeViewMode == WorkspaceViewMode.Editor)
        {
            var items = await QueryCurrentScopeItemsAsync();
            var allWorkspaceItems = await _context.Items.ListAllAsync();
            _editorView.BindItems(items.Select(WorkspaceItemRow.FromEntity).ToList(), selectedDetailed);
            _editorView.SetBacklinks(ComputeBacklinks(allWorkspaceItems, selectedDetailed));
        }

        await RenderTabStripAsync();
        if (_rightInspectorHost.Visible)
        {
            await _contextPanel.RefreshAsync(selectedDetailed, _activeSpaceId);
        }

        if (_activeLeftPane == LeftSidebarMode.Codebase)
        {
            await _leftCodebasePanel.RefreshAsync(_selectedItemId, _activeSpaceId);
        }
        else if (_activeLeftPane == LeftSidebarMode.Context)
        {
            await _leftContextPanel.RefreshAsync(selectedDetailed);
        }
    }

    private IReadOnlyList<(Guid Id, string Title)> ComputeBacklinks(
        IReadOnlyList<WorkspaceItem> allItems,
        WorkspaceItem? selectedItem)
    {
        if (selectedItem is null || string.IsNullOrWhiteSpace(selectedItem.Title))
        {
            return [];
        }

        var result = new List<(Guid Id, string Title)>();
        foreach (var other in allItems)
        {
            if (other.Id == selectedItem.Id || other.IsDeleted || string.IsNullOrWhiteSpace(other.ContentMarkdown))
            {
                continue;
            }

            var links = _context.CodebaseInspector.ExtractWikiLinks(other.ContentMarkdown);
            if (links.Any(l => l.TargetTitle.Equals(selectedItem.Title, StringComparison.OrdinalIgnoreCase)))
            {
                result.Add((other.Id, other.Title));
            }
        }

        return result.OrderBy(b => b.Title).ToList();
    }

    private async Task<List<QuickSwitcherDialog.QuickEntry>> BuildCodeQuickEntriesAsync()
    {
        var entries = new List<QuickSwitcherDialog.QuickEntry>();
        var allLinks = await _context.FileLinks.ListAllAsync();
        var repoDirs = allLinks
            .Where(l => l.IsDirectory && Directory.Exists(l.OriginalPath))
            .DistinctBy(l => l.OriginalPath, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var fileCount = 0;
        var symbolFiles = 0;
        foreach (var dir in repoDirs)
        {
            foreach (var item in _context.CodebaseInspector.ScanDirectoryTree(dir.OriginalPath))
            {
                if (item.IsDirectory || _context.CodebaseInspector.IsBinaryExtension(item.Extension))
                {
                    continue;
                }

                if (fileCount++ < 120)
                {
                    entries.Add(new QuickSwitcherDialog.QuickEntry(
                        QuickSwitcherDialog.QuickActionKind.OpenCodeFile,
                        null,
                        item.Name,
                        $"Code · {item.RelativePath}",
                        item.FullPath));
                }

                if (symbolFiles < 40 && IsSymbolIndexable(item.FullPath))
                {
                    symbolFiles++;
                    var preview = _context.CodebaseInspector.ReadCodePreview(item.FullPath);
                    if (!preview.IsBinary)
                    {
                        foreach (var sym in _context.CodebaseInspector.ExtractSymbols(preview).Take(6))
                        {
                            entries.Add(new QuickSwitcherDialog.QuickEntry(
                                QuickSwitcherDialog.QuickActionKind.OpenCodeSymbol,
                                null,
                                $"{sym.Kind} {sym.Name}",
                                $"{item.Name}:{sym.LineNumber}",
                                item.FullPath,
                                sym.LineNumber));
                        }
                    }
                }
            }
        }

        return entries;
    }

    private static bool IsSymbolIndexable(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.Equals(".cs", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".ts", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".tsx", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".js", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".py", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".go", StringComparison.OrdinalIgnoreCase) ||
               ext.Equals(".rs", StringComparison.OrdinalIgnoreCase);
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
            ShowToast(_context.Localization.GetString("Action.LinkFile"), link.DisplayName, MicaGlyph.LinkFile);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task LinkCodeFolderAsync(Guid? targetSpaceId)
    {
        using var dialog = new FolderBrowserDialog();
        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            return;
        }

        try
        {
            var link = await _context.FileLinkService.AttachPhysicalPathAsync(dialog.SelectedPath, _selectedItemId, targetSpaceId);
            await SelectItemWithHistoryAsync(link.WorkspaceItemId, recordHistory: true);
            SwitchLeftSidebarMode(LeftSidebarMode.Codebase);

            await RefreshWorkspaceAsync();
            ShowToast(_context.Localization.GetString("Code.AttachFolder"), link.DisplayName, MicaGlyph.CodeRepo);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task UpdateBoardTaskStatusAsync(Guid itemId, WorkTaskStatus newStatus)
    {
        try
        {
            var item = await _context.Items.GetByIdAsync(itemId);
            if (item is null || item.IsDeleted)
            {
                return;
            }

            var enableTask = newStatus != WorkTaskStatus.None;
            await _context.ItemService.ConfigureTaskAsync(itemId, enableTask, newStatus, item.Priority, item.DueDateUtc);
            await RefreshWorkspaceAsync();
            ShowToast("Kanban", $"{item.Title} -> {newStatus}", MicaGlyph.ViewBoard);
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
            await RefreshWorkspaceAsync();
            ShowToast(_context.Localization.GetString("Action.VerifyLinks"), $"Verification complete. Detached links: {detached}.", MicaGlyph.VerifyLinks);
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
            var existing = await _context.Items.GetByIdAsync(payload.ItemId);
            var titleChanged = existing is not null && !string.Equals(existing.Title, payload.Title, StringComparison.Ordinal);

            await _context.ItemService.UpdateContentAsync(payload.ItemId, payload.Title, payload.Markdown);
            await _context.ItemService.ConfigureTaskAsync(
                payload.ItemId,
                payload.IsTask,
                payload.Status,
                payload.Priority,
                payload.DueDate);

            if (payload.IsSilent && _activeViewMode == WorkspaceViewMode.Editor)
            {
                var updated = await _context.Items.GetDetailedByIdAsync(payload.ItemId);
                if (updated is not null)
                {
                    _editorView.UpdateItemRowInPlace(WorkspaceItemRow.FromEntity(updated));
                }

                if (titleChanged)
                {
                    await RenderTabStripAsync();
                }

                return;
            }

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
            ShowToast(_context.Localization.GetString("Action.ExportMarkdown"), Path.GetFileName(saveDialog.FileName), MicaGlyph.ExportMarkdown);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task ExportItemPdfAsync(Guid itemId)
    {
        var detailed = await _context.Items.GetDetailedByIdAsync(itemId);
        if (detailed is null)
        {
            return;
        }

        using var saveDialog = new SaveFileDialog
        {
            Filter = "PDF Document (*.pdf)|*.pdf",
            FileName = $"{SanitizeFileName(detailed.Title)}.pdf"
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            PdfWorkspaceExporter.ExportReport(
                saveDialog.FileName,
                detailed.Title,
                _activeScopeTitle,
                [detailed],
                _context.Localization.CurrentLanguage);
            ShowToast(_context.Localization.GetString("Action.ExportPdf"), Path.GetFileName(saveDialog.FileName), MicaGlyph.PdfExport);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task ExportCurrentScopePdfAsync()
    {
        var allDetailed = await _context.Items.ListDetailedAllAsync();
        var scoped = await QueryCurrentScopeItemsAsync();
        var scopedIds = scoped.Select(s => s.Id).ToHashSet();
        var detailedInScope = allDetailed.Where(i => scopedIds.Contains(i.Id)).ToList();

        using var saveDialog = new SaveFileDialog
        {
            Filter = "PDF Document (*.pdf)|*.pdf",
            FileName = $"{SanitizeFileName(_activeScopeTitle)}_Report.pdf"
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            PdfWorkspaceExporter.ExportReport(
                saveDialog.FileName,
                $"Mica — {_activeScopeTitle}",
                _activeScopeTitle,
                detailedInScope,
                _context.Localization.CurrentLanguage);
            ShowToast(_context.Localization.GetString("Action.ExportPdf"), Path.GetFileName(saveDialog.FileName), MicaGlyph.PdfExport);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task CreateLinkedTaskForCodeFileAsync(string filePath)
    {
        try
        {
            _editorView.FlushPendingSave();
            var fileName = Path.GetFileName(filePath);
            var title = _context.Localization.CurrentLanguage == "tr"
                ? $"{fileName} inceleme görevi"
                : $"Review {fileName}";
            var body = $"# {fileName}\n\nLinked source file: `{filePath}`\n\n- [ ] Inspect implementation\n- [ ] Document edge cases";
            var item = await _context.ItemService.CreateItemAsync(title, body, _activeSpaceId);
            await _context.ItemService.ConfigureTaskAsync(item.Id, true, WorkTaskStatus.Todo, WorkTaskPriority.Medium, null);
            await _context.FileLinkService.AttachPhysicalPathAsync(filePath, item.Id, _activeSpaceId);
            await NavigateToItemAsync(item.Id, recordHistory: true);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task HandleWikiLinkActivatedAsync(Guid sourceItemId, string targetTitle)
    {
        try
        {
            var allItems = await _context.Items.ListAllAsync();
            var match = allItems.FirstOrDefault(i => string.Equals(i.Title.Trim(), targetTitle.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                if (match.Id != sourceItemId)
                {
                    var existing = await _context.Relations.FindItemRelationAsync(sourceItemId, match.Id, "wiki-link");
                    if (existing is null)
                    {
                        await _context.ItemService.AddRelationAsync(sourceItemId, match.Id, "wiki-link");
                    }
                }

                await NavigateToItemAsync(match.Id, recordHistory: true);
                return;
            }

            var prompt = _context.Localization.CurrentLanguage == "tr"
                ? $"'{targetTitle}' başlıklı bir öğe bulunamadı. Oluşturup wiki-bağı kurmak ister misin?"
                : $"No item titled '{targetTitle}' exists yet. Create it and link via wiki-link?";
            if (!MicaDialogs.Confirm(this, _context.Localization.GetString("Editor.WikiLinks"), prompt))
            {
                return;
            }

            var created = await _context.ItemService.CreateItemAsync(targetTitle, string.Empty, _activeSpaceId);
            await _context.ItemService.AddRelationAsync(sourceItemId, created.Id, "wiki-link");
            await NavigateToItemAsync(created.Id, recordHistory: true);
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

    private async Task RemoveFileLinkByIdAsync(Guid linkId)
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        var msg = tr
            ? "Bu dosya referansı kaldırılsın mı?\n(Diskteki fiziksel dosya kesinlikle silinmez.)"
            : "Remove this file link reference?\n(The physical file on disk will NOT be deleted.)";
        if (!MicaDialogs.Confirm(this, tr ? "Dosya Bağlantısını Kaldır" : "Unlink File Reference", msg))
        {
            return;
        }

        try
        {
            await _context.FileLinkService.RemoveLinkAsync(linkId);
            await RefreshWorkspaceAsync();
            ShowToast(tr ? "Bağ Kaldırıldı" : "Link Removed", tr ? "Fiziksel dosya korundu." : "Physical file untouched.", MicaGlyph.Trash);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private async Task HandleGraphQuickLinkAsync(GraphNodeLinkRequest req)
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        try
        {
            var srcIsSpace = req.SourceKind == "Space";
            var tgtIsSpace = req.TargetKind == "Space";

            if (srcIsSpace && !tgtIsSpace)
            {
                await _context.ItemService.AssignToSpaceAsync(req.TargetId, req.SourceId);
                await RefreshWorkspaceAsync();
                ShowToast(tr ? "Alana Eklendi" : "Assigned to Space", $"{req.TargetLabel} → {req.SourceLabel}", MicaGlyph.NewSpace);
                return;
            }

            if (!srcIsSpace && tgtIsSpace)
            {
                await _context.ItemService.AssignToSpaceAsync(req.SourceId, req.TargetId);
                await RefreshWorkspaceAsync();
                ShowToast(tr ? "Alana Eklendi" : "Assigned to Space", $"{req.SourceLabel} → {req.TargetLabel}", MicaGlyph.NewSpace);
                return;
            }

            using var dlg = new LinkRelationDialog(
                [(req.TargetId, req.TargetLabel)],
                tr ? $"İlişki Kur: {req.SourceLabel} → {req.TargetLabel}" : $"Link: {req.SourceLabel} → {req.TargetLabel}",
                tr ? "Hedef" : "Target",
                _context.Localization,
                _context.Theme);
            if (dlg.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            if (srcIsSpace && tgtIsSpace)
            {
                await _context.SpaceService.AddSemanticRelationAsync(req.SourceId, req.TargetId, dlg.RelationLabel);
            }
            else
            {
                await _context.ItemService.AddRelationAsync(req.SourceId, req.TargetId, dlg.RelationLabel);
            }

            await RefreshWorkspaceAsync();
            ShowToast(tr ? "İlişki Kuruldu" : "Relation Linked", $"{req.SourceLabel} → {req.TargetLabel}", MicaGlyph.Backlink);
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
        if (_isSettingsOpen)
        {
            await CloseInlineSettingsAsync();
            return;
        }

        _editorView.FlushPendingSave();
        _isSettingsOpen = true;
        _settingsView.ApplyTheme(_context.Theme);
        _settingsView.ApplyLocalization(_context.Localization);
        await _settingsView.LoadCurrentAsync();

        _viewHost.Controls.Clear();
        _viewHost.Controls.Add(_settingsView);
        UpdateViewToggleIcons();
        await RenderTabStripAsync();
    }

    private async Task CloseInlineSettingsAsync()
    {
        if (!_isSettingsOpen)
        {
            return;
        }

        _isSettingsOpen = false;
        await SwitchViewAsync(_activeViewMode);
    }

    private void UpdateScopeStatusBar(IReadOnlyList<WorkspaceItemRow> rows)
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        var detachedCount = rows.Sum(r => r.DetachedFileCount);
        var scopeText = _activeScopeTitle;
        var itemsText = tr ? $"{rows.Count} öğe" : $"{rows.Count} items";
        var detachedSuffix = detachedCount > 0
            ? (tr ? $"  ·  ⚠ {detachedCount} kopuk bağ" : $"  ·  ⚠ {detachedCount} detached")
            : string.Empty;
        _lblStatusLeft.Text = $"{scopeText}  ·  {itemsText}{detachedSuffix}  ·  UTF-8 · Markdown";
    }

    private void UpdateEditorStatusBar(string wordStats, string saveLabel, bool isDirty)
    {
        var p = _context.Theme.Current;
        _lblStatusWords.Text = wordStats;
        _lblStatusSave.Text = saveLabel;
        _lblStatusSave.Appearance.ForeColor = isDirty ? p.Warning : p.Success;
        _lblStatusSave.Appearance.Options.UseForeColor = true;
    }

    private async void OnLanguageChanged(object? sender, EventArgs e)
    {
        if (IsDisposed)
        {
            return;
        }

        ApplyLocalization();
        if (_isLoaded)
        {
            await RefreshNavCountsAsync();
            await UpdateBreadcrumbAsync();
        }
    }

    private async void OnThemeChanged(object? sender, EventArgs e)
    {
        if (IsDisposed)
        {
            return;
        }

        ApplyTheme();
        if (_isLoaded)
        {
            await RenderTabStripAsync();
        }
    }

    private void ApplyTheme()
    {
        var theme = _context.Theme;
        var p = theme.Current;
        var railBg = p.IsDark ? ColorTranslator.FromHtml("#13141B") : ColorTranslator.FromHtml("#E4E8F2");

        theme.ApplyWindowChrome(this);
        BackColor = p.Canvas;
        ForeColor = p.Text;
        _topBar.BackColor = p.Sidebar;
        _activityBar.BackColor = railBg;
        _statusBar.BackColor = railBg;
        _leftSidebar.BackColor = p.Sidebar;
        _workspaceBody.BackColor = p.Canvas;
        _viewHost.BackColor = p.Canvas;
        _rightInspectorHost.BackColor = p.Sidebar;

        foreach (var div in new[] { _topDivider, _topTabSep, _activityDivider, _activityViewsSep, _activitySettingsSep, _statusDivider, _leftIconsDivider, _spacesHeaderDivider })
        {
            div.BackColor = p.Border;
        }

        _leftDivider.ApplyTheme(p);
        _rightDivider.ApplyTheme(p);

        _lblSpacesHeader.Appearance.ForeColor = p.Muted;
        _lblSpacesHeader.Appearance.Options.UseForeColor = true;
        _lblStatusLeft.Appearance.ForeColor = p.Muted;
        _lblStatusLeft.Appearance.Options.UseForeColor = true;
        _lblStatusWords.Appearance.ForeColor = p.Muted;
        _lblStatusWords.Appearance.Options.UseForeColor = true;

        _btnToggleLeft.ApplyTheme(p);
        _btnToggleRight.ApplyTheme(p);
        _btnActivitySearch.ApplyTheme(p);
        _leftExplorerHost.BackColor = p.Sidebar;
        _leftCodebasePanel.ApplyTheme(theme);
        _leftContextPanel.ApplyTheme(theme);

        _btnMiniNewNote.ApplyTheme(p);
        _btnMiniNewSpace.ApplyTheme(p);
        _btnMiniLinkFile.ApplyTheme(p);
        _btnMiniLinkFolder.ApplyTheme(p);
        _btnMiniVerifyLinks.ApplyTheme(p);
        _btnMiniImportMd.ApplyTheme(p);
        _btnMiniExportPdf.ApplyTheme(p);

        _alertControl.AppearanceCaption.ForeColor = p.Accent;
        _alertControl.AppearanceText.ForeColor = p.Text;

        theme.StyleListBox(_navFilters, p.Sidebar);
        theme.StyleTreeList(_spaceTree);

        UpdateViewToggleIcons();

        foreach (var v in _allViews)
        {
            v.ApplyTheme(theme);
        }

        _settingsView.ApplyTheme(theme);
        _fileViewer.ApplyTheme(theme);
        _contextPanel.ApplyTheme(theme);
    }

    private void UpdateViewToggleIcons()
    {
        var p = _context.Theme.Current;
        var inWorkspace = !_isSettingsOpen && string.IsNullOrWhiteSpace(_activeFilePath);
        _btnViewEditor.IsActive = inWorkspace && _activeViewMode == WorkspaceViewMode.Editor && _activeLeftPane == LeftSidebarMode.Explorer;
        _btnSideCodebase.IsActive = _leftSidebar.Visible && _activeLeftPane == LeftSidebarMode.Codebase;
        _btnSideContext.IsActive = _leftSidebar.Visible && _activeLeftPane == LeftSidebarMode.Context;
        _btnViewGrid.IsActive = inWorkspace && _activeViewMode == WorkspaceViewMode.Grid;
        _btnViewBoard.IsActive = inWorkspace && _activeViewMode == WorkspaceViewMode.Board;
        _btnViewGraph.IsActive = inWorkspace && _activeViewMode == WorkspaceViewMode.Graph;
        _btnToggleLeft.IsActive = _leftSidebar.Visible;
        _btnToggleRight.IsActive = _rightInspectorHost.Visible;
        _btnSettings.IsActive = _isSettingsOpen;

        _btnViewEditor.ApplyTheme(p);
        _btnSideCodebase.ApplyTheme(p);
        _btnSideContext.ApplyTheme(p);
        _btnViewGrid.ApplyTheme(p);
        _btnViewBoard.ApplyTheme(p);
        _btnViewGraph.ApplyTheme(p);
        _btnActivitySearch.ApplyTheme(p);
        _btnToggleLeft.ApplyTheme(p);
        _btnToggleRight.ApplyTheme(p);
        _btnSettings.ApplyTheme(p);
    }

    private void ApplyLocalization()
    {
        var loc = _context.Localization;
        var tr = loc.CurrentLanguage == "tr";
        Text = loc.GetString("App.Title");

        _lblSpacesHeader.Text = loc.GetString("Nav.Spaces").ToUpperInvariant();

        _toolTip.SetToolTip(_btnToggleLeft, loc.GetString("Nav.Workspace"));
        _toolTip.SetToolTip(_btnViewEditor, loc.GetString("View.Editor"));
        _toolTip.SetToolTip(_btnSideCodebase, loc.GetString("Panel.CodebaseTab"));
        _toolTip.SetToolTip(_btnSideContext, tr ? "Bağlam & Etkinlik" : "Context & Activity");
        _toolTip.SetToolTip(_btnViewGrid, loc.GetString("View.Grid"));
        _toolTip.SetToolTip(_btnViewBoard, loc.GetString("View.Board"));
        _toolTip.SetToolTip(_btnViewGraph, loc.GetString("View.Graph"));
        _toolTip.SetToolTip(_btnActivitySearch, $"{loc.GetString("Action.QuickSwitch")} (Ctrl+K)");
        _toolTip.SetToolTip(_btnToggleRight, loc.GetString("Ai.PanelTitle"));
        _toolTip.SetToolTip(_btnSettings, $"{loc.GetString("Action.Settings")} (Ctrl+,)");
        _toolTip.SetToolTip(_btnMiniNewNote, $"{loc.GetString("Action.NewItem")} (Ctrl+N)");
        _toolTip.SetToolTip(_btnMiniNewSpace, loc.GetString("Action.NewSpace"));
        _toolTip.SetToolTip(_btnMiniLinkFile, $"{loc.GetString("Action.LinkFile")} (Ctrl+O)");
        _toolTip.SetToolTip(_btnMiniLinkFolder, loc.GetString("Code.AttachFolder"));
        _toolTip.SetToolTip(_btnMiniVerifyLinks, loc.GetString("Action.VerifyLinks"));
        _toolTip.SetToolTip(_btnMiniImportMd, $"{loc.GetString("Action.ImportMarkdown")} (Ctrl+I)");
        _toolTip.SetToolTip(_btnMiniExportPdf, loc.GetString("Action.ExportPdf"));

        _mnuNewRootSpace.Caption = loc.GetString("Action.NewSpace");
        _mnuNewSubspace.Caption = loc.GetString("Action.NewSubspace");
        _mnuRenameSpace.Caption = loc.GetString("Action.RenameSpace");
        _mnuLinkSpaceRelation.Caption = loc.GetString("Action.LinkRelatedSpace");
        _mnuLinkCodeFolder.Caption = loc.GetString("Code.AttachFolder");
        _mnuMoveToRoot.Caption = loc.GetString("Action.MoveToRoot");
        _mnuDeleteSpace.Caption = loc.GetString("Action.DeleteSpace");

        foreach (var v in _allViews)
        {
            v.ApplyLocalization(loc);
        }

        _settingsView.ApplyLocalization(loc);
        _fileViewer.ApplyLocalization(loc);
        _leftCodebasePanel.ApplyLocalization(loc);
        _leftContextPanel.ApplyLocalization(loc);
        _contextPanel.ApplyLocalization(loc);
    }

    private void ShowToast(string caption, string text, MicaGlyph glyph)
    {
        var icon = MicaIcons.Render(glyph, _context.Theme.Current.Accent, 20, _context.Theme.Current.Accent);
        _alertControl.Show(this, caption, text, icon);
    }

    private static MicaIconButton CreateMiniIconButton(MicaGlyph glyph) => new()
    {
        Size = new Size(30, 30),
        Glyph = glyph,
        IconSize = 16,
        ShowFrame = false,
        Margin = new Padding(0, 0, 2, 0)
    };

    private static MicaIconButton CreateTopIconButton(MicaGlyph glyph, int width, int height, int iconSize = 17) => new()
    {
        Size = new Size(width, height),
        Glyph = glyph,
        IconSize = iconSize,
        ShowFrame = false,
        Margin = new Padding(2, 0, 2, 0)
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
