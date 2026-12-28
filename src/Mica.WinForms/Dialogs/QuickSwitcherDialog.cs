using System.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Entities;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Dialogs;

/// <summary>
/// Centered Ctrl+K quick switcher modal for jumping to any item, space, or link verification command.
/// </summary>
public sealed class QuickSwitcherDialog : MicaDialogForm
{
    public enum QuickActionKind
    {
        OpenItem,
        OpenSpace,
        OpenCodeFile,
        OpenCodeSymbol,
        CreateNote,
        LinkFile,
        LinkFolder,
        VerifyLinks
    }

    public sealed record QuickEntry(
        QuickActionKind Kind,
        Guid? TargetId,
        string Title,
        string Subtitle,
        string? TargetPath = null,
        int? LineNumber = null)
    {
        public override string ToString()
            => string.IsNullOrWhiteSpace(Subtitle) ? Title : $"{Title}   —   {Subtitle}";
    }

    private readonly List<QuickEntry> _allEntries;
    private readonly TextEdit _txtQuery;
    private readonly ListBoxControl _listResults;

    public QuickSwitcherDialog(
        IReadOnlyList<WorkspaceItem> items,
        IReadOnlyList<Space> spaces,
        MicaThemeManager theme,
        string placeholder,
        IEnumerable<QuickEntry>? extraEntries = null)
        : base(theme)
    {
        var p = theme.Current;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        ClientSize = new Size(520, 340);
        BackColor = p.Border;

        _allEntries =
        [
            new QuickEntry(QuickActionKind.CreateNote, null, "New Note / Item", "Ctrl+N"),
            new QuickEntry(QuickActionKind.LinkFile, null, "Link File", "Ctrl+O"),
            new QuickEntry(QuickActionKind.LinkFolder, null, "Link Code Folder", "Codebase"),
            new QuickEntry(QuickActionKind.VerifyLinks, null, "Verify Physical File Links", "Check Detached")
        ];

        foreach (var space in spaces.OrderBy(s => s.Name))
        {
            _allEntries.Add(new QuickEntry(QuickActionKind.OpenSpace, space.Id, space.Name, "Space"));
        }

        foreach (var item in items.OrderByDescending(i => i.UpdatedAtUtc))
        {
            var tagHint = item.IsTaskEnabled ? item.TaskStatus.ToString() : "Note";
            _allEntries.Add(new QuickEntry(QuickActionKind.OpenItem, item.Id, item.Title, tagHint));
        }

        if (extraEntries is not null)
        {
            _allEntries.AddRange(extraEntries);
        }

        var inner = new PanelControl
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyles.NoBorder,
            Padding = new Padding(1)
        };
        inner.Appearance.BackColor = p.Sidebar;
        inner.Appearance.Options.UseBackColor = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = p.Sidebar,
            Padding = new Padding(10)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 9));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _txtQuery = new TextEdit { Dock = DockStyle.Fill };
        _txtQuery.Properties.NullValuePrompt = placeholder;
        _txtQuery.Properties.Appearance.Font = new Font("Segoe UI", 11f);
        theme.StyleTextEdit(_txtQuery, p.Canvas);
        _txtQuery.TextChanged += (_, _) => FilterResults();
        _txtQuery.KeyDown += OnInputKeyDown;

        var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = p.Border, Margin = new Padding(0, 4, 0, 4) };

        _listResults = new ListBoxControl
        {
            Dock = DockStyle.Fill,
            ItemHeight = 30
        };
        theme.StyleListBox(_listResults, p.Sidebar);
        _listResults.DoubleClick += (_, _) => AcceptCurrent();
        _listResults.KeyDown += OnInputKeyDown;

        layout.Controls.Add(_txtQuery, 0, 0);
        layout.Controls.Add(divider, 0, 1);
        layout.Controls.Add(_listResults, 0, 2);

        inner.Controls.Add(layout);
        Controls.Add(inner);

        FilterResults();
        Shown += (_, _) => _txtQuery.Focus();
    }

    public QuickEntry? SelectedEntry { get; private set; }

    private void FilterResults()
    {
        var q = _txtQuery.Text.Trim();
        var filtered = string.IsNullOrWhiteSpace(q)
            ? _allEntries.Take(25).ToList()
            : _allEntries
                .Where(e => e.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                            e.Subtitle.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Take(25)
                .ToList();

        _listResults.DataSource = filtered;
        if (filtered.Count > 0)
        {
            _listResults.SelectedIndex = 0;
        }
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        if (e.KeyCode == Keys.Enter)
        {
            e.Handled = true;
            AcceptCurrent();
            return;
        }

        if (e.KeyCode == Keys.Down && sender == _txtQuery && _listResults.ItemCount > 0)
        {
            e.Handled = true;
            _listResults.SelectedIndex = Math.Min(_listResults.SelectedIndex + 1, _listResults.ItemCount - 1);
        }
        else if (e.KeyCode == Keys.Up && sender == _txtQuery && _listResults.ItemCount > 0)
        {
            e.Handled = true;
            _listResults.SelectedIndex = Math.Max(_listResults.SelectedIndex - 1, 0);
        }
    }

    private void AcceptCurrent()
    {
        if (_listResults.SelectedItem is QuickEntry entry)
        {
            SelectedEntry = entry;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
