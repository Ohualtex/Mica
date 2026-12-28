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
    private bool _suppressSelection;

    public GridViewControl()
    {
        Dock = DockStyle.Fill;
        Padding = new Padding(12);

        _grid = new GridControl { Dock = DockStyle.Fill };
        _gridView = new GridView(_grid);
        _grid.MainView = _gridView;

        _gridView.OptionsBehavior.Editable = false;
        _gridView.OptionsBehavior.ReadOnly = true;
        _gridView.OptionsView.ShowGroupPanel = false;
        _gridView.OptionsView.ShowIndicator = false;
        _gridView.OptionsView.EnableAppearanceEvenRow = true;
        _gridView.OptionsSelection.EnableAppearanceFocusedCell = false;
        _gridView.OptionsFind.AlwaysVisible = true;
        _gridView.OptionsFind.ShowCloseButton = false;
        _gridView.RowHeight = 36;
        _gridView.RowCellStyle += OnGridRowCellStyle;

        _colTitle = CreateColumn(nameof(WorkspaceItemRow.Title), 220);
        _colPreview = CreateColumn(nameof(WorkspaceItemRow.Preview), 280);
        _colStatus = CreateColumn(nameof(WorkspaceItemRow.TaskStatusText), 100);
        _colPriority = CreateColumn(nameof(WorkspaceItemRow.PriorityText), 90);
        _colDueDate = CreateColumn(nameof(WorkspaceItemRow.DueDateUtc), 105);
        _colDueDate.DisplayFormat.FormatType = FormatType.DateTime;
        _colDueDate.DisplayFormat.FormatString = "yyyy-MM-dd";

        _colFiles = CreateColumn(nameof(WorkspaceItemRow.FileBadge), 85);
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

        Controls.Add(_grid);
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
        BackColor = theme.Current.Canvas;
        theme.StyleGridView(_gridView);
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _colTitle.Caption = localization.GetString("Col.Title");
        _colPreview.Caption = localization.GetString("Col.Preview");
        _colStatus.Caption = localization.GetString("Col.Status");
        _colPriority.Caption = localization.GetString("Col.Priority");
        _colDueDate.Caption = localization.GetString("Col.DueDate");
        _colFiles.Caption = localization.GetString("Panel.FilesSection");
        _colUpdated.Caption = localization.GetString("Col.Updated");
        _gridView.OptionsFind.FindNullPrompt = localization.GetString("Action.SearchPlaceholder");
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
    private readonly MicaIconButton _btnTasksOnly;
    private readonly LabelControl _lblStats;
    private readonly LabelControl _lblHint;
    private readonly Panel _gridHost;
    private readonly GridControl _grid;
    private readonly TileView _tileView;
    private readonly TileViewItemElement _elStripe;
    private readonly TileViewItemElement _elTitle;
    private readonly TileViewItemElement _elPreview;
    private readonly TileViewItemElement _elMeta;
    private List<WorkspaceItemRow> _allRows = [];
    private MicaThemeManager? _theme;
    private ILocalizationService? _loc;
    private bool _tasksOnly;
    private bool _suppressSelection;

    public BoardViewControl()
    {
        Dock = DockStyle.Fill;

        _topBar = new Panel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(16, 6, 16, 6) };
        _topDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var leftBar = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        _btnTasksOnly = new MicaIconButton { Size = new Size(106, 28), BadgeText = "All Items", Margin = new Padding(0, 0, 12, 0) };
        _btnTasksOnly.Click += (_, _) =>
        {
            _tasksOnly = !_tasksOnly;
            _btnTasksOnly.IsActive = _tasksOnly;
            UpdateHeaderLabels();
            RebindFiltered();
        };

        _lblStats = new LabelControl { Padding = new Padding(2, 6, 0, 0) };
        _lblStats.Appearance.Font = new Font("Segoe UI Semibold", 8.75f);
        leftBar.Controls.AddRange([_btnTasksOnly, _lblStats]);

        _lblHint = new LabelControl { Dock = DockStyle.Right, Padding = new Padding(0, 6, 0, 0), Text = "Drag cards between columns to change status" };
        _lblHint.Appearance.Font = new Font("Segoe UI", 8.5f);
        _topBar.Controls.Add(leftBar);
        _topBar.Controls.Add(_lblHint);

        _gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        _grid = new GridControl { Dock = DockStyle.Fill };
        _tileView = new TileView(_grid);
        _grid.MainView = _tileView;

        _tileView.OptionsTiles.LayoutMode = TileViewLayoutMode.Kanban;
        _tileView.OptionsTiles.ItemSize = new Size(236, 138);
        _tileView.OptionsTiles.Padding = new Padding(10);
        _tileView.OptionsTiles.IndentBetweenGroups = 12;
        _tileView.OptionsTiles.IndentBetweenItems = 10;
        _tileView.OptionsTiles.ShowGroupText = true;
        _tileView.OptionsKanban.GroupFooterButton.Visible = DefaultBoolean.False;
        _tileView.OptionsDragDrop.AllowDrag = true;
        _tileView.ItemDrop += OnTileItemDrop;

        var colGroup = new GridColumn { FieldName = nameof(WorkspaceItemRow.TaskStatusText), Caption = "Stage", Visible = true };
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
            Height = 114
        };
        _elStripe.Appearance.Normal.Options.UseBackColor = true;

        _elTitle = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(16, 10),
            Width = 208,
            Height = 36
        };
        _elTitle.Appearance.Normal.Font = new Font("Segoe UI Semibold", 10f);
        _elTitle.Appearance.Normal.TextOptions.WordWrap = WordWrap.Wrap;
        _elTitle.Appearance.Normal.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _elTitle.Appearance.Normal.Options.UseFont = true;
        _elTitle.Appearance.Normal.Options.UseTextOptions = true;

        _elPreview = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(16, 50),
            Width = 208,
            Height = 52
        };
        _elPreview.Appearance.Normal.Font = new Font("Segoe UI", 8.5f);
        _elPreview.Appearance.Normal.TextOptions.WordWrap = WordWrap.Wrap;
        _elPreview.Appearance.Normal.TextOptions.Trimming = Trimming.EllipsisCharacter;
        _elPreview.Appearance.Normal.Options.UseFont = true;
        _elPreview.Appearance.Normal.Options.UseTextOptions = true;

        _elMeta = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(16, 108),
            Width = 208,
            Height = 20
        };
        _elMeta.Appearance.Normal.Font = new Font("Segoe UI Semibold", 8.25f);
        _elMeta.Appearance.Normal.Options.UseFont = true;

        _tileView.TileTemplate.Add(_elStripe);
        _tileView.TileTemplate.Add(_elTitle);
        _tileView.TileTemplate.Add(_elPreview);
        _tileView.TileTemplate.Add(_elMeta);

        _tileView.ItemCustomize += (_, e) =>
        {
            if (_tileView.GetRow(e.RowHandle) is not WorkspaceItemRow row || e.Item.Elements.Count < 4)
            {
                return;
            }

            var p = _theme?.Current ?? MicaPalette.CrystalCharcoalDark;
            var stripeColor = !row.IsTaskEnabled
                ? p.Border
                : row.PriorityText == nameof(WorkTaskPriority.High)
                    ? p.Warning
                    : row.PriorityText == nameof(WorkTaskPriority.Medium) ? p.Accent : p.Success;

            e.Item.Elements[0].Appearance.Normal.BackColor = stripeColor;
            e.Item.Elements[1].Text = row.Title;
            e.Item.Elements[2].Text = string.IsNullOrWhiteSpace(row.Preview) ? "—" : row.Preview;
            e.Item.Elements[3].Text = row.IsTaskEnabled
                ? (row.FileCount > 0 ? $"{row.PriorityText}  ·  {row.FileCount} file" : row.PriorityText)
                : (row.FileCount > 0 ? $"Note  ·  {row.FileCount} file" : "Note");
        };

        _tileView.FocusedRowChanged += (_, _) =>
        {
            if (_suppressSelection)
            {
                return;
            }

            if (_tileView.GetFocusedRow() is WorkspaceItemRow row)
            {
                ItemSelected?.Invoke(this, row.Id);
            }
        };

        _tileView.ItemDoubleClick += (_, e) =>
        {
            if (_tileView.GetRow(e.Item.RowHandle) is WorkspaceItemRow row)
            {
                ItemActivated?.Invoke(this, row.Id);
            }
        };

        _gridHost.Controls.Add(_grid);
        Controls.Add(_gridHost);
        Controls.Add(_topDivider);
        Controls.Add(_topBar);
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
        _lblStats.Appearance.ForeColor = p.Muted;
        _lblStats.Appearance.Options.UseForeColor = true;
        _lblHint.Appearance.ForeColor = p.Muted;
        _lblHint.Appearance.Options.UseForeColor = true;
        _btnTasksOnly.ApplyTheme(p);

        theme.StyleTileView(_tileView);
        _tileView.Appearance.GroupText.Font = new Font("Segoe UI Semibold", 10.5f);
        _tileView.Appearance.GroupText.Options.UseFont = true;
        _elTitle.Appearance.Normal.ForeColor = p.Text;
        _elTitle.Appearance.Normal.Options.UseForeColor = true;
        _elPreview.Appearance.Normal.ForeColor = p.Muted;
        _elPreview.Appearance.Normal.Options.UseForeColor = true;
        _elMeta.Appearance.Normal.ForeColor = p.Accent;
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
        _suppressSelection = true;
        try
        {
            var filtered = _tasksOnly
                ? _allRows.Where(r => r.IsTaskEnabled).ToList()
                : _allRows;
            _grid.DataSource = filtered;
            _grid.ForceInitialize();
            if (selectedItem is not null)
            {
                var handle = _tileView.LocateByValue(nameof(WorkspaceItemRow.Id), selectedItem.Id);
                if (handle >= 0)
                {
                    _tileView.FocusedRowHandle = handle;
                }
            }

            UpdateStatsText();
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    private void UpdateHeaderLabels()
    {
        var tr = _loc?.CurrentLanguage == "tr";
        _btnTasksOnly.BadgeText = _tasksOnly
            ? (_loc?.GetString("Board.TasksOnly") ?? "Tasks Only")
            : (_loc?.GetString("Board.AllCards") ?? "All Items");
        _lblHint.Text = tr
            ? "Kartları sütunlar arasında sürükleyerek görev durumunu güncelle"
            : "Drag cards between columns to change status";
        if (_theme is not null)
        {
            _btnTasksOnly.ApplyTheme(_theme.Current);
        }

        UpdateStatsText();
    }

    private void UpdateStatsText()
    {
        var todo = _allRows.Count(r => r.IsTaskEnabled && r.TaskStatusText == nameof(WorkTaskStatus.Todo));
        var prog = _allRows.Count(r => r.IsTaskEnabled && r.TaskStatusText == nameof(WorkTaskStatus.InProgress));
        var done = _allRows.Count(r => r.IsTaskEnabled && r.TaskStatusText == nameof(WorkTaskStatus.Done));
        _lblStats.Text = $"Todo: {todo}  ·  InProgress: {prog}  ·  Done: {done}";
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
}
