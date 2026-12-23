using System.Xml.Linq;
using EbookReader.Epub.Container;
using EbookReader.Epub.Content;
using EbookReader.Epub.Package;
using EbookReader.Epub.Validation;

namespace EbookReader.Epub.Navigation;

/// <summary>
/// Operational table-of-contents reading. When the strict reader rejects the navigation resource, every usable entry
/// is still collected, first from the EPUB 3 nav and then from an NCX.
/// </summary>
internal static class EpubNavigationRecovery
{
    private static readonly char[] TokenSeparators = [' ', '\t', '\r', '\n', '\f'];

    public static EpubNavigationDocument? Read(
        EpubContainer container,
        EpubPackageDocument package,
        EpubRecoveryLog log)
    {
        string failure;
        try
        {
            return EpubNavigationReader.Read(container, package);
        }
        catch (EpubNavigationException exception)
        {
            failure = exception.Message;
        }
        catch (EpubContainerException exception)
        {
            failure = exception.Message;
        }

        foreach ((EpubManifestItem item, bool isNcx) in Candidates(package))
        {
            Collector collector = new(item.LocalPath!);
            List<EpubNavigationNode> nodes = Collect(container, collector, isNcx);
            if (nodes.Count == 0)
            {
                continue;
            }

            string dropped = collector.DroppedCount == 0
                ? string.Empty
                : $" Voci senza titolo o destinazione valida omesse: {collector.DroppedCount}.";
            log.Add(
                EpubDiagnosticCodes.NavigationRepaired,
                EpubDiagnosticSeverity.Warning,
                EpubDiagnosticCategory.Navigation,
                $"Indice difettoso recuperato da '{item.LocalPath!.Value}': {DiagnosticText.Bound(failure, 300)}{dropped}");
            return new EpubNavigationDocument(
                isNcx ? EpubNavigationSourceKind.Epub2Ncx : EpubNavigationSourceKind.Epub3NavigationDocument,
                item.LocalPath,
                [new EpubNavigationList(EpubNavigationListKind.TableOfContents, null, nodes)]);
        }

        log.Add(
            EpubDiagnosticCodes.NavigationUnavailable,
            EpubDiagnosticSeverity.Error,
            EpubDiagnosticCategory.Navigation,
            $"Indice di navigazione non disponibile; la lettura continua senza TOC: {DiagnosticText.Bound(failure, 300)}");
        return null;
    }

    private static IEnumerable<(EpubManifestItem Item, bool IsNcx)> Candidates(EpubPackageDocument package)
    {
        foreach (EpubManifestItem item in package.Manifest.Where(item => item.LocalPath is not null && item.HasProperty("nav")))
        {
            yield return (item, false);
        }

        foreach (EpubManifestItem item in package.Manifest
                     .Where(item => item.LocalPath is not null &&
                         (item.Id == package.SpineTocId ||
                          string.Equals(item.MediaType, "application/x-dtbncx+xml", StringComparison.OrdinalIgnoreCase) ||
                          item.LocalPath.Value.EndsWith(".ncx", StringComparison.OrdinalIgnoreCase)))
                     .OrderByDescending(item => item.Id == package.SpineTocId))
        {
            yield return (item, true);
        }
    }

    private static List<EpubNavigationNode> Collect(EpubContainer container, Collector collector, bool isNcx)
    {
        TolerantText source;
        try
        {
            using Stream stream = container.OpenEntry(collector.SourcePath);
            source = TolerantText.Read(stream, EpubNavigationLimits.MaxDocumentBytes);
        }
        catch (EpubContainerException)
        {
            return [];
        }

        if (source.IsBinary)
        {
            return [];
        }

        XElement document = TolerantMarkupReader.Read(source.Text);
        if (isNcx)
        {
            return document.Descendants("navmap").FirstOrDefault() is XElement navMap
                ? collector.ReadNcxPoints(navMap, depth: 1)
                : [];
        }

        XElement[] navs = document.Descendants("nav").ToArray();
        XElement? toc = Array.Find(navs, IsTableOfContents)
            ?? Array.Find(navs, nav => nav.Attribute("type") is null);
        XElement? list = toc?.Descendants().FirstOrDefault(IsList);
        return list is null ? [] : collector.ReadList(list, depth: 1);
    }

    private static bool IsTableOfContents(XElement nav) =>
        ((string?)nav.Attribute("type") ?? string.Empty)
            .Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Contains("toc", StringComparer.Ordinal) ||
        (string?)nav.Attribute("role") == "doc-toc";

    private static bool IsList(XElement element) => element.Name.LocalName is "ol" or "ul";

    private sealed class Collector(OcfPath sourcePath)
    {
        private int _nodeCount;

        public OcfPath SourcePath { get; } = sourcePath;

        public int DroppedCount { get; private set; }

        public List<EpubNavigationNode> ReadList(XElement list, int depth)
        {
            List<EpubNavigationNode> result = [];
            foreach (XElement item in list.Elements("li"))
            {
                if (!TryEnter(depth))
                {
                    break;
                }

                XNode[] labelNodes = item.Nodes().Where(node => node is not XElement element || !IsList(element)).ToArray();
                XElement? link = labelNodes.OfType<XElement>()
                    .SelectMany(element => element.DescendantsAndSelf("a"))
                    .FirstOrDefault();
                string label = Label(link is null ? labelNodes : [link]);
                List<EpubNavigationNode> children = item.Elements()
                    .Where(IsList)
                    .SelectMany(nested => ReadList(nested, depth + 1))
                    .ToList();
                Add(result, label, (string?)link?.Attribute("href"), children);
            }

            return result;
        }

        public List<EpubNavigationNode> ReadNcxPoints(XElement parent, int depth)
        {
            List<EpubNavigationNode> result = [];
            foreach (XElement point in parent.Elements("navpoint"))
            {
                if (!TryEnter(depth))
                {
                    break;
                }

                string? source = (string?)point.Element("content")?.Attribute("src");
                Add(result, Label(point.Elements("navlabel").Take(1)), source, ReadNcxPoints(point, depth + 1));
            }

            return result;
        }

        private bool TryEnter(int depth) =>
            depth <= EpubNavigationLimits.MaxDepth && ++_nodeCount <= EpubNavigationLimits.MaxNodes;

        private void Add(
            List<EpubNavigationNode> result,
            string label,
            string? href,
            List<EpubNavigationNode> children)
        {
            EpubNavigationTarget? target = href is null ? null : TryResolve(href.Trim());
            if (label.Length == 0 && target is not null)
            {
                label = Path.GetFileNameWithoutExtension(target.LocalPath.Value);
            }

            if (label.Length == 0 || (target is null && children.Count == 0))
            {
                // An unusable parent must not take its children with it.
                DroppedCount++;
                result.AddRange(children);
                return;
            }

            result.Add(new EpubNavigationNode(label, target, new HashSet<string>(StringComparer.Ordinal), children));
        }

        private static string Label(IEnumerable<XNode> nodes)
        {
            string text = string.Join(' ', nodes.Select(node => node switch
            {
                XText value => value.Value,
                XElement element when !string.IsNullOrWhiteSpace(element.Value) => element.Value,
                XElement element => (string?)element.DescendantsAndSelf("img").FirstOrDefault()?.Attribute("alt") ?? string.Empty,
                _ => string.Empty,
            }));
            string label = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            return label.Length <= EpubNavigationLimits.MaxLabelLength
                ? label
                : label[..EpubNavigationLimits.MaxLabelLength];
        }

        private EpubNavigationTarget? TryResolve(string href)
        {
            if (href.Length == 0 || Uri.TryCreate(href, UriKind.Absolute, out _))
            {
                return null;
            }

            int hash = href.IndexOf('#');
            string path = hash < 0 ? href : href[..hash];
            string? fragment = hash < 0 || hash == href.Length - 1 ? null : Uri.UnescapeDataString(href[(hash + 1)..]);
            int query = path.IndexOf('?');
            path = (query < 0 ? path : path[..query]).Replace('\\', '/');
            if (path.Length == 0)
            {
                return new EpubNavigationTarget(href, SourcePath, fragment);
            }

            int slash = SourcePath.Value.LastIndexOf('/');
            try
            {
                return new EpubNavigationTarget(
                    href,
                    OcfPath.FromContainerReference(slash < 0 ? path : $"{SourcePath.Value[..slash]}/{path}"),
                    fragment);
            }
            catch (EpubContainerException)
            {
                return null;
            }
        }
    }
}
