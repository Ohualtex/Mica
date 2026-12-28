using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using DevExpress.Utils;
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

    private sealed record LinkDisplay(FileLink Link, string StatusLabel, bool IsDetached)
    {
        public override string ToString() => $"{Link.DisplayName} ({StatusLabel})";
    }

    private sealed record RelationDisplay(Guid TargetId, string Arrow, string Label, string TargetName)
    {
        public override string ToString() => $"{Arrow} [{Label}] {TargetName}";
    }

    private sealed record RepoFolderChoice(string RootPath, string DisplayName)
    {
        public override string ToString() => DisplayName;
    }

    private sealed record ActivityLogDisplay(string TimeText, string ActionType, string Summary)
    {
        public override string ToString() => $"{TimeText} [{ActionType}] {Summary}";
    }

    /// <summary>
    /// Custom underline tab strip replacing legacy sharp XtraTabControl headers while keeping XtraTabControl as page host.
    /// </summary>
    private sealed class InspectorTabStrip : Control
    {
        private MicaPalette _palette = MicaPalette.CrystalCharcoalDark;
        private string[] _labels = ["Context", "Codebase", "AI", "Activity"];
        private int _selectedIndex;
        private int _hoveredIndex = -1;

        public InspectorTabStrip()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
            Dock = DockStyle.Top;
            Height = 38;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI Semibold", 8.75f);
        }

        public event EventHandler<int>? TabSelected;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int SelectedIndex
        {
            get => _selectedIndex;
            set
            {
                if (_selectedIndex != value)
                {
                    _selectedIndex = Math.Clamp(value, 0, _labels.Length - 1);
                    Invalidate();
                }
            }
        }

        public void SetLabels(params string[] labels)
        {
            if (labels.Length > 0)
            {
                _labels = labels;
                Invalidate();
            }
        }

        public void ApplyTheme(MicaPalette palette)
        {
            _palette = palette;
            BackColor = palette.Sidebar;
            Invalidate();
        }

        private int HitTest(int x)
        {
            if (_labels.Length == 0 || Width <= 0)
            {
                return -1;
            }

            var tabW = (float)Width / _labels.Length;
            return Math.Clamp((int)(x / tabW), 0, _labels.Length - 1);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var idx = HitTest(e.X);
            if (idx != _hoveredIndex)
            {
                _hoveredIndex = idx;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hoveredIndex = -1;
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            var idx = HitTest(e.X);
            if (idx >= 0 && idx < _labels.Length)
            {
                _selectedIndex = idx;
                Invalidate();
                TabSelected?.Invoke(this, idx);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_palette.Sidebar);

            using (var borderPen = new Pen(_palette.Border, 1f))
            {
                g.DrawLine(borderPen, 0, Height - 1, Width, Height - 1);
            }

            if (_labels.Length == 0)
            {
                return;
            }

            var tabW = Width / (float)_labels.Length;
            for (var i = 0; i < _labels.Length; i++)
            {
                var x = (int)Math.Round(i * tabW);
                var w = (int)Math.Round((i + 1) * tabW) - x;
                var rect = new Rectangle(x, 0, w, Height - 2);
                var active = i == _selectedIndex;
                var hovered = i == _hoveredIndex;

                var fg = active ? _palette.Text : (hovered ? _palette.Text : _palette.Muted);
                TextRenderer.DrawText(
                    g,
                    _labels[i],
                    Font,
                    rect,
                    fg,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                if (active)
                {
                    using var accentBrush = new SolidBrush(_palette.Accent);
                    g.FillRectangle(accentBrush, x + 8, Height - 3, Math.Max(12, w - 16), 2);
                }
            }
        }
    }

    private readonly WorkspaceShellContext _context;
    private readonly InspectorTabStrip _tabStrip;
    private readonly XtraTabControl _tabs;
    private readonly XtraTabPage _tabContext;
    private readonly XtraTabPage _tabCodebase;
    private readonly XtraTabPage _tabAi;
    private readonly XtraTabPage _tabLogs;

    private readonly MicaCardPanel _cardSpaces;
    private readonly MicaCardPanel _cardFiles;
    private readonly MicaCardPanel _cardRelations;
    private readonly MicaCardPanel _cardSpaceRelations;

    private readonly LabelControl _lblSpacesCap;
    private readonly ListBoxControl _lstSpaces;
    private readonly ComboBoxEdit _cmbAvailableSpaces;
    private readonly MicaRoundedBox _cmbSpacesBox;
    private readonly MicaButton _btnAssignSpace;
    private readonly MicaButton _btnRemoveSpace;

    private readonly LabelControl _lblFilesCap;
    private readonly ListBoxControl _lstFiles;
    private readonly MicaButton _btnAttachFile;
    private readonly MicaButton _btnOpenFile;
    private readonly MicaButton _btnRelinkFile;
    private readonly MicaButton _btnVerifyLinks;

    private readonly LabelControl _lblRelationsCap;
    private readonly ListBoxControl _lstRelations;
    private readonly MicaButton _btnAddRelation;

    private readonly LabelControl _lblSpaceRelationsCap;
    private readonly ListBoxControl _lstSpaceRelations;
    private readonly MicaButton _btnAddSpaceRelation;

    // Codebase Explorer controls
    private readonly ComboBoxEdit _cmbRepoFolders;
    private readonly MicaRoundedBox _cmbRepoBox;
    private readonly MicaButton _btnAttachCodeFolder;
    private readonly MicaButton _btnOpenVsCode;
    private readonly MicaButton _btnCreateLinkedTask;
    private readonly MicaButton _btnInsertRef;
    private readonly LabelControl _lblCodeHint;
    private readonly ListBoxControl _lstCodeTree;
    private readonly MicaRoundedBox _codeTreeBox;
    private readonly LabelControl _lblCodePreviewMeta;
    private readonly FlowLayoutPanel _codeSymbolsPanel;
    private readonly RichTextBox _rtfCodePreview;
    private readonly MicaRoundedBox _codePreviewBox;
    private IReadOnlyList<CodeSymbolEntry> _currentSymbols = [];
    private List<CodeTreeEntry> _codeEntries = [];
    private CodeTreeEntry? _selectedCodeEntry;
    private bool _suppressRepoSelection;

    // AI Assistant controls
    private readonly LabelControl _lblAiHint;
    private readonly MicaButton _btnSummarize;
    private readonly MicaButton _btnSuggestTags;
    private readonly MicaButton _btnDevPlan;
    private readonly TextEdit _txtAskPrompt;
    private readonly MicaRoundedBox _askPromptBox;
    private readonly MicaButton _btnAskWorkspace;
    private readonly RichTextBox _rtfAiOutput;
    private readonly MicaRoundedBox _aiOutputBox;
    private readonly MicaCardPanel _cardSuggestedTags;
    private readonly LabelControl _lblSuggestedTagsCap;
    private readonly CheckedListBoxControl _chkSuggestedTags;
    private readonly MicaButton _btnApplyTags;
    private bool _aiHasOutput;

    private readonly ListBoxControl _lstActivityLogs;

    private WorkspaceItem? _selectedItem;
    private Guid? _activeSpaceId;

    public ContextAndAiPanel(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        _tabStrip = new InspectorTabStrip();
        _tabs = new XtraTabControl
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyles.NoBorder,
            BorderStylePage = BorderStyles.NoBorder,
            ShowTabHeader = DefaultBoolean.False
        };
        _tabContext = new XtraTabPage();
        _tabCodebase = new XtraTabPage();
        _tabAi = new XtraTabPage();
        _tabLogs = new XtraTabPage();

        _tabStrip.TabSelected += (_, idx) =>
        {
            if (idx >= 0 && idx < _tabs.TabPages.Count)
            {
                _tabs.SelectedTabPageIndex = idx;
            }
        };
        _tabs.SelectedPageChanged += (_, _) => _tabStrip.SelectedIndex = _tabs.SelectedTabPageIndex;

        // --- Tab 1: Scrollable Rounded Cards for Context & Files ---
        var ctxScroll = new XtraScrollableControl { Dock = DockStyle.Fill, Padding = new Padding(10, 10, 10, 10) };
        var ctxStack = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 4
        };
        ctxStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        // Spaces Card
        _lblSpacesCap = CreateSectionHeader();
        _lstSpaces = new ListBoxControl { Dock = DockStyle.Top, Height = 68, ItemHeight = 24, BorderStyle = BorderStyles.NoBorder };
        _lstSpaces.DrawItem += OnDrawSpaceItem;
        _cmbAvailableSpaces = new ComboBoxEdit { Dock = DockStyle.Fill };
        _cmbAvailableSpaces.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbSpacesBox = new MicaRoundedBox(_cmbAvailableSpaces, 6, new Padding(8, 3, 6, 3)) { Dock = DockStyle.Top, Height = 29, Margin = new Padding(0, 6, 0, 6) };
        _btnAssignSpace = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Primary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.5f), Margin = new Padding(0, 0, 4, 0) };
        _btnRemoveSpace = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.5f), Margin = new Padding(4, 0, 0, 0) };
        _btnAssignSpace.Click += async (_, _) => await AssignSpaceAsync();
        _btnRemoveSpace.Click += async (_, _) => await RemoveSpaceAsync();
        var spacesFooter = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 4, 0, 0) };
        spacesFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        spacesFooter.Controls.Add(_cmbSpacesBox, 0, 0);
        spacesFooter.Controls.Add(CreateEqualRow(_btnAssignSpace, _btnRemoveSpace), 0, 1);
        _cardSpaces = WrapCard(_lblSpacesCap, _lstSpaces, spacesFooter);

        // Linked Files Card (2x2 balanced button grid — Verify Links never clips!)
        _lblFilesCap = CreateSectionHeader();
        _lstFiles = new ListBoxControl { Dock = DockStyle.Top, Height = 88, ItemHeight = 28, BorderStyle = BorderStyles.NoBorder };
        _lstFiles.DrawItem += OnDrawFileItem;
        _btnAttachFile = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f), Margin = new Padding(0, 0, 4, 4) };
        _btnOpenFile = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f), Margin = new Padding(4, 0, 0, 4) };
        _btnRelinkFile = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f), Margin = new Padding(0, 2, 4, 0) };
        _btnVerifyLinks = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f), Margin = new Padding(4, 2, 0, 0) };
        _btnAttachFile.Click += async (_, _) => await AttachFileToCurrentItemAsync();
        _btnOpenFile.Click += (_, _) => OpenSelectedFile();
        _btnRelinkFile.Click += async (_, _) => await RelinkSelectedFileAsync();
        _btnVerifyLinks.Click += async (_, _) => await VerifyAllLinksAsync();
        var filesGrid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 2, Margin = new Padding(0, 6, 0, 0) };
        filesGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
        filesGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
        filesGrid.Controls.Add(_btnAttachFile, 0, 0);
        filesGrid.Controls.Add(_btnOpenFile, 1, 0);
        filesGrid.Controls.Add(_btnRelinkFile, 0, 1);
        filesGrid.Controls.Add(_btnVerifyLinks, 1, 1);
        _cardFiles = WrapCard(_lblFilesCap, _lstFiles, filesGrid);

        // Relations Card
        _lblRelationsCap = CreateSectionHeader();
        _lstRelations = new ListBoxControl { Dock = DockStyle.Top, Height = 78, ItemHeight = 24, BorderStyle = BorderStyles.NoBorder };
        _lstRelations.DrawItem += OnDrawRelationItem;
        _lstRelations.DoubleClick += (_, _) =>
        {
            if (_lstRelations.SelectedItem is RelationDisplay rel)
            {
                ItemNavigationRequested?.Invoke(this, rel.TargetId);
            }
        };
        _btnAddRelation = new MicaButton { Dock = DockStyle.Left, Size = new Size(124, 28), Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f) };
        _btnAddRelation.Click += async (_, _) => await AddRelationAsync();
        var relFooter = new Panel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(0, 4, 0, 0) };
        relFooter.Controls.Add(_btnAddRelation);
        _cardRelations = WrapCard(_lblRelationsCap, _lstRelations, relFooter);

        // Space Relations Card
        _lblSpaceRelationsCap = CreateSectionHeader();
        _lstSpaceRelations = new ListBoxControl { Dock = DockStyle.Top, Height = 68, ItemHeight = 24, BorderStyle = BorderStyles.NoBorder };
        _lstSpaceRelations.DrawItem += OnDrawRelationItem;
        _lstSpaceRelations.DoubleClick += (_, _) =>
        {
            if (_lstSpaceRelations.SelectedItem is RelationDisplay rel)
            {
                SpaceNavigationRequested?.Invoke(this, rel.TargetId);
            }
        };
        _btnAddSpaceRelation = new MicaButton { Dock = DockStyle.Left, Size = new Size(146, 28), Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f) };
        _btnAddSpaceRelation.Click += async (_, _) => await AddSpaceRelationAsync();
        var spRelFooter = new Panel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(0, 4, 0, 0) };
        spRelFooter.Controls.Add(_btnAddSpaceRelation);
        _cardSpaceRelations = WrapCard(_lblSpaceRelationsCap, _lstSpaceRelations, spRelFooter);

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
        codeLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 44f));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        codeLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 56f));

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

        _btnAttachCodeFolder = new MicaButton { Dock = DockStyle.Fill, Height = 27, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8f), Margin = new Padding(0, 0, 4, 0) };
        _btnOpenVsCode = new MicaButton { Dock = DockStyle.Fill, Height = 27, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8f), Margin = new Padding(0, 0, 4, 0) };
        _btnCreateLinkedTask = new MicaButton { Dock = DockStyle.Fill, Height = 27, Kind = MicaButtonKind.Primary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8f), Enabled = false, Margin = new Padding(0, 0, 4, 0) };
        _btnInsertRef = new MicaButton { Dock = DockStyle.Fill, Height = 27, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8f), Enabled = false, Margin = new Padding(0) };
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

        var codeActionRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 4, RowCount = 1, Margin = new Padding(0, 0, 0, 6) };
        codeActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24f));
        codeActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24f));
        codeActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26f));
        codeActionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26f));
        codeActionRow.Controls.Add(_btnAttachCodeFolder, 0, 0);
        codeActionRow.Controls.Add(_btnOpenVsCode, 1, 0);
        codeActionRow.Controls.Add(_btnCreateLinkedTask, 2, 0);
        codeActionRow.Controls.Add(_btnInsertRef, 3, 0);

        _lblCodeHint = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 2, 0, 6) };
        _lstCodeTree = new ListBoxControl { Dock = DockStyle.Fill, ItemHeight = 24, BorderStyle = BorderStyles.NoBorder };
        _lstCodeTree.DrawItem += OnDrawCodeTreeItem;
        _lstCodeTree.SelectedIndexChanged += (_, _) => PreviewSelectedCodeEntry();
        _codeTreeBox = new MicaRoundedBox(_lstCodeTree, 7, new Padding(3)) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4) };

        _lblCodePreviewMeta = new LabelControl { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        _lblCodePreviewMeta.Appearance.Font = new Font("Segoe UI Semibold", 8.25f);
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
        _codePreviewBox = new MicaRoundedBox(_rtfCodePreview, 7, new Padding(6, 5, 4, 5)) { Dock = DockStyle.Fill, Margin = new Padding(0) };

        codeLayout.Controls.Add(_cmbRepoBox, 0, 0);
        codeLayout.Controls.Add(codeActionRow, 0, 1);
        codeLayout.Controls.Add(_lblCodeHint, 0, 2);
        codeLayout.Controls.Add(_codeTreeBox, 0, 3);
        codeLayout.Controls.Add(_lblCodePreviewMeta, 0, 4);
        codeLayout.Controls.Add(_codeSymbolsPanel, 0, 5);
        codeLayout.Controls.Add(_codePreviewBox, 0, 6);
        _tabCodebase.Controls.Add(codeLayout);

        // --- Tab 3: AI Assistant (BYOK) ---
        var aiLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10),
            ColumnCount = 1,
            RowCount = 5
        };
        aiLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 58f));
        aiLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 42f));

        _lblAiHint = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
        _btnSummarize = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f), Margin = new Padding(0, 0, 4, 0) };
        _btnSuggestTags = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f), Margin = new Padding(2, 0, 2, 0) };
        _btnDevPlan = new MicaButton { Dock = DockStyle.Fill, Height = 28, Kind = MicaButtonKind.Secondary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.25f), Margin = new Padding(4, 0, 0, 0) };
        _btnSummarize.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.Summarize);
        _btnSuggestTags.Click += async (_, _) => await RunAiTaskAsync(AiTaskKind.SuggestMetadata);
        _btnDevPlan.Click += async (_, _) => await RunDevPlanAiAsync();
        var aiActionRow = CreateEqualRow(_btnSummarize, _btnSuggestTags, _btnDevPlan);
        aiActionRow.Margin = new Padding(0, 0, 0, 8);

        _txtAskPrompt = new TextEdit { Dock = DockStyle.Fill };
        _askPromptBox = new MicaRoundedBox(_txtAskPrompt, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 30, Margin = new Padding(0, 0, 6, 0) };
        _btnAskWorkspace = new MicaButton { Size = new Size(92, 30), Kind = MicaButtonKind.Primary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.5f), Margin = new Padding(0) };
        _btnAskWorkspace.Click += async (_, _) => await AskWorkspaceAsync();
        var askRow = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 0, 0, 8) };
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
            Font = new Font("Segoe UI", 9f),
            ScrollBars = RichTextBoxScrollBars.Vertical
        };
        _aiOutputBox = new MicaRoundedBox(_rtfAiOutput, 8, new Padding(10, 8, 6, 8)) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };

        _lblSuggestedTagsCap = CreateSectionHeader();
        _chkSuggestedTags = new CheckedListBoxControl { Dock = DockStyle.Fill, BorderStyle = BorderStyles.NoBorder };
        _btnApplyTags = new MicaButton { Dock = DockStyle.Right, Size = new Size(168, 28), Kind = MicaButtonKind.Primary, CornerRadius = 6, Font = new Font("Segoe UI Semibold", 8.5f), Enabled = false };
        _btnApplyTags.Click += async (_, _) => await ApplySelectedTagsAsync();
        var tagsFooter = new Panel { Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(0, 6, 0, 0) };
        tagsFooter.Controls.Add(_btnApplyTags);
        _cardSuggestedTags = new MicaCardPanel { Dock = DockStyle.Fill, CornerRadius = 8, Padding = new Padding(10), Margin = new Padding(0) };
        _cardSuggestedTags.Controls.Add(_chkSuggestedTags);
        _cardSuggestedTags.Controls.Add(tagsFooter);
        _cardSuggestedTags.Controls.Add(_lblSuggestedTagsCap);
        _lblSuggestedTagsCap.Dock = DockStyle.Top;

        aiLayout.Controls.Add(_lblAiHint, 0, 0);
        aiLayout.Controls.Add(aiActionRow, 0, 1);
        aiLayout.Controls.Add(askRow, 0, 2);
        aiLayout.Controls.Add(_aiOutputBox, 0, 3);
        aiLayout.Controls.Add(_cardSuggestedTags, 0, 4);
        _tabAi.Controls.Add(aiLayout);

        // --- Tab 4: Activity Log (Custom Drawn Timeline) ---
        _lstActivityLogs = new ListBoxControl
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyles.NoBorder,
            ItemHeight = 48
        };
        _lstActivityLogs.DrawItem += OnDrawActivityLogItem;
        _tabLogs.Controls.Add(_lstActivityLogs);

        _tabs.TabPages.AddRange([_tabContext, _tabCodebase, _tabAi, _tabLogs]);
        Controls.Add(_tabs);
        Controls.Add(_tabStrip);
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
        _tabStrip.ApplyTheme(p);
        _tabContext.BackColor = p.Sidebar;
        _tabCodebase.BackColor = p.Sidebar;
        _tabAi.BackColor = p.Sidebar;
        _tabLogs.BackColor = p.Sidebar;

        foreach (var card in new[] { _cardSpaces, _cardFiles, _cardRelations, _cardSpaceRelations, _cardSuggestedTags })
        {
            card.FillOverride = p.Canvas;
            card.BorderOverride = p.Border;
            card.ApplyTheme(p);
        }

        foreach (var lbl in new[] { _lblSpacesCap, _lblFilesCap, _lblRelationsCap, _lblSpaceRelationsCap, _lblSuggestedTagsCap, _lblAiHint, _lblCodeHint, _lblCodePreviewMeta })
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

        _codeTreeBox.FillOverride = p.Canvas;
        _codeTreeBox.ApplyTheme(p);
        _codePreviewBox.FillOverride = p.Canvas;
        _codePreviewBox.ApplyTheme(p);
        _aiOutputBox.FillOverride = p.Canvas;
        _aiOutputBox.ApplyTheme(p);

        theme.StyleRichTextBox(_rtfCodePreview, p.Canvas);
        theme.StyleRichTextBox(_rtfAiOutput, p.Canvas);
        if (!_aiHasOutput)
        {
            _rtfAiOutput.ForeColor = p.Muted;
        }

        _codeSymbolsPanel.BackColor = p.Sidebar;
        RenderCodeSymbols(_currentSymbols);

        theme.StyleComboBox(_cmbAvailableSpaces, p.Card);
        theme.StyleComboBox(_cmbRepoFolders, p.Card);
        theme.StyleTextEdit(_txtAskPrompt, p.Card);

        foreach (var btn in new[]
                 {
                     _btnAssignSpace, _btnRemoveSpace, _btnAttachFile, _btnOpenFile,
                     _btnRelinkFile, _btnVerifyLinks, _btnAddRelation, _btnAddSpaceRelation,
                     _btnAttachCodeFolder, _btnOpenVsCode, _btnCreateLinkedTask, _btnInsertRef,
                     _btnSummarize, _btnSuggestTags, _btnDevPlan, _btnAskWorkspace, _btnApplyTags
                 })
        {
            btn.ApplyTheme(p);
        }

        _lstSpaces.Invalidate();
        _lstFiles.Invalidate();
        _lstRelations.Invalidate();
        _lstSpaceRelations.Invalidate();
        _lstCodeTree.Invalidate();
        _lstActivityLogs.Invalidate();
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
                var isDetached = link.Status == FileLinkStatus.Detached;
                var statusKey = isDetached ? "Status.Detached" : "Status.Active";
                _lstFiles.Items.Add(new LinkDisplay(link, _context.Localization.GetString(statusKey), isDetached));
            }

            foreach (var outRel in selectedItem.OutgoingRelations)
            {
                var targetName = outRel.TargetItem?.Title ?? outRel.TargetItemId.ToString();
                _lstRelations.Items.Add(new RelationDisplay(outRel.TargetItemId, "→", outRel.RelationLabel, targetName));
            }

            foreach (var inRel in selectedItem.IncomingRelations)
            {
                var srcName = inRel.SourceItem?.Title ?? inRel.SourceItemId.ToString();
                _lstRelations.Items.Add(new RelationDisplay(inRel.SourceItemId, "←", inRel.RelationLabel, srcName));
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
                var arrow = isOutgoing ? "→" : "←";
                _lstSpaceRelations.Items.Add(new RelationDisplay(otherId, arrow, sr.RelationLabel, otherName));
            }
        }

        var logs = await _context.Logs.GetRecentAsync(40);
        _lstActivityLogs.Items.Clear();
        foreach (var log in logs)
        {
            _lstActivityLogs.Items.Add(new ActivityLogDisplay(
                log.CreatedAtUtc.ToLocalTime().ToString("HH:mm:ss"),
                log.ActionType.ToString(),
                log.Summary));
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
        var tr = loc.CurrentLanguage == "tr";
        _tabContext.Text = loc.GetString("Panel.ContextTab").Replace("&", "&&");
        _tabCodebase.Text = loc.GetString("Panel.CodebaseTab");
        _tabAi.Text = loc.GetString("Panel.AiTab");
        _tabLogs.Text = loc.GetString("Panel.ActivityTab");
        _tabStrip.SetLabels(
            tr ? "Bağlam" : "Context",
            tr ? "Kod Tabanı" : "Codebase",
            tr ? "AI" : "AI",
            tr ? "Etkinlik" : "Activity");

        _btnAttachCodeFolder.Text = tr ? "Klasör" : "Attach";
        _btnOpenVsCode.Text = loc.GetString("Code.OpenVsCode");
        _btnCreateLinkedTask.Text = tr ? "+ Görev" : "+ Task";
        _btnInsertRef.Text = tr ? "Ref Ekle" : "Insert Ref";
        _lblCodeHint.Text = loc.GetString("Code.NoFolderHint");

        _lblSpacesCap.Text = loc.GetString("Panel.SpacesSection").ToUpperInvariant();
        _btnAssignSpace.Text = loc.GetString("Panel.AddToSpace");
        _btnRemoveSpace.Text = loc.GetString("Panel.RemoveFromSpace");

        _lblFilesCap.Text = loc.GetString("Panel.FilesSection").ToUpperInvariant();
        _btnAttachFile.Text = loc.GetString("Action.LinkFile");
        _btnOpenFile.Text = loc.GetString("Action.OpenFile");
        _btnRelinkFile.Text = loc.GetString("Action.Relink");
        _btnVerifyLinks.Text = loc.GetString("Action.VerifyLinks");

        _lblRelationsCap.Text = loc.GetString("Panel.RelationsSection").ToUpperInvariant();
        _btnAddRelation.Text = "+ " + loc.GetString("Panel.AddRelation");

        _lblSpaceRelationsCap.Text = loc.GetString("Panel.SpaceRelationsSection").ToUpperInvariant();
        _btnAddSpaceRelation.Text = "+ " + loc.GetString("Action.LinkRelatedSpace");

        _lblAiHint.Text = loc.GetString("Ai.NoKeyHint");
        _btnSummarize.Text = tr ? "Özetle" : "Summarize";
        _btnSuggestTags.Text = tr ? "Etiket Öner" : "Suggest Tags";
        _btnDevPlan.Text = tr ? "Geliştirme Planı" : "Dev Plan";
        _txtAskPrompt.Properties.NullValuePrompt = loc.GetString("Ai.PromptPlaceholder");
        _btnAskWorkspace.Text = tr ? "Sor" : "Ask";
        _lblSuggestedTagsCap.Text = tr ? "ÖNERİLEN ETİKETLER" : "SUGGESTED TAGS";
        _btnApplyTags.Text = loc.GetString("Ai.ApplySelected");

        if (!_aiHasOutput)
        {
            _rtfAiOutput.Text = tr
                ? "Bu notu özetlemek, etiket önerisi almak veya bağlı kod tabanı için geliştirme planı üretmek için yukarıdaki düğmeleri kullanabilir ya da aşağıya kendi sorunu yazabilirsin."
                : "Use Summarize, Suggest Tags, or Dev Plan above — or ask a question about your notes and linked codebase. AI responses never overwrite your notes without your approval.";
            _rtfAiOutput.ForeColor = _context.Theme.Current.Muted;
        }
    }

    private void OnDrawSpaceItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstSpaces.Items.Count || _lstSpaces.Items[e.Index] is not SpaceChoice choice)
        {
            return;
        }

        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(selected ? p.CardHover : p.Canvas, e.Bounds);

        using (var dotBrush = new SolidBrush(p.Accent))
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(dotBrush, e.Bounds.X + 6, e.Bounds.Y + (e.Bounds.Height - 7) / 2, 7, 7);
        }

        using var font = new Font("Segoe UI", 8.75f);
        TextRenderer.DrawText(
            e.Graphics,
            choice.Name,
            font,
            new Rectangle(e.Bounds.X + 20, e.Bounds.Y, Math.Max(20, e.Bounds.Width - 24), e.Bounds.Height),
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnDrawFileItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstFiles.Items.Count || _lstFiles.Items[e.Index] is not LinkDisplay display)
        {
            return;
        }

        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(selected ? p.CardHover : p.Canvas, e.Bounds);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var glyph = display.Link.IsDirectory ? MicaGlyph.CodeRepo : MicaGlyph.FileCode;
        var iconColor = display.IsDetached ? p.Warning : p.Muted;
        using (var icon = MicaIcons.Render(glyph, iconColor, 14, p.Accent))
        {
            e.Graphics.DrawImage(icon, e.Bounds.X + 4, e.Bounds.Y + (e.Bounds.Height - 14) / 2, 14, 14);
        }

        var badgeColor = display.IsDetached ? p.Warning : p.Success;
        using var badgeFont = new Font("Segoe UI Semibold", 7.25f);
        var badgeSize = TextRenderer.MeasureText(display.StatusLabel, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
        var badgeW = Math.Min(80, badgeSize.Width + 12);
        var badgeH = 18;
        var badgeRect = new Rectangle(e.Bounds.Right - badgeW - 4, e.Bounds.Y + (e.Bounds.Height - badgeH) / 2, badgeW, badgeH);
        using (var path = RoundedDrawHelper.CreatePath(badgeRect, 5f))
        {
            using var fill = new SolidBrush(Color.FromArgb(p.IsDark ? 42 : 28, badgeColor));
            e.Graphics.FillPath(fill, path);
            using var pen = new Pen(Color.FromArgb(140, badgeColor), 1f);
            e.Graphics.DrawPath(pen, path);
        }

        TextRenderer.DrawText(
            e.Graphics,
            display.StatusLabel,
            badgeFont,
            badgeRect,
            badgeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        using var nameFont = new Font("Segoe UI", 8.5f);
        var nameRect = new Rectangle(e.Bounds.X + 24, e.Bounds.Y, Math.Max(20, badgeRect.X - e.Bounds.X - 30), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            display.Link.DisplayName,
            nameFont,
            nameRect,
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnDrawRelationItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (sender is not ListBoxControl lb || e.Index < 0 || e.Index >= lb.Items.Count || lb.Items[e.Index] is not RelationDisplay rel)
        {
            return;
        }

        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(selected ? p.CardHover : p.Canvas, e.Bounds);

        using var arrowFont = new Font("Segoe UI Semibold", 8.5f);
        TextRenderer.DrawText(e.Graphics, rel.Arrow, arrowFont, new Rectangle(e.Bounds.X + 4, e.Bounds.Y, 16, e.Bounds.Height), p.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        using var textFont = new Font("Segoe UI", 8.5f);
        var labelText = $"{rel.TargetName}  ·  {rel.Label}";
        TextRenderer.DrawText(
            e.Graphics,
            labelText,
            textFont,
            new Rectangle(e.Bounds.X + 22, e.Bounds.Y, Math.Max(20, e.Bounds.Width - 26), e.Bounds.Height),
            selected ? p.Accent : p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnDrawActivityLogItem(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _lstActivityLogs.Items.Count || _lstActivityLogs.Items[e.Index] is not ActivityLogDisplay entry)
        {
            return;
        }

        var p = _context.Theme.Current;
        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(selected ? p.CardHover : p.Sidebar, e.Bounds);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var badgeColor = entry.ActionType switch
        {
            "Created" or "Restored" => p.Success,
            "FileDetached" => p.Warning,
            "SoftDeleted" or "Deleted" => p.Danger,
            _ => p.Accent
        };

        using var timeFont = new Font("Consolas", 8f);
        var timeRect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 6, 66, 16);
        TextRenderer.DrawText(e.Graphics, entry.TimeText, timeFont, timeRect, p.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        using var badgeFont = new Font("Segoe UI Semibold", 7.25f);
        var badgeSize = TextRenderer.MeasureText(entry.ActionType, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
        var badgeW = Math.Min(110, badgeSize.Width + 12);
        var badgeRect = new Rectangle(timeRect.Right + 6, e.Bounds.Y + 5, badgeW, 18);
        using (var path = RoundedDrawHelper.CreatePath(badgeRect, 5f))
        {
            using var fill = new SolidBrush(Color.FromArgb(p.IsDark ? 42 : 28, badgeColor));
            e.Graphics.FillPath(fill, path);
        }

        TextRenderer.DrawText(
            e.Graphics,
            entry.ActionType,
            badgeFont,
            badgeRect,
            badgeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        using var sumFont = new Font("Segoe UI", 8.25f);
        var sumRect = new Rectangle(e.Bounds.X + 10, e.Bounds.Y + 25, Math.Max(40, e.Bounds.Width - 20), 18);
        TextRenderer.DrawText(
            e.Graphics,
            entry.Summary,
            sumFont,
            sumRect,
            p.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        using var sep = new Pen(Color.FromArgb(70, p.Border), 1f);
        e.Graphics.DrawLine(sep, e.Bounds.X + 10, e.Bounds.Bottom - 1, e.Bounds.Right - 10, e.Bounds.Bottom - 1);
        e.Handled = true;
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
            using var chipFont = new Font("Segoe UI Semibold", 7.75f);
            foreach (var sym in symbols.Take(10))
            {
                var lineNo = sym.LineNumber;
                var label = $"{sym.Kind} {sym.Name} :{lineNo}";
                var measured = TextRenderer.MeasureText(label, chipFont, Size.Empty, TextFormatFlags.NoPadding);
                var chip = new MicaButton
                {
                    Text = label,
                    Kind = MicaButtonKind.Secondary,
                    CornerRadius = 5,
                    Font = new Font("Segoe UI Semibold", 7.75f),
                    Size = new Size(Math.Min(220, measured.Width + 16), 22),
                    Margin = new Padding(0, 0, 5, 4)
                };
                chip.ApplyTheme(p);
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

    private static MicaCardPanel WrapCard(LabelControl header, Control list, Control footerRow)
    {
        var card = new MicaCardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            CornerRadius = 8,
            Padding = new Padding(10),
            Margin = new Padding(0, 0, 0, 10)
        };
        var inner = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 3 };
        inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        inner.Controls.Add(header, 0, 0);
        inner.Controls.Add(list, 0, 1);
        inner.Controls.Add(footerRow, 0, 2);
        card.Controls.Add(inner);
        return card;
    }

    private static TableLayoutPanel CreateEqualRow(params Control[] controls)
    {
        var row = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = controls.Length,
            RowCount = 1
        };
        var pct = 100f / Math.Max(1, controls.Length);
        for (var i = 0; i < controls.Length; i++)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, pct));
            row.Controls.Add(controls[i], i, 0);
        }

        return row;
    }

    private static LabelControl CreateSectionHeader()
    {
        var lbl = new LabelControl { Margin = new Padding(0, 0, 0, 6) };
        lbl.Appearance.Font = new Font("Segoe UI Semibold", 7.75f);
        return lbl;
    }
}
