using System.Drawing;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraGrid.Views.Tile;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Views;

/// <summary>
/// Tabular DevExpress GridControl presentation styled with Crystal Charcoal tokens.
/// </summary>
public sealed class GridViewControl : XtraUserControl, IWorkspaceView
{
    private readonly Panel _topBar;
    private readonly Panel _topDivider;
    private readonly TextEdit _txtSearch;
    private readonly MicaButton _btnClearSearch;
    private readonly LabelControl _lblRowCount;
    private readonly Panel _gridHost;
    private readonly GridControl _grid;
    private readonly GridView _gridView;
    private readonly GridColumn _colTitle;
    private readonly GridColumn _colPreview;
    private readonly GridColumn _colStatus;
    private readonly GridColumn _colPriority;
    private readonly GridColumn _colDueDate;
    private readonly GridColumn _colFiles;
    private readonly GridColumn _colUpdated;
    private MicaThemeManager? _theme;
    private ILocalizationService? _loc;
    private bool _suppressSelection;

    public GridViewControl()
    {
        Dock = DockStyle.Fill;

        _topBar = new Panel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(16, 6, 16, 6) };
        _topDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var leftBar = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        _txtSearch = new TextEdit { Font = new Font("Segoe UI", 9f) };
        var searchBox = new MicaRoundedBox(_txtSearch, 6, new Padding(10, 3, 10, 3)) { Size = new Size(290, 30), Margin = new Padding(0, 0, 8, 0) };
        _btnClearSearch = new MicaButton { Size = new Size(64, 26), Text = "Clear", Kind = MicaButtonKind.Ghost, CornerRadius = 6, Margin = new Padding(0, 2, 0, 0), Visible = false };
        leftBar.Controls.AddRange([searchBox, _btnClearSearch]);

        _lblRowCount = new LabelControl { Dock = DockStyle.Right, Padding = new Padding(0, 6, 0, 0) };
        _lblRowCount.Appearance.Font = new Font("Segoe UI Semibold", 8.75f);

        _topBar.Controls.Add(leftBar);
        _topBar.Controls.Add(_lblRowCount);

        _gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        _grid = new GridControl { Dock = DockStyle.Fill };
        _gridView = new GridView(_grid);
        _grid.MainView = _gridView;

        _txtSearch.TextChanged += (_, _) =>
        {
            var q = _txtSearch.Text.Trim();
            _gridView.ApplyFindFilter(q);
            _btnClearSearch.Visible = !string.IsNullOrEmpty(q);
        };
        _btnClearSearch.Click += (_, _) => _txtSearch.Text = string.Empty;

        _gridView.OptionsBehavior.Editable = false;
        _gridView.OptionsBehavior.ReadOnly = true;
        _gridView.OptionsBehavior.AllowPixelScrolling = DevExpress.Utils.DefaultBoolean.True;
        _gridView.OptionsView.ShowGroupPanel = false;
        _gridView.OptionsView.ShowIndicator = false;
        _gridView.OptionsView.EnableAppearanceEvenRow = true;
        _gridView.OptionsSelection.EnableAppearanceFocusedCell = false;
        _gridView.OptionsFind.AlwaysVisible = false;
        _gridView.RowHeight = 40;
        _gridView.RowCellStyle += OnGridRowCellStyle;
        _gridView.CustomDrawCell += OnGridCustomDrawCell;

        _colTitle = CreateColumn(nameof(WorkspaceItemRow.Title), 220);
        _colPreview = CreateColumn(nameof(WorkspaceItemRow.Preview), 280);
        _colStatus = CreateColumn(nameof(WorkspaceItemRow.TaskStatusText), 108);
        _colPriority = CreateColumn(nameof(WorkspaceItemRow.PriorityText), 94);
        _colDueDate = CreateColumn(nameof(WorkspaceItemRow.DueDateUtc), 105);
        _colDueDate.DisplayFormat.FormatType = FormatType.DateTime;
        _colDueDate.DisplayFormat.FormatString = "yyyy-MM-dd";

        _colFiles = CreateColumn(nameof(WorkspaceItemRow.FileBadge), 96);
        _colUpdated = CreateColumn(nameof(WorkspaceItemRow.UpdatedAtUtc), 130);
        _colUpdated.DisplayFormat.FormatType = FormatType.DateTime;
        _colUpdated.DisplayFormat.FormatString = "yyyy-MM-dd HH:mm";

        _gridView.Columns.AddRange([_colTitle, _colPreview, _colStatus, _colPriority, _colDueDate, _colFiles, _colUpdated]);

        _gridView.FocusedRowChanged += (_, _) =>
        {
            if (_suppressSelection)
            {
                return;
            }

            if (_gridView.GetFocusedRow() is WorkspaceItemRow row)
            {
                ItemSelected?.Invoke(this, row.Id);
            }
        };

        _gridView.DoubleClick += (_, _) =>
        {
            if (_gridView.GetFocusedRow() is WorkspaceItemRow row)
            {
                ItemActivated?.Invoke(this, row.Id);
            }
        };

        _gridHost.Controls.Add(_grid);
        Controls.Add(_gridHost);
        Controls.Add(_topDivider);
        Controls.Add(_topBar);
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Grid;

    public Control AsControl => this;

    public event EventHandler<Guid>? ItemSelected;

    public event EventHandler<Guid>? ItemActivated;

    public void BindItems(IReadOnlyList<WorkspaceItemRow> rows, WorkspaceItem? selectedItem)
    {
        _suppressSelection = true;
        try
        {
            _grid.DataSource = rows.ToList();
            UpdateRowCountText(rows.Count);
            if (selectedItem is not null)
            {
                var rowHandle = _gridView.LocateByValue(nameof(WorkspaceItemRow.Id), selectedItem.Id);
                if (rowHandle >= 0)
                {
                    _gridView.FocusedRowHandle = rowHandle;
                }
            }
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        _theme = theme;
        var p = theme.Current;
        BackColor = p.Canvas;
        _topBar.BackColor = p.Sidebar;
        _topDivider.BackColor = p.Border;
        _gridHost.BackColor = p.Canvas;
        theme.StyleTextEdit(_txtSearch, p.Card, framed: true);
        _btnClearSearch.ApplyTheme(p);
        _lblRowCount.Appearance.ForeColor = p.Muted;
        _lblRowCount.Appearance.Options.UseForeColor = true;
        theme.StyleGridView(_gridView);
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _loc = localization;
        _colTitle.Caption = localization.GetString("Col.Title");
        _colPreview.Caption = localization.GetString("Col.Preview");
        _colStatus.Caption = localization.GetString("Col.Status");
        _colPriority.Caption = localization.GetString("Col.Priority");
        _colDueDate.Caption = localization.GetString("Col.DueDate");
        _colFiles.Caption = localization.CurrentLanguage == "tr" ? "Dosyalar" : "Files";
        _colUpdated.Caption = localization.GetString("Col.Updated");
        _txtSearch.Properties.NullValuePrompt = localization.GetString("Action.SearchPlaceholder");
        _btnClearSearch.Text = localization.CurrentLanguage == "tr" ? "Temizle" : "Clear";
        UpdateRowCountText(_gridView.DataRowCount);
    }

    private void UpdateRowCountText(int count)
    {
        _lblRowCount.Text = _loc?.CurrentLanguage == "tr" ? $"{count} öğe" : $"{count} items";
    }

    private void OnGridCustomDrawCell(object? sender, DevExpress.XtraGrid.Views.Base.RowCellCustomDrawEventArgs e)
    {
        if (_theme is null || (e.Column != _colStatus && e.Column != _colPriority))
        {
            return;
        }

        if (_gridView.GetRow(e.RowHandle) is not WorkspaceItemRow row)
        {
            return;
        }

        var text = e.DisplayText;
        if (string.IsNullOrWhiteSpace(text) || text == "-")
        {
            return;
        }

        var p = _theme.Current;
        var fg = e.Column == _colStatus
            ? row.TaskStatusText switch
            {
                nameof(WorkTaskStatus.Done) => p.Success,
                nameof(WorkTaskStatus.InProgress) => p.Accent,
                _ => p.Text
            }
            : row.PriorityText switch
            {
                nameof(WorkTaskPriority.High) => p.Warning,
                nameof(WorkTaskPriority.Medium) => p.Accent,
                _ => p.Success
            };

        var tr = _loc?.CurrentLanguage == "tr";
        var displayText = text;
        if (tr)
        {
            displayText = e.Column == _colStatus
                ? row.TaskStatusText switch
                {
                    nameof(WorkTaskStatus.Done) => "Tamamlandı",
                    nameof(WorkTaskStatus.InProgress) => "Devam Ediyor",
                    nameof(WorkTaskStatus.Todo) => "Yapılacak",
                    _ => text
                }
                : row.PriorityText switch
                {
                    nameof(WorkTaskPriority.High) => "Yüksek",
                    nameof(WorkTaskPriority.Medium) => "Orta",
                    nameof(WorkTaskPriority.Low) => "Düşük",
                    _ => text
                };
        }

        e.DefaultDraw();
        e.Cache.FillRectangle(e.Appearance.BackColor, e.Bounds);

        using var pillFont = new Font("Segoe UI Semibold", 8.25f);
        var size = TextRenderer.MeasureText(displayText, pillFont, Size.Empty, TextFormatFlags.NoPadding);
        var pillW = Math.Min(e.Bounds.Width - 10, size.Width + 16);
        var pillRect = new RectangleF(e.Bounds.X + 4, e.Bounds.Y + (e.Bounds.Height - 22) / 2f, pillW, 22);
        using var path = RoundedDrawHelper.CreatePath(pillRect, 6f);
        using var fill = new SolidBrush(Color.FromArgb(34, fg));
        using var border = new Pen(Color.FromArgb(95, fg), 1f);
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);

        TextRenderer.DrawText(
            e.Graphics,
            displayText,
            pillFont,
            Rectangle.Round(pillRect),
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        e.Handled = true;
    }

    private void OnGridRowCellStyle(object? sender, RowCellStyleEventArgs e)
    {
        if (_theme is null || _gridView.GetRow(e.RowHandle) is not WorkspaceItemRow row)
        {
            return;
        }

        var p = _theme.Current;
        if (e.Column == _colStatus)
        {
            if (row.TaskStatusText == nameof(WorkTaskStatus.Done))
            {
                e.Appearance.ForeColor = p.Success;
            }
            else if (row.TaskStatusText == nameof(WorkTaskStatus.InProgress))
            {
                e.Appearance.ForeColor = p.Accent;
            }
        }
        else if (e.Column == _colPriority && row.PriorityText == nameof(WorkTaskPriority.High))
        {
            e.Appearance.ForeColor = p.Warning;
        }
        else if (e.Column == _colFiles && row.DetachedFileCount > 0)
        {
            e.Appearance.ForeColor = p.Warning;
        }
    }

    private static GridColumn CreateColumn(string fieldName, int width) => new()
    {
        FieldName = fieldName,
        Visible = true,
        Width = width
    };
}

/// <summary>
/// Card/Kanban-style DevExpress TileView presentation styled with Crystal Charcoal tokens.
/// </summary>
public sealed class BoardViewControl : XtraUserControl, IWorkspaceView
{
    private readonly Panel _topBar;
    private readonly Panel _topDivider;
    private readonly MicaSegmentHost _filterSegment;
    private readonly MicaIconButton _btnAllItems;
    private readonly MicaIconButton _btnTasksOnly;
    private readonly Panel _statsPanel;
    private readonly LabelControl _lblHint;
    private readonly Panel _gridHost;
    private readonly GridControl _grid;
    private readonly TileView _tileView;
    private readonly TileViewItemElement _elStripe;
    private readonly TileViewItemElement _elTitle;
    private readonly TileViewItemElement _elPreview;
    private readonly TileViewItemElement _elPriorityBadge;
    private readonly TileViewItemElement _elMeta;
    private List<WorkspaceItemRow> _allRows = [];
    private MicaThemeManager? _theme;
    private ILocalizationService? _loc;
    private bool _tasksOnly;
    private Guid? _selectedItemId;

    public BoardViewControl()
    {
        Dock = DockStyle.Fill;

        _topBar = new Panel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(16, 6, 16, 6) };
        _topDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var leftBar = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        _filterSegment = new MicaSegmentHost { Padding = new Padding(3), CornerRadius = 7, Margin = new Padding(0, 0, 14, 0) };
        _btnAllItems = new MicaIconButton { Size = new Size(94, 24), BadgeText = "All Items", IsActive = true, Margin = new Padding(0, 0, 2, 0) };
        _btnTasksOnly = new MicaIconButton { Size = new Size(134, 24), BadgeText = "Tasks Only", IsActive = false, Margin = new Padding(0) };
        _btnAllItems.Click += (_, _) => SetTasksFilter(false);
        _btnTasksOnly.Click += (_, _) => SetTasksFilter(true);
        _filterSegment.Controls.AddRange([_btnAllItems, _btnTasksOnly]);

        _statsPanel = new Panel { Size = new Size(360, 30), Margin = new Padding(0, 2, 0, 0) };
        _statsPanel.Paint += OnPaintStatsDots;
        leftBar.Controls.AddRange([_filterSegment, _statsPanel]);

        _lblHint = new LabelControl { Dock = DockStyle.Right, Padding = new Padding(0, 6, 0, 0), Text = "Drag cards between columns to change status" };
        _lblHint.Appearance.Font = new Font("Segoe UI", 8.5f);
        _topBar.Controls.Add(leftBar);
        _topBar.Controls.Add(_lblHint);

        _gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        _gridHost.Resize += (_, _) => UpdateResponsiveTileSize();
        _grid = new GridControl { Dock = DockStyle.Fill };
        _tileView = new TileView(_grid);
        _grid.MainView = _tileView;

        _tileView.OptionsTiles.LayoutMode = TileViewLayoutMode.Kanban;
        _tileView.OptionsTiles.ItemSize = new Size(276, 156);
        _tileView.OptionsTiles.Padding = new Padding(12);
        _tileView.OptionsTiles.IndentBetweenGroups = 16;
        _tileView.OptionsTiles.IndentBetweenItems = 12;
        _tileView.OptionsTiles.ShowGroupText = true;
        _tileView.OptionsTiles.ItemBorderVisibility = TileItemBorderVisibility.Always;
        _tileView.OptionsKanban.GroupFooterButton.Visible = DefaultBoolean.False;
        _tileView.OptionsDragDrop.AllowDrag = true;
        _tileView.ItemDrop += OnTileItemDrop;
        _tileView.CustomDrawTile += OnCustomDrawKanbanTile;

        var colGroup = new GridColumn { FieldName = nameof(WorkspaceItemRow.TaskStatusText), Caption = "Status", Visible = true };
        var colTitle = new GridColumn { FieldName = nameof(WorkspaceItemRow.Title), Caption = " ", Visible = true };
        var colPreview = new GridColumn { FieldName = nameof(WorkspaceItemRow.Preview), Caption = " ", Visible = true };
        var colMeta = new GridColumn { FieldName = nameof(WorkspaceItemRow.PriorityText), Caption = " ", Visible = true };
        _tileView.Columns.AddRange([colGroup, colTitle, colPreview, colMeta]);
        _tileView.ColumnSet.GroupColumn = colGroup;
        _tileView.OptionsKanban.Groups.Add(new KanbanGroup { GroupValue = nameof(WorkTaskStatus.Todo), Caption = "Todo" });
        _tileView.OptionsKanban.Groups.Add(new KanbanGroup { GroupValue = nameof(WorkTaskStatus.InProgress), Caption = "In Progress" });
        _tileView.OptionsKanban.Groups.Add(new KanbanGroup { GroupValue = nameof(WorkTaskStatus.Done), Caption = "Done" });
        _tileView.OptionsKanban.Groups.Add(new KanbanGroup { GroupValue = "-", Caption = "Notes" });

        _elStripe = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(0, 12),
            Width = 4,
            Height = 132
        };
        _elStripe.Appearance.Normal.Options.UseBackColor = true;

        _elTitle = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(16, 12),
            Width = 220,
            Height = 40
        };
        _elTitle.Appearance.Normal.Font = new Font("Segoe UI Semibold", 9.75f);
        _elTitle.Appearance.Normal.TextOptions.WordWrap = WordWrap.Wrap;
        _elTitle.Appearance.Normal.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _elTitle.Appearance.Normal.Options.UseFont = true;
        _elTitle.Appearance.Normal.Options.UseTextOptions = true;

        _elPreview = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(16, 56),
            Width = 220,
            Height = 56
        };
        _elPreview.Appearance.Normal.Font = new Font("Segoe UI", 8.5f);
        _elPreview.Appearance.Normal.TextOptions.WordWrap = WordWrap.Wrap;
        _elPreview.Appearance.Normal.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _elPreview.Appearance.Normal.Options.UseFont = true;
        _elPreview.Appearance.Normal.Options.UseTextOptions = true;

        _elPriorityBadge = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(16, 122),
            Width = 72,
            Height = 22
        };
        _elPriorityBadge.Appearance.Normal.Font = new Font("Segoe UI Semibold", 8f);
        _elPriorityBadge.Appearance.Normal.TextOptions.HAlignment = HorzAlignment.Center;
        _elPriorityBadge.Appearance.Normal.TextOptions.VAlignment = VertAlignment.Center;
        _elPriorityBadge.Appearance.Normal.Options.UseFont = true;
        _elPriorityBadge.Appearance.Normal.Options.UseBackColor = true;
        _elPriorityBadge.Appearance.Normal.Options.UseForeColor = true;
        _elPriorityBadge.Appearance.Normal.Options.UseTextOptions = true;

        _elMeta = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(98, 122),
            Width = 148,
            Height = 22
        };
        _elMeta.Appearance.Normal.Font = new Font("Segoe UI", 8f);
        _elMeta.Appearance.Normal.TextOptions.VAlignment = VertAlignment.Center;
        _elMeta.Appearance.Normal.Options.UseFont = true;
        _elMeta.Appearance.Normal.Options.UseTextOptions = true;

        _tileView.TileTemplate.Add(_elStripe);
        _tileView.TileTemplate.Add(_elTitle);
        _tileView.TileTemplate.Add(_elPreview);
        _tileView.TileTemplate.Add(_elPriorityBadge);
        _tileView.TileTemplate.Add(_elMeta);

        _tileView.ItemCustomize += (_, e) =>
        {
            if (_tileView.GetRow(e.RowHandle) is not WorkspaceItemRow row || e.Item.Elements.Count < 5)
            {
                return;
            }

            var tr = _loc?.CurrentLanguage == "tr";
            var p = _theme?.Current ?? MicaPalette.CrystalCharcoalDark;
            var stripeColor = !row.IsTaskEnabled
                ? p.Border
                : row.PriorityText == nameof(WorkTaskPriority.High)
                    ? p.Warning
                    : row.PriorityText == nameof(WorkTaskPriority.Medium) ? p.Accent : p.Success;

            var badgeFg = !row.IsTaskEnabled ? p.Muted : stripeColor;
            var badgeText = !row.IsTaskEnabled
                ? (tr ? "Not" : "Note")
                : tr
                    ? row.PriorityText switch
                    {
                        nameof(WorkTaskPriority.High) => "Yüksek",
                        nameof(WorkTaskPriority.Medium) => "Orta",
                        nameof(WorkTaskPriority.Low) => "Düşük",
                        _ => row.PriorityText
                    }
                    : row.PriorityText;

            e.Item.Elements[0].Appearance.Normal.BackColor = stripeColor;
            e.Item.Elements[1].Text = row.Title;
            e.Item.Elements[2].Text = string.IsNullOrWhiteSpace(row.Preview) ? "—" : row.Preview;
            e.Item.Elements[3].Text = badgeText;
            e.Item.Elements[3].Appearance.Normal.ForeColor = badgeFg;
            e.Item.Elements[3].Appearance.Normal.BackColor = Color.FromArgb(34, badgeFg);

            var dateRef = row.DueDateUtc ?? row.UpdatedAtUtc;
            var shortDate = MicaFormat.ShortDate(dateRef, _loc?.CurrentLanguage);
            var dateLabel = row.DueDateUtc.HasValue && row.IsTaskEnabled
                ? (tr ? $"Son: {shortDate}" : $"Due {shortDate}")
                : shortDate;
            e.Item.Elements[4].Text = row.FileCount > 0
                ? (tr ? $"{row.FileCount} dosya · {dateLabel}" : $"{row.FileCount} file · {dateLabel}")
                : dateLabel;
        };

        _tileView.ItemClick += (_, e) =>
        {
            if (_tileView.GetRow(e.Item.RowHandle) is WorkspaceItemRow row)
            {
                _selectedItemId = row.Id;
                _tileView.Invalidate();
                ItemSelected?.Invoke(this, row.Id);
            }
        };

        _grid.MouseDown += (_, e) =>
        {
            var hit = _tileView.CalcHitInfo(e.Location);
            if (!hit.InItem && _selectedItemId.HasValue)
            {
                _selectedItemId = null;
                _tileView.FocusedRowHandle = GridControl.InvalidRowHandle;
                _tileView.Invalidate();
            }
        };

        _tileView.ItemDoubleClick += (_, e) =>
        {
            if (_tileView.GetRow(e.Item.RowHandle) is WorkspaceItemRow row)
            {
                _selectedItemId = row.Id;
                _tileView.Invalidate();
                ItemActivated?.Invoke(this, row.Id);
            }
        };

        VisibleChanged += (_, _) =>
        {
            if (Visible)
            {
                _selectedItemId = null;
                _tileView.FocusedRowHandle = GridControl.InvalidRowHandle;
                _tileView.Invalidate();
            }
        };

        _gridHost.Controls.Add(_grid);
        Controls.Add(_gridHost);
        Controls.Add(_topDivider);
        Controls.Add(_topBar);
    }

    private void UpdateResponsiveTileSize()
    {
        if (_gridHost.Width < 300)
        {
            return;
        }

        // Fill wide / 1920px screens evenly across all 4 Kanban columns without awkward empty side voids.
        var available = _gridHost.ClientSize.Width - 24;
        var colCount = 4;
        var cardW = Math.Clamp((available - (colCount * 22) - ((colCount - 1) * 14)) / colCount, 240, 380);
        if (_tileView.OptionsTiles.ItemSize.Width == cardW)
        {
            return;
        }

        _tileView.BeginUpdate();
        try
        {
            _tileView.OptionsTiles.ItemSize = new Size(cardW, 156);
            var textW = Math.Max(180, cardW - 32);
            _elTitle.Width = textW;
            _elPreview.Width = textW;
            _elMeta.Width = Math.Max(100, cardW - 104);
        }
        finally
        {
            _tileView.EndUpdate();
        }
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Board;

    public Control AsControl => this;

    public event EventHandler<Guid>? ItemSelected;

    public event EventHandler<Guid>? ItemActivated;

    public event EventHandler<(Guid ItemId, WorkTaskStatus NewStatus)>? TaskStatusChanged;

    public void BindItems(IReadOnlyList<WorkspaceItemRow> rows, WorkspaceItem? selectedItem)
    {
        _allRows = rows.ToList();
        RebindFiltered(selectedItem);
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        _theme = theme;
        var p = theme.Current;
        BackColor = p.Canvas;
        _topBar.BackColor = p.Sidebar;
        _topDivider.BackColor = p.Border;
        _gridHost.BackColor = p.Canvas;
        _statsPanel.BackColor = p.Sidebar;
        _lblHint.Appearance.ForeColor = p.Muted;
        _lblHint.Appearance.Options.UseForeColor = true;
        _btnAllItems.ApplyTheme(p);
        _btnTasksOnly.ApplyTheme(p);
        _filterSegment.ApplyTheme(p);
        _statsPanel.Invalidate();

        theme.StyleTileView(_tileView);
        _tileView.Appearance.GroupText.Font = new Font("Segoe UI Semibold", 10.5f);
        _tileView.Appearance.GroupText.Options.UseFont = true;
        _elTitle.Appearance.Normal.ForeColor = p.Text;
        _elTitle.Appearance.Normal.Options.UseForeColor = true;
        _elPreview.Appearance.Normal.ForeColor = p.Muted;
        _elPreview.Appearance.Normal.Options.UseForeColor = true;
        _elMeta.Appearance.Normal.ForeColor = p.Muted;
        _elMeta.Appearance.Normal.Options.UseForeColor = true;
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _loc = localization;
        UpdateHeaderLabels();
        _tileView.RefreshData();
    }

    private void RebindFiltered(WorkspaceItem? selectedItem = null)
    {
        var filtered = _tasksOnly
            ? _allRows.Where(r => r.IsTaskEnabled).ToList()
            : _allRows;
        _grid.DataSource = filtered;
        _grid.ForceInitialize();
        if (_selectedItemId.HasValue && filtered.All(r => r.Id != _selectedItemId.Value))
        {
            _selectedItemId = null;
        }
        _tileView.FocusedRowHandle = GridControl.InvalidRowHandle;
        UpdateStatsText();
    }

    private void SetTasksFilter(bool tasksOnly)
    {
        _tasksOnly = tasksOnly;
        _selectedItemId = null;
        _btnAllItems.IsActive = !tasksOnly;
        _btnTasksOnly.IsActive = tasksOnly;
        UpdateHeaderLabels();
        RebindFiltered();
    }

    private void UpdateHeaderLabels()
    {
        var tr = _loc?.CurrentLanguage == "tr";
        _btnAllItems.BadgeText = _loc?.GetString("Board.AllCards") ?? "All Items";
        _btnTasksOnly.BadgeText = _loc?.GetString("Board.TasksOnly") ?? "Tasks Only";
        _lblHint.Text = tr
            ? "Kartları sütunlar arasında sürükleyerek görev durumunu güncelle"
            : "Drag cards between columns to change status";

        if (_tileView.OptionsKanban.Groups.Count >= 4)
        {
            _tileView.OptionsKanban.Groups[0].Caption = tr ? "Yapılacak" : "Todo";
            _tileView.OptionsKanban.Groups[1].Caption = tr ? "Devam Ediyor" : "In Progress";
            _tileView.OptionsKanban.Groups[2].Caption = tr ? "Tamamlandı" : "Done";
            _tileView.OptionsKanban.Groups[3].Caption = tr ? "Notlar" : "Notes";
        }

        if (_theme is not null)
        {
            _btnAllItems.ApplyTheme(_theme.Current);
            _btnTasksOnly.ApplyTheme(_theme.Current);
        }

        UpdateStatsText();
    }

    private void UpdateStatsText() => _statsPanel.Invalidate();

    private void OnPaintStatsDots(object? sender, PaintEventArgs e)
    {
        var p = _theme?.Current ?? MicaPalette.CrystalCharcoalDark;
        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        e.Graphics.Clear(p.Sidebar);

        var todo = _allRows.Count(r => r.IsTaskEnabled && r.TaskStatusText == nameof(WorkTaskStatus.Todo));
        var prog = _allRows.Count(r => r.IsTaskEnabled && r.TaskStatusText == nameof(WorkTaskStatus.InProgress));
        var done = _allRows.Count(r => r.IsTaskEnabled && r.TaskStatusText == nameof(WorkTaskStatus.Done));

        var tr = _loc?.CurrentLanguage == "tr";
        using var font = new Font("Segoe UI Semibold", 8.5f);
        var entries = new[]
        {
            (p.Warning, tr ? $"Yapılacak {todo}" : $"Todo {todo}"),
            (p.Accent, tr ? $"Devam Ediyor {prog}" : $"In Progress {prog}"),
            (p.Success, tr ? $"Tamamlandı {done}" : $"Done {done}")
        };

        var x = 0f;
        foreach (var (dotCol, label) in entries)
        {
            using var brush = new SolidBrush(dotCol);
            e.Graphics.FillEllipse(brush, x, 11f, 6f, 6f);
            var textSize = TextRenderer.MeasureText(label, font, Size.Empty, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(
                e.Graphics,
                label,
                font,
                new Rectangle((int)x + 10, 0, textSize.Width + 4, _statsPanel.Height),
                p.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            x += textSize.Width + 24;
        }
    }

    private void OnTileItemDrop(object? sender, DevExpress.XtraGrid.Views.Tile.ItemDropEventArgs e)
    {
        if (_tileView.GetRow(e.RowHandle) is not WorkspaceItemRow row)
        {
            return;
        }

        var nextStatus = Enum.TryParse<WorkTaskStatus>(row.TaskStatusText, ignoreCase: true, out var parsed)
            ? parsed
            : WorkTaskStatus.None;
        TaskStatusChanged?.Invoke(this, (row.Id, nextStatus));
    }

    private void OnCustomDrawKanbanTile(object? sender, DevExpress.XtraGrid.Views.Tile.TileViewItemCustomDrawEventArgs e)
    {
        if (_tileView.GetRow(e.RowHandle) is not WorkspaceItemRow row)
        {
            return;
        }

        var p = _theme?.Current ?? MicaPalette.CrystalCharcoalDark;
        var tr = _loc?.CurrentLanguage == "tr";
        var g = e.Cache.Graphics;
        if (g is null)
        {
            return;
        }
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        // Clear background cleanly so no boxy skin rectangle bleeds through
        using (var clearBg = new SolidBrush(p.Canvas))
        {
            g.FillRectangle(clearBg, e.Bounds);
        }

        var cardRect = new RectangleF(e.Bounds.X + 2f, e.Bounds.Y + 2f, Math.Max(40, e.Bounds.Width - 4f), Math.Max(40, e.Bounds.Height - 6f));

        // Subtle elevation shadow in Light mode
        if (!p.IsDark)
        {
            var shadowRect = new RectangleF(cardRect.X, cardRect.Y + 2f, cardRect.Width, cardRect.Height);
            using var shadowPath = RoundedDrawHelper.CreatePath(shadowRect, 10f);
            using var shadowBrush = new SolidBrush(Color.FromArgb(16, 15, 23, 42));
            g.FillPath(shadowBrush, shadowPath);
        }

        var isSelected = _selectedItemId.HasValue && row.Id == _selectedItemId.Value;
        var cardFill = isSelected
            ? (p.IsDark ? Color.FromArgb(40, 38, 58) : Color.FromArgb(245, 244, 255))
            : (p.IsDark ? p.Card : Color.White);
        var cardBorder = isSelected
            ? p.Accent
            : (p.IsDark ? p.Border : Color.FromArgb(218, 223, 235));

        using (var cardPath = RoundedDrawHelper.CreatePath(cardRect, 10f))
        {
            using var fillBrush = new SolidBrush(cardFill);
            using var borderPen = new Pen(cardBorder, isSelected ? 1.4f : 1f);
            g.FillPath(fillBrush, cardPath);
            g.DrawPath(borderPen, cardPath);
        }

        var stripeColor = !row.IsTaskEnabled
            ? p.Muted
            : row.PriorityText == nameof(WorkTaskPriority.High)
                ? p.Warning
                : row.PriorityText == nameof(WorkTaskPriority.Medium) ? p.Accent : p.Success;

        // Rounded left accent indicator bar
        var stripeRect = new RectangleF(cardRect.X + 5f, cardRect.Y + 12f, 3.5f, cardRect.Height - 24f);
        using (var stripePath = RoundedDrawHelper.CreatePath(stripeRect, 1.75f))
        using (var stripeBrush = new SolidBrush(stripeColor))
        {
            g.FillPath(stripeBrush, stripePath);
        }

        var left = (int)cardRect.X + 18;
        var textW = Math.Max(60, (int)cardRect.Width - 30);

        using var titleFont = new Font("Segoe UI Semibold", 9.5f);
        using var prevFont = new Font("Segoe UI", 8.25f);
        using var pillFont = new Font("Segoe UI Semibold", 7.5f);
        using var dateFont = new Font("Segoe UI", 7.75f);

        // Title (up to 2 crisp lines)
        var titleRect = new Rectangle(left, (int)cardRect.Y + 12, textW, 38);
        TextRenderer.DrawText(
            g,
            row.Title,
            titleFont,
            titleRect,
            p.Text,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Preview (up to 2 subtle lines)
        var previewText = string.IsNullOrWhiteSpace(row.Preview) ? "—" : row.Preview.Replace('\n', ' ');
        var prevRect = new Rectangle(left, (int)cardRect.Y + 54, textW, 42);
        TextRenderer.DrawText(
            g,
            previewText,
            prevFont,
            prevRect,
            p.Muted,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        // Thin hairline divider above footer
        var footerLineY = cardRect.Bottom - 36f;
        using (var sepPen = new Pen(Color.FromArgb(p.IsDark ? 65 : 90, p.Border), 1f))
        {
            g.DrawLine(sepPen, left, footerLineY, cardRect.Right - 14f, footerLineY);
        }

        // Bottom row: Rounded Priority / Note pill + optional File pill + right-aligned date
        var badgeFg = !row.IsTaskEnabled ? p.Muted : stripeColor;
        var badgeText = !row.IsTaskEnabled
            ? (tr ? "Not" : "Note")
            : tr
                ? row.PriorityText switch
                {
                    nameof(WorkTaskPriority.High) => "Yüksek",
                    nameof(WorkTaskPriority.Medium) => "Orta",
                    nameof(WorkTaskPriority.Low) => "Düşük",
                    _ => row.PriorityText
                }
                : row.PriorityText;

        var pillY = (int)cardRect.Bottom - 28;
        var curX = left;
        curX += DrawCardPill(g, pillFont, badgeText, curX, pillY, badgeFg);

        if (row.DetachedFileCount > 0)
        {
            curX += DrawCardPill(g, pillFont, tr ? $"Kopuk ({row.DetachedFileCount})" : $"Detached ({row.DetachedFileCount})", curX, pillY, p.Warning);
        }
        else if (row.FileCount > 0)
        {
            var fileLbl = tr ? $"{row.FileCount} dosya" : (row.FileCount == 1 ? "1 file" : $"{row.FileCount} files");
            curX += DrawCardPill(g, pillFont, fileLbl, curX, pillY, p.Success);
        }

        var dateRef = row.DueDateUtc ?? row.UpdatedAtUtc;
        var shortDate = MicaFormat.ShortDate(dateRef, _loc?.CurrentLanguage);
        var dateLabel = row.DueDateUtc.HasValue && row.IsTaskEnabled
            ? (tr ? $"Son: {shortDate}" : $"Due {shortDate}")
            : shortDate;
        var dateRect = new Rectangle(curX, pillY, Math.Max(40, (int)cardRect.Right - 14 - curX), 20);
        TextRenderer.DrawText(
            g,
            dateLabel,
            dateFont,
            dateRect,
            p.Muted,
            TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        e.Handled = true;
    }

    private static int DrawCardPill(Graphics g, Font font, string text, int x, int y, Color accent)
    {
        var sz = TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding);
        var w = sz.Width + 14;
        var rect = new RectangleF(x, y, w, 20f);
        using var path = RoundedDrawHelper.CreatePath(rect, 6f);
        using var fill = new SolidBrush(Color.FromArgb(28, accent));
        using var border = new Pen(Color.FromArgb(95, accent), 1f);
        g.FillPath(fill, path);
        g.DrawPath(border, path);
        TextRenderer.DrawText(
            g,
            text,
            font,
            Rectangle.Round(rect),
            accent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        return w + 6;
    }
}
