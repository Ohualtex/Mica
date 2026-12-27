using System.Drawing;
using DevExpress.Drawing;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using Mica.Domain.Entities;
using Mica.Domain.Enums;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Exports a WorkspaceItem or an entire Space scope into a formatted, Unicode-safe A4 PDF report via DevExpress PrintingSystem.
/// </summary>
public static class PdfWorkspaceExporter
{
    public static void ExportReport(
        string outputPath,
        string reportTitle,
        string scopeSubtitle,
        IReadOnlyList<WorkspaceItem> items,
        string language)
    {
        var isTr = string.Equals(language, "tr", StringComparison.OrdinalIgnoreCase);

        using var ps = new PrintingSystem();
        ps.PageSettings.PaperKind = DXPaperKind.A4;
        ps.PageMargins.Left = 48;
        ps.PageMargins.Right = 48;
        ps.PageMargins.Top = 48;
        ps.PageMargins.Bottom = 48;

        ps.ExportOptions.Pdf.DocumentOptions.Author = "Mica Workspace";
        ps.ExportOptions.Pdf.DocumentOptions.Title = reportTitle;
        ps.ExportOptions.Pdf.DocumentOptions.Application = "Mica";

        using var link = new Link(ps);
        link.CreateDetailArea += (_, args) => DrawDocument(args.Graph, reportTitle, scopeSubtitle, items, isTr);
        link.CreateDocument();
        ps.ExportToPdf(outputPath);
    }

    private static void DrawDocument(
        BrickGraphics g,
        string reportTitle,
        string scopeSubtitle,
        IReadOnlyList<WorkspaceItem> items,
        bool isTr)
    {
        var pageWidth = 690f;
        var y = 0f;

        var accentColor = ColorTranslator.FromHtml("#5D5FA8");
        var inkColor = ColorTranslator.FromHtml("#16192A");
        var mutedColor = ColorTranslator.FromHtml("#4F5973");
        var cardBg = ColorTranslator.FromHtml("#F4F6FB");
        var borderColor = ColorTranslator.FromHtml("#D0D6E6");
        var warnColor = ColorTranslator.FromHtml("#B86B11");

        // Header Accent Strip
        DrawRect(g, 0, y, pageWidth, 4f, accentColor, accentColor);
        y += 14f;

        using var brandFont = new Font("Segoe UI Semibold", 9.5f);
        using var titleFont = new Font("Segoe UI Semibold", 18f);
        using var subFont = new Font("Segoe UI", 9.5f);
        using var sectionFont = new Font("Segoe UI Semibold", 12.5f);
        using var metaFont = new Font("Segoe UI Semibold", 8.5f);
        using var bodyFont = new Font("Segoe UI", 9.75f);

        DrawText(g, "MICA — PERSONAL WORKSPACE REPORT", brandFont, accentColor, Color.Transparent, 0, y, pageWidth, 18f);
        y += 20f;

        DrawText(g, reportTitle, titleFont, inkColor, Color.Transparent, 0, y, pageWidth, 30f);
        y += 32f;

        var generatedLabel = isTr
            ? $"Kapsam: {scopeSubtitle}   •   Oluşturma: {DateTime.Now:yyyy-MM-dd HH:mm}"
            : $"Scope: {scopeSubtitle}   •   Generated: {DateTime.Now:yyyy-MM-dd HH:mm}";
        DrawText(g, generatedLabel, subFont, mutedColor, Color.Transparent, 0, y, pageWidth, 20f);
        y += 26f;

        // KPI Summary Bar
        var taskCount = items.Count(i => i.IsTaskEnabled);
        var doneCount = items.Count(i => i.IsTaskEnabled && i.TaskStatus == WorkTaskStatus.Done);
        var linkCount = items.Sum(i => i.FileLinks.Count);
        var summaryText = isTr
            ? $"Toplam Öğe: {items.Count}    |    Görevler: {doneCount}/{taskCount} Tamamlandı    |    Bağlı Dosya: {linkCount}"
            : $"Total Items: {items.Count}    |    Tasks: {doneCount}/{taskCount} Done    |    Linked Files: {linkCount}";

        DrawText(g, summaryText, metaFont, inkColor, cardBg, 0, y, pageWidth, 28f, padding: 8, borderColor: borderColor);
        y += 38f;

        if (items.Count == 0)
        {
            var emptyMsg = isTr ? "Bu kapsamda dışa aktarılacak öğe bulunmuyor." : "No items in this scope.";
            DrawText(g, emptyMsg, bodyFont, mutedColor, Color.Transparent, 0, y, pageWidth, 24f);
            return;
        }

        foreach (var item in items)
        {
            DrawText(g, item.Title, sectionFont, inkColor, Color.Transparent, 0, y, pageWidth, 24f);
            y += 24f;

            var metaParts = new List<string>();
            if (item.IsTaskEnabled)
            {
                metaParts.Add($"Task: {item.TaskStatus} ({item.Priority})");
                if (item.DueDateUtc.HasValue)
                {
                    metaParts.Add($"Due: {item.DueDateUtc.Value.ToLocalTime():yyyy-MM-dd}");
                }
            }
            else
            {
                metaParts.Add(isTr ? "Not" : "Note");
            }

            if (item.ItemTags.Count > 0)
            {
                var tags = string.Join(", ", item.ItemTags.Where(t => t.Tag is not null).Select(t => $"#{t.Tag!.Name}"));
                if (!string.IsNullOrWhiteSpace(tags))
                {
                    metaParts.Add(tags);
                }
            }

            metaParts.Add($"{(isTr ? "Güncelleme" : "Updated")}: {item.UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}");
            DrawText(g, string.Join("   ·   ", metaParts), metaFont, mutedColor, Color.Transparent, 0, y, pageWidth, 18f);
            y += 20f;

            if (item.FileLinks.Count > 0)
            {
                foreach (var link in item.FileLinks)
                {
                    var isDetached = link.Status == FileLinkStatus.Detached;
                    var linkLine = $"[{(isDetached ? "Detached" : "Linked")}] {link.DisplayName} — {link.OriginalPath}";
                    DrawText(g, linkLine, metaFont, isDetached ? warnColor : accentColor, cardBg, 8, y, pageWidth - 8, 19f, padding: 3);
                    y += 21f;
                }
            }

            var content = string.IsNullOrWhiteSpace(item.ContentMarkdown)
                ? (isTr ? "(İçerik yok)" : "(No content)")
                : item.ContentMarkdown.Trim();

            var bodyHeight = MeasureWrappedHeight(content, bodyFont, (int)(pageWidth - 12));
            DrawText(g, content, bodyFont, inkColor, Color.Transparent, 0, y, pageWidth, bodyHeight, multiLine: true);
            y += bodyHeight + 12f;

            DrawRect(g, 0, y, pageWidth, 1f, borderColor, borderColor);
            y += 16f;
        }
    }

    private static float MeasureWrappedHeight(string text, Font font, int widthPx)
    {
        var size = TextRenderer.MeasureText(
            text,
            font,
            new Size(widthPx, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        return Math.Max(22f, size.Height + 10f);
    }

    private static void DrawRect(BrickGraphics g, float x, float y, float w, float h, Color fill, Color border)
    {
        var brick = g.DrawRect(new RectangleF(x, y, w, h), BorderSide.None, border, fill);
        brick.BorderWidth = 0;
    }

    private static void DrawText(
        BrickGraphics g,
        string text,
        Font font,
        Color foreColor,
        Color backColor,
        float x,
        float y,
        float w,
        float h,
        bool multiLine = false,
        int padding = 0,
        Color? borderColor = null)
    {
        var brick = g.DrawString(text, foreColor, new RectangleF(x, y, w, h), BorderSide.None);
        brick.Font = font;
        brick.BackColor = backColor;
        if (borderColor.HasValue)
        {
            brick.Sides = BorderSide.All;
            brick.BorderColor = borderColor.Value;
            brick.BorderWidth = 1;
        }

        brick.Padding = new PaddingInfo(padding, padding, padding / 2, padding / 2);
        brick.StringFormat = multiLine
            ? new BrickStringFormat(DXStringFormatFlags.LineLimit, DXStringAlignment.Near, DXStringAlignment.Near)
            : new BrickStringFormat(DXStringFormatFlags.NoWrap, DXStringAlignment.Near, DXStringAlignment.Center);
    }
}
