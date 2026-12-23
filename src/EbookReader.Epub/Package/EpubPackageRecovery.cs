using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using EbookReader.Epub.Container;
using EbookReader.Epub.Content;
using EbookReader.Epub.Validation;

namespace EbookReader.Epub.Package;

/// <summary>
/// Second-chance OPF reading, used only after strict parsing failed. It keeps every usable declaration and, when
/// the package cannot give a reading order, derives one from the documents present in the archive.
/// </summary>
internal static class EpubPackageRecovery
{
    private const string XhtmlMediaType = "application/xhtml+xml";
    private const string NcxMediaType = "application/x-dtbncx+xml";
    private const string UnknownTitle = "Titolo sconosciuto";
    private const string DcNamespacePrefix = "http://purl.org/dc/elements/";

    private static readonly Dictionary<string, string> MediaTypeByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".xhtml"] = XhtmlMediaType,
        [".html"] = XhtmlMediaType,
        [".htm"] = XhtmlMediaType,
        [".ncx"] = NcxMediaType,
        [".css"] = "text/css",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".gif"] = "image/gif",
        [".webp"] = "image/webp",
        [".svg"] = "image/svg+xml",
    };

    public static EpubPackageDocument Rebuild(EpubContainer container, EpubRecoveryLog log, Exception failure)
    {
        XElement? source = LoadSource(container);
        EpubPackageMetadata metadata = ReadMetadata(container, source);

        if (source is not null && Repair(container, source, metadata) is EpubPackageDocument repaired)
        {
            log.AddFormalDefect(failure.Message);
            return repaired;
        }

        if (Synthesize(container, metadata) is EpubPackageDocument synthetic)
        {
            log.Add(
                EpubDiagnosticCodes.PackageReconstructed,
                EpubDiagnosticSeverity.Error,
                EpubDiagnosticCategory.Package,
                $"Struttura del libro non utilizzabile ({DiagnosticText.Bound(failure.Message, 300)}) I capitoli trovati nell'archivio sono mostrati in ordine di nome file: la sequenza può non essere quella originale.");
            return synthetic;
        }

        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        throw failure;
    }

    /// <summary>Makes images that exist in the archive but are missing from the manifest resolvable.</summary>
    public static EpubPackageDocument IncludeUndeclaredImages(EpubContainer container, EpubPackageDocument package)
    {
        HashSet<string> declaredPaths = package.Manifest
            .Where(item => item.LocalPath is not null)
            .Select(item => item.LocalPath!.Value)
            .ToHashSet(StringComparer.Ordinal);
        HashSet<string> ids = package.Manifest.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        List<EpubManifestItem> manifest = [.. package.Manifest];

        for (int index = 0; index < container.EntryPaths.Count; index++)
        {
            string path = container.EntryPaths[index];
            string? mediaType = MediaTypeFor(path);
            if (mediaType is null || !mediaType.StartsWith("image/", StringComparison.Ordinal) ||
                declaredPaths.Contains(path) || IsContainerMetadata(path))
            {
                continue;
            }

            string id = $"undeclared-{index + 1:D6}";
            if (ids.Add(id))
            {
                manifest.Add(LocalItem(id, path, mediaType));
            }
        }

        return manifest.Count == package.Manifest.Count
            ? package
            : new EpubPackageDocument(
                package.Path,
                package.Version,
                package.UniqueIdentifierId,
                package.Metadata,
                manifest,
                [.. package.Spine],
                package.SpineTocId,
                package.PageProgressionDirection);
    }

    public static bool IsHtmlLike(EpubManifestItem item) =>
        string.Equals(item.MediaType, XhtmlMediaType, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(item.MediaType, "text/html", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(item.MediaType, "text/x-oeb1-document", StringComparison.OrdinalIgnoreCase) ||
        (item.LocalPath is not null && MediaTypeFor(item.LocalPath.Value) == XhtmlMediaType);

    private static XElement? LoadSource(EpubContainer container)
    {
        if (container.RootFiles.Count == 0)
        {
            return null;
        }

        TolerantText source;
        try
        {
            using Stream stream = container.OpenDefaultPackageDocument();
            source = TolerantText.Read(stream, EpubPackageLimits.MaxPackageDocumentBytes);
        }
        catch (EpubContainerException)
        {
            return null;
        }

        if (source.IsBinary)
        {
            return null;
        }

        XmlReaderSettings settings = new()
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersInDocument = EpubPackageLimits.MaxPackageDocumentBytes,
        };

        try
        {
            using StringReader text = new(source.Text);
            using XmlReader reader = XmlReader.Create(text, settings);
            return XDocument.Load(reader, LoadOptions.None).Root;
        }
        catch (XmlException)
        {
            // Unescaped ampersands, truncated files...
            return TolerantMarkupReader.Read(source.Text);
        }
    }

    private static EpubPackageMetadata ReadMetadata(EpubContainer container, XElement? source)
    {
        List<EpubDublinCoreMetadata> values = [];
        foreach (XElement element in (source?.Descendants() ?? [])
                     .Where(element => element.Name.NamespaceName == "dc" ||
                         element.Name.NamespaceName.StartsWith(DcNamespacePrefix, StringComparison.OrdinalIgnoreCase))
                     .Take(EpubPackageLimits.MaxMetadataEntries))
        {
            string value = string.Join(' ', element.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (value.Length > 0)
            {
                values.Add(new EpubDublinCoreMetadata(
                    element.Name.LocalName.ToLowerInvariant(),
                    value,
                    Attribute(element, "id"),
                    Attribute(element, "lang"),
                    Attribute(element, "role"),
                    Attribute(element, "file-as"),
                    Attribute(element, "scheme")));
            }
        }

        if (!values.Exists(value => value.Name == "title"))
        {
            values.Add(new EpubDublinCoreMetadata("title", UnknownTitle, null, null, null, null, null));
        }

        string? uniqueIdentifierId = source is null ? null : Attribute(PackageElement(source), "unique-identifier");
        List<EpubDublinCoreMetadata> identifiers = values.FindAll(value => value.Name == "identifier");
        string identifier =
            (identifiers.Find(value => value.Id is not null && value.Id == uniqueIdentifierId) ?? identifiers.FirstOrDefault())?.Value
            ?? FallbackIdentifier(container, values);

        return new EpubPackageMetadata(values, identifier, modified: null);
    }

    /// <summary>Stable across openings, so bookmarks and notes keep matching a book without identifier.</summary>
    private static string FallbackIdentifier(EpubContainer container, List<EpubDublinCoreMetadata> values)
    {
        string seed = string.Join('\n', container.EntryPaths.Concat(values.Select(value => value.Value)));
        return $"urn:ereader:sha256:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(seed)))}";
    }

    private static EpubPackageDocument? Repair(
        EpubContainer container,
        XElement source,
        EpubPackageMetadata metadata)
    {
        OcfPath packagePath = container.DefaultRootFile.Path;
        List<XElement> declarations = [];
        Dictionary<string, EpubManifestItem> byId = new(StringComparer.Ordinal);
        Dictionary<string, string> idByResource = new(StringComparer.Ordinal);
        Dictionary<string, string> canonicalIds = new(StringComparer.Ordinal);
        List<EpubManifestItem> manifest = [];

        foreach (XElement element in source.Descendants()
                     .Where(element => element.Name.LocalName == "item")
                     .Take(EpubPackageLimits.MaxManifestItems))
        {
            string? href = Attribute(element, "href");
            string id = Attribute(element, "id") ?? $"item-{declarations.Count + 1:D6}";
            declarations.Add(element);
            if (href is null || canonicalIds.ContainsKey(id) ||
                !TryResolve(packagePath, href, out OcfPath? localPath, out Uri? remoteUri) ||
                localPath == packagePath)
            {
                continue;
            }

            // Several ids for one resource are common: references to any of them reach the first item.
            string resource = localPath?.Value ?? remoteUri!.AbsoluteUri;
            if (idByResource.TryGetValue(resource, out string? firstId))
            {
                canonicalIds.Add(id, firstId);
                continue;
            }

            EpubManifestItem item = new(
                id,
                href,
                Attribute(element, "media-type") ?? MediaTypeFor(resource) ?? "application/octet-stream",
                localPath,
                remoteUri,
                Tokens(element),
                Attribute(element, "fallback"),
                mediaOverlayId: null);
            canonicalIds.Add(id, id);
            idByResource.Add(resource, id);
            byId.Add(id, item);
            manifest.Add(item);
        }

        for (int index = 0; index < manifest.Count; index++)
        {
            EpubManifestItem item = manifest[index];
            if (item.FallbackId is not null)
            {
                manifest[index] = new EpubManifestItem(
                    item.Id,
                    item.Href,
                    item.MediaType,
                    item.LocalPath,
                    item.RemoteUri,
                    item.Properties.ToHashSet(StringComparer.Ordinal),
                    canonicalIds.GetValueOrDefault(item.FallbackId),
                    mediaOverlayId: null);
            }
        }

        List<EpubSpineItem> spine = source.Descendants()
            .Where(element => element.Name.LocalName == "itemref")
            .Take(EpubPackageLimits.MaxSpineItems)
            .Select(element => (Element: element, Id: canonicalIds.GetValueOrDefault(Attribute(element, "idref") ?? string.Empty)))
            .Where(reference => reference.Id is not null)
            .Select(reference => new EpubSpineItem(
                reference.Id!,
                !string.Equals(Attribute(reference.Element, "linear"), "no", StringComparison.OrdinalIgnoreCase),
                Tokens(reference.Element)))
            .ToList();
        if (spine.Count == 0)
        {
            spine = manifest
                .Where(item => IsHtmlLike(item) && !item.HasProperty("nav") && item.LocalPath is not null && container.Contains(item.LocalPath))
                .Select(item => new EpubSpineItem(item.Id, true, new HashSet<string>(StringComparer.Ordinal)))
                .ToList();
        }

        if (spine.Count == 0)
        {
            return null;
        }

        if (!spine.Exists(item => item.IsLinear))
        {
            spine = spine.ConvertAll(item => new EpubSpineItem(
                item.IdRef,
                true,
                item.Properties.ToHashSet(StringComparer.Ordinal)));
        }

        XElement? spineElement = source.Descendants().FirstOrDefault(element => element.Name.LocalName == "spine");
        string? tocId = spineElement is null ? null : Attribute(spineElement, "toc");
        bool isEpub3 = manifest.Exists(item => item.HasProperty("nav")) ||
            (Attribute(PackageElement(source), "version")?.StartsWith('3') ?? false);

        return new EpubPackageDocument(
            packagePath,
            isEpub3 ? "3.0" : "2.0",
            Attribute(PackageElement(source), "unique-identifier") ?? string.Empty,
            metadata,
            manifest,
            spine,
            tocId is null ? null : canonicalIds.GetValueOrDefault(tocId),
            pageProgressionDirection: null);
    }

    private static EpubPackageDocument? Synthesize(EpubContainer container, EpubPackageMetadata metadata)
    {
        List<EpubManifestItem> manifest = [];
        List<EpubManifestItem> chapters = [];
        EpubManifestItem? ncx = null;
        bool hasNavigation = false;

        for (int index = 0; index < container.EntryPaths.Count && manifest.Count < EpubPackageLimits.MaxManifestItems; index++)
        {
            string path = container.EntryPaths[index];
            string? mediaType = MediaTypeFor(path);
            if (mediaType is null || IsContainerMetadata(path))
            {
                continue;
            }

            bool isNavigation = mediaType == XhtmlMediaType && !hasNavigation &&
                Path.GetFileNameWithoutExtension(path).ToUpperInvariant() is "NAV" or "TOC";
            EpubManifestItem item = LocalItem($"entry-{index + 1:D6}", path, mediaType, isNavigation ? "nav" : null);
            manifest.Add(item);
            hasNavigation |= isNavigation;
            if (mediaType == NcxMediaType)
            {
                ncx ??= item;
            }
            else if (mediaType == XhtmlMediaType && !isNavigation)
            {
                chapters.Add(item);
            }
        }

        if (chapters.Count == 0)
        {
            return null;
        }

        List<EpubSpineItem> spine = chapters
            .OrderBy(item => NaturalSortKey(item.LocalPath!.Value), StringComparer.Ordinal)
            .Take(EpubPackageLimits.MaxSpineItems)
            .Select(item => new EpubSpineItem(item.Id, true, new HashSet<string>(StringComparer.Ordinal)))
            .ToList();

        return new EpubPackageDocument(
            container.RootFiles.Count > 0 ? container.DefaultRootFile.Path : OcfPath.FromArchiveEntry("package.opf"),
            hasNavigation ? "3.0" : "2.0",
            string.Empty,
            metadata,
            manifest,
            spine,
            ncx?.Id,
            pageProgressionDirection: null);
    }

    private static bool TryResolve(OcfPath packagePath, string href, out OcfPath? localPath, out Uri? remoteUri)
    {
        localPath = null;
        remoteUri = null;
        if (Uri.TryCreate(href, UriKind.Absolute, out Uri? absolute))
        {
            if (absolute.Scheme != Uri.UriSchemeHttp && absolute.Scheme != Uri.UriSchemeHttps)
            {
                return false;
            }

            remoteUri = absolute;
            return true;
        }

        int suffix = href.IndexOfAny(['#', '?']);
        string path = (suffix < 0 ? href : href[..suffix]).Replace('\\', '/');
        int slash = packagePath.Value.LastIndexOf('/');
        try
        {
            localPath = OcfPath.FromContainerReference(slash < 0 ? path : $"{packagePath.Value[..slash]}/{path}");
            return true;
        }
        catch (EpubContainerException)
        {
            return false;
        }
    }

    private static EpubManifestItem LocalItem(string id, string path, string mediaType, string? property = null)
    {
        HashSet<string> properties = new(StringComparer.Ordinal);
        if (property is not null)
        {
            properties.Add(property);
        }

        return new EpubManifestItem(
            id,
            path,
            mediaType,
            OcfPath.FromArchiveEntry(path),
            remoteUri: null,
            properties,
            fallbackId: null,
            mediaOverlayId: null);
    }

    private static XElement PackageElement(XElement source) =>
        source.DescendantsAndSelf().FirstOrDefault(element => element.Name.LocalName == "package") ?? source;

    private static HashSet<string> Tokens(XElement element) =>
        (Attribute(element, "properties") ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .ToHashSet(StringComparer.Ordinal);

    private static string? Attribute(XElement element, string localName)
    {
        string? value = element.Attributes()
            .FirstOrDefault(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.LocalName == localName)
            ?.Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static string? MediaTypeFor(string path) =>
        MediaTypeByExtension.GetValueOrDefault(Path.GetExtension(path));

    private static bool IsContainerMetadata(string path) =>
        path.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase);

    /// <summary>Pads digit runs so that ch2 precedes ch10.</summary>
    private static string NaturalSortKey(string path)
    {
        const int digits = 12;
        StringBuilder key = new(path.Length + digits);
        int position = 0;
        while (position < path.Length)
        {
            int end = position;
            while (end < path.Length && char.IsAsciiDigit(path[end]))
            {
                end++;
            }

            if (end == position)
            {
                key.Append(char.ToUpperInvariant(path[position++]));
                continue;
            }

            key.Append(path[position..end].PadLeft(digits, '0'));
            position = end;
        }

        return key.ToString();
    }
}
