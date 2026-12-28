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
/// Compact Context (Spaces, Linked Files, Relations) & Activity Timeline panel hosted in the left sidebar with icon-first controls.
/// </summary>
public sealed class LeftContextPanel : XtraUserControl
{
    private sealed record SpaceChoice(Guid Id, string Name) { public override string ToString() => Name; }
    private sealed record LinkDisplay(FileLink Link, string StatusLabel, bool IsDetached) { public override string ToString() => Link.DisplayName; }
    private sealed record RelationDisplay(Guid TargetId, string Arrow, string Label, string TargetName) { public override string ToString() => TargetName; }
    private sealed record ActivityLogDisplay(string TimeText, string ActionType, string Summary) { public override string ToString() => Summary; }

    private readonly WorkspaceShellContext _context;
    private readonly ToolTip _toolTip = new();

    private readonly LabelControl _lblSpacesCap;
    private readonly ListBoxControl _lstSpaces;
    private readonly ComboBoxEdit _cmbSpaces;
    private readonly MicaIconButton _btnAssignSpace;
    private readonly MicaIconButton _btnRemoveSpace;

    private readonly LabelControl _lblFilesCap;
    private readonly ListBoxControl _lstFiles;
    private readonly MicaIconButton _btnAttachFile;
    private readonly MicaIconButton _btnOpenFile;
    private readonly MicaIconButton _btnRelinkFile;
    private readonly MicaIconButton _btnVerifyLinks;

    private readonly LabelControl _lblRelationsCap;
    private readonly ListBoxControl _lstRelations;
    private readonly MicaIconButton _btnAddRelation;

    private readonly LabelControl _lblActivityCap;
    private readonly ListBoxControl _lstLogs;

    private WorkspaceItem? _selectedItem;

    public LeftContextPanel(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8),
            ColumnCount = 1,
            RowCount = 9
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // Spaces section
        _lblSpacesCap = CreateCap();
        _btnAssignSpace = CreateIcon(MicaGlyph.NewSpace);
        _btnRemoveSpace = CreateIcon(MicaGlyph.Trash);
        _btnAssignSpace.Click += async (_, _) => await AssignSpaceAsync();
        _btnRemoveSpace.Click += async (_, _) => await RemoveSpaceAsync();
        _lstSpaces = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 22, BorderStyle = BorderStyles.NoBorder };
        _cmbSpaces = new ComboBoxEdit { Dock = DockStyle.Fill };
        _cmbSpaces.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        var cmbBox = new MicaRoundedBox(_cmbSpaces, 6, new Padding(7, 3, 5, 2)) { Dock = DockStyle.Fill, Height = 27, Margin = new Padding(0, 4, 0, 8) };

        // Files section (all 4 icon buttons!)
        _lblFilesCap = CreateCap();
        _btnAttachFile = CreateIcon(MicaGlyph.LinkFile);
        _btnOpenFile = CreateIcon(MicaGlyph.OpenExternal);
        _btnRelinkFile = CreateIcon(MicaGlyph.WikiLink);
        _btnVerifyLinks = CreateIcon(MicaGlyph.VerifyLinks);
        _btnAttachFile.Click += async (_, _) => await AttachFileAsync();
        _btnOpenFile.Click += (_, _) => OpenSelectedFile();
        _btnRelinkFile.Click += async (_, _) => await RelinkSelectedFileAsync();
        _btnVerifyLinks.Click += async (_, _) => await VerifyLinksAsync();
        _lstFiles = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 26, BorderStyle = BorderStyles.NoBorder };
        _lstFiles.DrawItem += OnDrawFileItem;
        _lstFiles.DoubleClick += (_, _) => OpenSelectedFile();

        // Relations section
        _lblRelationsCap = CreateCap();
        _btnAddRelation = CreateIcon(MicaGlyph.Backlink);
        _btnAddRelation.Click += async (_, _) => await AddRelationAsync();
        _lstRelations = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 22, BorderStyle = BorderStyles.NoBorder };
        _lstRelations.DoubleClick += (_, _) =>
        {
            if (_lstRelations.SelectedItem is RelationDisplay rel)
            {
                ItemNavigationRequested?.Invoke(this, rel.TargetId);
            }
        };

        // Activity section
        _lblActivityCap = CreateCap();
        _lstLogs = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 40, BorderStyle = BorderStyles.NoBorder };
        _lstLogs.DrawItem += OnDrawLogItem;

        layout.Controls.Add(BuildHeader(_lblSpacesCap, _btnAssignSpace, _btnRemoveSpace), 0, 0);
        layout.Controls.Add(_lstSpaces, 0, 1);
        layout.Controls.Add(cmbBox, 0, 2);
        layout.Controls.Add(BuildHeader(_lblFilesCap, _btnAttachFile, _btnOpenFile, _btnRelinkFile, _btnVerifyLinks), 0, 3);
        layout.Controls.Add(_lstFiles, 0, 4);
        layout.Controls.Add(BuildHeader(_lblRelationsCap, _btnAddRelation), 0, 5);
        layout.Controls.Add(_lstRelations, 0, 6);
        layout.Controls.Add(BuildHeader(_lblActivityCap), 0, 7);
        layout.Controls.Add(_lstLogs, 0, 8);
        Controls.Add(layout);
    }

    public event EventHandler? WorkspaceMutated;
    public event EventHandler<Guid>? ItemNavigationRequested;
    public event EventHandler<string>? FileOpenRequested;

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Sidebar;
        foreach (var cap in new[] { _lblSpacesCap, _lblFilesCap, _lblRelationsCap, _lblActivityCap })
        {
            cap.Appearance.ForeColor = p.Muted;
            cap.Appearance.Options.UseForeColor = true;
        }

        theme.StyleComboBox(_cmbSpaces, p.Card);
        theme.StyleListBox(_lstSpaces, p.Sidebar);
        theme.StyleListBox(_lstFiles, p.Sidebar);
        theme.StyleListBox(_lstRelations, p.Sidebar);
        theme.StyleListBox(_lstLogs, p.Sidebar);

        foreach (var btn in new[] { _btnAssignSpace, _btnRemoveSpace, _btnAttachFile, _btnOpenFile, _btnRelinkFile, _btnVerifyLinks, _btnAddRelation })
        {
            btn.ApplyTheme(p);
        }
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        var tr = loc.CurrentLanguage == "tr";
        _lblSpacesCap.Text = loc.GetString("Panel.SpacesSection").ToUpperInvariant();
        _lblFilesCap.Text = loc.GetString("Panel.FilesSection").ToUpperInvariant();
        _lblRelationsCap.Text = loc.GetString("Panel.RelationsSection").ToUpperInvariant();
        _lblActivityCap.Text = (tr ? "ETKİNLİK" : "ACTIVITY").ToUpperInvariant();

        _toolTip.SetToolTip(_btnAssignSpace, loc.GetString("Panel.AddToSpace"));
        _toolTip.SetToolTip(_btnRemoveSpace, loc.GetString("Panel.RemoveFromSpace"));
        _toolTip.SetToolTip(_btnAttachFile, loc.GetString("Action.LinkFile"));
        _toolTip.SetToolTip(_btnOpenFile, loc.GetString("Action.OpenFile"));
        _toolTip.SetToolTip(_btnRelinkFile, loc.GetString("Action.Relink"));
        _toolTip.SetToolTip(_btnVerifyLinks, loc.GetString("Action.VerifyLinks"));
        _toolTip.SetToolTip(_btnAddRelation, loc.GetString("Panel.AddRelation"));
    }

    public async Task RefreshAsync(WorkspaceItem? selectedItem)
    {
        _selectedItem = selectedItem;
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
                _lstRelations.Items.Add(new RelationDisplay(r.TargetItemId, "→", r.RelationLabel, r.TargetItem?.Title ?? r.TargetItemId.ToString()));
            }

            foreach (var r in selectedItem.IncomingRelations)
            {
                _lstRelations.Items.Add(new RelationDisplay(r.SourceItemId, "←", r.RelationLabel, r.SourceItem?.Title ?? r.SourceItemId.ToString()));
            }
        }

        var logs = await _context.Logs.GetRecentAsync(25);
        _lstLogs.Items.Clear();
        foreach (var log in logs)
        {
            _lstLogs.Items.Add(new ActivityLogDisplay(log.CreatedAtUtc.ToLocalTime().ToString("HH:mm:ss"), log.ActionType.ToString(), log.Summary));
        }

        var hasItem = selectedItem is not null && !selectedItem.IsDeleted;
        _btnAssignSpace.Enabled = hasItem;
        _btnRemoveSpace.Enabled = hasItem;
        _btnAttachFile.Enabled = hasItem;
        _btnAddRelation.Enabled = hasItem;
    }

    private void OnDrawFileItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstFiles.Items.Count || _lstFiles.Items[e.Index] is not LinkDisplay display) return;
        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(selected ? p.CardHover : p.Sidebar, e.Bounds);

        var dotColor = display.IsDetached ? p.Warning : p.Success;
        using (var b = new SolidBrush(dotColor))
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(b, e.Bounds.X + 4, e.Bounds.Y + (e.Bounds.Height - 7) / 2, 7, 7);
        }

        using var f = new Font("Segoe UI", 8.5f);
        TextRenderer.DrawText(e.Graphics, display.Link.DisplayName, f, new Rectangle(e.Bounds.X + 16, e.Bounds.Y, Math.Max(20, e.Bounds.Width - 20), e.Bounds.Height), selected ? p.Accent : p.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnDrawLogItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstLogs.Items.Count || _lstLogs.Items[e.Index] is not ActivityLogDisplay entry) return;
        var p = _context.Theme.Current;
        e.Cache.FillRectangle(p.Sidebar, e.Bounds);

        using var tf = new Font("Consolas", 7.5f);
        using var sf = new Font("Segoe UI", 8f);
        TextRenderer.DrawText(e.Graphics, $"{entry.TimeText} · {entry.ActionType}", tf, new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 3, e.Bounds.Width - 4, 14), p.Accent, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(e.Graphics, entry.Summary, sf, new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 19, e.Bounds.Width - 4, 16), p.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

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
            MicaDialogs.ShowInfo(this, _context.Localization.GetString("Action.VerifyLinks"), $"Detached links found: {detached}.");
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

    private static LabelControl CreateCap()
    {
        var lbl = new LabelControl { Dock = DockStyle.Left, AutoSizeMode = LabelAutoSizeMode.Horizontal, Padding = new Padding(2, 6, 0, 0) };
        lbl.Appearance.Font = new Font("Segoe UI Semibold", 7.75f);
        return lbl;
    }

    private static Panel BuildHeader(LabelControl cap, params Control[] buttons)
    {
        var p = new Panel { Dock = DockStyle.Fill, Height = 28, Margin = new Padding(0, 4, 0, 2) };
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
