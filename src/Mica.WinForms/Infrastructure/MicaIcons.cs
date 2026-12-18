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
    Trash
}

/// <summary>
/// Custom anti-aliased GDI+ vector glyph renderer ensuring zero emojis are used anywhere in the UI.
/// </summary>
public static class MicaIcons
{
    public static Bitmap Render(MicaGlyph glyph, Color strokeColor, int size = 16, Color? accentOverride = null)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        var scale = size / 24f;
        g.ScaleTransform(scale, scale);

        using var pen = new Pen(strokeColor, 1.85f)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round,
            LineJoin = LineJoin.Round
        };

        switch (glyph)
        {
            case MicaGlyph.CrystalLogo:
                DrawCrystal(g, accentOverride ?? strokeColor);
                break;
            case MicaGlyph.SidebarLeft:
                DrawRoundedRect(g, pen, 3, 4, 18, 16, 2);
                g.DrawLine(pen, 9, 4, 9, 20);
                break;
            case MicaGlyph.SidebarRight:
                DrawRoundedRect(g, pen, 3, 4, 18, 16, 2);
                g.DrawLine(pen, 15, 4, 15, 20);
                break;
            case MicaGlyph.Search:
                g.DrawEllipse(pen, 4, 4, 12, 12);
                g.DrawLine(pen, 14.5f, 14.5f, 20, 20);
                break;
            case MicaGlyph.NewNote:
                g.DrawLines(pen, [new PointF(14, 3), new PointF(6, 3), new PointF(5, 4), new PointF(5, 20), new PointF(6, 21), new PointF(18, 21), new PointF(19, 20), new PointF(19, 10)]);
                g.DrawLine(pen, 13, 12, 20, 5);
                g.DrawLine(pen, 17, 4, 21, 8);
                break;
            case MicaGlyph.NewSpace:
                DrawFolderOutline(g, pen);
                g.DrawLine(pen, 12, 10.5f, 12, 16.5f);
                g.DrawLine(pen, 9, 13.5f, 15, 13.5f);
                break;
            case MicaGlyph.LinkFile:
                g.DrawArc(pen, 11, 5, 8, 8, -110, 200);
                g.DrawArc(pen, 5, 11, 8, 8, 70, 200);
                g.DrawLine(pen, 9.5f, 14.5f, 14.5f, 9.5f);
                break;
            case MicaGlyph.LinkFolder:
                DrawFolderOutline(g, pen);
                g.DrawLine(pen, 9.5f, 13.5f, 14.5f, 13.5f);
                break;
            case MicaGlyph.VerifyLinks:
                g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                g.DrawLines(pen, [new PointF(8.5f, 12.2f), new PointF(11, 14.8f), new PointF(16, 9.4f)]);
                break;
            case MicaGlyph.ImportMarkdown:
                DrawRoundedRect(g, pen, 4, 3, 16, 18, 2);
                g.DrawLine(pen, 12, 7, 12, 15);
                g.DrawLines(pen, [new PointF(9, 12), new PointF(12, 15), new PointF(15, 12)]);
                break;
            case MicaGlyph.ExportMarkdown:
                DrawRoundedRect(g, pen, 4, 3, 16, 18, 2);
                g.DrawLine(pen, 12, 15, 12, 7);
                g.DrawLines(pen, [new PointF(9, 10), new PointF(12, 7), new PointF(15, 10)]);
                break;
            case MicaGlyph.ViewEditor:
                DrawRoundedRect(g, pen, 4, 3, 16, 18, 2);
                g.DrawLine(pen, 8, 8.5f, 16, 8.5f);
                g.DrawLine(pen, 8, 12.5f, 16, 12.5f);
                g.DrawLine(pen, 8, 16.5f, 13, 16.5f);
                break;
            case MicaGlyph.ViewTable:
                DrawRoundedRect(g, pen, 3, 4, 18, 16, 2);
                g.DrawLine(pen, 3, 9.5f, 21, 9.5f);
                g.DrawLine(pen, 3, 15, 21, 15);
                g.DrawLine(pen, 9.5f, 4, 9.5f, 20);
                break;
            case MicaGlyph.ViewBoard:
                DrawRoundedRect(g, pen, 3.5f, 4, 4.5f, 14, 1);
                DrawRoundedRect(g, pen, 9.8f, 4, 4.5f, 10, 1);
                DrawRoundedRect(g, pen, 16, 4, 4.5f, 16, 1);
                break;
            case MicaGlyph.Settings:
                g.DrawEllipse(pen, 9, 9, 6, 6);
                for (var i = 0; i < 8; i++)
                {
                    var angle = i * Math.PI / 4;
                    var x1 = (float)(12 + Math.Cos(angle) * 6.2);
                    var y1 = (float)(12 + Math.Sin(angle) * 6.2);
                    var x2 = (float)(12 + Math.Cos(angle) * 8.8);
                    var y2 = (float)(12 + Math.Sin(angle) * 8.8);
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
                break;
            case MicaGlyph.SparkleAi:
                var pts = new PointF[]
                {
                    new(12, 3), new(14.3f, 9.7f), new(21, 12), new(14.3f, 14.3f),
                    new(12, 21), new(9.7f, 14.3f), new(3, 12), new(9.7f, 9.7f)
                };
                g.DrawPolygon(pen, pts);
                break;
            case MicaGlyph.AllItems:
                g.DrawPolygon(pen, [new PointF(12, 4), new PointF(20, 8.5f), new PointF(12, 13), new PointF(4, 8.5f)]);
                g.DrawLines(pen, [new PointF(4, 13), new PointF(12, 17.5f), new PointF(20, 13)]);
                break;
            case MicaGlyph.Unassigned:
                DrawRoundedRect(g, pen, 4, 5, 16, 14, 2);
                g.DrawLines(pen, [new PointF(4, 14), new PointF(9, 14), new PointF(10.5f, 16), new PointF(13.5f, 16), new PointF(15, 14), new PointF(20, 14)]);
                break;
            case MicaGlyph.Detached:
                g.DrawPolygon(pen, [new PointF(12, 4), new PointF(21, 19.5f), new PointF(3, 19.5f)]);
                g.DrawLine(pen, 12, 10, 12, 14);
                g.DrawLine(pen, 12, 16.5f, 12, 16.8f);
                break;
            case MicaGlyph.Trash:
                g.DrawLine(pen, 4.5f, 7, 19.5f, 7);
                g.DrawLine(pen, 9.5f, 4, 14.5f, 4);
                g.DrawLines(pen, [new PointF(6.5f, 7), new PointF(7.5f, 20), new PointF(16.5f, 20), new PointF(17.5f, 7)]);
                break;
        }

        return bmp;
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

        using var baseBrush = new SolidBrush(Color.FromArgb(225, accent));
        g.FillPolygon(baseBrush, poly);

        var topFacet = new PointF[] { new(14.5f, 2.5f), new(21f, 9.5f), new(11.5f, 12.5f), new(7.5f, 5f) };
        using var lightBrush = new SolidBrush(Color.FromArgb(145, 232, 236, 252));
        g.FillPolygon(lightBrush, topFacet);

        var shadowFacet = new PointF[] { new(11.5f, 12.5f), new(16.5f, 20.5f), new(6f, 19f), new(3f, 12f) };
        using var darkBrush = new SolidBrush(Color.FromArgb(120, 20, 22, 44));
        g.FillPolygon(darkBrush, shadowFacet);

        using var edgePen = new Pen(Color.FromArgb(170, 235, 240, 255), 0.9f) { LineJoin = LineJoin.Round };
        g.DrawPolygon(edgePen, poly);
        g.DrawLine(edgePen, 7.5f, 5f, 11.5f, 12.5f);
        g.DrawLine(edgePen, 21f, 9.5f, 11.5f, 12.5f);
        g.DrawLine(edgePen, 11.5f, 12.5f, 16.5f, 20.5f);
    }

    private static void DrawFolderOutline(Graphics g, Pen pen)
    {
        g.DrawPolygon(pen, [
            new PointF(3.5f, 6),
            new PointF(9.5f, 6),
            new PointF(11.5f, 8.5f),
            new PointF(20.5f, 8.5f),
            new PointF(20.5f, 19),
            new PointF(3.5f, 19)
        ]);
    }

    private static void DrawRoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        using var path = new GraphicsPath();
        var d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }
}
