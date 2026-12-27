using System.Drawing;
using System.Text;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Lightweight, zero-dependency Markdown-to-RTF converter styled with Crystal Charcoal palette tokens.
/// </summary>
public static class MarkdownRtfRenderer
{
    public static string RenderToRtf(string? markdown, MicaPalette palette)
    {
        var sb = new StringBuilder();
        sb.Append(@"{\rtf1\ansi\deff0");
        sb.Append(@"{\fonttbl{\f0 Segoe UI;}{\f1 Consolas;}}");
        sb.Append("{\\colortbl;");
        AppendRtfColor(sb, palette.Text);    // \cf1
        AppendRtfColor(sb, palette.Muted);   // \cf2
        AppendRtfColor(sb, palette.Accent);  // \cf3
        AppendRtfColor(sb, palette.Success); // \cf4
        AppendRtfColor(sb, palette.Warning); // \cf5
        AppendRtfColor(sb, palette.Card);    // \cf6 / \highlight6
        sb.Append('}');
        sb.Append(@"\viewkind4\uc1\pard\f0\fs21\cf1 ");

        if (string.IsNullOrWhiteSpace(markdown))
        {
            sb.Append(@"\cf2\i Nothing to preview yet.\i0\par}");
            return sb.ToString();
        }

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var inCodeBlock = false;

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.TrimEnd();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                inCodeBlock = !inCodeBlock;
                if (inCodeBlock)
                {
                    sb.Append(@"\pard\li180\f1\fs19\cf3 ");
                }
                else
                {
                    sb.Append(@"\pard\f0\fs21\cf1\par ");
                }

                continue;
            }

            if (inCodeBlock)
            {
                sb.Append(@"\f1\fs19\cf3 ");
                AppendEscapedText(sb, rawLine);
                sb.Append(@"\par ");
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                sb.Append(@"\pard\fs12\par\fs21\cf1 ");
                continue;
            }

            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\sa80\f0\fs24\b\cf1 ");
                AppendInlineMarkdown(sb, trimmed[4..]);
                sb.Append(@"\b0\fs21\par ");
            }
            else if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\sb120\sa80\f0\fs27\b\cf3 ");
                AppendInlineMarkdown(sb, trimmed[3..]);
                sb.Append(@"\b0\fs21\cf1\par ");
            }
            else if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\sb140\sa120\f0\fs33\b\cf1 ");
                AppendInlineMarkdown(sb, trimmed[2..]);
                sb.Append(@"\b0\fs21\par ");
            }
            else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\li220\sa60\f0\fs21\cf3\b |\b0  \cf2\i ");
                AppendInlineMarkdown(sb, trimmed[2..]);
                sb.Append(@"\i0\cf1\par ");
            }
            else if (trimmed.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(@"\pard\li180\sa50\f0\fs21\cf4 [x] \cf1 ");
                AppendInlineMarkdown(sb, trimmed[6..]);
                sb.Append(@"\par ");
            }
            else if (trimmed.StartsWith("- [ ] ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\li180\sa50\f0\fs21\cf2 [ ] \cf1 ");
                AppendInlineMarkdown(sb, trimmed[6..]);
                sb.Append(@"\par ");
            }
            else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\li180\sa50\f0\fs21\cf3 \u8226? \cf1 ");
                AppendInlineMarkdown(sb, trimmed[2..]);
                sb.Append(@"\par ");
            }
            else
            {
                sb.Append(@"\pard\sa70\f0\fs21\cf1 ");
                AppendInlineMarkdown(sb, trimmed);
                sb.Append(@"\par ");
            }
        }

        sb.Append('}');
        return sb.ToString();
    }

    private static void AppendInlineMarkdown(StringBuilder sb, string text)
    {
        var i = 0;
        while (i < text.Length)
        {
            if (i + 1 < text.Length && text[i] == '[' && text[i + 1] == '[')
            {
                var end = text.IndexOf("]]", i + 2, StringComparison.Ordinal);
                if (end > i + 2)
                {
                    var inner = text[(i + 2)..end];
                    var pipeIdx = inner.IndexOf('|');
                    var display = pipeIdx > 0 ? inner[(pipeIdx + 1)..] : inner;
                    sb.Append(@"\cf3\ul ");
                    AppendEscapedText(sb, display.Trim());
                    sb.Append(@"\ulnone\cf1 ");
                    i = end + 2;
                    continue;
                }
            }

            if (i + 1 < text.Length && text[i] == '*' && text[i + 1] == '*')
            {
                var end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end > i + 2)
                {
                    sb.Append(@"\b ");
                    AppendEscapedText(sb, text[(i + 2)..end]);
                    sb.Append(@"\b0 ");
                    i = end + 2;
                    continue;
                }
            }

            if (text[i] == '`')
            {
                var end = text.IndexOf('`', i + 1);
                if (end > i + 1)
                {
                    sb.Append(@"\f1\fs19\cf3\highlight6  ");
                    AppendEscapedText(sb, text[(i + 1)..end]);
                    sb.Append(@" \highlight0\cf1\f0\fs21 ");
                    i = end + 1;
                    continue;
                }
            }

            if (text[i] == '*')
            {
                var end = text.IndexOf('*', i + 1);
                if (end > i + 1)
                {
                    sb.Append(@"\i ");
                    AppendEscapedText(sb, text[(i + 1)..end]);
                    sb.Append(@"\i0 ");
                    i = end + 1;
                    continue;
                }
            }

            AppendEscapedChar(sb, text[i]);
            i++;
        }
    }

    private static void AppendEscapedText(StringBuilder sb, string text)
    {
        foreach (var ch in text)
        {
            AppendEscapedChar(sb, ch);
        }
    }

    private static void AppendEscapedChar(StringBuilder sb, char ch)
    {
        switch (ch)
        {
            case '\\':
                sb.Append(@"\\");
                break;
            case '{':
                sb.Append(@"\{");
                break;
            case '}':
                sb.Append(@"\}");
                break;
            default:
                if (ch <= 0x7F)
                {
                    sb.Append(ch);
                }
                else
                {
                    sb.Append(@"\u").Append((short)ch).Append('?');
                }

                break;
        }
    }

    private static void AppendRtfColor(StringBuilder sb, Color c)
        => sb.Append(@"\red").Append(c.R).Append(@"\green").Append(c.G).Append(@"\blue").Append(c.B).Append(';');
}
