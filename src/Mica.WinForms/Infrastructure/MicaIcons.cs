using System.Drawing;
using System.Drawing.Drawing2D;

namespace Mica.WinForms.Infrastructure;

public enum MicaGlyph
{
    CrystalLogo,
    SidebarLeft,
    SidebarRight,
    Search,
    NewNote,
    NewSpace,
    LinkFile,
    LinkFolder,
    VerifyLinks,
    ImportMarkdown,
    ExportMarkdown,
    ViewEditor,
    ViewTable,
    ViewBoard,
    Settings,
    SparkleAi,
    AllItems,
    Unassigned,
    Detached,
    Trash,
    ViewGraph,
    CodeRepo,
    FileCode,
    PdfExport,
    ThemeDark,
    ThemeLight,
    OpenExternal,
    WikiLink,
    Backlink,
    CodeSymbol,
    MoreActions,
    SendPlane,
    ContextActivity,
    Copy,
    Check
}

/// <summary>
/// Custom anti-aliased GDI+ vector glyph renderer on a unified 24x24 Lucide/VS Code optical grid (zero emojis).
/// </summary>
public static class MicaIcons
{
    public static Bitmap Render(MicaGlyph glyph, Color strokeColor, int size = 18, Color? accentOverride = null)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        var scale = size / 24f;
        g.ScaleTransform(scale, scale);

        var strokeWidth = size <= 16 ? 1.9f : 1.65f;
        using var pen = new Pen(strokeColor, strokeWidth)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var fillBrush = new SolidBrush(strokeColor);

        switch (glyph)
        {
            case MicaGlyph.CrystalLogo:
                DrawCrystal(g, accentOverride ?? strokeColor);
                break;

            case MicaGlyph.SidebarLeft:
                DrawRoundedRect(g, pen, 3.5f, 4.5f, 17f, 15f, 2.2f);
                g.DrawLine(pen, 9f, 4.5f, 9f, 19.5f);
                break;

            case MicaGlyph.SidebarRight:
                DrawRoundedRect(g, pen, 3.5f, 4.5f, 17f, 15f, 2.2f);
                g.DrawLine(pen, 15f, 4.5f, 15f, 19.5f);
                break;

            case MicaGlyph.Search:
                g.DrawEllipse(pen, 4.2f, 4.2f, 12f, 12f);
                g.DrawLine(pen, 14.7f, 14.7f, 19.8f, 19.8f);
                break;

            case MicaGlyph.NewNote:
                using (var box = new GraphicsPath())
                {
                    box.AddLine(12f, 4.5f, 6.5f, 4.5f);
                    box.AddArc(4.5f, 4.5f, 4f, 4f, 270f, -90f);
                    box.AddLine(4.5f, 6.5f, 4.5f, 17.5f);
                    box.AddArc(4.5f, 15.5f, 4f, 4f, 180f, -90f);
                    box.AddLine(6.5f, 19.5f, 17.5f, 19.5f);
                    box.AddArc(15.5f, 15.5f, 4f, 4f, 90f, -90f);
                    box.AddLine(19.5f, 17.5f, 19.5f, 12f);
                    g.DrawPath(pen, box);
                }

                g.DrawPolygon(pen, [
                    new PointF(16.8f, 4.2f),
                    new PointF(19.8f, 7.2f),
                    new PointF(12.2f, 14.8f),
                    new PointF(8.8f, 15.2f),
                    new PointF(9.2f, 11.8f)
                ]);
                break;

            case MicaGlyph.NewSpace:
                DrawFolderOutline(g, pen);
                g.DrawLine(pen, 12f, 11.5f, 12f, 16.5f);
                g.DrawLine(pen, 9.5f, 14f, 14.5f, 14f);
                break;

            case MicaGlyph.LinkFile:
            {
                var st = g.Save();
                g.TranslateTransform(12f, 12f);
                g.RotateTransform(-45f);
                g.TranslateTransform(-12f, -12f);

                using (var leftLink = new GraphicsPath())
                {
                    leftLink.AddLine(10f, 8.5f, 7f, 8.5f);
                    leftLink.AddArc(3.5f, 8.5f, 7f, 7f, 270f, -180f);
                    leftLink.AddLine(7f, 15.5f, 10f, 15.5f);
                    g.DrawPath(pen, leftLink);
                }

                using (var rightLink = new GraphicsPath())
                {
                    rightLink.AddLine(14f, 8.5f, 17f, 8.5f);
                    rightLink.AddArc(13.5f, 8.5f, 7f, 7f, 270f, 180f);
                    rightLink.AddLine(17f, 15.5f, 14f, 15.5f);
                    g.DrawPath(pen, rightLink);
                }

                g.DrawLine(pen, 8.5f, 12f, 15.5f, 12f);
                g.Restore(st);
                break;
            }

            case MicaGlyph.LinkFolder:
                DrawFolderOutline(g, pen);
                g.DrawLines(pen, [new PointF(10f, 12f), new PointF(8f, 14f), new PointF(10f, 16f)]);
                g.DrawLines(pen, [new PointF(14f, 12f), new PointF(16f, 14f), new PointF(14f, 16f)]);
                break;

            case MicaGlyph.VerifyLinks:
                g.DrawPolygon(pen, [
                    new PointF(12f, 3.5f),
                    new PointF(19.5f, 6.5f),
                    new PointF(18.5f, 14.5f),
                    new PointF(12f, 20.5f),
                    new PointF(5.5f, 14.5f),
                    new PointF(4.5f, 6.5f)
                ]);
                g.DrawLines(pen, [new PointF(8.8f, 12f), new PointF(11f, 14.5f), new PointF(15.5f, 9.5f)]);
                break;

            case MicaGlyph.ImportMarkdown:
                g.DrawLine(pen, 12f, 4f, 12f, 14.5f);
                g.DrawLines(pen, [new PointF(8f, 10.5f), new PointF(12f, 14.5f), new PointF(16f, 10.5f)]);
                g.DrawLines(pen, [new PointF(4.5f, 15.5f), new PointF(4.5f, 19.5f), new PointF(19.5f, 19.5f), new PointF(19.5f, 15.5f)]);
                break;

            case MicaGlyph.ExportMarkdown:
                g.DrawLine(pen, 12f, 14.5f, 12f, 4f);
                g.DrawLines(pen, [new PointF(8f, 8f), new PointF(12f, 4f), new PointF(16f, 8f)]);
                g.DrawLines(pen, [new PointF(4.5f, 15.5f), new PointF(4.5f, 19.5f), new PointF(19.5f, 19.5f), new PointF(19.5f, 15.5f)]);
                break;

            case MicaGlyph.ViewEditor:
                DrawRoundedRect(g, pen, 5f, 3f, 14f, 18f, 2.2f);
                g.DrawLine(pen, 8.5f, 8.5f, 15.5f, 8.5f);
                g.DrawLine(pen, 8.5f, 12.5f, 15.5f, 12.5f);
                g.DrawLine(pen, 8.5f, 16.5f, 12.5f, 16.5f);
                break;

            case MicaGlyph.ViewTable:
                DrawRoundedRect(g, pen, 3.5f, 4.5f, 17f, 15f, 2.2f);
                g.DrawLine(pen, 3.5f, 9.5f, 20.5f, 9.5f);
                g.DrawLine(pen, 3.5f, 14.5f, 20.5f, 14.5f);
                g.DrawLine(pen, 9.5f, 9.5f, 9.5f, 19.5f);
                break;

            case MicaGlyph.ViewBoard:
                DrawRoundedRect(g, pen, 3.2f, 4f, 4.8f, 13.5f, 1.1f);
                DrawRoundedRect(g, pen, 9.6f, 4f, 4.8f, 9.5f, 1.1f);
                DrawRoundedRect(g, pen, 16f, 4f, 4.8f, 16f, 1.1f);
                break;

            case MicaGlyph.Settings:
                DrawGear(g, pen);
                break;

            case MicaGlyph.SparkleAi:
                g.DrawPolygon(pen, [
                    new PointF(12f, 3.5f),
                    new PointF(14.2f, 9.8f),
                    new PointF(20.5f, 12f),
                    new PointF(14.2f, 14.2f),
                    new PointF(12f, 20.5f),
                    new PointF(9.8f, 14.2f),
                    new PointF(3.5f, 12f),
                    new PointF(9.8f, 9.8f)
                ]);
                break;

            case MicaGlyph.AllItems:
                g.DrawPolygon(pen, [new PointF(12f, 4f), new PointF(20f, 8.2f), new PointF(12f, 12.4f), new PointF(4f, 8.2f)]);
                g.DrawLines(pen, [new PointF(4f, 12.4f), new PointF(12f, 16.4f), new PointF(20f, 12.4f)]);
                g.DrawLines(pen, [new PointF(4f, 16.2f), new PointF(12f, 20.2f), new PointF(20f, 16.2f)]);
                break;

            case MicaGlyph.Unassigned:
                DrawRoundedRect(g, pen, 4f, 4.5f, 16f, 15f, 2.2f);
                g.DrawLines(pen, [
                    new PointF(4f, 13f),
                    new PointF(8.5f, 13f),
                    new PointF(10f, 15.5f),
                    new PointF(14f, 15.5f),
                    new PointF(15.5f, 13f),
                    new PointF(20f, 13f)
                ]);
                break;

            case MicaGlyph.Detached:
                g.DrawPolygon(pen, [new PointF(12f, 4f), new PointF(20.5f, 19f), new PointF(3.5f, 19f)]);
                g.DrawLine(pen, 12f, 9.5f, 12f, 13.8f);
                g.FillEllipse(fillBrush, 11f, 15.8f, 2f, 2f);
                break;

            case MicaGlyph.Trash:
                g.DrawLine(pen, 4.5f, 6.5f, 19.5f, 6.5f);
                g.DrawLines(pen, [new PointF(9f, 6.5f), new PointF(9.5f, 4f), new PointF(14.5f, 4f), new PointF(15f, 6.5f)]);
                g.DrawLines(pen, [new PointF(6.5f, 6.5f), new PointF(7.5f, 19.5f), new PointF(16.5f, 19.5f), new PointF(17.5f, 6.5f)]);
                g.DrawLine(pen, 10.2f, 10.5f, 10.2f, 16f);
                g.DrawLine(pen, 13.8f, 10.5f, 13.8f, 16f);
                break;

            case MicaGlyph.ViewGraph:
                DrawTrimmedEdge(g, pen, 6.2f, 12f, 2.7f, 17.5f, 6.2f, 2.7f);
                DrawTrimmedEdge(g, pen, 6.2f, 12f, 2.7f, 17.5f, 17.8f, 2.7f);
                DrawTrimmedEdge(g, pen, 17.5f, 6.2f, 2.7f, 17.5f, 17.8f, 2.7f);
                g.DrawEllipse(pen, 6.2f - 2.7f, 12f - 2.7f, 5.4f, 5.4f);
                g.DrawEllipse(pen, 17.5f - 2.7f, 6.2f - 2.7f, 5.4f, 5.4f);
                g.DrawEllipse(pen, 17.5f - 2.7f, 17.8f - 2.7f, 5.4f, 5.4f);
                break;

            case MicaGlyph.CodeRepo:
                DrawFolderOutline(g, pen);
                break;

            case MicaGlyph.FileCode:
                DrawRoundedRect(g, pen, 5f, 3f, 14f, 18f, 2.2f);
                g.DrawLines(pen, [new PointF(10f, 10f), new PointF(8f, 12f), new PointF(10f, 14f)]);
                g.DrawLines(pen, [new PointF(14f, 10f), new PointF(16f, 12f), new PointF(14f, 14f)]);
                break;

            case MicaGlyph.PdfExport:
                DrawRoundedRect(g, pen, 5f, 3f, 14f, 18f, 2.2f);
                g.DrawLine(pen, 8.5f, 9f, 15.5f, 9f);
                g.DrawLine(pen, 12f, 12.5f, 12f, 17.5f);
                g.DrawLines(pen, [new PointF(9.5f, 15f), new PointF(12f, 17.5f), new PointF(14.5f, 15f)]);
                break;

            case MicaGlyph.ThemeDark:
                using (var moon = new GraphicsPath())
                {
                    moon.AddArc(4.5f, 4.5f, 15f, 15f, 15f, 240f);
                    moon.AddBezier(10f, 4.8f, 7.6f, 10.8f, 12.8f, 16.4f, 19.2f, 14f);
                    moon.CloseFigure();
                    g.DrawPath(pen, moon);
                }
                break;

            case MicaGlyph.ThemeLight:
                g.DrawEllipse(pen, 8.2f, 8.2f, 7.6f, 7.6f);
                for (var k = 0; k < 8; k++)
                {
                    var a = k * Math.PI / 4.0;
                    g.DrawLine(
                        pen,
                        (float)(12 + Math.Cos(a) * 6.8),
                        (float)(12 + Math.Sin(a) * 6.8),
                        (float)(12 + Math.Cos(a) * 9.4),
                        (float)(12 + Math.Sin(a) * 9.4));
                }
                break;

            case MicaGlyph.OpenExternal:
                g.DrawLines(pen, [new PointF(11f, 5f), new PointF(5f, 5f), new PointF(5f, 19f), new PointF(19f, 19f), new PointF(19f, 13f)]);
                g.DrawLine(pen, 11.5f, 12.5f, 19.5f, 4.5f);
                g.DrawLines(pen, [new PointF(14.5f, 4.5f), new PointF(19.5f, 4.5f), new PointF(19.5f, 9.5f)]);
                break;

            case MicaGlyph.WikiLink:
                g.DrawLines(pen, [new PointF(9f, 5.5f), new PointF(5.5f, 5.5f), new PointF(5.5f, 18.5f), new PointF(9f, 18.5f)]);
                g.DrawLines(pen, [new PointF(15f, 5.5f), new PointF(18.5f, 5.5f), new PointF(18.5f, 18.5f), new PointF(15f, 18.5f)]);
                g.DrawLine(pen, 9.5f, 12f, 14.5f, 12f);
                break;

            case MicaGlyph.Backlink:
                g.DrawLines(pen, [new PointF(9f, 6.5f), new PointF(4.5f, 11f), new PointF(9f, 15.5f)]);
                using (var bp = new GraphicsPath())
                {
                    bp.AddLine(4.5f, 11f, 15f, 11f);
                    bp.AddArc(11f, 11f, 8f, 8f, 270f, 90f);
                    bp.AddLine(19f, 15f, 19f, 18f);
                    g.DrawPath(pen, bp);
                }
                break;

            case MicaGlyph.CodeSymbol:
                g.DrawLines(pen, [new PointF(9.5f, 5f), new PointF(7f, 5f), new PointF(7f, 10.5f), new PointF(5f, 12f), new PointF(7f, 13.5f), new PointF(7f, 19f), new PointF(9.5f, 19f)]);
                g.DrawLines(pen, [new PointF(14.5f, 5f), new PointF(17f, 5f), new PointF(17f, 10.5f), new PointF(19f, 12f), new PointF(17f, 13.5f), new PointF(17f, 19f), new PointF(14.5f, 19f)]);
                break;

            case MicaGlyph.MoreActions:
                g.FillEllipse(fillBrush, 4.5f, 10.5f, 3f, 3f);
                g.FillEllipse(fillBrush, 10.5f, 10.5f, 3f, 3f);
                g.FillEllipse(fillBrush, 16.5f, 10.5f, 3f, 3f);
                break;

            case MicaGlyph.SendPlane:
                // Clean Lucide/VS Code paper-plane send icon
                g.DrawPolygon(pen, [new PointF(20.5f, 3.5f), new PointF(13.5f, 20.5f), new PointF(10.5f, 13.5f), new PointF(3.5f, 10.5f)]);
                g.DrawLine(pen, 20.5f, 3.5f, 10.5f, 13.5f);
                break;

            case MicaGlyph.ContextActivity:
                // Clean Lucide pulse/activity wave icon for Context & Activity sidebar
                g.DrawLines(pen, [
                    new PointF(2.8f, 12f),
                    new PointF(6.6f, 12f),
                    new PointF(9.5f, 4.8f),
                    new PointF(14.5f, 19.2f),
                    new PointF(17.4f, 12f),
                    new PointF(21.2f, 12f)
                ]);
                break;

            case MicaGlyph.Copy:
                // Clean Lucide copy (two overlapping rounded squares)
                DrawRoundedRect(g, pen, 9f, 9f, 11f, 11f, 2f);
                using (var backPath = new GraphicsPath())
                {
                    backPath.AddLine(6f, 15f, 5f, 15f);
                    backPath.AddArc(4f, 13f, 2f, 2f, 90f, 90f);
                    backPath.AddLine(4f, 14f, 4f, 6f);
                    backPath.AddArc(4f, 4f, 4f, 4f, 180f, 90f);
                    backPath.AddLine(6f, 4f, 14f, 4f);
                    backPath.AddArc(13f, 4f, 2f, 2f, 270f, 90f);
                    g.DrawPath(pen, backPath);
                }
                break;

            case MicaGlyph.Check:
                g.DrawLines(pen, [new PointF(5f, 12.5f), new PointF(9.8f, 17.5f), new PointF(19.2f, 7.2f)]);
                break;
        }

        return bmp;
    }

    private static void DrawTrimmedEdge(Graphics g, Pen pen, float x1, float y1, float r1, float x2, float y2, float r2)
    {
        var dx = x2 - x1;
        var dy = y2 - y1;
        var dist = MathF.Sqrt(dx * dx + dy * dy);
        if (dist <= r1 + r2 + 0.2f)
        {
            return;
        }

        var ux = dx / dist;
        var uy = dy / dist;
        g.DrawLine(pen, x1 + ux * r1, y1 + uy * r1, x2 - ux * r2, y2 - uy * r2);
    }

    private static void DrawGear(Graphics g, Pen pen)
    {
        var pts = new List<PointF>(24);
        for (var i = 0; i < 6; i++)
        {
            var baseA = (i * 60.0) - 90.0;
            foreach (var (da, r) in new[] { (-14.0, 7.2), (-9.0, 9.6), (9.0, 9.6), (14.0, 7.2) })
            {
                var rad = (baseA + da) * Math.PI / 180.0;
                pts.Add(new PointF((float)(12 + Math.Cos(rad) * r), (float)(12 + Math.Sin(rad) * r)));
            }
        }

        g.DrawPolygon(pen, pts.ToArray());
        g.DrawEllipse(pen, 9f, 9f, 6f, 6f);
    }

    private static void DrawCrystal(Graphics g, Color accent)
    {
        var poly = new PointF[]
        {
            new(14.5f, 2.5f),
            new(21f, 9.5f),
            new(16.5f, 20.5f),
            new(6f, 19f),
            new(3f, 12f),
            new(7.5f, 5f)
        };

        var topFacet = new PointF[]
        {
            new(14.5f, 2.5f),
            new(21f, 9.5f),
            new(11.5f, 12.5f),
            new(7.5f, 5f)
        };

        using var baseWash = new SolidBrush(Color.FromArgb(38, accent));
        g.FillPolygon(baseWash, poly);

        using var topWash = new SolidBrush(Color.FromArgb(52, accent));
        g.FillPolygon(topWash, topFacet);

        using var outerPen = new Pen(accent, 1.75f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };
        using var innerPen = new Pen(Color.FromArgb(205, accent), 1.35f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        g.DrawPolygon(outerPen, poly);
        g.DrawLine(innerPen, 7.5f, 5f, 11.5f, 12.5f);
        g.DrawLine(innerPen, 21f, 9.5f, 11.5f, 12.5f);
        g.DrawLine(innerPen, 11.5f, 12.5f, 16.5f, 20.5f);
        g.DrawLine(innerPen, 3f, 12f, 11.5f, 12.5f);
    }

    private static void DrawFolderOutline(Graphics g, Pen pen)
    {
        g.DrawPolygon(pen, [
            new PointF(3.5f, 6f),
            new PointF(9.5f, 6f),
            new PointF(11.5f, 8.5f),
            new PointF(20.5f, 8.5f),
            new PointF(20.5f, 19f),
            new PointF(3.5f, 19f)
        ]);
    }

    private static void DrawRoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using var path = new GraphicsPath();
        var d = r * 2f;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }
}
