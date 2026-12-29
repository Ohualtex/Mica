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
    private readonly MicaPalette _palette;
    private readonly bool _isTurkish;
    private readonly TextEdit _txtQuery;
    private readonly ListBoxControl _listResults;

    public QuickSwitcherDialog(
        IReadOnlyList<WorkspaceItem> items,
        IReadOnlyList<Space> spaces,
        MicaThemeManager theme,
        string placeholder,
        IEnumerable<QuickEntry>? extraEntries = null,
        bool isTurkish = false)
        : base(theme)
    {
        var p = theme.Current;
        _palette = p;
        _isTurkish = isTurkish;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        ClientSize = new Size(640, 440);
        BackColor = p.Border;

        _allEntries =
        [
            new QuickEntry(QuickActionKind.CreateNote, null, isTurkish ? "Yeni Not / Öğe" : "New Note / Item", "Ctrl+N"),
            new QuickEntry(QuickActionKind.LinkFile, null, isTurkish ? "Dosya Bağla" : "Link File", "Ctrl+O"),
            new QuickEntry(QuickActionKind.LinkFolder, null, isTurkish ? "Kod Klasörü Bağla" : "Link Code Folder", isTurkish ? "Kod Tabanı" : "Codebase"),
            new QuickEntry(QuickActionKind.VerifyLinks, null, isTurkish ? "Fiziksel Dosya Bağlarını Doğrula" : "Verify Physical File Links", isTurkish ? "Kopuk Kontrolü" : "Check Detached")
        ];

        foreach (var space in spaces.OrderBy(s => s.Name))
        {
            _allEntries.Add(new QuickEntry(QuickActionKind.OpenSpace, space.Id, space.Name, isTurkish ? "Alan" : "Space"));
        }

        foreach (var item in items.OrderByDescending(i => i.UpdatedAtUtc))
        {
            var tagHint = item.IsTaskEnabled
                ? (isTurkish
                    ? item.TaskStatus switch
                    {
                        Mica.Domain.Enums.WorkTaskStatus.Done => "Tamamlandı",
                        Mica.Domain.Enums.WorkTaskStatus.InProgress => "Devam Ediyor",
                        Mica.Domain.Enums.WorkTaskStatus.Todo => "Yapılacak",
                        _ => "Görev"
                    }
                    : item.TaskStatus.ToString())
                : (isTurkish ? "Not" : "Note");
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
            RowCount = 4,
            BackColor = p.Sidebar,
            Padding = new Padding(14)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _txtQuery = new TextEdit();
        _txtQuery.Properties.NullValuePrompt = placeholder;
        var queryFont = new Font("Segoe UI", 10.5f);
        _txtQuery.Properties.Appearance.Font = queryFont;
        _txtQuery.Properties.Appearance.Options.UseFont = true;
        _txtQuery.Properties.AppearanceFocused.Font = queryFont;
        _txtQuery.Properties.AppearanceFocused.Options.UseFont = true;
        var queryBox = new MicaRoundedBox(_txtQuery, 8, new Padding(12, 4, 12, 4)) { Dock = DockStyle.Fill, Height = 42 };
        theme.StyleTextEdit(_txtQuery, p.Canvas, framed: true);
        _txtQuery.TextChanged += (_, _) => FilterResults();
        _txtQuery.KeyDown += OnInputKeyDown;

        var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = p.Border, Margin = new Padding(0, 5, 0, 5) };

        _listResults = new ListBoxControl
        {
            Dock = DockStyle.Fill,
            ItemHeight = 42
        };
        theme.StyleListBox(_listResults, p.Sidebar);
        _listResults.DrawItem += OnDrawQuickEntry;
        _listResults.DoubleClick += (_, _) => AcceptCurrent();
        _listResults.KeyDown += OnInputKeyDown;

        var hintBar = new LabelControl
        {
            Dock = DockStyle.Fill,
            Text = isTurkish ? "↑↓ Gezin   ·   Enter Seç   ·   Esc Kapat" : "↑↓ Navigate   ·   Enter Select   ·   Esc Close",
            Padding = new Padding(2, 6, 0, 0)
        };
        hintBar.Appearance.Font = new Font("Segoe UI", 8f);
        hintBar.Appearance.ForeColor = p.Muted;
        hintBar.Appearance.Options.UseForeColor = true;

        layout.Controls.Add(queryBox, 0, 0);
        layout.Controls.Add(divider, 0, 1);
        layout.Controls.Add(_listResults, 0, 2);
        layout.Controls.Add(hintBar, 0, 3);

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

    private void OnDrawQuickEntry(object? sender, ListBoxDrawItemEventArgs e)
    {
        if (e.Index < 0 || _listResults.GetItem(e.Index) is not QuickEntry entry)
        {
            return;
        }

        var selected = (e.State & DrawItemState.Selected) != 0;
        e.Cache.FillRectangle(_palette.Sidebar, e.Bounds);

        e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var rowRect = new RectangleF(e.Bounds.X + 2f, e.Bounds.Y + 2f, e.Bounds.Width - 6f, e.Bounds.Height - 4f);
        if (selected)
        {
            using var rowPath = RoundedDrawHelper.CreatePath(rowRect, 6f);
            using var bgBrush = new SolidBrush(_palette.CardHover);
            using var borderPen = new Pen(Color.FromArgb(145, _palette.Accent), 1f);
            e.Graphics.FillPath(bgBrush, rowPath);
            e.Graphics.DrawPath(borderPen, rowPath);
        }

        var isNote = entry.Subtitle is "Note" or "Not";
        var (badgeText, badgeCol) = entry.Kind switch
        {
            QuickActionKind.OpenItem => (isNote ? (_isTurkish ? "Not" : "Note") : (_isTurkish ? "Görev" : "Task"), isNote ? _palette.Accent : _palette.Success),
            QuickActionKind.OpenSpace => (_isTurkish ? "Alan" : "Space", _palette.Muted),
            QuickActionKind.OpenCodeFile => (_isTurkish ? "Kod" : "Code", _palette.Success),
            QuickActionKind.OpenCodeSymbol => (_isTurkish ? "Sembol" : "Symbol", _palette.Accent),
            _ => (_isTurkish ? "Eylem" : "Action", _palette.Warning)
        };

        using var badgeFont = new Font("Segoe UI Semibold", 7.75f);
        var badgeW = 58;
        var badgeRect = new RectangleF(e.Bounds.X + 10f, e.Bounds.Y + (e.Bounds.Height - 22) / 2f, badgeW, 22f);
        using (var bPath = RoundedDrawHelper.CreatePath(badgeRect, 5f))
        using (var bBrush = new SolidBrush(Color.FromArgb(36, badgeCol)))
        using (var bPen = new Pen(Color.FromArgb(95, badgeCol), 1f))
        {
            e.Graphics.FillPath(bBrush, bPath);
            e.Graphics.DrawPath(bPen, bPath);
        }

        TextRenderer.DrawText(
            e.Graphics,
            badgeText,
            badgeFont,
            Rectangle.Round(badgeRect),
            badgeCol,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        var subSize = string.IsNullOrWhiteSpace(entry.Subtitle)
            ? Size.Empty
            : TextRenderer.MeasureText(entry.Subtitle, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
        var subReserve = Math.Min(175, subSize.Width + 18);

        using var titleFont = new Font("Segoe UI", 9.5f, selected ? FontStyle.Bold : FontStyle.Regular);
        var titleRect = new Rectangle(e.Bounds.X + 78, e.Bounds.Y, Math.Max(40, e.Bounds.Width - 88 - subReserve), e.Bounds.Height);
        TextRenderer.DrawText(
            e.Graphics,
            entry.Title,
            titleFont,
            titleRect,
            selected ? _palette.Text : _palette.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        if (!string.IsNullOrWhiteSpace(entry.Subtitle))
        {
            var subRect = new Rectangle(e.Bounds.Right - subReserve - 8, e.Bounds.Y, subReserve, e.Bounds.Height);
            TextRenderer.DrawText(
                e.Graphics,
                entry.Subtitle,
                badgeFont,
                subRect,
                _palette.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        e.Handled = true;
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
