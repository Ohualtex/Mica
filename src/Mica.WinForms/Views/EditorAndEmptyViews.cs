using System.Drawing;
using DevExpress.XtraEditors;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;

namespace Mica.WinForms.Views;

/// <summary>
/// Calm, pressure-free empty start view honoring the "This is your space" design principle.
/// </summary>
public sealed class EmptyStateControl : XtraUserControl
{
    private readonly LabelControl _lblHeadline;
    private readonly LabelControl _lblSubtitle;
    private readonly SimpleButton _btnNewItem;
    private readonly SimpleButton _btnLinkFile;

    public EmptyStateControl()
    {
        Dock = DockStyle.Fill;

        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5
        };
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 38f));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 45f));

        _lblHeadline = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Text = "This is your space."
        };
        _lblHeadline.Appearance.Font = new Font("Segoe UI Semibold", 20f);
        _lblHeadline.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;

        _lblSubtitle = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Padding = new Padding(24, 6, 24, 18),
            Text = "Start simply with a note or link an existing file without copying it."
        };
        _lblSubtitle.Appearance.Font = new Font("Segoe UI", 10.5f);
        _lblSubtitle.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;

        var buttonPanel = new FlowLayoutPanel
        {
            AutoSize = true,
            Anchor = AnchorStyles.None,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false
        };

        _btnNewItem = new SimpleButton
        {
            Size = new Size(165, 38),
            Margin = new Padding(6)
        };
        _btnNewItem.Appearance.Font = new Font("Segoe UI Semibold", 9.5f);
        _btnNewItem.Click += (_, _) => CreateNoteRequested?.Invoke(this, EventArgs.Empty);

        _btnLinkFile = new SimpleButton
        {
            Size = new Size(175, 38),
            Margin = new Padding(6)
        };
        _btnLinkFile.Appearance.Font = new Font("Segoe UI", 9.5f);
        _btnLinkFile.Click += (_, _) => LinkFileRequested?.Invoke(this, EventArgs.Empty);

        buttonPanel.Controls.Add(_btnNewItem);
        buttonPanel.Controls.Add(_btnLinkFile);

        container.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 0);
        container.Controls.Add(_lblHeadline, 0, 1);
        container.Controls.Add(_lblSubtitle, 0, 2);
        container.Controls.Add(buttonPanel, 0, 3);
        container.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 4);

        Controls.Add(container);
    }

    public event EventHandler? CreateNoteRequested;

    public event EventHandler? LinkFileRequested;

    public void ApplyLocalization(ILocalizationService localization)
    {
        _lblHeadline.Text = localization.GetString("Empty.Headline");
        _lblSubtitle.Text = localization.GetString("Empty.Subtitle");
        _btnNewItem.Text = localization.GetString("Action.NewItem");
        _btnLinkFile.Text = localization.GetString("Action.LinkFile");
    }
}

/// <summary>
/// Focused note/task editor paired with a compact item list for fast navigation.
/// </summary>
public sealed class EditorViewControl : XtraUserControl, IWorkspaceView
{
    private readonly SplitContainerControl _split;
    private readonly ListBoxControl _itemList;
    private readonly PanelControl _editorHost;
    private readonly EmptyStateControl _emptyState;
    private readonly TextEdit _txtTitle;
    private readonly MemoEdit _memoContent;
    private readonly ToggleSwitch _tglTask;
    private readonly ComboBoxEdit _cmbStatus;
    private readonly ComboBoxEdit _cmbPriority;
    private readonly DateEdit _dtDueDate;
    private readonly TextEdit _txtNewTag;
    private readonly SimpleButton _btnAddTag;
    private readonly FlowLayoutPanel _tagChipsPanel;
    private readonly SimpleButton _btnSave;
    private readonly SimpleButton _btnExportMd;
    private readonly SimpleButton _btnDelete;
    private readonly SimpleButton _btnRestore;
    private readonly LabelControl _lblStatusCap;
    private readonly LabelControl _lblPriorityCap;
    private readonly LabelControl _lblDueCap;
    private readonly LabelControl _lblTagsCap;

    private List<WorkspaceItemRow> _rows = [];
    private WorkspaceItem? _currentItem;
    private bool _suppressSelection;
    private bool _isTrashView;

    public EditorViewControl()
    {
        Dock = DockStyle.Fill;

        _split = new SplitContainerControl
        {
            Dock = DockStyle.Fill,
            SplitterPosition = 250,
            FixedPanel = SplitFixedPanel.Panel1
        };

        _itemList = new ListBoxControl
        {
            Dock = DockStyle.Fill,
            ItemHeight = 32
        };
        _itemList.DisplayMember = nameof(WorkspaceItemRow.Title);
        _itemList.ValueMember = nameof(WorkspaceItemRow.Id);
        _itemList.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressSelection)
            {
                return;
            }

            if (_itemList.SelectedItem is WorkspaceItemRow row)
            {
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
        _split.Panel1.Controls.Add(_itemList);

        _emptyState = new EmptyStateControl();
        _emptyState.CreateNoteRequested += (_, _) => CreateNoteRequested?.Invoke(this, EventArgs.Empty);
        _emptyState.LinkFileRequested += (_, _) => LinkFileRequested?.Invoke(this, EventArgs.Empty);

        _editorHost = new PanelControl
        {
            Dock = DockStyle.Fill,
            BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
            Padding = new Padding(14)
        };

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtTitle = new TextEdit { Dock = DockStyle.Fill };
        _txtTitle.Properties.Appearance.Font = new Font("Segoe UI Semibold", 13.5f);
        _txtTitle.Margin = new Padding(0, 0, 0, 8);

        var taskBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 2, 0, 8)
        };

        _tglTask = new ToggleSwitch { AutoSize = true, Margin = new Padding(0, 4, 12, 4) };
        _tglTask.Toggled += (_, _) => UpdateTaskControlsEnabled();

        _lblStatusCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(4, 7, 4, 4) };
        _cmbStatus = new ComboBoxEdit { Width = 115, Margin = new Padding(0, 2, 10, 2) };
        _cmbStatus.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _cmbStatus.Properties.Items.AddRange(new[] { WorkTaskStatus.Todo, WorkTaskStatus.InProgress, WorkTaskStatus.Done });

        _lblPriorityCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(4, 7, 4, 4) };
        _cmbPriority = new ComboBoxEdit { Width = 95, Margin = new Padding(0, 2, 10, 2) };
        _cmbPriority.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        _cmbPriority.Properties.Items.AddRange(new[] { WorkTaskPriority.Low, WorkTaskPriority.Medium, WorkTaskPriority.High });

        _lblDueCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(4, 7, 4, 4) };
        _dtDueDate = new DateEdit { Width = 120, Margin = new Padding(0, 2, 4, 2) };
        _dtDueDate.Properties.AllowNullInput = DevExpress.Utils.DefaultBoolean.True;

        taskBar.Controls.AddRange(new Control[]
        {
            _tglTask, _lblStatusCap, _cmbStatus, _lblPriorityCap, _cmbPriority, _lblDueCap, _dtDueDate
        });

        var tagBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 8)
        };
        _lblTagsCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(0, 6, 6, 4) };
        _tagChipsPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 8, 0) };
        _txtNewTag = new TextEdit { Width = 120, Margin = new Padding(0, 2, 4, 2) };
        _btnAddTag = new SimpleButton { Size = new Size(90, 26), Margin = new Padding(0, 1, 0, 1) };
        _btnAddTag.Click += (_, _) =>
        {
            if (_currentItem is not null && !string.IsNullOrWhiteSpace(_txtNewTag.Text))
            {
                var tag = _txtNewTag.Text.Trim();
                _txtNewTag.Text = string.Empty;
                AddTagRequested?.Invoke(this, (_currentItem.Id, tag));
            }
        };
        tagBar.Controls.AddRange(new Control[] { _lblTagsCap, _tagChipsPanel, _txtNewTag, _btnAddTag });

        _memoContent = new MemoEdit { Dock = DockStyle.Fill };
        _memoContent.Properties.Appearance.Font = new Font("Consolas", 10.5f);
        _memoContent.Properties.WordWrap = true;

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 10, 0, 0)
        };
        _btnSave = new SimpleButton { Size = new Size(105, 32), Margin = new Padding(6, 0, 0, 0) };
        _btnExportMd = new SimpleButton { Size = new Size(135, 32), Margin = new Padding(6, 0, 0, 0) };
        _btnDelete = new SimpleButton { Size = new Size(135, 32), Margin = new Padding(6, 0, 0, 0) };
        _btnRestore = new SimpleButton { Size = new Size(115, 32), Margin = new Padding(6, 0, 0, 0), Visible = false };

        _btnSave.Click += (_, _) => RaiseSaveRequested();
        _btnExportMd.Click += (_, _) =>
        {
            if (_currentItem is not null)
            {
                ExportMarkdownRequested?.Invoke(this, _currentItem.Id);
            }
        };
        _btnDelete.Click += (_, _) =>
        {
            if (_currentItem is not null)
            {
                DeleteRequested?.Invoke(this, (_currentItem.Id, _isTrashView));
            }
        };
        _btnRestore.Click += (_, _) =>
        {
            if (_currentItem is not null)
            {
                RestoreRequested?.Invoke(this, _currentItem.Id);
            }
        };

        actionBar.Controls.AddRange(new Control[] { _btnSave, _btnExportMd, _btnRestore, _btnDelete });

        rootLayout.Controls.Add(_txtTitle, 0, 0);
        rootLayout.Controls.Add(taskBar, 0, 1);
        rootLayout.Controls.Add(tagBar, 0, 2);
        rootLayout.Controls.Add(_memoContent, 0, 3);
        rootLayout.Controls.Add(actionBar, 0, 4);

        _editorHost.Controls.Add(rootLayout);
        _split.Panel2.Controls.Add(_editorHost);
        _split.Panel2.Controls.Add(_emptyState);

        Controls.Add(_split);
        UpdateTaskControlsEnabled();
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Editor;

    public Control AsControl => this;

    public event EventHandler<Guid>? ItemSelected;

    public event EventHandler<Guid>? ItemActivated;

    public event EventHandler? CreateNoteRequested;

    public event EventHandler? LinkFileRequested;

    public event EventHandler<(Guid ItemId, string Title, string Markdown, bool IsTask, WorkTaskStatus Status, WorkTaskPriority Priority, DateTime? DueDate)>? SaveRequested;

    public event EventHandler<(Guid ItemId, string TagName)>? AddTagRequested;

    public event EventHandler<(Guid ItemId, Guid TagId)>? RemoveTagRequested;

    public event EventHandler<Guid>? ExportMarkdownRequested;

    public event EventHandler<(Guid ItemId, bool Permanent)>? DeleteRequested;

    public event EventHandler<Guid>? RestoreRequested;

    public void SetTrashMode(bool isTrashView)
    {
        _isTrashView = isTrashView;
        _btnRestore.Visible = isTrashView;
        _btnSave.Enabled = !isTrashView;
    }

    public void BindItems(IReadOnlyList<WorkspaceItemRow> rows, WorkspaceItem? selectedItem)
    {
        _rows = rows.ToList();
        _currentItem = selectedItem;

        _suppressSelection = true;
        try
        {
            _itemList.DataSource = _rows;
            if (selectedItem is not null)
            {
                var idx = _rows.FindIndex(r => r.Id == selectedItem.Id);
                _itemList.SelectedIndex = idx;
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
            _editorHost.Visible = false;
            _emptyState.Visible = true;
            _emptyState.BringToFront();
            return;
        }

        _emptyState.Visible = false;
        _editorHost.Visible = true;
        _editorHost.BringToFront();

        _txtTitle.Text = selectedItem.Title;
        _memoContent.Text = selectedItem.ContentMarkdown;
        _tglTask.IsOn = selectedItem.IsTaskEnabled;
        _cmbStatus.SelectedItem = selectedItem.TaskStatus == WorkTaskStatus.None ? WorkTaskStatus.Todo : selectedItem.TaskStatus;
        _cmbPriority.SelectedItem = selectedItem.Priority;
        _dtDueDate.EditValue = selectedItem.DueDateUtc?.ToLocalTime();

        RenderTagChips(selectedItem);
        UpdateTaskControlsEnabled();
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _emptyState.ApplyLocalization(localization);
        _txtTitle.Properties.NullValuePrompt = localization.GetString("Editor.TitlePlaceholder");
        _memoContent.Properties.NullValuePrompt = localization.GetString("Editor.ContentPlaceholder");
        _tglTask.Properties.OnText = localization.GetString("Editor.TaskToggle");
        _tglTask.Properties.OffText = localization.GetString("Editor.TaskToggle");
        _lblStatusCap.Text = localization.GetString("Editor.Status") + ":";
        _lblPriorityCap.Text = localization.GetString("Editor.Priority") + ":";
        _lblDueCap.Text = localization.GetString("Editor.DueDate") + ":";
        _lblTagsCap.Text = localization.GetString("Editor.Tags") + ":";
        _btnAddTag.Text = localization.GetString("Editor.AddTag");
        _btnSave.Text = localization.GetString("Action.Save");
        _btnExportMd.Text = localization.GetString("Action.ExportMarkdown");
        _btnRestore.Text = localization.GetString("Action.Restore");
        _btnDelete.Text = _isTrashView
            ? localization.GetString("Action.DeleteForever")
            : localization.GetString("Action.Delete");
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
            var chip = new SimpleButton
            {
                AutoSize = true,
                Height = 24,
                Text = $"#{itemTag.Tag.Name}  ×",
                Margin = new Padding(0, 2, 4, 2)
            };
            chip.Click += (_, _) => RemoveTagRequested?.Invoke(this, (item.Id, tagId));
            _tagChipsPanel.Controls.Add(chip);
        }
    }

    private void UpdateTaskControlsEnabled()
    {
        var enabled = _tglTask.IsOn && !_isTrashView;
        _cmbStatus.Enabled = enabled;
        _cmbPriority.Enabled = enabled;
        _dtDueDate.Enabled = enabled;
    }

    private void RaiseSaveRequested()
    {
        if (_currentItem is null)
        {
            return;
        }

        var status = _cmbStatus.SelectedItem is WorkTaskStatus st ? st : WorkTaskStatus.Todo;
        var priority = _cmbPriority.SelectedItem is WorkTaskPriority pr ? pr : WorkTaskPriority.Medium;
        DateTime? dueUtc = _dtDueDate.DateTime == DateTime.MinValue || _dtDueDate.EditValue is null
            ? null
            : _dtDueDate.DateTime.ToUniversalTime();

        SaveRequested?.Invoke(
            this,
            (_currentItem.Id, _txtTitle.Text, _memoContent.Text, _tglTask.IsOn, status, priority, dueUtc));
    }
}
