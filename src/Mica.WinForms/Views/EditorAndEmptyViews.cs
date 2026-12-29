using System.Drawing;
using System.Runtime.InteropServices;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Services.CodeWorkspace;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Views;

/// <summary>
/// Controls whether the editor displays raw Markdown, a split Edit+Preview pane, or full formatted Preview.
/// </summary>
public enum MarkdownDisplayMode
{
    Edit = 0,
    Split = 1,
    Preview = 2
}

/// <summary>
/// Serene, Obsidian-inspired empty start screen with crystal emblem and custom-painted pill action buttons.
/// </summary>
public sealed class EmptyStateControl : XtraUserControl
{
    private readonly PictureBox _crystalEmblem;
    private readonly LabelControl _lblHeadline;
    private readonly LabelControl _lblSubtitle;
    private readonly MicaPillButton _btnNewItem;
    private readonly MicaPillButton _btnLinkFile;
    private readonly MicaPillButton _btnImportMd;
    private readonly MicaPillButton _btnQuickSwitch;

    public EmptyStateControl()
    {
        Dock = DockStyle.Fill;

        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6
        };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 26f));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));

        _crystalEmblem = new PictureBox
        {
            Size = new Size(64, 64),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0, 0, 0, 14)
        };

        _lblHeadline = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.None,
            Dock = DockStyle.Fill,
            Height = 44,
            Text = "This is your space."
        };
        _lblHeadline.Appearance.Font = new Font("Segoe UI Semibold", 21f);
        _lblHeadline.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
        _lblHeadline.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _lblHeadline.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        _lblHeadline.Appearance.Options.UseFont = true;
        _lblHeadline.Appearance.Options.UseTextOptions = true;

        _lblSubtitle = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.None,
            Dock = DockStyle.Fill,
            Height = 56,
            Padding = new Padding(24, 4, 24, 18),
            Text = "Start simply with a note or link an existing file without copying it."
        };
        _lblSubtitle.Appearance.Font = new Font("Segoe UI", 10.5f);
        _lblSubtitle.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;
        _lblSubtitle.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Top;
        _lblSubtitle.Appearance.TextOptions.WordWrap = DevExpress.Utils.WordWrap.Wrap;
        _lblSubtitle.Appearance.Options.UseFont = true;
        _lblSubtitle.Appearance.Options.UseTextOptions = true;

        var pillStack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            Anchor = AnchorStyles.None,
            Padding = new Padding(0)
        };

        _btnNewItem = CreatePillButton(MicaGlyph.NewNote, "Ctrl + N", isPrimary: true);
        _btnLinkFile = CreatePillButton(MicaGlyph.LinkFile, "Ctrl + O", isPrimary: false);
        _btnImportMd = CreatePillButton(MicaGlyph.ImportMarkdown, "Ctrl + I", isPrimary: false);
        _btnQuickSwitch = CreatePillButton(MicaGlyph.Search, "Ctrl + K", isPrimary: false);

        _btnNewItem.Click += (_, _) => CreateNoteRequested?.Invoke(this, EventArgs.Empty);
        _btnLinkFile.Click += (_, _) => LinkFileRequested?.Invoke(this, EventArgs.Empty);
        _btnImportMd.Click += (_, _) => ImportMarkdownRequested?.Invoke(this, EventArgs.Empty);
        _btnQuickSwitch.Click += (_, _) => QuickSwitchRequested?.Invoke(this, EventArgs.Empty);

        pillStack.Controls.AddRange([_btnNewItem, _btnLinkFile, _btnImportMd, _btnQuickSwitch]);

        container.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 0);
        container.Controls.Add(_crystalEmblem, 0, 1);
        container.Controls.Add(_lblHeadline, 0, 2);
        container.Controls.Add(_lblSubtitle, 0, 3);
        container.Controls.Add(pillStack, 0, 4);
        container.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 5);

        Controls.Add(container);
    }

    public event EventHandler? CreateNoteRequested;
    public event EventHandler? LinkFileRequested;
    public event EventHandler? ImportMarkdownRequested;
    public event EventHandler? QuickSwitchRequested;

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Canvas;
        _crystalEmblem.Image?.Dispose();
        _crystalEmblem.Image = MicaIcons.Render(MicaGlyph.CrystalLogo, p.Accent, 56, p.Accent);

        _lblHeadline.Appearance.ForeColor = p.Text;
        _lblHeadline.Appearance.Options.UseForeColor = true;
        _lblSubtitle.Appearance.ForeColor = p.Muted;
        _lblSubtitle.Appearance.Options.UseForeColor = true;

        _btnNewItem.ApplyTheme(p);
        _btnLinkFile.ApplyTheme(p);
        _btnImportMd.ApplyTheme(p);
        _btnQuickSwitch.ApplyTheme(p);
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _lblHeadline.Text = localization.GetString("Empty.Headline");
        _lblSubtitle.Text = localization.GetString("Empty.Subtitle");
        _btnNewItem.Text = localization.GetString("Action.NewItem");
        _btnLinkFile.Text = localization.GetString("Action.LinkFile");
        _btnImportMd.Text = localization.GetString("Action.ImportMarkdown");
        _btnQuickSwitch.Text = localization.GetString("Action.QuickSwitcher");
    }

    private static MicaPillButton CreatePillButton(MicaGlyph glyph, string shortcut, bool isPrimary) => new()
    {
        Size = new Size(340, 44),
        Margin = new Padding(0, 5, 0, 5),
        Glyph = glyph,
        ShortcutText = shortcut,
        IsPrimary = isPrimary,
        IconSize = 18,
        CornerRadius = 9,
        Font = new Font("Segoe UI", 10f)
    };
}

/// <summary>
/// Focused editor with custom-drawn card-row item list, debounced auto-save, Edit/Split/Preview Markdown, and inline detached link alert.
/// </summary>
public sealed class EditorViewControl : XtraUserControl, IWorkspaceView
{
    private sealed record StatusChoice(WorkTaskStatus Value, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record PriorityChoice(WorkTaskPriority Value, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly Panel _itemStripHost;
    private readonly MicaSplitter _stripDivider;
    private readonly ListBoxControl _itemList;
    private readonly ContextMenuStrip _itemContextMenu;
    private readonly ToolStripMenuItem _mnuExportMd;
    private readonly ToolStripMenuItem _mnuRestore;
    private readonly ToolStripMenuItem _mnuDelete;

    private readonly Panel _rightHost;
    private readonly EmptyStateControl _emptyState;
    private readonly Panel _writingHost;

    private readonly Panel _editorSubBar;
    private readonly Panel _editorSubDivider;
    private readonly Panel _subBarSep;
    private readonly ToolTip _toolTip = new();
    private readonly MicaIconButton _btnFocusMode;
    private readonly MicaIconButton _btnModeEdit;
    private readonly MicaIconButton _btnModeSplit;
    private readonly MicaIconButton _btnModePreview;
    private readonly MicaButton _btnFmtBold;
    private readonly MicaIconButton _btnFmtCode;
    private readonly MicaIconButton _btnFmtTask;
    private readonly MicaIconButton _btnFmtWiki;
    private readonly MicaIconButton _btnMoreActions;
    private readonly ContextMenuStrip _moreActionsMenu;
    private readonly ToolStripMenuItem _mnuMoreSave;
    private readonly ToolStripMenuItem _mnuMoreExportMd;
    private readonly ToolStripMenuItem _mnuMoreExportPdf;
    private readonly ToolStripMenuItem _mnuMoreRestore;
    private readonly ToolStripMenuItem _mnuMoreDelete;
    private string _lastWordStats = string.Empty;
    private string _lastSaveLabel = string.Empty;

    private readonly MicaCardPanel _detachedBanner;
    private readonly LabelControl _lblDetachedText;
    private readonly MicaButton _btnBannerRelink;

    private readonly TextEdit _txtTitle;
    private readonly RichTextBox _memoContent;
    private readonly SplitContainerControl _splitContainer;
    private readonly RichTextBox _rtfPreview;
    private readonly MicaTogglePill _tglTask;
    private readonly ComboBoxEdit _cmbStatus;
    private readonly ComboBoxEdit _cmbPriority;
    private readonly DateEdit _dtDueDate;
    private readonly TextEdit _txtNewTag;
    private readonly FlowLayoutPanel _tagChipsPanel;
    private readonly FlowLayoutPanel _wikiLinksPanel;
    private readonly LabelControl _lblWikiLinksCap;
    private readonly LabelControl _lblBacklinksCap;
    private IReadOnlyList<(Guid Id, string Title)> _backlinks = [];
    private readonly Panel _metaDivider;

    private readonly System.Windows.Forms.Timer _autoSaveTimer;
    private readonly System.Windows.Forms.Timer _previewDebounceTimer;
    private readonly CodebaseInspectorService _wikiParser = new();
    private string _lastRenderedRtf = string.Empty;
    private string _lastWikiKey = string.Empty;
    private List<WorkspaceItemRow> _rows = [];
    private WorkspaceItem? _currentItem;
    private FileLink? _firstDetachedLink;
    private MicaThemeManager? _theme;
    private ILocalizationService? _loc;
    private MarkdownDisplayMode _displayMode = MarkdownDisplayMode.Split;
    private bool _focusMode;
    private bool _suppressSelection;
    private bool _suppressDirtyTracking;
    private bool _isDirty;
    private bool _isTrashView;

    public EditorViewControl()
    {
        Dock = DockStyle.Fill;

        _autoSaveTimer = new System.Windows.Forms.Timer { Interval = 700 };
        _autoSaveTimer.Tick += (_, _) =>
        {
            _autoSaveTimer.Stop();
            CommitPendingChanges(isSilent: true);
        };

        _previewDebounceTimer = new System.Windows.Forms.Timer { Interval = 140 };
        _previewDebounceTimer.Tick += (_, _) =>
        {
            _previewDebounceTimer.Stop();
            RefreshMarkdownPreview();
            RefreshWikiLinkChips();
        };

        // --- Left Card-Row Strip ---
        _itemStripHost = new Panel { Dock = DockStyle.Left, Width = 254, Padding = new Padding(8, 8, 6, 8) };
        _stripDivider = new MicaSplitter { Dock = DockStyle.Left, Width = 5, MinSize = 215, MinExtra = 380 };

        _itemContextMenu = new ContextMenuStrip();
        _mnuExportMd = new ToolStripMenuItem("Export Markdown");
        _mnuRestore = new ToolStripMenuItem("Restore") { Visible = false };
        _mnuDelete = new ToolStripMenuItem("Move to Trash");
        _mnuExportMd.Click += (_, _) =>
        {
            if (_currentItem is not null)
            {
                ExportMarkdownRequested?.Invoke(this, _currentItem.Id);
            }
        };
        _mnuRestore.Click += (_, _) =>
        {
            if (_currentItem is not null)
            {
                RestoreRequested?.Invoke(this, _currentItem.Id);
            }
        };
        _mnuDelete.Click += (_, _) =>
        {
            if (_currentItem is not null)
            {
                DeleteRequested?.Invoke(this, (_currentItem.Id, _isTrashView));
            }
        };
        _itemContextMenu.Items.AddRange([_mnuExportMd, _mnuRestore, _mnuDelete]);

        _itemList = new ListBoxControl
        {
            Dock = DockStyle.Fill,
            ItemHeight = 88,
            BorderStyle = BorderStyles.NoBorder,
            ContextMenuStrip = _itemContextMenu
        };
        _itemList.DisplayMember = nameof(WorkspaceItemRow.Title);
        _itemList.ValueMember = nameof(WorkspaceItemRow.Id);
        _itemList.DrawItem += OnDrawNoteCardItem;
        _itemList.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
            {
                var idx = _itemList.IndexFromPoint(e.Location);
                if (idx >= 0)
                {
                    _itemList.SelectedIndex = idx;
                }
            }
        };
        _itemList.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressSelection)
            {
                return;
            }

            if (_itemList.SelectedItem is WorkspaceItemRow row)
            {
                CommitPendingChanges(isSilent: true);
                ItemSelected?.Invoke(this, row.Id);
            }
        };
        _itemList.DoubleClick += (_, _) =>
        {
            if (_itemList.SelectedItem is WorkspaceItemRow row)
            {
                ItemActivated?.Invoke(this, row.Id);
                _txtTitle?.Focus();
            }
        };
        _itemStripHost.Controls.Add(_itemList);

        // --- Right Writing Surface ---
        _rightHost = new Panel { Dock = DockStyle.Fill };
        _emptyState = new EmptyStateControl();
        _emptyState.CreateNoteRequested += (_, _) => CreateNoteRequested?.Invoke(this, EventArgs.Empty);
        _emptyState.LinkFileRequested += (_, _) => LinkFileRequested?.Invoke(this, EventArgs.Empty);
        _emptyState.ImportMarkdownRequested += (_, _) => ImportMarkdownRequested?.Invoke(this, EventArgs.Empty);
        _emptyState.QuickSwitchRequested += (_, _) => QuickSwitchRequested?.Invoke(this, EventArgs.Empty);

        _writingHost = new Panel { Dock = DockStyle.Fill };

        // Sleek VS Code-style icon-first editor sub-bar
        _editorSubBar = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(12, 4, 10, 4) };
        _editorSubDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var subLeft = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new Padding(0, 1, 0, 0) };
        _btnFocusMode = new MicaIconButton { Size = new Size(28, 26), Glyph = MicaGlyph.SidebarLeft, IconSize = 15, ShowFrame = false, Margin = new Padding(0, 0, 2, 0) };
        _btnModeEdit = new MicaIconButton { Size = new Size(28, 26), Glyph = MicaGlyph.NewNote, IconSize = 15, ShowFrame = false, Margin = new Padding(0, 0, 2, 0) };
        _btnModeSplit = new MicaIconButton { Size = new Size(28, 26), Glyph = MicaGlyph.ViewEditor, IconSize = 15, ShowFrame = false, IsActive = true, Margin = new Padding(0, 0, 2, 0) };
        _btnModePreview = new MicaIconButton { Size = new Size(28, 26), Glyph = MicaGlyph.OpenExternal, IconSize = 15, ShowFrame = false, Margin = new Padding(0) };

        _subBarSep = new Panel { Size = new Size(1, 16), Margin = new Padding(8, 5, 8, 0) };

        _btnFmtBold = new MicaButton { Size = new Size(28, 26), Text = "B", Kind = MicaButtonKind.Ghost, CornerRadius = 6, Margin = new Padding(0, 0, 2, 0), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
        _btnFmtCode = new MicaIconButton { Size = new Size(28, 26), Glyph = MicaGlyph.CodeSymbol, IconSize = 15, ShowFrame = false, Margin = new Padding(0, 0, 2, 0) };
        _btnFmtTask = new MicaIconButton { Size = new Size(28, 26), Glyph = MicaGlyph.VerifyLinks, IconSize = 15, ShowFrame = false, Margin = new Padding(0, 0, 2, 0) };
        _btnFmtWiki = new MicaIconButton { Size = new Size(28, 26), Glyph = MicaGlyph.WikiLink, IconSize = 15, ShowFrame = false, Margin = new Padding(0) };

        _btnFocusMode.Click += (_, _) => ToggleFocusMode();
        _btnModeEdit.Click += (_, _) => SetDisplayMode(MarkdownDisplayMode.Edit);
        _btnModeSplit.Click += (_, _) => SetDisplayMode(MarkdownDisplayMode.Split);
        _btnModePreview.Click += (_, _) => SetDisplayMode(MarkdownDisplayMode.Preview);
        _btnFmtBold.Click += (_, _) => InsertMarkdownSnippet("**bold text**");
        _btnFmtCode.Click += (_, _) => InsertMarkdownSnippet("`code`");
        _btnFmtTask.Click += (_, _) => InsertMarkdownSnippet("\n- [ ] Task item");
        _btnFmtWiki.Click += (_, _) => InsertMarkdownSnippet("[[Target Note]]");

        subLeft.Controls.AddRange(new Control[]
        {
            _btnFocusMode, _btnModeEdit, _btnModeSplit, _btnModePreview,
            _subBarSep,
            _btnFmtBold, _btnFmtCode, _btnFmtTask, _btnFmtWiki
        });

        _moreActionsMenu = new ContextMenuStrip();
        _mnuMoreSave = new ToolStripMenuItem("Save (Ctrl+S)");
        _mnuMoreExportMd = new ToolStripMenuItem("Export Markdown");
        _mnuMoreExportPdf = new ToolStripMenuItem("Export PDF");
        _mnuMoreRestore = new ToolStripMenuItem("Restore") { Visible = false };
        _mnuMoreDelete = new ToolStripMenuItem("Move to Trash");
        _mnuMoreSave.Click += (_, _) => CommitPendingChanges(isSilent: false);
        _mnuMoreExportMd.Click += (_, _) => { if (_currentItem is not null) ExportMarkdownRequested?.Invoke(this, _currentItem.Id); };
        _mnuMoreExportPdf.Click += (_, _) => { if (_currentItem is not null) ExportPdfRequested?.Invoke(this, _currentItem.Id); };
        _mnuMoreRestore.Click += (_, _) => { if (_currentItem is not null) RestoreRequested?.Invoke(this, _currentItem.Id); };
        _mnuMoreDelete.Click += (_, _) => { if (_currentItem is not null) DeleteRequested?.Invoke(this, (_currentItem.Id, _isTrashView)); };
        _moreActionsMenu.Items.AddRange([_mnuMoreSave, new ToolStripSeparator(), _mnuMoreExportMd, _mnuMoreExportPdf, new ToolStripSeparator(), _mnuMoreRestore, _mnuMoreDelete]);

        _btnMoreActions = new MicaIconButton
        {
            Dock = DockStyle.Right,
            Size = new Size(30, 30),
            Glyph = MicaGlyph.MoreActions,
            IconSize = 17,
            ShowFrame = false
        };
        _btnMoreActions.Click += (_, _) => _moreActionsMenu.Show(_btnMoreActions, new Point(0, _btnMoreActions.Height + 2));

        _editorSubBar.Controls.Add(subLeft);
        _editorSubBar.Controls.Add(_btnMoreActions);

        var bodyContainer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(26, 16, 26, 10) };

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6
        };
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 11));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _txtTitle = new TextEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
        _txtTitle.Properties.Appearance.Font = new Font("Segoe UI Semibold", 18.5f);
        _txtTitle.EditValueChanged += (_, _) => MarkDirty();

        // Detached File Banner (shown only when current item has a missing physical file)
        _detachedBanner = new MicaCardPanel
        {
            Dock = DockStyle.Fill,
            Height = 42,
            CornerRadius = 7,
            Padding = new Padding(12, 6, 10, 6),
            Margin = new Padding(0, 0, 0, 8),
            Visible = false
        };
        _lblDetachedText = new LabelControl { Dock = DockStyle.Fill, AutoSizeMode = LabelAutoSizeMode.None };
        _lblDetachedText.Appearance.TextOptions.VAlignment = DevExpress.Utils.VertAlignment.Center;
        _btnBannerRelink = new MicaButton { Dock = DockStyle.Right, Width = 104, Kind = MicaButtonKind.Primary, CornerRadius = 6 };
        _btnBannerRelink.Click += (_, _) =>
        {
            if (_firstDetachedLink is not null)
            {
                RelinkFileRequested?.Invoke(this, _firstDetachedLink);
            }
        };
        _detachedBanner.Controls.Add(_lblDetachedText);
        _detachedBanner.Controls.Add(_btnBannerRelink);

        var metaFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 4) };
        _tglTask = new MicaTogglePill { Size = new Size(86, 26), Text = "Task", Margin = new Padding(0, 1, 8, 2) };
        _tglTask.Toggled += (_, _) =>
        {
            UpdateTaskControlsEnabled();
            MarkDirty();
        };

        _cmbStatus = new ComboBoxEdit { Width = 104, Margin = new Padding(0, 2, 6, 2) };
        _cmbStatus.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbStatus.SelectedIndexChanged += (_, _) => MarkDirty();

        _cmbPriority = new ComboBoxEdit { Width = 96, Margin = new Padding(0, 2, 6, 2) };
        _cmbPriority.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbPriority.SelectedIndexChanged += (_, _) => MarkDirty();

        PopulateLocalizedTaskDropdowns(isTr: false);

        _dtDueDate = new DateEdit { Width = 108, Margin = new Padding(0, 2, 10, 2) };
        _dtDueDate.Properties.AllowNullInput = DevExpress.Utils.DefaultBoolean.True;
        _dtDueDate.Properties.NullText = "Due date";
        _dtDueDate.EditValueChanged += (_, _) => MarkDirty();

        _tagChipsPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 4, 0) };
        _txtNewTag = new TextEdit { Width = 88, Margin = new Padding(0, 2, 0, 2) };
        _txtNewTag.Properties.NullValuePrompt = "+ tag";
        _txtNewTag.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && _currentItem is not null && !string.IsNullOrWhiteSpace(_txtNewTag.Text))
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                var tag = _txtNewTag.Text.Trim();
                _txtNewTag.Text = string.Empty;
                AddTagRequested?.Invoke(this, (_currentItem.Id, tag));
            }
        };

        var statusBox = new MicaRoundedBox(_cmbStatus, 6, new Padding(7, 3, 4, 2)) { Size = new Size(124, 28), Margin = new Padding(0, 1, 6, 2) };
        var priorityBox = new MicaRoundedBox(_cmbPriority, 6, new Padding(7, 3, 4, 2)) { Size = new Size(116, 28), Margin = new Padding(0, 1, 6, 2) };
        var dueBox = new MicaRoundedBox(_dtDueDate, 6, new Padding(7, 3, 4, 2)) { Size = new Size(118, 28), Margin = new Padding(0, 1, 8, 2) };
        var tagInputBox = new MicaRoundedBox(_txtNewTag, 6, new Padding(8, 4, 6, 3)) { Size = new Size(92, 28), Margin = new Padding(0, 1, 0, 2) };

        metaFlow.Controls.AddRange(new Control[]
        {
            _tglTask, statusBox, priorityBox, dueBox, _tagChipsPanel, tagInputBox
        });

        _wikiLinksPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 4),
            Visible = false
        };
        _lblWikiLinksCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(0, 5, 6, 2), Text = "Wiki-Links:" };
        _lblBacklinksCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(10, 5, 6, 2), Text = "Backlinks:" };

        _metaDivider = new Panel { Dock = DockStyle.Top, Height = 1, Margin = new Padding(0, 4, 0, 6) };

        // Ultra-slim 1px hairline DevExpress SplitContainerControl (no chunky skin bar)
        _splitContainer = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            Horizontal = true,
            BorderStyle = BorderStyles.NoBorder,
            FixedPanel = SplitFixedPanel.None,
            ShowSplitGlyph = DevExpress.Utils.DefaultBoolean.False
        };
        _splitContainer.LookAndFeel.UseDefaultLookAndFeel = false;
        _splitContainer.LookAndFeel.Style = DevExpress.LookAndFeel.LookAndFeelStyle.Flat;
        _splitContainer.Paint += (_, e) =>
        {
            if (_displayMode != MarkdownDisplayMode.Split || _theme is null)
            {
                return;
            }

            var p = _theme.Current;
            var sb = _splitContainer.SplitterBounds;
            if (sb.Width <= 0)
            {
                return;
            }

            using var clearBrush = new SolidBrush(p.Canvas);
            e.Graphics.FillRectangle(clearBrush, sb);
            using var linePen = new Pen(p.Border, 1f);
            var cx = sb.X + sb.Width / 2;
            e.Graphics.DrawLine(linePen, cx, 0, cx, _splitContainer.Height);
        };
        _splitContainer.SizeChanged += (_, _) =>
        {
            if (_displayMode == MarkdownDisplayMode.Split && _splitContainer.Width > 220)
            {
                _splitContainer.SplitterPosition = _splitContainer.Width / 2;
            }
        };
        _splitContainer.Panel1.Padding = new Padding(0, 0, 12, 0);
        _splitContainer.Panel2.Padding = new Padding(12, 0, 0, 0);

        _memoContent = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = System.Windows.Forms.BorderStyle.None,
            Font = new Font("Consolas", 10.5f),
            WordWrap = true,
            AcceptsTab = true,
            DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Vertical
        };
        _memoContent.TextChanged += (_, _) =>
        {
            MarkDirty();
            UpdateWordStats();
            if (_suppressDirtyTracking)
            {
                return;
            }

            _previewDebounceTimer.Stop();
            _previewDebounceTimer.Start();
        };

        _rtfPreview = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = System.Windows.Forms.BorderStyle.None,
            ReadOnly = true,
            Padding = new Padding(12),
            ScrollBars = RichTextBoxScrollBars.Vertical
        };

        _splitContainer.Panel1.Controls.Add(_memoContent);
        _splitContainer.Panel2.Controls.Add(_rtfPreview);

        rootLayout.Controls.Add(_txtTitle, 0, 0);
        rootLayout.Controls.Add(_detachedBanner, 0, 1);
        rootLayout.Controls.Add(metaFlow, 0, 2);
        rootLayout.Controls.Add(_wikiLinksPanel, 0, 3);
        rootLayout.Controls.Add(_metaDivider, 0, 4);
        rootLayout.Controls.Add(_splitContainer, 0, 5);

        bodyContainer.Controls.Add(rootLayout);
        _writingHost.Controls.Add(bodyContainer);
        _writingHost.Controls.Add(_editorSubDivider);
        _writingHost.Controls.Add(_editorSubBar);

        _rightHost.Controls.Add(_writingHost);
        _rightHost.Controls.Add(_emptyState);

        Controls.Add(_rightHost);
        Controls.Add(_stripDivider);
        Controls.Add(_itemStripHost);

        UpdateTaskControlsEnabled();
        ApplyDisplayModeLayout();
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Editor;

    public Control AsControl => this;

    public event EventHandler<Guid>? ItemSelected;
    public event EventHandler<Guid>? ItemActivated;
    public event EventHandler? CreateNoteRequested;
    public event EventHandler? LinkFileRequested;
    public event EventHandler? ImportMarkdownRequested;
    public event EventHandler? QuickSwitchRequested;
    public event EventHandler<(Guid ItemId, string Title, string Markdown, bool IsTask, WorkTaskStatus Status, WorkTaskPriority Priority, DateTime? DueDate, bool IsSilent)>? SaveRequested;
    public event EventHandler<(Guid ItemId, string TagName)>? AddTagRequested;
    public event EventHandler<(Guid ItemId, Guid TagId)>? RemoveTagRequested;
    public event EventHandler<Guid>? ExportMarkdownRequested;
    public event EventHandler<Guid>? ExportPdfRequested;
    public event EventHandler<(Guid ItemId, bool Permanent)>? DeleteRequested;
    public event EventHandler<Guid>? RestoreRequested;
    public event EventHandler<FileLink>? RelinkFileRequested;
    public event EventHandler<(Guid SourceItemId, string TargetTitle)>? WikiLinkActivated;
    public event EventHandler<(string WordStats, string SaveLabel, bool IsDirty)>? StatusChanged;

    public void SaveCurrent() => CommitPendingChanges(isSilent: false);

    public void FlushPendingSave() => CommitPendingChanges(isSilent: true);

    public void AppendTextToEditor(string snippet)
    {
        if (_currentItem is null || _isTrashView || string.IsNullOrEmpty(snippet))
        {
            return;
        }

        var existing = _memoContent.Text ?? string.Empty;
        _memoContent.Text = string.IsNullOrWhiteSpace(existing)
            ? snippet
            : $"{existing.TrimEnd()}{Environment.NewLine}{Environment.NewLine}{snippet}";
        MarkDirty();
        RefreshMarkdownPreview();
        RefreshWikiLinkChips();
    }

    public void SetTrashMode(bool isTrashView)
    {
        _isTrashView = isTrashView;
        _mnuMoreRestore.Visible = isTrashView;
        _mnuMoreSave.Enabled = !isTrashView;
        _mnuRestore.Visible = isTrashView;
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        _theme = theme;
        var p = theme.Current;

        BackColor = p.Canvas;
        _itemStripHost.BackColor = p.Sidebar;
        _stripDivider.ApplyTheme(p);
        _rightHost.BackColor = p.Canvas;
        _writingHost.BackColor = p.Canvas;
        _editorSubBar.BackColor = p.Canvas;
        _editorSubDivider.BackColor = p.Border;
        _subBarSep.BackColor = p.Border;
        _metaDivider.BackColor = p.Border;
        _splitContainer.BackColor = p.Canvas;
        _splitContainer.Panel1.BackColor = p.Canvas;
        _splitContainer.Panel2.BackColor = p.Canvas;
        theme.StyleRichTextBox(_memoContent, p.Canvas);
        theme.StyleRichTextBox(_rtfPreview, p.Canvas);

        _detachedBanner.FillOverride = p.IsDark ? Color.FromArgb(46, 39, 30) : Color.FromArgb(255, 248, 236);
        _detachedBanner.BorderOverride = Color.FromArgb(150, p.Warning);
        _detachedBanner.ApplyTheme(p);
        _lblDetachedText.Appearance.ForeColor = p.Warning;
        _lblDetachedText.Appearance.Options.UseForeColor = true;
        _btnBannerRelink.ApplyTheme(p);

        theme.StyleListBox(_itemList, p.Sidebar);
        theme.StyleTextEdit(_txtTitle, p.Canvas, framed: false);
        theme.StyleTextEdit(_txtNewTag, p.Card, framed: true);
        theme.StyleComboBox(_cmbStatus, p.Card);
        theme.StyleComboBox(_cmbPriority, p.Card);
        theme.StyleDateEdit(_dtDueDate, p.Card);
        _tglTask.ApplyTheme(p);

        foreach (var lbl in new[] { _lblWikiLinksCap, _lblBacklinksCap })
        {
            lbl.Appearance.ForeColor = p.Muted;
            lbl.Appearance.Options.UseForeColor = true;
        }

        _btnFmtBold.ApplyTheme(p);
        _btnFmtCode.ApplyTheme(p);
        _btnFmtTask.ApplyTheme(p);
        _btnFmtWiki.ApplyTheme(p);
        _btnMoreActions.ApplyTheme(p);

        UpdateModeButtonsTheme();
        _emptyState.ApplyTheme(theme);
        RefreshMarkdownPreview();

        foreach (var chip in _tagChipsPanel.Controls.OfType<MicaButton>())
        {
            chip.ApplyTheme(p);
        }

        foreach (var chip in _wikiLinksPanel.Controls.OfType<MicaButton>())
        {
            chip.ApplyTheme(p);
        }

        _itemList.Invalidate();
    }

    public void BindItems(IReadOnlyList<WorkspaceItemRow> rows, WorkspaceItem? selectedItem)
    {
        var isSameItemEditing = selectedItem is not null &&
                                _currentItem is not null &&
                                selectedItem.Id == _currentItem.Id &&
                                (_txtTitle.ContainsFocus || _memoContent.ContainsFocus);

        _rows = rows.ToList();
        _currentItem = selectedItem;
        _backlinks = [];

        UpdateStripVisibility();

        _suppressSelection = true;
        try
        {
            _itemList.DataSource = _rows;
            if (selectedItem is not null)
            {
                _itemList.SelectedIndex = _rows.FindIndex(r => r.Id == selectedItem.Id);
            }
            else
            {
                _itemList.SelectedIndex = -1;
            }
        }
        finally
        {
            _suppressSelection = false;
        }

        if (selectedItem is null)
        {
            _writingHost.Visible = false;
            _emptyState.Visible = true;
            _emptyState.BringToFront();
            return;
        }

        _emptyState.Visible = false;
        _writingHost.Visible = true;
        _writingHost.BringToFront();

        if (!isSameItemEditing)
        {
            _suppressDirtyTracking = true;
            try
            {
                _txtTitle.Text = selectedItem.Title;
                _memoContent.Text = (selectedItem.ContentMarkdown ?? string.Empty)
                    .Replace("\r\n", "\n")
                    .Replace("\n", Environment.NewLine);
                _tglTask.IsOn = selectedItem.IsTaskEnabled;
                SelectStatusValue(selectedItem.TaskStatus == WorkTaskStatus.None ? WorkTaskStatus.Todo : selectedItem.TaskStatus);
                SelectPriorityValue(selectedItem.Priority);
                _dtDueDate.EditValue = selectedItem.DueDateUtc?.ToLocalTime();
                _isDirty = false;
                UpdateSaveStatusLabel();
            }
            finally
            {
                _suppressDirtyTracking = false;
            }
        }

        _firstDetachedLink = selectedItem.FileLinks.FirstOrDefault(f => f.Status == FileLinkStatus.Detached);
        _detachedBanner.Visible = _firstDetachedLink is not null;
        if (_firstDetachedLink is not null)
        {
            var msg = _loc?.GetString("Editor.DetachedBanner") ?? "Physical file missing on disk.";
            _lblDetachedText.Text = $"{_firstDetachedLink.DisplayName} — {msg}";
        }

        RenderTagChips(selectedItem);
        RefreshWikiLinkChips();
        UpdateTaskControlsEnabled();
        UpdateWordStats();
        RefreshMarkdownPreview();
    }

    public void SetBacklinks(IReadOnlyList<(Guid Id, string Title)> backlinks)
    {
        _backlinks = backlinks;
        RefreshWikiLinkChips();
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _loc = localization;
        var tr = localization.CurrentLanguage == "tr";
        _emptyState.ApplyLocalization(localization);
        _txtTitle.Properties.NullValuePrompt = localization.GetString("Editor.TitlePlaceholder");
        _tglTask.Text = tr ? "Görev" : "Task";
        _dtDueDate.Properties.NullText = tr ? "Bitiş tarihi" : "Due date";
        _txtNewTag.Properties.NullValuePrompt = tr ? "+ etiket" : "+ tag";
        PopulateLocalizedTaskDropdowns(tr);
        _lblWikiLinksCap.Text = localization.GetString("Editor.WikiLinks") + ":";
        _lblBacklinksCap.Text = localization.GetString("Editor.Backlinks") + ":";
        UpdateWordStats();

        _toolTip.SetToolTip(_btnFocusMode, localization.GetString("Editor.FocusMode"));
        _toolTip.SetToolTip(_btnModeEdit, localization.GetString("Editor.ModeEdit"));
        _toolTip.SetToolTip(_btnModeSplit, localization.GetString("Editor.ModeSplit"));
        _toolTip.SetToolTip(_btnModePreview, localization.GetString("Editor.ModePreview"));
        _toolTip.SetToolTip(_btnFmtBold, tr ? "Kalın Metin (**kalın**)" : "Bold (**text**)");
        _toolTip.SetToolTip(_btnFmtCode, tr ? "Satır İçi Kod (`kod`)" : "Inline Code (`code`)");
        _toolTip.SetToolTip(_btnFmtTask, tr ? "Görev Maddesi (- [ ])" : "Checklist Item (- [ ])");
        _toolTip.SetToolTip(_btnFmtWiki, tr ? "Wiki-Link Ekle ([[Not]])" : "Insert Wiki-Link ([[Note]])");
        _btnBannerRelink.Text = localization.GetString("Action.Relink");

        _mnuMoreSave.Text = $"{localization.GetString("Action.Save")} (Ctrl+S)";
        _mnuMoreExportMd.Text = localization.GetString("Action.ExportMarkdown");
        _mnuMoreExportPdf.Text = tr ? "PDF Raporu" : "Export PDF";
        _mnuMoreRestore.Text = localization.GetString("Action.Restore");
        _mnuMoreDelete.Text = _isTrashView
            ? localization.GetString("Action.DeleteForever")
            : localization.GetString("Action.Delete");

        _mnuExportMd.Text = localization.GetString("Action.ExportMarkdown");
        _mnuRestore.Text = localization.GetString("Action.Restore");
        _mnuDelete.Text = _mnuMoreDelete.Text;

        UpdateSaveStatusLabel();
        RefreshMarkdownPreview();
        _itemList.Invalidate();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public MarkdownDisplayMode CurrentDisplayMode => _displayMode;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool IsFocusMode => _focusMode;

    public void RestoreEditorState(MarkdownDisplayMode mode, bool focusMode)
    {
        _displayMode = mode;
        _focusMode = focusMode;
        ApplyDisplayModeLayout();
        UpdateStripVisibility();
        UpdateModeButtonsTheme();
        RefreshMarkdownPreview();
    }

    private void ToggleFocusMode()
    {
        _focusMode = !_focusMode;
        UpdateStripVisibility();
        UpdateModeButtonsTheme();
    }

    private void UpdateStripVisibility()
    {
        var showStrip = _rows.Count > 0 && !_focusMode;
        _itemStripHost.Visible = showStrip;
        _stripDivider.Visible = showStrip;
    }

    private void SetDisplayMode(MarkdownDisplayMode mode)
    {
        _displayMode = mode;
        ApplyDisplayModeLayout();
        UpdateModeButtonsTheme();
        RefreshMarkdownPreview();
    }

    private void ApplyDisplayModeLayout()
    {
        _splitContainer.SuspendLayout();
        try
        {
            switch (_displayMode)
            {
                case MarkdownDisplayMode.Edit:
                    _splitContainer.PanelVisibility = SplitPanelVisibility.Panel1;
                    break;

                case MarkdownDisplayMode.Preview:
                    _splitContainer.PanelVisibility = SplitPanelVisibility.Panel2;
                    break;

                default:
                    _splitContainer.PanelVisibility = SplitPanelVisibility.Both;
                    if (_splitContainer.Width > 160)
                    {
                        _splitContainer.SplitterPosition = _splitContainer.Width / 2;
                    }
                    break;
            }
        }
        finally
        {
            _splitContainer.ResumeLayout();
        }
    }

    private void UpdateModeButtonsTheme()
    {
        if (_theme is null)
        {
            return;
        }

        var p = _theme.Current;
        _btnFocusMode.IsActive = _focusMode;
        _btnModeEdit.IsActive = _displayMode == MarkdownDisplayMode.Edit;
        _btnModeSplit.IsActive = _displayMode == MarkdownDisplayMode.Split;
        _btnModePreview.IsActive = _displayMode == MarkdownDisplayMode.Preview;

        _btnFocusMode.ApplyTheme(p);
        _btnModeEdit.ApplyTheme(p);
        _btnModeSplit.ApplyTheme(p);
        _btnModePreview.ApplyTheme(p);
    }

    public void UpdateItemRowInPlace(WorkspaceItemRow updated)
    {
        var idx = _rows.FindIndex(r => r.Id == updated.Id);
        if (idx < 0)
        {
            return;
        }

        _rows[idx] = updated;
        _itemList.Invalidate();
    }

    private void RefreshMarkdownPreview()
    {
        if (_theme is null || _displayMode == MarkdownDisplayMode.Edit)
        {
            return;
        }

        var emptyHint = _loc?.CurrentLanguage == "tr"
            ? "Henüz önizlenecek içerik yok."
            : "Nothing to preview yet.";
        var rtf = MarkdownRtfRenderer.RenderToRtf(_memoContent.Text, _theme.Current, emptyHint);
        if (string.Equals(rtf, _lastRenderedRtf, StringComparison.Ordinal))
        {
            return;
        }

        _lastRenderedRtf = rtf;
        if (!_rtfPreview.IsHandleCreated)
        {
            _rtfPreview.Rtf = rtf;
            return;
        }

        var scrollPos = new Point();
        _ = SendMessagePoint(_rtfPreview.Handle, EmGetScrollPos, IntPtr.Zero, ref scrollPos);
        _ = SendMessage(_rtfPreview.Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
        try
        {
            _rtfPreview.Rtf = rtf;
            _ = SendMessagePoint(_rtfPreview.Handle, EmSetScrollPos, IntPtr.Zero, ref scrollPos);
        }
        finally
        {
            _ = SendMessage(_rtfPreview.Handle, WmSetRedraw, new IntPtr(1), IntPtr.Zero);
            _rtfPreview.Invalidate();
        }
    }

    private const int WmSetRedraw = 0x000B;
    private const int EmGetScrollPos = 0x04DD;
    private const int EmSetScrollPos = 0x04DE;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessage")]
    private static extern IntPtr SendMessagePoint(IntPtr hWnd, int msg, IntPtr wParam, ref Point lParam);

    private void MarkDirty()
    {
        if (_suppressDirtyTracking || _currentItem is null || _isTrashView)
        {
            return;
        }

        _isDirty = true;
        UpdateSaveStatusLabel();
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
    }

    private void UpdateSaveStatusLabel(bool isSaving = false)
    {
        var text = isSaving
            ? (_loc?.GetString("Editor.Saving") ?? "Saving...")
            : _isDirty
                ? (_loc?.GetString("Editor.Unsaved") ?? "Unsaved")
                : (_loc?.GetString("Editor.AutoSaved") ?? "Auto-saved");

        _lastSaveLabel = $"●  {text}";
        StatusChanged?.Invoke(this, (_lastWordStats, _lastSaveLabel, _isDirty));
    }

    private void CommitPendingChanges(bool isSilent)
    {
        _autoSaveTimer.Stop();
        if (_currentItem is null || _isTrashView)
        {
            return;
        }

        if (isSilent && !_isDirty)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_txtTitle.Text))
        {
            return;
        }

        UpdateSaveStatusLabel(isSaving: true);
        var status = (_cmbStatus.SelectedItem as StatusChoice)?.Value ?? WorkTaskStatus.Todo;
        var priority = (_cmbPriority.SelectedItem as PriorityChoice)?.Value ?? WorkTaskPriority.Medium;
        DateTime? dueUtc = _dtDueDate.DateTime == DateTime.MinValue || _dtDueDate.EditValue is null
            ? null
            : _dtDueDate.DateTime.ToUniversalTime();

        _isDirty = false;
        SaveRequested?.Invoke(
            this,
            (_currentItem.Id, _txtTitle.Text, _memoContent.Text, _tglTask.IsOn, status, priority, dueUtc, isSilent));
        UpdateSaveStatusLabel();
    }

    private void OnDrawNoteCardItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _rows.Count || _theme is null)
        {
            return;
        }

        var row = _rows[e.Index];
        var p = _theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        var tr = _loc?.CurrentLanguage == "tr";

        e.Cache.FillRectangle(p.Sidebar, e.Bounds);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        // Crisp elevated micro-card design with soft border and left accent pill when selected
        var cardRect = new RectangleF(e.Bounds.X + 3f, e.Bounds.Y + 3f, Math.Max(24, e.Bounds.Width - 6f), Math.Max(24, e.Bounds.Height - 6f));
        var cardFill = selected
            ? (p.IsDark ? Color.FromArgb(40, 38, 56) : Color.FromArgb(241, 240, 254))
            : (p.IsDark ? p.Card : p.Canvas);
        var cardBorder = selected ? Color.FromArgb(165, p.Accent) : Color.FromArgb(p.IsDark ? 95 : 155, p.Border);

        using (var cardPath = RoundedDrawHelper.CreatePath(cardRect, 8f))
        {
            using var fillBrush = new SolidBrush(cardFill);
            using var borderPen = new Pen(cardBorder, 1f);
            e.Graphics.FillPath(fillBrush, cardPath);
            e.Graphics.DrawPath(borderPen, cardPath);
        }

        if (selected)
        {
            var barRect = new RectangleF(cardRect.X + 1.5f, cardRect.Y + 12f, 3f, cardRect.Height - 24f);
            using var barPath = RoundedDrawHelper.CreatePath(barRect, 1.5f);
            using var accentBar = new SolidBrush(p.Accent);
            e.Graphics.FillPath(accentBar, barPath);
        }

        var left = e.Bounds.X + 14;
        var dateW = 54;
        var titleW = Math.Max(40, e.Bounds.Width - 28 - dateW);
        var fullW = Math.Max(40, e.Bounds.Width - 28);

        using var titleFont = new Font("Segoe UI Semibold", 9.25f);
        using var prevFont = new Font("Segoe UI", 8.15f);
        using var badgeFont = new Font("Segoe UI Semibold", 7.25f);

        // Row 1: Title (left) + Date (right)
        TextRenderer.DrawText(
            e.Graphics,
            row.Title,
            titleFont,
            new Rectangle(left, e.Bounds.Y + 10, titleW, 20),
            p.Text,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        var dateText = MicaFormat.ShortDate(row.UpdatedAtUtc, _loc?.CurrentLanguage);
        TextRenderer.DrawText(
            e.Graphics,
            dateText,
            badgeFont,
            new Rectangle(e.Bounds.Right - dateW - 12, e.Bounds.Y + 12, dateW, 16),
            p.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // Row 2: Clean single preview line
        var preview = string.IsNullOrWhiteSpace(row.Preview) ? "—" : row.Preview.Replace('\n', ' ');
        TextRenderer.DrawText(
            e.Graphics,
            preview,
            prevFont,
            new Rectangle(left, e.Bounds.Y + 33, fullW, 18),
            p.Muted,
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Row 3: Localized compact badges (Status + Priority + Files)
        var badgeX = left;
        var badgeY = e.Bounds.Y + 57;

        if (row.IsTaskEnabled)
        {
            var taskColor = row.TaskStatusText == nameof(WorkTaskStatus.Done) ? p.Success : p.Accent;
            var statusLabel = LocalizeStatusText(row.TaskStatusText, tr);
            badgeX += DrawInlineBadge(e.Graphics, badgeFont, statusLabel, badgeX, badgeY, taskColor, cardFill);
        }

        if (row.DetachedFileCount > 0)
        {
            var detLabel = tr ? $"Kopuk ({row.DetachedFileCount})" : $"Detached ({row.DetachedFileCount})";
            badgeX += DrawInlineBadge(e.Graphics, badgeFont, detLabel, badgeX, badgeY, p.Warning, cardFill);
        }
        else if (row.FileCount > 0)
        {
            var fileLabel = tr ? $"{row.FileCount} dosya" : (row.FileCount == 1 ? "1 file" : $"{row.FileCount} files");
            badgeX += DrawInlineBadge(e.Graphics, badgeFont, fileLabel, badgeX, badgeY, p.Success, cardFill);
        }

        e.Handled = true;
    }

    private void PopulateLocalizedTaskDropdowns(bool isTr)
    {
        var prevStatus = (_cmbStatus.SelectedItem as StatusChoice)?.Value ?? WorkTaskStatus.Todo;
        var prevPriority = (_cmbPriority.SelectedItem as PriorityChoice)?.Value ?? WorkTaskPriority.Medium;

        _suppressDirtyTracking = true;
        try
        {
            _cmbStatus.Properties.Items.Clear();
            _cmbStatus.Properties.Items.Add(new StatusChoice(WorkTaskStatus.Todo, isTr ? "Yapılacak" : "Todo"));
            _cmbStatus.Properties.Items.Add(new StatusChoice(WorkTaskStatus.InProgress, isTr ? "Devam Ediyor" : "In Progress"));
            _cmbStatus.Properties.Items.Add(new StatusChoice(WorkTaskStatus.Done, isTr ? "Tamamlandı" : "Done"));
            SelectStatusValue(prevStatus);

            _cmbPriority.Properties.Items.Clear();
            _cmbPriority.Properties.Items.Add(new PriorityChoice(WorkTaskPriority.Low, isTr ? "Düşük" : "Low"));
            _cmbPriority.Properties.Items.Add(new PriorityChoice(WorkTaskPriority.Medium, isTr ? "Orta" : "Medium"));
            _cmbPriority.Properties.Items.Add(new PriorityChoice(WorkTaskPriority.High, isTr ? "Yüksek" : "High"));
            SelectPriorityValue(prevPriority);
        }
        finally
        {
            _suppressDirtyTracking = false;
        }
    }

    private void SelectStatusValue(WorkTaskStatus value)
    {
        _cmbStatus.SelectedItem = _cmbStatus.Properties.Items.Cast<StatusChoice>()
            .FirstOrDefault(x => x.Value == value) ?? _cmbStatus.Properties.Items[0];
    }

    private void SelectPriorityValue(WorkTaskPriority value)
    {
        _cmbPriority.SelectedItem = _cmbPriority.Properties.Items.Cast<PriorityChoice>()
            .FirstOrDefault(x => x.Value == value) ?? _cmbPriority.Properties.Items[1];
    }

    private static string LocalizeStatusText(string statusText, bool isTr)
    {
        if (!isTr)
        {
            return statusText == nameof(WorkTaskStatus.InProgress) ? "In Progress" : statusText;
        }

        return statusText switch
        {
            nameof(WorkTaskStatus.Todo) => "Yapılacak",
            nameof(WorkTaskStatus.InProgress) => "Devam Ediyor",
            nameof(WorkTaskStatus.Done) => "Tamamlandı",
            _ => statusText
        };
    }

    private static int DrawInlineBadge(Graphics g, Font font, string text, int x, int y, Color fg, Color bg)
    {
        var size = TextRenderer.MeasureText(text, font);
        var rect = new RectangleF(x, y, size.Width + 10, 17);
        using var path = RoundedDrawHelper.CreatePath(rect, 5f);
        using var brush = new SolidBrush(Color.FromArgb(40, fg));
        using var pen = new Pen(Color.FromArgb(90, fg), 1f);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
        TextRenderer.DrawText(g, text, font, Rectangle.Round(rect), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        return (int)rect.Width + 6;
    }

    private void RenderTagChips(WorkspaceItem item)
    {
        _tagChipsPanel.Controls.Clear();
        foreach (var itemTag in item.ItemTags)
        {
            if (itemTag.Tag is null)
            {
                continue;
            }

            var tagId = itemTag.TagId;
            var text = $"#{itemTag.Tag.Name} ×";
            using var chipFont = new Font("Segoe UI Semibold", 8f);
            var w = TextRenderer.MeasureText(text, chipFont, Size.Empty, TextFormatFlags.NoPadding).Width + 16;
            var chip = new MicaButton
            {
                Size = new Size(w, 24),
                Text = text,
                Kind = MicaButtonKind.Secondary,
                CornerRadius = 6,
                Font = new Font("Segoe UI Semibold", 8f),
                Margin = new Padding(0, 2, 4, 2)
            };
            if (_theme is not null)
            {
                chip.ApplyTheme(_theme.Current);
            }

            chip.Click += (_, _) => RemoveTagRequested?.Invoke(this, (item.Id, tagId));
            _tagChipsPanel.Controls.Add(chip);
        }
    }

    private void InsertMarkdownSnippet(string snippet)
    {
        if (_currentItem is null || _isTrashView)
        {
            return;
        }

        AppendTextToEditor(snippet);
        _memoContent.Focus();
    }

    private void UpdateWordStats()
    {
        var text = _memoContent.Text ?? string.Empty;
        var words = string.IsNullOrWhiteSpace(text)
            ? 0
            : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var lines = string.IsNullOrEmpty(text)
            ? 0
            : text.Replace("\r\n", "\n").Split('\n').Length;
        var isTr = _loc?.CurrentLanguage == "tr";
        _lastWordStats = isTr
            ? $"{words} kelime  ·  {lines} satır"
            : $"{words} words  ·  {lines} lines";
        StatusChanged?.Invoke(this, (_lastWordStats, _lastSaveLabel, _isDirty));
    }

    private void RefreshWikiLinkChips()
    {
        if (_currentItem is null)
        {
            if (_wikiLinksPanel.Visible)
            {
                _wikiLinksPanel.Controls.Clear();
                _wikiLinksPanel.Visible = false;
                _lastWikiKey = string.Empty;
            }
            return;
        }

        var links = _wikiParser.ExtractWikiLinks(_memoContent.Text);
        var key = $"{_currentItem.Id}|{string.Join(",", links.Select(l => l.TargetTitle + ":" + l.Alias))}|{string.Join(",", _backlinks.Select(b => b.Id + ":" + b.Title))}";
        if (string.Equals(key, _lastWikiKey, StringComparison.Ordinal))
        {
            return;
        }

        _lastWikiKey = key;
        _wikiLinksPanel.SuspendLayout();
        try
        {
            _wikiLinksPanel.Controls.Clear();
            if (links.Count == 0 && _backlinks.Count == 0)
            {
                _wikiLinksPanel.Visible = false;
                return;
            }

            _wikiLinksPanel.Visible = true;
            var currentId = _currentItem.Id;

            if (links.Count > 0)
            {
                _wikiLinksPanel.Controls.Add(_lblWikiLinksCap);
                foreach (var link in links)
                {
                    var target = link.TargetTitle;
                    var rawLabel = string.IsNullOrWhiteSpace(link.Alias) ? $"[[{target}]]" : $"[[{link.Alias}]]";
                    using var chipFont = new Font("Segoe UI Semibold", 8f);
                    var w = Math.Min(220, TextRenderer.MeasureText(rawLabel, chipFont, Size.Empty, TextFormatFlags.NoPadding).Width + 16);
                    var chip = new MicaButton
                    {
                        Size = new Size(w, 24),
                        Text = rawLabel,
                        Kind = MicaButtonKind.Secondary,
                        CornerRadius = 6,
                        Font = new Font("Segoe UI Semibold", 8f),
                        Margin = new Padding(0, 2, 5, 2)
                    };
                    if (_theme is not null)
                    {
                        chip.ApplyTheme(_theme.Current);
                    }

                    chip.Click += (_, _) => WikiLinkActivated?.Invoke(this, (currentId, target));
                    _wikiLinksPanel.Controls.Add(chip);
                }
            }

            if (_backlinks.Count > 0)
            {
                _wikiLinksPanel.Controls.Add(_lblBacklinksCap);
                foreach (var (backId, backTitle) in _backlinks)
                {
                    var targetId = backId;
                    var label = $"<- {backTitle}";
                    using var chipFont = new Font("Segoe UI Semibold", 8f);
                    var w = Math.Min(220, TextRenderer.MeasureText(label, chipFont, Size.Empty, TextFormatFlags.NoPadding).Width + 16);
                    var chip = new MicaButton
                    {
                        Size = new Size(w, 24),
                        Text = label,
                        Kind = MicaButtonKind.Secondary,
                        CornerRadius = 6,
                        Font = new Font("Segoe UI Semibold", 8f),
                        Margin = new Padding(0, 2, 5, 2)
                    };
                    if (_theme is not null)
                    {
                        chip.ApplyTheme(_theme.Current);
                    }

                    chip.Click += (_, _) => ItemActivated?.Invoke(this, targetId);
                    _wikiLinksPanel.Controls.Add(chip);
                }
            }
        }
        finally
        {
            _wikiLinksPanel.ResumeLayout(true);
        }
    }

    private void UpdateTaskControlsEnabled()
    {
        var enabled = _tglTask.IsOn && !_isTrashView;
        _cmbStatus.Enabled = enabled;
        _cmbPriority.Enabled = enabled;
        _dtDueDate.Enabled = enabled;
    }
}
