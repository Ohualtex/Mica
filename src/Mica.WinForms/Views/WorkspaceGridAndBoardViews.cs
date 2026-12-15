using System.Drawing;
using DevExpress.Utils;
using DevExpress.XtraEditors;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraGrid.Views.Tile;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;

namespace Mica.WinForms.Views;

/// <summary>
/// Tabular DevExpress GridControl presentation of workspace items.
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
    private bool _suppressSelection;

    public GridViewControl()
    {
        Dock = DockStyle.Fill;

        _grid = new GridControl { Dock = DockStyle.Fill };
        _gridView = new GridView(_grid);
        _grid.MainView = _gridView;

        _gridView.OptionsBehavior.Editable = false;
        _gridView.OptionsBehavior.ReadOnly = true;
        _gridView.OptionsView.ShowGroupPanel = false;
        _gridView.OptionsView.EnableAppearanceEvenRow = true;
        _gridView.OptionsSelection.EnableAppearanceFocusedCell = false;
        _gridView.OptionsFind.AlwaysVisible = false;
        _gridView.RowHeight = 30;

        _colTitle = CreateColumn(nameof(WorkspaceItemRow.Title), 200);
        _colPreview = CreateColumn(nameof(WorkspaceItemRow.Preview), 260);
        _colStatus = CreateColumn(nameof(WorkspaceItemRow.TaskStatusText), 95);
        _colPriority = CreateColumn(nameof(WorkspaceItemRow.PriorityText), 85);
        _colDueDate = CreateColumn(nameof(WorkspaceItemRow.DueDateUtc), 105);
        _colDueDate.DisplayFormat.FormatType = FormatType.DateTime;
        _colDueDate.DisplayFormat.FormatString = "yyyy-MM-dd";

        _colFiles = CreateColumn(nameof(WorkspaceItemRow.FileBadge), 80);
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

    public void ApplyLocalization(ILocalizationService localization)
    {
        _colTitle.Caption = localization.GetString("Col.Title");
        _colPreview.Caption = localization.GetString("Col.Preview");
        _colStatus.Caption = localization.GetString("Col.Status");
        _colPriority.Caption = localization.GetString("Col.Priority");
        _colDueDate.Caption = localization.GetString("Col.DueDate");
        _colFiles.Caption = localization.GetString("Panel.FilesSection");
        _colUpdated.Caption = localization.GetString("Col.Updated");
    }

    private static GridColumn CreateColumn(string fieldName, int width) => new()
    {
        FieldName = fieldName,
        Visible = true,
        Width = width
    };
}

/// <summary>
/// Card/Kanban-style DevExpress TileView presentation for workspace items and tasks.
/// </summary>
public sealed class BoardViewControl : XtraUserControl, IWorkspaceView
{
    private readonly GridControl _grid;
    private readonly TileView _tileView;
    private bool _suppressSelection;

    public BoardViewControl()
    {
        Dock = DockStyle.Fill;

        _grid = new GridControl { Dock = DockStyle.Fill };
        _tileView = new TileView(_grid);
        _grid.MainView = _tileView;

        _tileView.OptionsTiles.LayoutMode = TileViewLayoutMode.Kanban;
        _tileView.OptionsTiles.ItemSize = new Size(250, 128);
        _tileView.OptionsTiles.Padding = new Padding(12);
        _tileView.OptionsTiles.IndentBetweenGroups = 14;
        _tileView.OptionsTiles.IndentBetweenItems = 10;
        _tileView.OptionsTiles.ShowGroupText = true;
        _tileView.OptionsKanban.GroupFooterButton.Visible = DefaultBoolean.False;

        var colGroup = new GridColumn { FieldName = nameof(WorkspaceItemRow.TaskStatusText), Visible = true };
        var colTitle = new GridColumn { FieldName = nameof(WorkspaceItemRow.Title), Visible = true };
        var colPreview = new GridColumn { FieldName = nameof(WorkspaceItemRow.Preview), Visible = true };
        var colMeta = new GridColumn { FieldName = nameof(WorkspaceItemRow.PriorityText), Visible = true };
        _tileView.Columns.AddRange([colGroup, colTitle, colPreview, colMeta]);
        _tileView.ColumnSet.GroupColumn = colGroup;

        var elTitle = new TileViewItemElement
        {
            Column = colTitle,
            TextAlignment = TileItemContentAlignment.TopLeft
        };
        elTitle.Appearance.Normal.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        elTitle.Appearance.Normal.Options.UseFont = true;

        var elPreview = new TileViewItemElement
        {
            Column = colPreview,
            TextAlignment = TileItemContentAlignment.MiddleLeft
        };
        elPreview.Appearance.Normal.Font = new Font("Segoe UI", 8.75f);
        elPreview.Appearance.Normal.Options.UseFont = true;

        var elMeta = new TileViewItemElement
        {
            Column = colMeta,
            TextAlignment = TileItemContentAlignment.BottomRight
        };
        elMeta.Appearance.Normal.Font = new Font("Segoe UI", 8f, FontStyle.Italic);
        elMeta.Appearance.Normal.Options.UseFont = true;

        _tileView.TileTemplate.Add(elTitle);
        _tileView.TileTemplate.Add(elPreview);
        _tileView.TileTemplate.Add(elMeta);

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

        Controls.Add(_grid);
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Board;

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
                var handle = _tileView.LocateByValue(nameof(WorkspaceItemRow.Id), selectedItem.Id);
                if (handle >= 0)
                {
                    _tileView.FocusedRowHandle = handle;
                }
            }
        }
        finally
        {
            _suppressSelection = false;
        }
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _tileView.RefreshData();
    }
}
