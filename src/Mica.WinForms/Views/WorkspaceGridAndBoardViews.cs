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
    private readonly GridControl _grid;
    private readonly TileView _tileView;
    private readonly TileViewItemElement _elTitle;
    private readonly TileViewItemElement _elPreview;
    private readonly TileViewItemElement _elMeta;
    private bool _suppressSelection;

    public BoardViewControl()
    {
        Dock = DockStyle.Fill;
        Padding = new Padding(12);

        _grid = new GridControl { Dock = DockStyle.Fill };
        _tileView = new TileView(_grid);
        _grid.MainView = _tileView;

        _tileView.OptionsTiles.LayoutMode = TileViewLayoutMode.Kanban;
        _tileView.OptionsTiles.ItemSize = new Size(258, 138);
        _tileView.OptionsTiles.Padding = new Padding(12);
        _tileView.OptionsTiles.IndentBetweenGroups = 16;
        _tileView.OptionsTiles.IndentBetweenItems = 10;
        _tileView.OptionsTiles.ShowGroupText = true;
        _tileView.OptionsKanban.GroupFooterButton.Visible = DefaultBoolean.False;
        _tileView.OptionsDragDrop.AllowDrag = true;
        _tileView.ItemDrop += OnTileItemDrop;

        var colGroup = new GridColumn { FieldName = nameof(WorkspaceItemRow.TaskStatusText), Caption = "Status", Visible = true };
        var colTitle = new GridColumn { FieldName = nameof(WorkspaceItemRow.Title), Caption = " ", Visible = true };
        var colPreview = new GridColumn { FieldName = nameof(WorkspaceItemRow.Preview), Caption = " ", Visible = true };
        var colMeta = new GridColumn { FieldName = nameof(WorkspaceItemRow.PriorityText), Caption = " ", Visible = true };
        _tileView.Columns.AddRange([colGroup, colTitle, colPreview, colMeta]);
        _tileView.ColumnSet.GroupColumn = colGroup;

        _elTitle = new TileViewItemElement
        {
            TextAlignment = TileItemContentAlignment.Manual,
            TextLocation = new Point(12, 10),
            Width = 232,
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
            TextLocation = new Point(12, 50),
            Width = 232,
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
            TextLocation = new Point(12, 108),
            Width = 232,
            Height = 20
        };
        _elMeta.Appearance.Normal.Font = new Font("Segoe UI Semibold", 8.25f);
        _elMeta.Appearance.Normal.Options.UseFont = true;

        _tileView.TileTemplate.Add(_elTitle);
        _tileView.TileTemplate.Add(_elPreview);
        _tileView.TileTemplate.Add(_elMeta);

        _tileView.ItemCustomize += (_, e) =>
        {
            if (_tileView.GetRow(e.RowHandle) is not WorkspaceItemRow row || e.Item.Elements.Count < 3)
            {
                return;
            }

            e.Item.Elements[0].Text = row.Title;
            e.Item.Elements[1].Text = string.IsNullOrWhiteSpace(row.Preview) ? "—" : row.Preview;
            e.Item.Elements[2].Text = row.IsTaskEnabled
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

        Controls.Add(_grid);
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Board;

    public Control AsControl => this;

    public event EventHandler<Guid>? ItemSelected;

    public event EventHandler<Guid>? ItemActivated;

    public event EventHandler<(Guid ItemId, WorkTaskStatus NewStatus)>? TaskStatusChanged;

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

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Canvas;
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
        _tileView.RefreshData();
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
