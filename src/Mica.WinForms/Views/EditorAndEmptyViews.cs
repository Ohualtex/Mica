using System.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Views;

/// <summary>
/// Serene, Obsidian-inspired empty start screen with crystal emblem and zero-emoji pill action buttons.
/// </summary>
public sealed class EmptyStateControl : XtraUserControl
{
    private readonly PictureBox _crystalEmblem;
    private readonly LabelControl _lblHeadline;
    private readonly LabelControl _lblSubtitle;
    private readonly SimpleButton _btnNewItem;
    private readonly SimpleButton _btnLinkFile;
    private readonly SimpleButton _btnImportMd;
    private readonly SimpleButton _btnQuickSwitch;

    public EmptyStateControl()
    {
        Dock = DockStyle.Fill;

        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6
        };
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 28f));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        container.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));

        _crystalEmblem = new PictureBox
        {
            Size = new Size(56, 56),
            SizeMode = PictureBoxSizeMode.CenterImage,
            Anchor = AnchorStyles.None,
            Margin = new Padding(0, 0, 0, 12)
        };

        _lblHeadline = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Text = "This is your space."
        };
        _lblHeadline.Appearance.Font = new Font("Segoe UI Semibold", 19f);
        _lblHeadline.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;

        _lblSubtitle = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Padding = new Padding(24, 6, 24, 22),
            Text = "Start simply with a note or link an existing file without copying it."
        };
        _lblSubtitle.Appearance.Font = new Font("Segoe UI", 10f);
        _lblSubtitle.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Center;

        var pillStack = new TableLayoutPanel
        {
            AutoSize = true,
            Anchor = AnchorStyles.None,
            ColumnCount = 1,
            RowCount = 4
        };

        _btnNewItem = CreatePillButton();
        _btnLinkFile = CreatePillButton();
        _btnImportMd = CreatePillButton();
        _btnQuickSwitch = CreatePillButton();

        _btnNewItem.Click += (_, _) => CreateNoteRequested?.Invoke(this, EventArgs.Empty);
        _btnLinkFile.Click += (_, _) => LinkFileRequested?.Invoke(this, EventArgs.Empty);
        _btnImportMd.Click += (_, _) => ImportMarkdownRequested?.Invoke(this, EventArgs.Empty);
        _btnQuickSwitch.Click += (_, _) => QuickSwitchRequested?.Invoke(this, EventArgs.Empty);

        pillStack.Controls.Add(_btnNewItem, 0, 0);
        pillStack.Controls.Add(_btnLinkFile, 0, 1);
        pillStack.Controls.Add(_btnImportMd, 0, 2);
        pillStack.Controls.Add(_btnQuickSwitch, 0, 3);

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
        _crystalEmblem.Image = MicaIcons.Render(MicaGlyph.CrystalLogo, p.Accent, 52, p.Accent);

        _lblHeadline.Appearance.ForeColor = p.Text;
        _lblHeadline.Appearance.Options.UseForeColor = true;
        _lblSubtitle.Appearance.ForeColor = p.Muted;
        _lblSubtitle.Appearance.Options.UseForeColor = true;

        StylePill(_btnNewItem, theme, MicaGlyph.NewNote, p.Accent, isPrimary: true);
        StylePill(_btnLinkFile, theme, MicaGlyph.LinkFile, p.Muted, isPrimary: false);
        StylePill(_btnImportMd, theme, MicaGlyph.ImportMarkdown, p.Muted, isPrimary: false);
        StylePill(_btnQuickSwitch, theme, MicaGlyph.Search, p.Muted, isPrimary: false);
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _lblHeadline.Text = localization.GetString("Empty.Headline");
        _lblSubtitle.Text = localization.GetString("Empty.Subtitle");
        _btnNewItem.Text = $"  {localization.GetString("Action.NewItem")}    (Ctrl+N)";
        _btnLinkFile.Text = $"  {localization.GetString("Action.LinkFile")}    (Ctrl+O)";
        _btnImportMd.Text = $"  {localization.GetString("Action.ImportMarkdown")}    (Ctrl+I)";
        _btnQuickSwitch.Text = $"  Quick Switcher    (Ctrl+K)";
    }

    private static SimpleButton CreatePillButton()
    {
        var btn = new SimpleButton
        {
            Size = new Size(290, 38),
            Margin = new Padding(0, 4, 0, 4),
            ImageToTextAlignment = ImageAlignToText.LeftCenter
        };
        btn.Appearance.Font = new Font("Segoe UI", 9.5f);
        btn.Appearance.TextOptions.HAlignment = DevExpress.Utils.HorzAlignment.Near;
        return btn;
    }

    private static void StylePill(SimpleButton btn, MicaThemeManager theme, MicaGlyph glyph, Color iconColor, bool isPrimary)
    {
        theme.StyleFlatButton(btn, accent: isPrimary, subtle: false);
        btn.ImageOptions.Image?.Dispose();
        btn.ImageOptions.Image = MicaIcons.Render(glyph, isPrimary ? theme.Current.AccentText : iconColor, 16);
    }
}

/// <summary>
/// Calm, borderless editor view pairing a slim item strip with a centered writing surface.
/// </summary>
public sealed class EditorViewControl : XtraUserControl, IWorkspaceView
{
    private readonly Panel _itemStripHost;
    private readonly Panel _stripDivider;
    private readonly ListBoxControl _itemList;
    private readonly Panel _rightHost;
    private readonly EmptyStateControl _emptyState;
    private readonly Panel _writingScrollHost;
    private readonly TextEdit _txtTitle;
    private readonly MemoEdit _memoContent;
    private readonly ToggleSwitch _tglTask;
    private readonly ComboBoxEdit _cmbStatus;
    private readonly ComboBoxEdit _cmbPriority;
    private readonly DateEdit _dtDueDate;
    private readonly TextEdit _txtNewTag;
    private readonly SimpleButton _btnAddTag;
    private readonly FlowLayoutPanel _tagChipsPanel;
    private readonly Panel _metaDivider;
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
    private MicaThemeManager? _theme;
    private bool _suppressSelection;
    private bool _isTrashView;

    public EditorViewControl()
    {
        Dock = DockStyle.Fill;

        _itemStripHost = new Panel { Dock = DockStyle.Left, Width = 215, Padding = new Padding(8) };
        _stripDivider = new Panel { Dock = DockStyle.Left, Width = 1 };

        _itemList = new ListBoxControl
        {
            Dock = DockStyle.Fill,
            ItemHeight = 32,
            BorderStyle = BorderStyles.NoBorder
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
        _itemStripHost.Controls.Add(_itemList);

        _rightHost = new Panel { Dock = DockStyle.Fill };
        _emptyState = new EmptyStateControl();
        _emptyState.CreateNoteRequested += (_, _) => CreateNoteRequested?.Invoke(this, EventArgs.Empty);
        _emptyState.LinkFileRequested += (_, _) => LinkFileRequested?.Invoke(this, EventArgs.Empty);
        _emptyState.ImportMarkdownRequested += (_, _) => ImportMarkdownRequested?.Invoke(this, EventArgs.Empty);
        _emptyState.QuickSwitchRequested += (_, _) => QuickSwitchRequested?.Invoke(this, EventArgs.Empty);

        _writingScrollHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(36, 26, 36, 18) };

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 6
        };
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 13));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtTitle = new TextEdit { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };
        _txtTitle.Properties.Appearance.Font = new Font("Segoe UI Semibold", 18f);

        var taskBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            WrapContents = true,
            Margin = new Padding(0, 0, 0, 6)
        };

        _tglTask = new ToggleSwitch { AutoSize = true, Margin = new Padding(0, 3, 12, 3) };
        _tglTask.Toggled += (_, _) => UpdateTaskControlsEnabled();

        _lblStatusCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(4, 6, 4, 3) };
        _cmbStatus = new ComboBoxEdit { Width = 110, Margin = new Padding(0, 1, 10, 1) };
        _cmbStatus.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbStatus.Properties.Items.AddRange(new[] { WorkTaskStatus.Todo, WorkTaskStatus.InProgress, WorkTaskStatus.Done });

        _lblPriorityCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(4, 6, 4, 3) };
        _cmbPriority = new ComboBoxEdit { Width = 92, Margin = new Padding(0, 1, 10, 1) };
        _cmbPriority.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        _cmbPriority.Properties.Items.AddRange(new[] { WorkTaskPriority.Low, WorkTaskPriority.Medium, WorkTaskPriority.High });

        _lblDueCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(4, 6, 4, 3) };
        _dtDueDate = new DateEdit { Width = 118, Margin = new Padding(0, 1, 4, 1) };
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
            Margin = new Padding(0, 0, 0, 6)
        };
        _lblTagsCap = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Horizontal, Margin = new Padding(0, 6, 6, 3) };
        _tagChipsPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 8, 0) };
        _txtNewTag = new TextEdit { Width = 120, Margin = new Padding(0, 2, 4, 2) };
        _btnAddTag = new SimpleButton { Size = new Size(88, 26), Margin = new Padding(0, 1, 0, 1) };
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

        _metaDivider = new Panel { Dock = DockStyle.Top, Height = 1, Margin = new Padding(0, 6, 0, 6) };

        _memoContent = new MemoEdit { Dock = DockStyle.Fill };
        _memoContent.Properties.Appearance.Font = new Font("Consolas", 10.5f);
        _memoContent.Properties.WordWrap = true;

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 12, 0, 0)
        };
        _btnSave = new SimpleButton { Size = new Size(105, 32), Margin = new Padding(8, 0, 0, 0) };
        _btnExportMd = new SimpleButton { Size = new Size(135, 32), Margin = new Padding(8, 0, 0, 0) };
        _btnDelete = new SimpleButton { Size = new Size(135, 32), Margin = new Padding(8, 0, 0, 0) };
        _btnRestore = new SimpleButton { Size = new Size(115, 32), Margin = new Padding(8, 0, 0, 0), Visible = false };

        _btnSave.Click += (_, _) => SaveCurrent();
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
        rootLayout.Controls.Add(_metaDivider, 0, 3);
        rootLayout.Controls.Add(_memoContent, 0, 4);
        rootLayout.Controls.Add(actionBar, 0, 5);

        _writingScrollHost.Controls.Add(rootLayout);
        _rightHost.Controls.Add(_writingScrollHost);
        _rightHost.Controls.Add(_emptyState);

        Controls.Add(_rightHost);
        Controls.Add(_stripDivider);
        Controls.Add(_itemStripHost);
        UpdateTaskControlsEnabled();
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Editor;

    public Control AsControl => this;

    public event EventHandler<Guid>? ItemSelected;
    public event EventHandler<Guid>? ItemActivated;
    public event EventHandler? CreateNoteRequested;
    public event EventHandler? LinkFileRequested;
    public event EventHandler? ImportMarkdownRequested;
    public event EventHandler? QuickSwitchRequested;
    public event EventHandler<(Guid ItemId, string Title, string Markdown, bool IsTask, WorkTaskStatus Status, WorkTaskPriority Priority, DateTime? DueDate)>? SaveRequested;
    public event EventHandler<(Guid ItemId, string TagName)>? AddTagRequested;
    public event EventHandler<(Guid ItemId, Guid TagId)>? RemoveTagRequested;
    public event EventHandler<Guid>? ExportMarkdownRequested;
    public event EventHandler<(Guid ItemId, bool Permanent)>? DeleteRequested;
    public event EventHandler<Guid>? RestoreRequested;

    public void SaveCurrent() => RaiseSaveRequested();

    public void SetTrashMode(bool isTrashView)
    {
        _isTrashView = isTrashView;
        _btnRestore.Visible = isTrashView;
        _btnSave.Enabled = !isTrashView;
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        _theme = theme;
        var p = theme.Current;

        BackColor = p.Canvas;
        _itemStripHost.BackColor = p.Sidebar;
        _stripDivider.BackColor = p.Border;
        _rightHost.BackColor = p.Canvas;
        _writingScrollHost.BackColor = p.Canvas;
        _metaDivider.BackColor = p.Border;

        theme.StyleListBox(_itemList, p.Sidebar);
        theme.StyleTextEdit(_txtTitle, p.Canvas);
        theme.StyleTextEdit(_txtNewTag, p.Card);
        theme.StyleMemoEdit(_memoContent, p.Canvas);

        _lblStatusCap.Appearance.ForeColor = p.Muted;
        _lblStatusCap.Appearance.Options.UseForeColor = true;
        _lblPriorityCap.Appearance.ForeColor = p.Muted;
        _lblPriorityCap.Appearance.Options.UseForeColor = true;
        _lblDueCap.Appearance.ForeColor = p.Muted;
        _lblDueCap.Appearance.Options.UseForeColor = true;
        _lblTagsCap.Appearance.ForeColor = p.Muted;
        _lblTagsCap.Appearance.Options.UseForeColor = true;

        theme.StyleFlatButton(_btnAddTag);
        theme.StyleFlatButton(_btnSave, accent: true);
        theme.StyleFlatButton(_btnExportMd);
        theme.StyleFlatButton(_btnRestore);
        theme.StyleFlatButton(_btnDelete, subtle: true);

        _emptyState.ApplyTheme(theme);

        foreach (SimpleButton chip in _tagChipsPanel.Controls.OfType<SimpleButton>())
        {
            theme.StyleFlatButton(chip);
        }
    }

    public void BindItems(IReadOnlyList<WorkspaceItemRow> rows, WorkspaceItem? selectedItem)
    {
        _rows = rows.ToList();
        _currentItem = selectedItem;

        _itemStripHost.Visible = _rows.Count > 0;
        _stripDivider.Visible = _rows.Count > 0;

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
            _writingScrollHost.Visible = false;
            _emptyState.Visible = true;
            _emptyState.BringToFront();
            return;
        }

        _emptyState.Visible = false;
        _writingScrollHost.Visible = true;
        _writingScrollHost.BringToFront();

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
        _btnSave.Text = $"{localization.GetString("Action.Save")} (Ctrl+S)";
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
            if (_theme is not null)
            {
                _theme.StyleFlatButton(chip);
            }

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
        if (_currentItem is null || _isTrashView)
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
