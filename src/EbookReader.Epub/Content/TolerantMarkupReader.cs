using System.Xml;
using System.Xml.Linq;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace EbookReader.Epub.Content;

/// <summary>
/// Parses markup that is not well-formed XML (unescaped ampersands, undefined entities, unclosed tags) with the HTML
/// parser, which never fails, and exposes it as a neutral tree. Names are lower-case; a prefix such as <c>dc:</c> is
/// kept as the namespace of the element, attributes are known by local name only.
/// </summary>
internal static class TolerantMarkupReader
{
    /// <summary>HTML tree construction is quadratic in the number of open elements.</summary>
    private const int MaxOpenElements = 3_000;

    // Their end tags may be omitted: the parser closes them itself, so they do not accumulate.
    private static readonly HashSet<string> ImplicitlyClosedElementNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "br", "dd", "dt", "hr", "img", "input", "li", "link", "meta", "option", "p", "td", "th", "tr",
    };

    /// <returns>The document tree, empty when the markup is nested beyond any plausible document.</returns>
    public static XElement Read(string source)
    {
        ArgumentNullException.ThrowIfNull(source);
        source = XhtmlSelfClosingTagExpander.Expand(source);
        if (ExceedsOpenElementLimit(source))
        {
            return new XElement("document");
        }

        using IDocument document = new HtmlParser().ParseDocument(source);
        XElement root = new("document");
        Stack<(INode Source, XElement Target)> pending = new();
        pending.Push((document.DocumentElement, root));

        while (pending.TryPop(out (INode Source, XElement Target) current))
        {
            foreach (INode child in current.Source.ChildNodes)
            {
                if (child is IText text)
                {
                    current.Target.Add(new XText(text.Data));
                }
                else if (child is IElement element)
                {
                    XElement copy = new(ElementName(element.LocalName));
                    foreach (IAttr attribute in element.Attributes.Where(attribute =>
                                 !attribute.Name.StartsWith("xmlns", StringComparison.Ordinal)))
                    {
                        copy.SetAttributeValue(LocalName(attribute.Name), attribute.Value);
                    }

                    current.Target.Add(copy);
                    pending.Push((element, copy));
                }
            }
        }

        return root;
    }

    private static bool ExceedsOpenElementLimit(string source)
    {
        int open = 0;
        for (int start = source.IndexOf('<'); start >= 0; start = source.IndexOf('<', start + 1))
        {
            bool isEndTag = start + 1 < source.Length && source[start + 1] == '/';
            int nameStart = start + (isEndTag ? 2 : 1);
            int nameEnd = nameStart;
            while (nameEnd < source.Length && char.IsAsciiLetterOrDigit(source[nameEnd]))
            {
                nameEnd++;
            }

            if (nameEnd == nameStart || ImplicitlyClosedElementNames.Contains(source[nameStart..nameEnd]))
            {
                continue;
            }

            open = isEndTag ? Math.Max(0, open - 1) : open + 1;
            if (open > MaxOpenElements)
            {
                return true;
            }
        }

        return false;
    }

    private static XName ElementName(string name)
    {
        int colon = name.IndexOf(':');
        return colon <= 0 ? LocalName(name) : XName.Get(LocalName(name), name[..colon]);
    }

    private static string LocalName(string name)
    {
        string local = name[(name.LastIndexOf(':') + 1)..];
        return local.Length == 0 ? "unnamed" : XmlConvert.EncodeLocalName(local);
    }
}
