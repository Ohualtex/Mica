using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Services.CodeWorkspace;
using Mica.WinForms.Dialogs;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Controls;

/// <summary>
/// Full-height VS Code-style Codebase File Tree for the left sidebar. Clicking any file opens it in the center FileViewerControl.
/// </summary>
public sealed class LeftCodebasePanel : XtraUserControl
{
    private sealed record RepoFolderChoice(string RootPath, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    private readonly WorkspaceShellContext _context;
    private readonly ToolTip _toolTip = new();

    private readonly LabelControl _lblHeader;
    private readonly ComboBoxEdit _cmbRepoFolders;
    private readonly MicaRoundedBox _cmbRepoBox;
    private readonly MicaIconButton _btnAttachFolder;
    private readonly MicaIconButton _btnOpenVsCode;
    private readonly MicaIconButton _btnCreateTask;
    private readonly LabelControl _lblHint;
    private readonly ListBoxControl _lstCodeTree;

    private List<CodeTreeEntry> _codeEntries = [];
    private CodeTreeEntry? _selectedEntry;
    private Guid? _activeSpaceId;
    private Guid? _selectedItemId;
    private bool _suppressRepoSelection;

    public LeftCodebasePanel(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 8, 8, 8),
            ColumnCount = 1,
            RowCount = 4
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Header + Icon-First Action Strip
        var headerRow = new Panel { Dock = DockStyle.Fill, Height = 30, Margin = new Padding(0, 0, 0, 6) };
        _lblHeader = new LabelControl { Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(2, 6, 0, 0) };
        _lblHeader.Appearance.Font = new Font("Segoe UI Semibold", 8.25f);

        var icons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        _btnAttachFolder = CreateIcon(MicaGlyph.LinkFolder);
        _btnOpenVsCode = CreateIcon(MicaGlyph.OpenExternal);
        _btnCreateTask = CreateIcon(MicaGlyph.NewNote);
        _btnCreateTask.Enabled = false;

        _btnAttachFolder.Click += async (_, _) => await AttachCodeFolderAsync();
        _btnOpenVsCode.Click += (_, _) => OpenInVsCode();
        _btnCreateTask.Click += (_, _) =>
        {
            if (_selectedEntry is not null && !_selectedEntry.IsDirectory)
            {
                CreateTaskForFileRequested?.Invoke(this, _selectedEntry.FullPath);
            }
        };
        icons.Controls.AddRange([_btnAttachFolder, _btnOpenVsCode, _btnCreateTask]);
        headerRow.Controls.Add(_lblHeader);
        headerRow.Controls.Add(icons);

        _cmbRepoFolders = new ComboBoxEdit { Dock = DockStyle.Fill };
        _cmbRepoFolders.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbRepoFolders.SelectedIndexChanged += (_, _) =>
        {
            if (!_suppressRepoSelection)
            {
                LoadSelectedRepoTree();
            }
        };
        _cmbRepoBox = new MicaRoundedBox(_cmbRepoFolders, 6, new Padding(8, 3, 6, 3)) { Dock = DockStyle.Fill, Height = 29, Margin = new Padding(0, 0, 0, 6) };

        _lblHint = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(2, 2, 2, 6) };
        _lblHint.Appearance.Font = new Font("Segoe UI", 8.25f);

        _lstCodeTree = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 25, BorderStyle = BorderStyles.NoBorder };
        _lstCodeTree.DrawItem += OnDrawCodeTreeItem;
        _lstCodeTree.SelectedIndexChanged += (_, _) =>
        {
            if (_lstCodeTree.SelectedItem is CodeTreeEntry entry)
            {
                _selectedEntry = entry;
                _btnCreateTask.Enabled = !entry.IsDirectory;
                if (!entry.IsDirectory)
                {
                    FileOpenRequested?.Invoke(this, entry.FullPath);
                }
            }
        };

        layout.Controls.Add(headerRow, 0, 0);
        layout.Controls.Add(_cmbRepoBox, 0, 1);
        layout.Controls.Add(_lblHint, 0, 2);
        layout.Controls.Add(_lstCodeTree, 0, 3);
        Controls.Add(layout);
    }

    public event EventHandler? WorkspaceMutated;
    public event EventHandler<string>? FileOpenRequested;
    public event EventHandler<string>? CreateTaskForFileRequested;

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Sidebar;
        _lblHeader.Appearance.ForeColor = p.Muted;
        _lblHeader.Appearance.Options.UseForeColor = true;
        _lblHint.Appearance.ForeColor = p.Muted;
        _lblHint.Appearance.Options.UseForeColor = true;
        theme.StyleComboBox(_cmbRepoFolders, p.Card);
        theme.StyleListBox(_lstCodeTree, p.Sidebar);
        _btnAttachFolder.ApplyTheme(p);
        _btnOpenVsCode.ApplyTheme(p);
        _btnCreateTask.ApplyTheme(p);
        _lstCodeTree.Invalidate();
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        var tr = loc.CurrentLanguage == "tr";
        _lblHeader.Text = tr ? "KOD TABANI" : "CODEBASE";
        _lblHint.Text = loc.GetString("Code.NoFolderHint");
        _toolTip.SetToolTip(_btnAttachFolder, loc.GetString("Code.AttachFolder"));
        _toolTip.SetToolTip(_btnOpenVsCode, loc.GetString("Code.OpenVsCode"));
        _toolTip.SetToolTip(_btnCreateTask, loc.GetString("Code.CreateLinkedTask"));
    }

    public async Task RefreshAsync(Guid? selectedItemId, Guid? activeSpaceId)
    {
        _selectedItemId = selectedItemId;
        _activeSpaceId = activeSpaceId;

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
                _cmbRepoFolders.Properties.Items.Add(new RepoFolderChoice(d.OriginalPath, d.DisplayName));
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
        _selectedEntry = null;
        _btnCreateTask.Enabled = false;

        if (_cmbRepoFolders.SelectedItem is not RepoFolderChoice choice)
        {
            _lblHint.Visible = true;
            return;
        }

        _lblHint.Visible = false;
        _codeEntries = _context.CodebaseInspector.ScanDirectoryTree(choice.RootPath, maxEntries: 500).ToList();
        foreach (var entry in _codeEntries)
        {
            _lstCodeTree.Items.Add(entry);
        }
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
        e.Cache.FillRectangle(selected ? p.CardHover : p.Sidebar, e.Bounds);

        var indent = entry.Depth * 14 + 4;
        var glyph = entry.IsDirectory ? MicaGlyph.CodeRepo : MicaGlyph.FileCode;
        var iconColor = entry.IsDirectory ? p.Accent : (selected ? p.Accent : p.Muted);

        using (var icon = MicaIcons.Render(glyph, iconColor, 14, p.Accent))
        {
            e.Graphics.DrawImage(icon, e.Bounds.X + indent, e.Bounds.Y + (e.Bounds.Height - 14) / 2, 14, 14);
        }

        using var font = new Font("Segoe UI", 8.75f, entry.IsDirectory ? FontStyle.Bold : FontStyle.Regular);
        var textRect = new Rectangle(e.Bounds.X + indent + 20, e.Bounds.Y, Math.Max(40, e.Bounds.Width - indent - 24), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            entry.Name,
            font,
            textRect,
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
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
            await _context.FileLinkService.AttachPhysicalPathAsync(dlg.SelectedPath, _selectedItemId, _activeSpaceId);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, Text, ex);
        }
    }

    private void OpenInVsCode()
    {
        var target = _selectedEntry?.FullPath ?? (_cmbRepoFolders.SelectedItem as RepoFolderChoice)?.RootPath;
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        if (!CodebaseInspectorService.TryOpenInVsCode(target, out var msg))
        {
            MicaDialogs.ShowWarning(this, _context.Localization.GetString("Code.OpenVsCode"), msg);
        }
    }

    private static MicaIconButton CreateIcon(MicaGlyph glyph) => new()
    {
        Size = new Size(28, 28),
        Glyph = glyph,
        IconSize = 15,
        ShowFrame = false,
        Margin = new Padding(1, 0, 1, 0)
    };
}

/// <summary>
/// Clean, segmented Context (Spaces, Linked Files, Relations) & Activity Timeline panel hosted in the left sidebar.
/// </summary>
public sealed class LeftContextPanel : XtraUserControl
{
    private sealed record SpaceChoice(Guid Id, string Name) { public override string ToString() => Name; }
    private sealed record LinkDisplay(FileLink Link, string StatusLabel, bool IsDetached) { public override string ToString() => Link.DisplayName; }
    private sealed record RelationDisplay(Guid SourceId, Guid TargetId, Guid NavTargetId, string Arrow, string Label, string TargetName) { public override string ToString() => TargetName; }
    private sealed record ActivityLogDisplay(DateTime LocalTime, AuditActionType ActionType, string Summary) { public override string ToString() => Summary; }

    private readonly WorkspaceShellContext _context;
    private readonly ToolTip _toolTip = new();

    private readonly LabelControl _lblPanelTitle;
    private readonly LabelControl _lblActiveItem;
    private readonly Panel _topDivider;
    private readonly MicaSegmentHost _tabSegment;
    private readonly MicaIconButton _btnTabContext;
    private readonly MicaIconButton _btnTabActivity;
    private readonly Panel _contextPage;
    private readonly Panel _activityPage;

    private readonly Panel _divSpaces;
    private readonly Panel _divFiles;

    private readonly LabelControl _lblSpacesCap;
    private readonly LabelControl _lblSpacesEmpty;
    private readonly ListBoxControl _lstSpaces;
    private readonly ComboBoxEdit _cmbSpaces;
    private readonly MicaRoundedBox _cmbSpacesBox;
    private readonly MicaIconButton _btnAssignSpace;
    private readonly MicaIconButton _btnRemoveSpace;

    private readonly LabelControl _lblFilesCap;
    private readonly LabelControl _lblFilesEmpty;
    private readonly ListBoxControl _lstFiles;
    private readonly MicaIconButton _btnAttachFile;
    private readonly MicaIconButton _btnOpenFile;
    private readonly MicaIconButton _btnRelinkFile;
    private readonly MicaIconButton _btnVerifyLinks;
    private readonly MicaIconButton _btnRemoveFile;

    private readonly LabelControl _lblRelationsCap;
    private readonly LabelControl _lblRelationsEmpty;
    private readonly ListBoxControl _lstRelations;
    private readonly MicaIconButton _btnAddRelation;
    private readonly MicaIconButton _btnRemoveRelation;

    private readonly LabelControl _lblActivityHint;
    private readonly ListBoxControl _lstLogs;

    private WorkspaceItem? _selectedItem;

    public LeftContextPanel(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 8, 10, 8),
            ColumnCount = 1,
            RowCount = 4
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Top Header + Active Item subtitle
        var headerBox = new Panel { Dock = DockStyle.Fill, Height = 40, Margin = new Padding(0, 0, 0, 6) };
        _lblPanelTitle = new LabelControl { Dock = DockStyle.Top, AutoSizeMode = LabelAutoSizeMode.None, Height = 18 };
        _lblPanelTitle.Appearance.Font = new Font("Segoe UI Semibold", 8.25f);
        _lblActiveItem = new LabelControl { Dock = DockStyle.Bottom, AutoSizeMode = LabelAutoSizeMode.None, Height = 18 };
        _lblActiveItem.Appearance.Font = new Font("Segoe UI", 8.5f);
        _lblActiveItem.Appearance.TextOptions.Trimming = DevExpress.Utils.Trimming.EllipsisCharacter;
        _lblActiveItem.Appearance.Options.UseTextOptions = true;
        headerBox.Controls.Add(_lblPanelTitle);
        headerBox.Controls.Add(_lblActiveItem);

        // Segmented switcher (Context | Activity)
        _tabSegment = new MicaSegmentHost { Dock = DockStyle.Fill, Height = 30, Padding = new Padding(3), CornerRadius = 7, Margin = new Padding(0, 0, 0, 8) };
        var segGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        segGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        segGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        segGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _btnTabContext = new MicaIconButton { Dock = DockStyle.Fill, BadgeText = "Context", IsActive = true, Margin = new Padding(0, 0, 2, 0) };
        _btnTabActivity = new MicaIconButton { Dock = DockStyle.Fill, BadgeText = "Activity", IsActive = false, Margin = new Padding(2, 0, 0, 0) };
        _btnTabContext.Click += (_, _) => SetActiveTab(false);
        _btnTabActivity.Click += (_, _) => SetActiveTab(true);
        segGrid.Controls.Add(_btnTabContext, 0, 0);
        segGrid.Controls.Add(_btnTabActivity, 1, 0);
        _tabSegment.Controls.Add(segGrid);

        _topDivider = new Panel { Dock = DockStyle.Fill, Height = 1, Margin = new Padding(0, 0, 0, 6) };

        var pageHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) };

        // --- TAB 1: CONTEXT PAGE (Spaces + Linked Files + Relations) ---
        _contextPage = new Panel { Dock = DockStyle.Fill };
        var ctxLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 9
        };
        ctxLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 0: Spaces header
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 28f));   // 1: Spaces list
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 2: Space picker row
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 3: Divider 1
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 4: Files header
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));   // 5: Files list
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 6: Divider 2
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));       // 7: Relations header
        ctxLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));   // 8: Relations list

        // Spaces section
        _lblSpacesCap = CreateCap();
        _btnAssignSpace = CreateIcon(MicaGlyph.NewSpace);
        _btnRemoveSpace = CreateIcon(MicaGlyph.Trash);
        _btnAssignSpace.Click += async (_, _) => await AssignSpaceAsync();
        _btnRemoveSpace.Click += async (_, _) => await RemoveSpaceAsync();

        var spacesHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 4) };
        _lstSpaces = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 28, BorderStyle = BorderStyles.NoBorder };
        _lstSpaces.DrawItem += OnDrawSpaceItem;
        _lblSpacesEmpty = CreateEmptyHint();
        spacesHost.Controls.Add(_lstSpaces);
        spacesHost.Controls.Add(_lblSpacesEmpty);
        _lblSpacesEmpty.BringToFront();

        var spacePickerRow = new TableLayoutPanel { Dock = DockStyle.Fill, Height = 30, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 8) };
        spacePickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        spacePickerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        spacePickerRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        _cmbSpaces = new ComboBoxEdit { Dock = DockStyle.Fill };
        _cmbSpaces.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbSpacesBox = new MicaRoundedBox(_cmbSpaces, 6, new Padding(7, 3, 5, 2)) { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 0, 4, 0) };
        _btnAssignSpace.Margin = new Padding(0, 1, 0, 0);
        spacePickerRow.Controls.Add(_cmbSpacesBox, 0, 0);
        spacePickerRow.Controls.Add(_btnAssignSpace, 1, 0);

        _divSpaces = new Panel { Dock = DockStyle.Fill, Height = 1, Margin = new Padding(0, 2, 0, 6) };

        // Files section
        _lblFilesCap = CreateCap();
        _btnAttachFile = CreateIcon(MicaGlyph.LinkFile);
        _btnOpenFile = CreateIcon(MicaGlyph.OpenExternal);
        _btnRelinkFile = CreateIcon(MicaGlyph.WikiLink);
        _btnVerifyLinks = CreateIcon(MicaGlyph.VerifyLinks);
        _btnRemoveFile = CreateIcon(MicaGlyph.Trash);
        _btnAttachFile.Click += async (_, _) => await AttachFileAsync();
        _btnOpenFile.Click += (_, _) => OpenSelectedFile();
        _btnRelinkFile.Click += async (_, _) => await RelinkSelectedFileAsync();
        _btnVerifyLinks.Click += async (_, _) => await VerifyLinksAsync();
        _btnRemoveFile.Click += async (_, _) => await RemoveSelectedFileLinkAsync();

        var filesHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 6) };
        _lstFiles = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 30, BorderStyle = BorderStyles.NoBorder };
        _lstFiles.DrawItem += OnDrawFileItem;
        _lstFiles.DoubleClick += (_, _) => OpenSelectedFile();
        _lblFilesEmpty = CreateEmptyHint();
        filesHost.Controls.Add(_lstFiles);
        filesHost.Controls.Add(_lblFilesEmpty);
        _lblFilesEmpty.BringToFront();

        _divFiles = new Panel { Dock = DockStyle.Fill, Height = 1, Margin = new Padding(0, 2, 0, 6) };

        // Relations section
        _lblRelationsCap = CreateCap();
        _btnAddRelation = CreateIcon(MicaGlyph.Backlink);
        _btnRemoveRelation = CreateIcon(MicaGlyph.Trash);
        _btnAddRelation.Click += async (_, _) => await AddRelationAsync();
        _btnRemoveRelation.Click += async (_, _) => await RemoveSelectedRelationAsync();

        var relsHost = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 2) };
        _lstRelations = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 32, BorderStyle = BorderStyles.NoBorder };
        _lstRelations.DrawItem += OnDrawRelationItem;
        _lstRelations.DoubleClick += (_, _) =>
        {
            if (_lstRelations.SelectedItem is RelationDisplay rel)
            {
                ItemNavigationRequested?.Invoke(this, rel.NavTargetId);
            }
        };
        _lblRelationsEmpty = CreateEmptyHint();
        relsHost.Controls.Add(_lstRelations);
        relsHost.Controls.Add(_lblRelationsEmpty);
        _lblRelationsEmpty.BringToFront();

        ctxLayout.Controls.Add(BuildHeader(_lblSpacesCap, _btnRemoveSpace), 0, 0);
        ctxLayout.Controls.Add(spacesHost, 0, 1);
        ctxLayout.Controls.Add(spacePickerRow, 0, 2);
        ctxLayout.Controls.Add(_divSpaces, 0, 3);
        ctxLayout.Controls.Add(BuildHeader(_lblFilesCap, _btnAttachFile, _btnOpenFile, _btnRelinkFile, _btnVerifyLinks, _btnRemoveFile), 0, 4);
        ctxLayout.Controls.Add(filesHost, 0, 5);
        ctxLayout.Controls.Add(_divFiles, 0, 6);
        ctxLayout.Controls.Add(BuildHeader(_lblRelationsCap, _btnAddRelation, _btnRemoveRelation), 0, 7);
        ctxLayout.Controls.Add(relsHost, 0, 8);
        _contextPage.Controls.Add(ctxLayout);

        // --- TAB 2: ACTIVITY TIMELINE PAGE ---
        _activityPage = new Panel { Dock = DockStyle.Fill, Visible = false };
        _lblActivityHint = new LabelControl
        {
            Dock = DockStyle.Top,
            AutoSizeMode = LabelAutoSizeMode.None,
            Height = 22,
            Padding = new Padding(2, 0, 2, 4)
        };
        _lblActivityHint.Appearance.Font = new Font("Segoe UI", 8f);
        _lstLogs = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 52, BorderStyle = BorderStyles.NoBorder };
        _lstLogs.DrawItem += OnDrawLogItem;
        _activityPage.Controls.Add(_lstLogs);
        _activityPage.Controls.Add(_lblActivityHint);

        pageHost.Controls.Add(_contextPage);
        pageHost.Controls.Add(_activityPage);

        root.Controls.Add(headerBox, 0, 0);
        root.Controls.Add(_tabSegment, 0, 1);
        root.Controls.Add(_topDivider, 0, 2);
        root.Controls.Add(pageHost, 0, 3);
        Controls.Add(root);
    }

    public event EventHandler? WorkspaceMutated;
    public event EventHandler<Guid>? ItemNavigationRequested;
    public event EventHandler<string>? FileOpenRequested;

    private void SetActiveTab(bool showActivity)
    {
        _btnTabContext.IsActive = !showActivity;
        _btnTabActivity.IsActive = showActivity;
        _contextPage.Visible = !showActivity;
        _activityPage.Visible = showActivity;
        var p = _context.Theme.Current;
        _btnTabContext.ApplyTheme(p);
        _btnTabActivity.ApplyTheme(p);
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Sidebar;
        _contextPage.BackColor = p.Sidebar;
        _activityPage.BackColor = p.Sidebar;
        _topDivider.BackColor = p.Border;
        _divSpaces.BackColor = p.Border;
        _divFiles.BackColor = p.Border;

        _lblPanelTitle.Appearance.ForeColor = p.Muted;
        _lblPanelTitle.Appearance.Options.UseForeColor = true;
        _lblActiveItem.Appearance.ForeColor = p.Text;
        _lblActiveItem.Appearance.Options.UseForeColor = true;
        _lblActivityHint.Appearance.ForeColor = p.Muted;
        _lblActivityHint.Appearance.Options.UseForeColor = true;

        foreach (var cap in new[] { _lblSpacesCap, _lblFilesCap, _lblRelationsCap })
        {
            cap.Appearance.ForeColor = p.Muted;
            cap.Appearance.Options.UseForeColor = true;
        }

        foreach (var hint in new[] { _lblSpacesEmpty, _lblFilesEmpty, _lblRelationsEmpty })
        {
            hint.BackColor = p.Sidebar;
            hint.Appearance.ForeColor = p.Muted;
            hint.Appearance.Options.UseForeColor = true;
        }

        _tabSegment.ApplyTheme(p);
        _btnTabContext.ApplyTheme(p);
        _btnTabActivity.ApplyTheme(p);

        theme.StyleComboBox(_cmbSpaces, p.Card);
        _cmbSpacesBox.ApplyTheme(p);
        theme.StyleListBox(_lstSpaces, p.Sidebar);
        theme.StyleListBox(_lstFiles, p.Sidebar);
        theme.StyleListBox(_lstRelations, p.Sidebar);
        theme.StyleListBox(_lstLogs, p.Sidebar);

        foreach (var btn in new[] { _btnAssignSpace, _btnRemoveSpace, _btnAttachFile, _btnOpenFile, _btnRelinkFile, _btnVerifyLinks, _btnRemoveFile, _btnAddRelation, _btnRemoveRelation })
        {
            btn.ApplyTheme(p);
        }
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        var tr = loc.CurrentLanguage == "tr";
        _lblPanelTitle.Text = tr ? "BAĞLAM & ETKİNLİK" : "CONTEXT & ACTIVITY";
        _btnTabContext.BadgeText = tr ? "Bağlam" : "Context";
        _btnTabActivity.BadgeText = tr ? "Etkinlik" : "Activity";
        _lblSpacesCap.Text = loc.GetString("Panel.SpacesSection").ToUpperInvariant();
        _lblFilesCap.Text = tr ? "BAĞLI DOSYALAR" : "LINKED FILES";
        _lblRelationsCap.Text = loc.GetString("Panel.RelationsSection").ToUpperInvariant();
        _lblActivityHint.Text = tr ? "Son çalışma alanı hareketleri" : "Recent workspace activity";

        _lblSpacesEmpty.Text = tr ? "Bu öğe henüz bir alana bağlı değil" : "Not assigned to any space yet";
        _lblFilesEmpty.Text = tr ? "Bağlı fiziksel dosya yok" : "No linked physical files";
        _lblRelationsEmpty.Text = tr ? "Tanımlı öğe ilişkisi yok" : "No item relations yet";
        UpdateActiveItemLabel();

        _toolTip.SetToolTip(_btnAssignSpace, loc.GetString("Panel.AddToSpace"));
        _toolTip.SetToolTip(_btnRemoveSpace, loc.GetString("Panel.RemoveFromSpace"));
        _toolTip.SetToolTip(_btnAttachFile, loc.GetString("Action.LinkFile"));
        _toolTip.SetToolTip(_btnOpenFile, loc.GetString("Action.OpenFile"));
        _toolTip.SetToolTip(_btnRelinkFile, loc.GetString("Action.Relink"));
        _toolTip.SetToolTip(_btnVerifyLinks, loc.GetString("Action.VerifyLinks"));
        _toolTip.SetToolTip(_btnRemoveFile, tr ? "Dosya Bağlantısını Kaldır (Diskteki dosya silinmez)" : "Unlink File Reference (disk file stays intact)");
        _toolTip.SetToolTip(_btnAddRelation, loc.GetString("Panel.AddRelation"));
        _toolTip.SetToolTip(_btnRemoveRelation, tr ? "Seçili İlişkiyi Kaldır" : "Remove Selected Relation");

        var p = _context.Theme.Current;
        _btnTabContext.ApplyTheme(p);
        _btnTabActivity.ApplyTheme(p);
        _lstLogs.Invalidate();
    }

    private void UpdateActiveItemLabel()
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        _lblActiveItem.Text = _selectedItem is not null
            ? _selectedItem.Title
            : (tr ? "Genel Çalışma Alanı (öğe seçili değil)" : "Workspace Overview (no item selected)");
    }

    public async Task RefreshAsync(WorkspaceItem? selectedItem)
    {
        _selectedItem = selectedItem;
        UpdateActiveItemLabel();

        var allSpaces = await _context.Spaces.ListAllAsync();

        _cmbSpaces.Properties.Items.Clear();
        foreach (var s in allSpaces.OrderBy(x => x.Name))
        {
            _cmbSpaces.Properties.Items.Add(new SpaceChoice(s.Id, s.Name));
        }

        if (_cmbSpaces.Properties.Items.Count > 0)
        {
            _cmbSpaces.SelectedIndex = 0;
        }

        _lstSpaces.Items.Clear();
        _lstFiles.Items.Clear();
        _lstRelations.Items.Clear();

        if (selectedItem is not null)
        {
            foreach (var m in selectedItem.SpaceItems.Where(si => si.Space is not null))
            {
                _lstSpaces.Items.Add(new SpaceChoice(m.SpaceId, m.Space!.Name));
            }

            foreach (var link in selectedItem.FileLinks)
            {
                var isDet = link.Status == FileLinkStatus.Detached;
                var label = _context.Localization.GetString(isDet ? "Status.Detached" : "Status.Active");
                _lstFiles.Items.Add(new LinkDisplay(link, label, isDet));
            }

            foreach (var r in selectedItem.OutgoingRelations)
            {
                _lstRelations.Items.Add(new RelationDisplay(r.SourceItemId, r.TargetItemId, r.TargetItemId, "→", r.RelationLabel, r.TargetItem?.Title ?? r.TargetItemId.ToString()));
            }

            foreach (var r in selectedItem.IncomingRelations)
            {
                _lstRelations.Items.Add(new RelationDisplay(r.SourceItemId, r.TargetItemId, r.SourceItemId, "←", r.RelationLabel, r.SourceItem?.Title ?? r.SourceItemId.ToString()));
            }
        }

        _lblSpacesEmpty.Visible = _lstSpaces.Items.Count == 0;
        _lblFilesEmpty.Visible = _lstFiles.Items.Count == 0;
        _lblRelationsEmpty.Visible = _lstRelations.Items.Count == 0;

        var logs = await _context.Logs.GetRecentAsync(35);
        _lstLogs.Items.Clear();
        foreach (var log in logs)
        {
            _lstLogs.Items.Add(new ActivityLogDisplay(log.CreatedAtUtc.ToLocalTime(), log.ActionType, log.Summary));
        }

        var hasItem = selectedItem is not null && !selectedItem.IsDeleted;
        _btnAssignSpace.Enabled = hasItem;
        _btnRemoveSpace.Enabled = hasItem && _lstSpaces.Items.Count > 0;
        _btnAttachFile.Enabled = hasItem;
        _btnRemoveFile.Enabled = hasItem && _lstFiles.Items.Count > 0;
        _btnAddRelation.Enabled = hasItem;
        _btnRemoveRelation.Enabled = hasItem && _lstRelations.Items.Count > 0;
        _cmbSpaces.Enabled = hasItem;
    }

    private void OnDrawSpaceItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstSpaces.Items.Count || _lstSpaces.Items[e.Index] is not SpaceChoice choice) return;
        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(p.Sidebar, e.Bounds);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rowRect = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 2, Math.Max(20, e.Bounds.Width - 2), Math.Max(16, e.Bounds.Height - 4));
        using (var path = RoundedDrawHelper.CreatePath(rowRect, 6f))
        using (var fill = new SolidBrush(selected ? p.CardHover : (p.IsDark ? p.Card : Color.White)))
        using (var border = new Pen(selected ? p.Accent : p.Border, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        using (var dot = new SolidBrush(p.Accent))
        {
            g.FillEllipse(dot, rowRect.X + 9f, rowRect.Y + (rowRect.Height - 6f) / 2f, 6f, 6f);
        }

        using var f = new Font("Segoe UI Semibold", 8.25f);
        TextRenderer.DrawText(
            g,
            choice.Name,
            f,
            new Rectangle((int)rowRect.X + 21, (int)rowRect.Y, Math.Max(20, (int)rowRect.Width - 26), (int)rowRect.Height),
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnDrawFileItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstFiles.Items.Count || _lstFiles.Items[e.Index] is not LinkDisplay display) return;
        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(p.Sidebar, e.Bounds);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rowRect = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 2, Math.Max(20, e.Bounds.Width - 2), Math.Max(18, e.Bounds.Height - 4));
        using (var path = RoundedDrawHelper.CreatePath(rowRect, 6f))
        using (var fill = new SolidBrush(selected ? p.CardHover : (p.IsDark ? p.Card : Color.White)))
        using (var border = new Pen(selected ? p.Accent : p.Border, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        var statusColor = display.IsDetached ? p.Warning : p.Success;
        using (var dot = new SolidBrush(statusColor))
        {
            g.FillEllipse(dot, rowRect.X + 9f, rowRect.Y + (rowRect.Height - 6.5f) / 2f, 6.5f, 6.5f);
        }

        using var badgeFont = new Font("Segoe UI Semibold", 7f);
        var badgeSz = TextRenderer.MeasureText(display.StatusLabel, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
        var badgeW = badgeSz.Width + 10;
        var badgeRect = new RectangleF(rowRect.Right - badgeW - 6f, rowRect.Y + (rowRect.Height - 16f) / 2f, badgeW, 16f);
        using (var bPath = RoundedDrawHelper.CreatePath(badgeRect, 4f))
        using (var bFill = new SolidBrush(Color.FromArgb(28, statusColor)))
        {
            g.FillPath(bFill, bPath);
        }
        TextRenderer.DrawText(g, display.StatusLabel, badgeFont, Rectangle.Round(badgeRect), statusColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        using var f = new Font("Segoe UI", 8.25f);
        var nameW = Math.Max(20, (int)(badgeRect.X - rowRect.X - 24));
        TextRenderer.DrawText(
            g,
            display.Link.DisplayName,
            f,
            new Rectangle((int)rowRect.X + 21, (int)rowRect.Y, nameW, (int)rowRect.Height),
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnDrawRelationItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstRelations.Items.Count || _lstRelations.Items[e.Index] is not RelationDisplay rel) return;
        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(p.Sidebar, e.Bounds);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rowRect = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 2, Math.Max(20, e.Bounds.Width - 2), Math.Max(18, e.Bounds.Height - 4));
        using (var path = RoundedDrawHelper.CreatePath(rowRect, 6f))
        using (var fill = new SolidBrush(selected ? p.CardHover : (p.IsDark ? p.Card : Color.White)))
        using (var border = new Pen(selected ? p.Accent : p.Border, 1f))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }

        using var arrowFont = new Font("Segoe UI Semibold", 8.5f);
        TextRenderer.DrawText(g, rel.Arrow, arrowFont, new Rectangle((int)rowRect.X + 6, (int)rowRect.Y, 16, (int)rowRect.Height), p.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var rightLimit = rowRect.Right - 6f;
        if (!string.IsNullOrWhiteSpace(rel.Label))
        {
            using var pillFont = new Font("Segoe UI Semibold", 7f);
            var pillSz = TextRenderer.MeasureText(rel.Label, pillFont, new Size(76, 16), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            var pillW = Math.Min(78, pillSz.Width + 10);
            var pillRect = new RectangleF(rowRect.Right - pillW - 6f, rowRect.Y + (rowRect.Height - 16f) / 2f, pillW, 16f);
            using (var pPath = RoundedDrawHelper.CreatePath(pillRect, 4f))
            using (var pFill = new SolidBrush(Color.FromArgb(26, p.Accent)))
            {
                g.FillPath(pFill, pPath);
            }
            TextRenderer.DrawText(g, rel.Label, pillFont, Rectangle.Round(pillRect), p.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            rightLimit = pillRect.X - 4f;
        }

        using var nameFont = new Font("Segoe UI", 8.25f);
        var titleW = Math.Max(20, (int)(rightLimit - (rowRect.X + 24f)));
        TextRenderer.DrawText(
            g,
            rel.TargetName,
            nameFont,
            new Rectangle((int)rowRect.X + 24, (int)rowRect.Y, titleW, (int)rowRect.Height),
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnDrawLogItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstLogs.Items.Count || _lstLogs.Items[e.Index] is not ActivityLogDisplay entry) return;
        var p = _context.Theme.Current;
        var tr = _context.Localization.CurrentLanguage == "tr";
        e.Cache.FillRectangle(p.Sidebar, e.Bounds);

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var railX = e.Bounds.X + 10f;
        var dotY = e.Bounds.Y + 14f;

        // Vertical timeline rail
        using (var railPen = new Pen(Color.FromArgb(p.IsDark ? 95 : 130, p.Border), 1.5f))
        {
            var topY = e.Index == 0 ? dotY : e.Bounds.Y;
            var botY = e.Index == _lstLogs.Items.Count - 1 ? dotY : e.Bounds.Bottom;
            g.DrawLine(railPen, railX, topY, railX, botY);
        }

        var (actionLabel, dotColor) = FormatAuditAction(entry.ActionType, tr, p);
        using (var halo = new SolidBrush(Color.FromArgb(40, dotColor)))
        using (var dot = new SolidBrush(dotColor))
        {
            g.FillEllipse(halo, railX - 5.5f, dotY - 5.5f, 11f, 11f);
            g.FillEllipse(dot, railX - 3.2f, dotY - 3.2f, 6.4f, 6.4f);
        }

        // Content card to the right of the timeline rail
        var cardRect = new RectangleF(e.Bounds.X + 22f, e.Bounds.Y + 3f, Math.Max(40, e.Bounds.Width - 24f), e.Bounds.Height - 6f);
        using (var cPath = RoundedDrawHelper.CreatePath(cardRect, 7f))
        using (var cFill = new SolidBrush(p.IsDark ? p.Card : Color.White))
        using (var cPen = new Pen(Color.FromArgb(p.IsDark ? 120 : 165, p.Border), 1f))
        {
            g.FillPath(cFill, cPath);
            g.DrawPath(cPen, cPath);
        }

        using var actFont = new Font("Segoe UI Semibold", 7.75f);
        using var timeFont = new Font("Segoe UI", 7.25f);
        using var sumFont = new Font("Segoe UI", 8f);

        var timeText = entry.LocalTime.Date == DateTime.Today
            ? entry.LocalTime.ToString("HH:mm")
            : MicaFormat.ShortDate(entry.LocalTime, _context.Localization.CurrentLanguage);

        var leftX = (int)cardRect.X + 8;
        var innerW = Math.Max(20, (int)cardRect.Width - 16);
        TextRenderer.DrawText(g, actionLabel, actFont, new Rectangle(leftX, (int)cardRect.Y + 5, innerW - 44, 16), dotColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, timeText, timeFont, new Rectangle(leftX + innerW - 46, (int)cardRect.Y + 5, 46, 16), p.Muted, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, entry.Summary, sumFont, new Rectangle(leftX, (int)cardRect.Y + 23, innerW, 18), p.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private static (string Label, Color Color) FormatAuditAction(AuditActionType action, bool tr, MicaPalette p) => action switch
    {
        AuditActionType.Created => (tr ? "Oluşturuldu" : "Created", p.Success),
        AuditActionType.Updated => (tr ? "Güncellendi" : "Updated", p.Accent),
        AuditActionType.SoftDeleted => (tr ? "Çöpe Taşındı" : "Moved to Trash", p.Warning),
        AuditActionType.Restored => (tr ? "Geri Yüklendi" : "Restored", p.Success),
        AuditActionType.PermanentlyDeleted => (tr ? "Kalıcı Silindi" : "Deleted", p.Warning),
        AuditActionType.SpaceDeletedWithInheritance => (tr ? "Alan Silindi" : "Space Deleted", p.Warning),
        AuditActionType.FileRelinked => (tr ? "Dosya Bağlandı" : "File Relinked", p.Success),
        AuditActionType.FileDetached => (tr ? "Kopuk Dosya" : "File Detached", p.Warning),
        AuditActionType.AiSuggestionApplied => (tr ? "AI Önerisi" : "AI Applied", p.Accent),
        AuditActionType.MarkdownExported => (tr ? "Dışa Aktarıldı" : "Exported MD", p.Accent),
        AuditActionType.MarkdownImported => (tr ? "İçe Aktarıldı" : "Imported MD", p.Success),
        _ => (action.ToString(), p.Muted)
    };

    private async Task AssignSpaceAsync()
    {
        if (_selectedItem is null || _cmbSpaces.SelectedItem is not SpaceChoice ch) return;
        try { await _context.ItemService.AssignToSpaceAsync(_selectedItem.Id, ch.Id); WorkspaceMutated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { MicaDialogs.ShowWarning(this, Text, ex.Message); }
    }

    private async Task RemoveSpaceAsync()
    {
        if (_selectedItem is null || _lstSpaces.SelectedItem is not SpaceChoice ch) return;
        try { await _context.ItemService.RemoveFromSpaceAsync(_selectedItem.Id, ch.Id); WorkspaceMutated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { MicaDialogs.ShowError(this, Text, ex); }
    }

    private async Task AttachFileAsync()
    {
        if (_selectedItem is null) return;
        using var dlg = new OpenFileDialog();
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { await _context.FileLinkService.AttachPhysicalPathAsync(dlg.FileName, _selectedItem.Id); WorkspaceMutated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { MicaDialogs.ShowError(this, Text, ex); }
    }

    private void OpenSelectedFile()
    {
        if (_lstFiles.SelectedItem is not LinkDisplay display) return;
        if (!display.Link.IsDirectory && File.Exists(display.Link.OriginalPath))
        {
            FileOpenRequested?.Invoke(this, display.Link.OriginalPath);
            return;
        }

        if (Directory.Exists(display.Link.OriginalPath))
        {
            Process.Start(new ProcessStartInfo(display.Link.OriginalPath) { UseShellExecute = true });
        }
    }

    private async Task RelinkSelectedFileAsync()
    {
        if (_lstFiles.SelectedItem is not LinkDisplay display) return;
        using var dlg = new OpenFileDialog { FileName = display.Link.DisplayName };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { await _context.FileLinkService.RelinkAsync(display.Link.Id, dlg.FileName); WorkspaceMutated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { MicaDialogs.ShowError(this, Text, ex); }
    }

    private async Task VerifyLinksAsync()
    {
        try
        {
            var detached = await _context.FileLinkService.VerifyAllLinksAsync();
            var tr = _context.Localization.CurrentLanguage == "tr";
            var msg = tr
                ? $"Doğrulama tamamlandı. Bulunan kopuk dosya bağı: {detached}."
                : $"Verification complete. Detached links found: {detached}.";
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Action.VerifyLinks"), msg);
            WorkspaceMutated?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) { MicaDialogs.ShowError(this, Text, ex); }
    }

    private async Task AddRelationAsync()
    {
        if (_selectedItem is null) return;
        var all = await _context.Items.ListAllAsync();
        var cands = all.Where(i => i.Id != _selectedItem.Id).OrderBy(i => i.Title).Select(i => (i.Id, i.Title)).ToList();
        if (cands.Count == 0) return;
        using var dlg = new LinkRelationDialog(cands, _context.Localization.GetString("RelationDialog.Title"), _context.Localization.GetString("RelationDialog.Target"), _context.Localization, _context.Theme);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try { await _context.ItemService.AddRelationAsync(_selectedItem.Id, dlg.TargetId, dlg.RelationLabel); WorkspaceMutated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { MicaDialogs.ShowWarning(this, Text, ex.Message); }
    }

    private async Task RemoveSelectedFileLinkAsync()
    {
        if (_lstFiles.SelectedItem is not LinkDisplay display) return;
        var tr = _context.Localization.CurrentLanguage == "tr";
        var msg = tr
            ? $"'{display.Link.DisplayName}' dosya referansı kaldırılsın mı?\n(Diskteki fiziksel dosya kesinlikle silinmez.)"
            : $"Remove file link reference '{display.Link.DisplayName}'?\n(The physical file on disk will NOT be deleted.)";
        if (!MicaDialogs.Confirm(this, tr ? "Dosya Bağlantısını Kaldır" : "Unlink File Reference", msg)) return;
        try { await _context.FileLinkService.RemoveLinkAsync(display.Link.Id); WorkspaceMutated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { MicaDialogs.ShowError(this, Text, ex); }
    }

    private async Task RemoveSelectedRelationAsync()
    {
        if (_lstRelations.SelectedItem is not RelationDisplay rel) return;
        var tr = _context.Localization.CurrentLanguage == "tr";
        var msg = tr
            ? $"'{rel.TargetName}' ({rel.Label}) ilişkisi kaldırılsın mı?"
            : $"Remove relation '{rel.TargetName}' ({rel.Label})?";
        if (!MicaDialogs.Confirm(this, tr ? "İlişkiyi Kaldır" : "Remove Relation", msg)) return;
        try { await _context.ItemService.RemoveRelationAsync(rel.SourceId, rel.TargetId, rel.Label); WorkspaceMutated?.Invoke(this, EventArgs.Empty); }
        catch (Exception ex) { MicaDialogs.ShowError(this, Text, ex); }
    }

    private static LabelControl CreateCap()
    {
        var lbl = new LabelControl { Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(2, 6, 0, 0) };
        lbl.Appearance.Font = new Font("Segoe UI Semibold", 7.75f);
        return lbl;
    }

    private static LabelControl CreateEmptyHint()
    {
        var lbl = new LabelControl
        {
            Dock = DockStyle.Fill,
            AutoSizeMode = LabelAutoSizeMode.None,
            Visible = false
        };
        lbl.Appearance.Font = new Font("Segoe UI", 8f, FontStyle.Italic);
        lbl.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
        lbl.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        lbl.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        lbl.Appearance.Options.UseTextOptions = true;
        return lbl;
    }

    private static Panel BuildHeader(LabelControl cap, params Control[] buttons)
    {
        var p = new Panel { Dock = DockStyle.Fill, Height = 26, Margin = new Padding(0, 2, 0, 2) };
        p.Controls.Add(cap);
        if (buttons.Length > 0)
        {
            var fl = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
            fl.Controls.AddRange(buttons);
            p.Controls.Add(fl);
        }
        return p;
    }

    private static MicaIconButton CreateIcon(MicaGlyph glyph) => new()
    {
        Size = new Size(26, 26),
        Glyph = glyph,
        IconSize = 14,
        ShowFrame = false,
        Margin = new Padding(1, 0, 1, 0)
    };
}
