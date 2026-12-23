using System.Text;
using AngleSharp.Dom;

namespace EbookReader.Epub.Content;

/// <summary>
/// Extracts paragraphs without structure or links from a document that exceeds the structured conversion limits.
/// The walk is iterative and bounded, so nesting depth and size cannot be abused.
/// </summary>
internal static class PlainTextFallback
{
    private static readonly HashSet<string> SkippedElements = new(StringComparer.Ordinal)
    {
        "form", "nav", "script", "style", "template",
    };

    private static readonly HashSet<string> InlineElements = new(StringComparer.Ordinal)
    {
        "a", "abbr", "acronym", "b", "bdi", "bdo", "big", "cite", "code", "del", "dfn", "em", "font", "i", "ins",
        "kbd", "mark", "q", "ruby", "s", "samp", "small", "span", "strike", "strong", "sub", "sup", "time", "tt",
        "u", "var", "wbr",
    };

    public static List<string> Extract(IElement body, int maximumParagraphs, out bool isTruncated)
    {
        List<string> paragraphs = [];
        StringBuilder current = new();
        Stack<(INode Node, int NextChild)> stack = new();
        stack.Push((body, 0));
        isTruncated = false;

        while (stack.Count > 0)
        {
            (INode node, int nextChild) = stack.Pop();
            if (nextChild >= node.ChildNodes.Length)
            {
                if (IsBoundary(node))
                {
                    Flush(current, paragraphs);
                }

                continue;
            }

            if (paragraphs.Count >= maximumParagraphs)
            {
                isTruncated = true;
                return paragraphs;
            }

            stack.Push((node, nextChild + 1));
            INode child = node.ChildNodes[nextChild];
            if (child is IText text)
            {
                Append(current, text.Data);
            }
            else if (child is IElement element && !SkippedElements.Contains(element.LocalName))
            {
                if (IsBoundary(element))
                {
                    Flush(current, paragraphs);
                }

                stack.Push((element, 0));
            }
        }

        Flush(current, paragraphs);
        return paragraphs;
    }

    private static bool IsBoundary(INode node) =>
        node is IElement element && !InlineElements.Contains(element.LocalName);

    private static void Append(StringBuilder target, string text)
    {
        foreach (char character in text)
        {
            if (!char.IsWhiteSpace(character))
            {
                target.Append(character);
            }
            else if (target.Length > 0 && target[^1] != ' ')
            {
                target.Append(' ');
            }
        }
    }

    private static void Flush(StringBuilder current, List<string> paragraphs)
    {
        string paragraph = current.ToString().TrimEnd();
        current.Clear();
        if (paragraph.Length > 0)
        {
            paragraphs.Add(paragraph);
        }
    }
}
