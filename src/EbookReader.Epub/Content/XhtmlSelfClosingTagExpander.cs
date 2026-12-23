using System.Text;

namespace EbookReader.Epub.Content;

/// <summary>
/// Rewrites XML self-closing tags (<c>&lt;a id="x"/&gt;</c>) as explicit start/end pairs. Content Documents are
/// XHTML but are parsed with HTML5 rules, which ignore the trailing slash on non-void elements and would
/// otherwise let the element swallow the content that follows it.
/// </summary>
internal static class XhtmlSelfClosingTagExpander
{
    private static readonly HashSet<string> VoidElementNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param",
        "source", "track", "wbr",
    };

    private static readonly HashSet<string> RawTextElementNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "textarea", "title",
    };

    public static string Expand(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Contains("/>", StringComparison.Ordinal))
        {
            return source;
        }

        StringBuilder result = new(source.Length + 256);
        int copied = 0;
        int position = 0;

        while (position < source.Length)
        {
            int start = source.IndexOf('<', position);
            if (start < 0 || start + 1 >= source.Length)
            {
                break;
            }

            char next = source[start + 1];
            if (next is '!' or '?' or '/')
            {
                position = SkipNonStartTag(source, start);
                if (position < 0)
                {
                    break;
                }

                continue;
            }

            if (!char.IsAsciiLetter(next))
            {
                position = start + 1;
                continue;
            }

            int nameEnd = start + 1;
            while (nameEnd < source.Length && source[nameEnd] is not ('>' or '/') && !char.IsWhiteSpace(source[nameEnd]))
            {
                nameEnd++;
            }

            int tagEnd = FindTagEnd(source, nameEnd, out bool isSelfClosing);
            if (tagEnd < 0)
            {
                break;
            }

            string name = source[(start + 1)..nameEnd];
            position = tagEnd + 1;

            if (isSelfClosing)
            {
                if (!VoidElementNames.Contains(name))
                {
                    result.Append(source, copied, tagEnd - 1 - copied).Append("></").Append(name).Append('>');
                    copied = position;
                }
            }
            else if (RawTextElementNames.Contains(name))
            {
                position = source.IndexOf($"</{name}", position, StringComparison.OrdinalIgnoreCase);
                if (position < 0)
                {
                    break;
                }
            }
        }

        return copied == 0
            ? source
            : result.Append(source, copied, source.Length - copied).ToString();
    }

    private static int SkipNonStartTag(string source, int start)
    {
        string terminator = ">";
        if (string.CompareOrdinal(source, start, "<!--", 0, 4) == 0)
        {
            terminator = "-->";
        }
        else if (string.CompareOrdinal(source, start, "<![CDATA[", 0, 9) == 0)
        {
            terminator = "]]>";
        }
        else if (source[start + 1] == '?')
        {
            terminator = "?>";
        }

        int end = source.IndexOf(terminator, start + 2, StringComparison.Ordinal);
        return end < 0 ? -1 : end + terminator.Length;
    }

    private static int FindTagEnd(string source, int position, out bool isSelfClosing)
    {
        isSelfClosing = false;
        int nameEnd = position;

        while (position < source.Length)
        {
            char character = source[position];
            if (character == '>')
            {
                isSelfClosing = position > nameEnd && source[position - 1] == '/';
                return position;
            }

            position++;
            if (character != '=')
            {
                continue;
            }

            while (position < source.Length && char.IsWhiteSpace(source[position]))
            {
                position++;
            }

            if (position >= source.Length)
            {
                break;
            }

            if (source[position] is '"' or '\'')
            {
                int closingQuote = source.IndexOf(source[position], position + 1);
                if (closingQuote < 0)
                {
                    break;
                }

                position = closingQuote + 1;
                continue;
            }

            // In an unquoted value the slash belongs to the value: <a href=foo/> is not self-closing.
            while (position < source.Length && source[position] != '>' && !char.IsWhiteSpace(source[position]))
            {
                position++;
            }

            if (position < source.Length && source[position] == '>')
            {
                return position;
            }
        }

        return -1;
    }
}
