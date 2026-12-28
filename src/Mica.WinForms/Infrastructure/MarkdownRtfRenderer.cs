using System.Drawing;
using System.Text;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Lightweight, zero-dependency Markdown-to-RTF converter styled with Crystal Charcoal palette tokens.
/// </summary>
public static class MarkdownRtfRenderer
{
    public static string RenderToRtf(string? markdown, MicaPalette palette, string? emptyHint = null)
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
        sb.Append(@"\viewkind4\uc1\pard\f0\fs20\cf1 ");

        if (string.IsNullOrWhiteSpace(markdown))
        {
            sb.Append(@"\cf2\i ");
            AppendEscapedText(sb, string.IsNullOrWhiteSpace(emptyHint) ? "Nothing to preview yet." : emptyHint);
            sb.Append(@"\i0\par}");
            return sb.ToString();
        }

        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var inCodeBlock = false;
        var codeBuffer = new List<string>();
        var codeLang = string.Empty;

        foreach (var rawLine in lines)
        {
            var trimmed = rawLine.TrimEnd();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                if (!inCodeBlock)
                {
                    inCodeBlock = true;
                    codeLang = trimmed.Length > 3 ? trimmed[3..].Trim() : string.Empty;
                    codeBuffer.Clear();
                }
                else
                {
                    FlushCodeBlockRtf(sb, codeLang, codeBuffer);
                    inCodeBlock = false;
                    codeBuffer.Clear();
                    codeLang = string.Empty;
                }

                continue;
            }

            if (inCodeBlock)
            {
                codeBuffer.Add(rawLine);
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                sb.Append(@"\pard\fs10\par\fs20\cf1 ");
                continue;
            }

            if (trimmed.StartsWith("### ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\sa70\sl276\slmult1\f0\fs22\b\cf1 ");
                AppendInlineMarkdown(sb, trimmed[4..]);
                sb.Append(@"\b0\fs20\par ");
            }
            else if (trimmed.StartsWith("## ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\sb110\sa70\sl276\slmult1\f0\fs25\b\cf3 ");
                AppendInlineMarkdown(sb, trimmed[3..]);
                sb.Append(@"\b0\fs20\cf1\par ");
            }
            else if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\sb120\sa100\sl288\slmult1\f0\fs30\b\cf1 ");
                AppendInlineMarkdown(sb, trimmed[2..]);
                sb.Append(@"\b0\fs20\par ");
            }
            else if (trimmed.StartsWith("> ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\li220\sa60\sl276\slmult1\f0\fs20\cf3\b |\b0  \cf2\i ");
                AppendInlineMarkdown(sb, trimmed[2..]);
                sb.Append(@"\i0\cf1\par ");
            }
            else if (trimmed.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(@"\pard\li180\sa55\sl276\slmult1\f0\fs20\cf4 [x] \cf1 ");
                AppendInlineMarkdown(sb, trimmed[6..]);
                sb.Append(@"\par ");
            }
            else if (trimmed.StartsWith("- [ ] ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\li180\sa55\sl276\slmult1\f0\fs20\cf2 [ ] \cf1 ");
                AppendInlineMarkdown(sb, trimmed[6..]);
                sb.Append(@"\par ");
            }
            else if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
            {
                sb.Append(@"\pard\li180\sa55\sl276\slmult1\f0\fs20\cf3 \u8226? \cf1 ");
                AppendInlineMarkdown(sb, trimmed[2..]);
                sb.Append(@"\par ");
            }
            else
            {
                sb.Append(@"\pard\sa70\sl276\slmult1\f0\fs20\cf1 ");
                AppendInlineMarkdown(sb, trimmed);
                sb.Append(@"\par ");
            }
        }

        if (inCodeBlock && codeBuffer.Count > 0)
        {
            FlushCodeBlockRtf(sb, codeLang, codeBuffer);
        }

        sb.Append('}');
        return sb.ToString();
    }

    private static void FlushCodeBlockRtf(StringBuilder sb, string lang, IReadOnlyList<string> lines)
    {
        if (!string.IsNullOrWhiteSpace(lang))
        {
            sb.Append(@"\pard\sb60\sa20\li180\f1\fs17\cf2 ");
            AppendEscapedText(sb, $"[{lang}]");
            sb.Append(@"\par ");
        }

        foreach (var codeLine in lines)
        {
            sb.Append(@"\pard\li180\sa20\f1\fs19\highlight6 ");
            AppendSyntaxLine(sb, codeLine);
            sb.Append(@"\highlight0\par ");
        }

        sb.Append(@"\pard\fs10\par\f0\fs20\cf1 ");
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
                    sb.Append(@"\f1\fs19\cf3 ");
                    AppendEscapedText(sb, text[(i + 1)..end]);
                    sb.Append(@"\cf1\f0\fs20 ");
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

    private static readonly HashSet<string> CodeKeywords = new(StringComparer.Ordinal)
    {
        "using", "namespace", "public", "private", "protected", "internal", "sealed", "abstract",
        "class", "interface", "record", "struct", "enum", "void", "async", "await", "return",
        "var", "if", "else", "for", "foreach", "while", "switch", "case", "new", "try", "catch",
        "finally", "throw", "true", "false", "null", "import", "from", "export", "const", "let",
        "function", "def", "yield", "override", "virtual", "static", "readonly"
    };

    public static string RenderSyntaxRtf(IReadOnlyList<string> lines, MicaPalette palette)
    {
        var sb = new StringBuilder();
        sb.Append(@"{\rtf1\ansi\deff0");
        sb.Append(@"{\fonttbl{\f0 Consolas;}}");
        sb.Append("{\\colortbl;");
        AppendRtfColor(sb, palette.Text);    // \cf1 code
        AppendRtfColor(sb, palette.Muted);   // \cf2 line numbers
        AppendRtfColor(sb, palette.Accent);  // \cf3 keywords
        AppendRtfColor(sb, palette.Success); // \cf4 comments
        AppendRtfColor(sb, palette.Warning); // \cf5 strings
        sb.Append('}');
        sb.Append(@"\viewkind4\uc1\pard\f0\fs18\cf1 ");

        for (var lineIdx = 0; lineIdx < lines.Count; lineIdx++)
        {
            sb.Append(@"\cf2 ");
            AppendEscapedText(sb, $"{lineIdx + 1,4} | ");
            AppendSyntaxLine(sb, lines[lineIdx]);
            sb.Append(@"\par ");
        }

        sb.Append('}');
        return sb.ToString();
    }

    private static void AppendSyntaxLine(StringBuilder sb, string line)
    {
        var i = 0;
        while (i < line.Length)
        {
            if (i + 1 < line.Length && line[i] == '/' && line[i + 1] == '/')
            {
                sb.Append(@"\cf4\i ");
                AppendEscapedText(sb, line[i..]);
                sb.Append(@"\i0 ");
                break;
            }

            if (line[i] == '"')
            {
                var end = i + 1;
                while (end < line.Length)
                {
                    if (line[end] == '"' && line[end - 1] != '\\')
                    {
                        end++;
                        break;
                    }

                    end++;
                }

                sb.Append(@"\cf5 ");
                AppendEscapedText(sb, line[i..end]);
                i = end;
                continue;
            }

            if (char.IsLetter(line[i]) || line[i] == '_')
            {
                var end = i + 1;
                while (end < line.Length && (char.IsLetterOrDigit(line[end]) || line[end] == '_'))
                {
                    end++;
                }

                var word = line[i..end];
                if (CodeKeywords.Contains(word))
                {
                    sb.Append(@"\cf3\b ");
                    AppendEscapedText(sb, word);
                    sb.Append(@"\b0 ");
                }
                else
                {
                    sb.Append(@"\cf1 ");
                    AppendEscapedText(sb, word);
                }

                i = end;
                continue;
            }

            sb.Append(@"\cf1 ");
            AppendEscapedChar(sb, line[i]);
            i++;
        }
    }

    private static void AppendRtfColor(StringBuilder sb, Color c)
        => sb.Append(@"\red").Append(c.R).Append(@"\green").Append(c.G).Append(@"\blue").Append(c.B).Append(';');
}
