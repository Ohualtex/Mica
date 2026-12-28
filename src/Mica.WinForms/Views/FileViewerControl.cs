using System.Diagnostics;
using System.Drawing;
using DevExpress.XtraEditors;
using Mica.Domain.Contracts;
using Mica.Services.CodeWorkspace;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Views;

/// <summary>
/// Universal center-canvas file viewer & editor supporting source code/text (with live editing & symbol chips),
/// images (PNG/JPG/ICO/GIF/BMP), and binary/PDF/document launch cards — VS Code style.
/// </summary>
public sealed class FileViewerControl : XtraUserControl
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".ico"
    };

    private readonly WorkspaceShellContext _context;
    private readonly ToolTip _toolTip = new();

    private readonly Panel _headerBar;
    private readonly Panel _headerDivider;
    private readonly LabelControl _lblFileTitle;
    private readonly LabelControl _lblFileMeta;
    private readonly MicaIconButton _btnSaveFile;
    private readonly MicaIconButton _btnOpenExternal;
    private readonly MicaIconButton _btnCreateTask;
    private readonly MicaIconButton _btnInsertRef;

    private readonly FlowLayoutPanel _symbolsPanel;
    private readonly Panel _contentHost;

    // Mode 1: Code / Text Editor
    private readonly RichTextBox _codeEditor;

    // Mode 2: Image Viewer
    private readonly PictureBox _imagePreview;

    // Mode 3: Binary / Document Card
    private readonly Panel _binaryHost;
    private readonly MicaCardPanel _binaryCard;
    private readonly LabelControl _lblBinaryName;
    private readonly LabelControl _lblBinaryMeta;
    private readonly MicaButton _btnBinaryOpen;
    private readonly MicaButton _btnBinaryReveal;

    private string? _currentFilePath;
    private bool _isCodeEditable;
    private bool _isDirty;
    private bool _suppressTextChanged;
    private IReadOnlyList<CodeSymbolEntry> _currentSymbols = [];

    public FileViewerControl(WorkspaceShellContext context)
    {
        _context = context;
        Dock = DockStyle.Fill;

        // Top File Header Bar (icon-first actions)
        _headerBar = new Panel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(16, 5, 12, 5) };
        _headerDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var titleStack = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        _lblFileTitle = new LabelControl { Margin = new Padding(0, 0, 10, 0) };
        _lblFileTitle.Appearance.Font = new Font("Segoe UI Semibold", 9.5f);
        _lblFileMeta = new LabelControl { Margin = new Padding(0, 1, 0, 0) };
        _lblFileMeta.Appearance.Font = new Font("Segoe UI", 8.25f);
        titleStack.Controls.AddRange([_lblFileTitle, _lblFileMeta]);

        var actionsRight = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false };
        _btnSaveFile = CreateActionIcon(MicaGlyph.VerifyLinks);
        _btnCreateTask = CreateActionIcon(MicaGlyph.NewNote);
        _btnInsertRef = CreateActionIcon(MicaGlyph.WikiLink);
        _btnOpenExternal = CreateActionIcon(MicaGlyph.OpenExternal);

        _btnSaveFile.Visible = false;
        _btnSaveFile.Click += (_, _) => SaveCurrentFile();
        _btnOpenExternal.Click += (_, _) => OpenCurrentFileExternally();
        _btnCreateTask.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_currentFilePath))
            {
                CreateTaskForFileRequested?.Invoke(this, _currentFilePath);
            }
        };
        _btnInsertRef.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_currentFilePath))
            {
                InsertCodeRefRequested?.Invoke(this, (Path.GetFileName(_currentFilePath), _currentFilePath));
            }
        };

        actionsRight.Controls.AddRange([_btnSaveFile, _btnCreateTask, _btnInsertRef, _btnOpenExternal]);
        _headerBar.Controls.Add(titleStack);
        _headerBar.Controls.Add(actionsRight);

        // Symbol Chips Strip (shown for code files with extracted symbols)
        _symbolsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            Padding = new Padding(16, 6, 16, 4),
            Visible = false
        };

        _contentHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0) };

        // 1. Code / Text Editor
        _codeEditor = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = System.Windows.Forms.BorderStyle.None,
            Font = new Font("Consolas", 10f),
            WordWrap = false,
            AcceptsTab = true,
            DetectUrls = false,
            ScrollBars = RichTextBoxScrollBars.Both,
            Visible = false
        };
        _codeEditor.TextChanged += (_, _) =>
        {
            if (_suppressTextChanged || !_isCodeEditable)
            {
                return;
            }

            _isDirty = true;
            _btnSaveFile.Visible = true;
            _btnSaveFile.IsActive = true;
            UpdateTitleIndicator();
        };
        _codeEditor.KeyDown += (_, e) =>
        {
            if (e.Control && e.KeyCode == Keys.S && _isCodeEditable)
            {
                e.Handled = true;
                e.SuppressKeyPress = true;
                SaveCurrentFile();
            }
        };

        // 2. Image Viewer
        _imagePreview = new PictureBox
        {
            Dock = DockStyle.Fill,
            SizeMode = PictureBoxSizeMode.Zoom,
            Padding = new Padding(28),
            Visible = false
        };

        // 3. Binary / External File Card
        _binaryHost = new Panel { Dock = DockStyle.Fill, Visible = false };
        _binaryCard = new MicaCardPanel
        {
            Size = new Size(480, 190),
            CornerRadius = 10,
            Padding = new Padding(22)
        };
        var binLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        binLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        binLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        binLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        binLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _lblBinaryName = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
        _lblBinaryName.Appearance.Font = new Font("Segoe UI Semibold", 12f);
        _lblBinaryMeta = new LabelControl { AutoSizeMode = LabelAutoSizeMode.Vertical, Dock = DockStyle.Fill };
        _lblBinaryMeta.Appearance.Font = new Font("Segoe UI", 8.75f);

        var binButtons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Padding = new Padding(0, 12, 0, 0) };
        _btnBinaryOpen = new MicaButton { Size = new Size(180, 32), Kind = MicaButtonKind.Primary, CornerRadius = 7, Glyph = MicaGlyph.OpenExternal, Margin = new Padding(0, 0, 8, 0) };
        _btnBinaryReveal = new MicaButton { Size = new Size(156, 32), Kind = MicaButtonKind.Secondary, CornerRadius = 7, Glyph = MicaGlyph.CodeRepo };
        _btnBinaryOpen.Click += (_, _) => OpenCurrentFileExternally();
        _btnBinaryReveal.Click += (_, _) => RevealInExplorer();
        binButtons.Controls.AddRange([_btnBinaryOpen, _btnBinaryReveal]);

        binLayout.Controls.Add(_lblBinaryName, 0, 0);
        binLayout.Controls.Add(_lblBinaryMeta, 0, 1);
        binLayout.Controls.Add(binButtons, 0, 2);
        _binaryCard.Controls.Add(binLayout);
        _binaryHost.Controls.Add(_binaryCard);
        _binaryHost.Resize += (_, _) => CenterBinaryCard();

        _contentHost.Controls.Add(_codeEditor);
        _contentHost.Controls.Add(_imagePreview);
        _contentHost.Controls.Add(_binaryHost);

        Controls.Add(_contentHost);
        Controls.Add(_symbolsPanel);
        Controls.Add(_headerDivider);
        Controls.Add(_headerBar);
    }

    public string? CurrentFilePath => _currentFilePath;

    public event EventHandler<string>? CreateTaskForFileRequested;
    public event EventHandler<(string FileName, string FullPath)>? InsertCodeRefRequested;
    public event EventHandler<string>? FileSaved;

    public void OpenFile(string filePath, int? lineNumber = null)
    {
        _currentFilePath = filePath;
        _isDirty = false;
        _isCodeEditable = false;
        _btnSaveFile.Visible = false;
        _symbolsPanel.Visible = false;
        _codeEditor.Visible = false;
        _imagePreview.Visible = false;
        _binaryHost.Visible = false;
        _imagePreview.Image?.Dispose();
        _imagePreview.Image = null;

        var fileName = Path.GetFileName(filePath);
        var ext = Path.GetExtension(filePath);
        _lblFileTitle.Text = fileName;

        if (!File.Exists(filePath))
        {
            ShowBinaryCard(fileName, filePath, 0, DateTime.MinValue, isMissing: true);
            return;
        }

        var fi = new FileInfo(filePath);

        // Image files -> crisp zoom-fit preview
        if (ImageExtensions.Contains(ext))
        {
            try
            {
                using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var raw = Image.FromStream(fs);
                _imagePreview.Image = new Bitmap(raw);
                _lblFileMeta.Text = $"{raw.Width} × {raw.Height} px  ·  {FormatBytes(fi.Length)}";
                _imagePreview.Visible = true;
                return;
            }
            catch
            {
                // Fall back to binary card if image decoding fails.
            }
        }

        // Source code & text files -> editable viewer + symbol chips
        var preview = _context.CodebaseInspector.ReadCodePreview(filePath, maxLines: 5000);
        if (!preview.IsBinary)
        {
            _suppressTextChanged = true;
            try
            {
                _codeEditor.Text = File.ReadAllText(filePath);
                _isCodeEditable = true;
            }
            finally
            {
                _suppressTextChanged = false;
            }

            var symbols = _context.CodebaseInspector.ExtractSymbols(preview);
            RenderSymbols(symbols);
            _lblFileMeta.Text = $"{preview.Language}  ·  {preview.TotalLineCount}L  ·  {FormatBytes(fi.Length)}";
            _codeEditor.Visible = true;

            if (lineNumber.HasValue)
            {
                JumpToLine(lineNumber.Value);
            }

            return;
        }

        // Any other binary / PDF / Office / Archive file -> VS Code binary launch card
        ShowBinaryCard(fileName, filePath, fi.Length, fi.LastWriteTime, isMissing: false);
    }

    public void SaveCurrentFile()
    {
        if (!_isCodeEditable || string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath))
        {
            return;
        }

        try
        {
            File.WriteAllText(_currentFilePath, _codeEditor.Text);
            _isDirty = false;
            _btnSaveFile.Visible = false;
            _btnSaveFile.IsActive = false;
            UpdateTitleIndicator();
            FileSaved?.Invoke(this, _currentFilePath);
        }
        catch (Exception ex)
        {
            MicaDialogs.ShowError(this, _lblFileTitle.Text, ex);
        }
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        var p = theme.Current;
        BackColor = p.Canvas;
        _headerBar.BackColor = p.Sidebar;
        _headerDivider.BackColor = p.Border;
        _symbolsPanel.BackColor = p.Canvas;
        _contentHost.BackColor = p.Canvas;
        _imagePreview.BackColor = p.Canvas;
        _binaryHost.BackColor = p.Canvas;

        _lblFileTitle.Appearance.ForeColor = p.Text;
        _lblFileTitle.Appearance.Options.UseForeColor = true;
        _lblFileMeta.Appearance.ForeColor = p.Muted;
        _lblFileMeta.Appearance.Options.UseForeColor = true;

        _btnSaveFile.ApplyTheme(p);
        _btnCreateTask.ApplyTheme(p);
        _btnInsertRef.ApplyTheme(p);
        _btnOpenExternal.ApplyTheme(p);

        theme.StyleRichTextBox(_codeEditor, p.Canvas);
        _binaryCard.FillOverride = p.Card;
        _binaryCard.BorderOverride = p.Border;
        _binaryCard.ApplyTheme(p);
        _lblBinaryName.Appearance.ForeColor = p.Text;
        _lblBinaryName.Appearance.Options.UseForeColor = true;
        _lblBinaryMeta.Appearance.ForeColor = p.Muted;
        _lblBinaryMeta.Appearance.Options.UseForeColor = true;
        _btnBinaryOpen.ApplyTheme(p);
        _btnBinaryReveal.ApplyTheme(p);
        RenderSymbols(_currentSymbols);
    }

    public void ApplyLocalization(ILocalizationService loc)
    {
        var tr = loc.CurrentLanguage == "tr";
        _toolTip.SetToolTip(_btnSaveFile, tr ? "Dosyayı Kaydet (Ctrl+S)" : "Save File (Ctrl+S)");
        _toolTip.SetToolTip(_btnCreateTask, tr ? "Bu Dosya İçin Görev Oluştur" : "Create Linked Task for File");
        _toolTip.SetToolTip(_btnInsertRef, tr ? "Aktif Nota Referans Ekle" : "Insert Reference into Active Note");
        _toolTip.SetToolTip(_btnOpenExternal, tr ? "VS Code / Varsayılan Uygulamada Aç" : "Open in VS Code / Default App");
        _btnBinaryOpen.Text = tr ? "Varsayılan Uygulamada Aç" : "Open with Default App";
        _btnBinaryReveal.Text = tr ? "Klasörde Göster" : "Reveal in Explorer";
    }

    private void ShowBinaryCard(string fileName, string filePath, long bytes, DateTime modified, bool isMissing)
    {
        var tr = _context.Localization.CurrentLanguage == "tr";
        _lblFileMeta.Text = isMissing ? (tr ? "Dosya bulunamadı" : "File missing") : FormatBytes(bytes);
        _lblBinaryName.Text = fileName;
        _lblBinaryMeta.Text = isMissing
            ? $"{filePath}\n\n{(tr ? "Bu dosya diskte taşınmış veya silinmiş." : "This file was moved or deleted on disk.")}"
            : $"{filePath}\n\n{(tr ? "Boyut" : "Size")}: {FormatBytes(bytes)}  ·  {(tr ? "Güncelleme" : "Modified")}: {modified:g}";
        _btnBinaryOpen.Enabled = !isMissing;
        _btnBinaryReveal.Enabled = !isMissing;
        _binaryHost.Visible = true;
        CenterBinaryCard();
    }

    private void CenterBinaryCard()
    {
        _binaryCard.Location = new Point(
            Math.Max(16, (_binaryHost.Width - _binaryCard.Width) / 2),
            Math.Max(24, (_binaryHost.Height - _binaryCard.Height) / 2));
    }

    private void RenderSymbols(IReadOnlyList<CodeSymbolEntry> symbols)
    {
        _currentSymbols = symbols;
        _symbolsPanel.SuspendLayout();
        try
        {
            foreach (Control c in _symbolsPanel.Controls) c.Dispose();
            _symbolsPanel.Controls.Clear();
            if (symbols.Count == 0)
            {
                _symbolsPanel.Visible = false;
                return;
            }

            var p = _context.Theme.Current;
            _symbolsPanel.Visible = true;
            using var chipFont = new Font("Segoe UI Semibold", 7.75f);
            foreach (var sym in symbols.Take(12))
            {
                var lineNo = sym.LineNumber;
                var text = $"{sym.Kind} {sym.Name} :{lineNo}";
                var w = TextRenderer.MeasureText(text, chipFont, Size.Empty, TextFormatFlags.NoPadding).Width + 16;
                var chip = new MicaButton
                {
                    Text = text,
                    Kind = MicaButtonKind.Secondary,
                    CornerRadius = 5,
                    Font = new Font("Segoe UI Semibold", 7.75f),
                    Size = new Size(Math.Min(230, w), 22),
                    Margin = new Padding(0, 0, 6, 4)
                };
                chip.ApplyTheme(p);
                chip.Click += (_, _) => JumpToLine(lineNo);
                _symbolsPanel.Controls.Add(chip);
            }
        }
        finally
        {
            _symbolsPanel.ResumeLayout();
        }
    }

    private void JumpToLine(int lineNumber)
    {
        var lines = _codeEditor.Lines;
        if (lines.Length == 0) return;
        var target = Math.Clamp(lineNumber - 1, 0, lines.Length - 1);
        var idx = _codeEditor.GetFirstCharIndexFromLine(target);
        if (idx >= 0)
        {
            _codeEditor.SelectionStart = idx;
            _codeEditor.SelectionLength = lines[target].Length;
            _codeEditor.ScrollToCaret();
            _codeEditor.Focus();
        }
    }

    private void OpenCurrentFileExternally()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath)) return;
        if (_isCodeEditable && CodebaseInspectorService.TryOpenInVsCode(_currentFilePath, out _)) return;
        Process.Start(new ProcessStartInfo(_currentFilePath) { UseShellExecute = true });
    }

    private void RevealInExplorer()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath) || !File.Exists(_currentFilePath)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_currentFilePath}\"") { UseShellExecute = true });
    }

    private void UpdateTitleIndicator()
    {
        if (string.IsNullOrWhiteSpace(_currentFilePath)) return;
        var name = Path.GetFileName(_currentFilePath);
        _lblFileTitle.Text = _isDirty ? $"● {name}" : name;
    }

    private static MicaIconButton CreateActionIcon(MicaGlyph glyph) => new()
    {
        Size = new Size(30, 30),
        Glyph = glyph,
        IconSize = 16,
        ShowFrame = false,
        Margin = new Padding(2, 0, 2, 0)
    };

    private static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }
}
