using System.Collections.ObjectModel;
using EbookReader.Domain.Books;
using EbookReader.Domain.Content;
using EbookReader.Epub.Container;
using EbookReader.Epub.Content;
using EbookReader.Epub.Navigation;
using EbookReader.Epub.Package;

namespace EbookReader.Epub.Validation;

/// <summary>
/// Non-throwing facade for expected EPUB format/support failures.
/// Programmer errors and unexpected runtime failures are intentionally not swallowed.
/// </summary>
public static class EpubPublicationValidator
{
    public static EpubValidationResult Validate(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        try
        {
            EpubRecoveryLog log = new();
            using EpubContainer container = EpubContainer.OpenRecovering(filePath, log);
            return Validate(container, log);
        }
        catch (EpubContainerException exception)
        {
            return Invalid(ContainerDiagnostic(exception));
        }
    }

    public static EpubValidationResult Validate(Stream stream, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(stream);

        try
        {
            EpubRecoveryLog log = new();
            using EpubContainer container = EpubContainer.OpenRecovering(stream, leaveOpen, log);
            return Validate(container, log);
        }
        catch (EpubContainerException exception)
        {
            return Invalid(ContainerDiagnostic(exception));
        }
    }

    public static EpubValidationResult Validate(EpubContainer container)
    {
        ArgumentNullException.ThrowIfNull(container);
        return Validate(container, new EpubRecoveryLog());
    }

    /// <summary>
    /// A publication is rejected only when nothing readable can be extracted from it; every other defect becomes
    /// a diagnostic on a readable book.
    /// </summary>
    private static EpubValidationResult Validate(EpubContainer container, EpubRecoveryLog log)
    {
        List<EpubDiagnostic> diagnostics = [];
        EpubProtectionReport protection = EpubProtectionInspector.InspectRecovering(container, log);
        AddProtectionInformation(protection, diagnostics);

        EpubPackageDocument package;
        EpubBookRecoveryResult recovery;
        try
        {
            package = EpubPackageReader.ReadForRecovery(container, log);
            EpubNavigationDocument? navigation = EpubNavigationRecovery.Read(container, package, log);
            recovery = EpubBookReader.ReadRecovering(container, package, navigation, GetProtectedPaths(protection));
        }
        catch (EpubPackageException exception)
        {
            return Unreadable(protection, diagnostics, PackageDiagnostic(exception));
        }
        catch (EpubContentException exception)
        {
            return Unreadable(protection, diagnostics, ContentDiagnostic(exception));
        }
        catch (EpubContainerException exception)
        {
            return Unreadable(protection, diagnostics, ContainerDiagnostic(exception));
        }

        if (protection.HasUnsupportedEncryption)
        {
            diagnostics.Add(new EpubDiagnostic(
                EpubDiagnosticCodes.EncryptedResourcesNotRead,
                EpubDiagnosticSeverity.Warning,
                EpubDiagnosticCategory.Protection,
                "Alcune risorse sono cifrate: EReader non le decritta e mostra soltanto il contenuto in chiaro."));
        }

        // Promises about continued reading are reported only once a readable book exists.
        diagnostics.AddRange(log.CreateDiagnostics());
        AddContentRecoveryDiagnostics(recovery.Issues, diagnostics);
        AddMissingResourceDiagnostics(container, package, recovery.Book, diagnostics);

        return new EpubValidationResult(
            EpubValidationStatus.Valid,
            recovery.Book,
            protection,
            diagnostics);
    }

    private static EpubValidationResult Unreadable(
        EpubProtectionReport protection,
        List<EpubDiagnostic> diagnostics,
        EpubDiagnostic failure)
    {
        if (!protection.HasUnsupportedEncryption)
        {
            diagnostics.Add(failure);
            return new EpubValidationResult(EpubValidationStatus.Invalid, null, protection, diagnostics);
        }

        diagnostics.Add(new EpubDiagnostic(
            EpubDiagnosticCodes.UnsupportedEncryption,
            EpubDiagnosticSeverity.Error,
            EpubDiagnosticCategory.Protection,
            "L'EPUB contiene una o più risorse cifrate. EReader supporta solo EPUB senza DRM/cifratura; non viene tentata alcuna decrittazione."));
        return new EpubValidationResult(EpubValidationStatus.Unsupported, null, protection, diagnostics);
    }

    private static HashSet<string> GetProtectedPaths(EpubProtectionReport protection) =>
        protection.Resources.Select(resource => resource.Path.Value).ToHashSet(StringComparer.Ordinal);

    private static void AddContentRecoveryDiagnostics(
        ReadOnlyCollection<EpubContentRecoveryIssue> issues,
        List<EpubDiagnostic> diagnostics)
    {
        foreach (EpubContentRecoveryIssue issue in issues)
        {
            diagnostics.Add(issue.Kind switch
            {
                EpubContentRecoveryKind.SupplementarySpineItemSkipped => new EpubDiagnostic(
                    EpubDiagnosticCodes.SupplementarySpineItemSkipped,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Content,
                    issue.Message),
                EpubContentRecoveryKind.TableOfContentsDropped => new EpubDiagnostic(
                    EpubDiagnosticCodes.TableOfContentsDropped,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Navigation,
                    issue.Message),
                EpubContentRecoveryKind.InternalHyperlinkDropped => new EpubDiagnostic(
                    EpubDiagnosticCodes.BrokenInternalHyperlink,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Navigation,
                    issue.Message),
                EpubContentRecoveryKind.UnsafeExternalHyperlinkSuppressed => new EpubDiagnostic(
                    EpubDiagnosticCodes.UnsafeExternalHyperlinkSuppressed,
                    EpubDiagnosticSeverity.Warning,
                    EpubDiagnosticCategory.Navigation,
                    issue.Message),
                EpubContentRecoveryKind.NavigationTargetDropped => new EpubDiagnostic(
                    EpubDiagnosticCodes.NavigationTargetDropped,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Navigation,
                    issue.Message),
                EpubContentRecoveryKind.DuplicateAnchorIgnored => new EpubDiagnostic(
                    EpubDiagnosticCodes.DuplicateAnchorIgnored,
                    EpubDiagnosticSeverity.Warning,
                    EpubDiagnosticCategory.Content,
                    issue.Message),
                EpubContentRecoveryKind.PrimaryContentUnavailable => new EpubDiagnostic(
                    EpubDiagnosticCodes.PrimaryContentUnavailable,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Content,
                    issue.Message),
                EpubContentRecoveryKind.ContentPartiallyRecovered => new EpubDiagnostic(
                    EpubDiagnosticCodes.ContentPartiallyRecovered,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Content,
                    issue.Message),
                EpubContentRecoveryKind.UnavailableImageReplaced => new EpubDiagnostic(
                    EpubDiagnosticCodes.UnavailableImageReplaced,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Content,
                    issue.Message),
                _ => throw new ArgumentOutOfRangeException(nameof(issues), issue.Kind, "Recovery EPUB non supportata."),
            });
        }
    }

    private static void AddMissingResourceDiagnostics(
        EpubContainer container,
        EpubPackageDocument package,
        Book book,
        List<EpubDiagnostic> diagnostics)
    {
        HashSet<string> navigationResourceIds = GetNavigationResourceIds(package);
        HashSet<string> spineResourceIds = GetSpineResourceIds(package);
        HashSet<string> referencedImageIds = book.ReadingOrder
            .SelectMany(section => section.Blocks)
            .OfType<ImageBlock>()
            .Select(block => block.ResourceId.Value)
            .ToHashSet(StringComparer.Ordinal);

        foreach (EpubManifestItem item in package.Manifest)
        {
            OcfPath? localPath = item.LocalPath;
            if (localPath is null || container.Contains(localPath))
            {
                continue;
            }

            if (navigationResourceIds.Contains(item.Id) || spineResourceIds.Contains(item.Id))
            {
                continue;
            }

            if (referencedImageIds.Contains(item.Id))
            {
                diagnostics.Add(new EpubDiagnostic(
                    EpubDiagnosticCodes.MissingReferencedImage,
                    EpubDiagnosticSeverity.Error,
                    EpubDiagnosticCategory.Content,
                    $"Immagine '{localPath.Value}' mancante: il testo resta leggibile e l'immagine rimane disponibile solo come placeholder/alt text."));
                continue;
            }

            diagnostics.Add(new EpubDiagnostic(
                EpubDiagnosticCodes.MissingOptionalResource,
                EpubDiagnosticSeverity.Warning,
                EpubDiagnosticCategory.Package,
                $"Risorsa locale opzionale '{localPath.Value}' dichiarata nel manifest ma assente; EReader continua senza cercare sostituti fuori dall'EPUB o su Internet."));
        }
    }

    private static HashSet<string> GetNavigationResourceIds(EpubPackageDocument package)
    {
        HashSet<string> result = package.Manifest
            .Where(item => item.HasProperty("nav"))
            .Select(item => item.Id)
            .ToHashSet(StringComparer.Ordinal);

        if (package.SpineTocId is not null)
        {
            result.Add(package.SpineTocId);
        }

        return result;
    }

    private static HashSet<string> GetSpineResourceIds(EpubPackageDocument package)
    {
        Dictionary<string, EpubManifestItem> byId = package.Manifest.ToDictionary(item => item.Id, StringComparer.Ordinal);
        HashSet<string> result = new(StringComparer.Ordinal);

        foreach (EpubSpineItem spineItem in package.Spine)
        {
            string? currentId = spineItem.IdRef;
            while (currentId is not null && result.Add(currentId))
            {
                currentId = byId[currentId].FallbackId;
            }
        }

        return result;
    }

    private static void AddProtectionInformation(
        EpubProtectionReport protection,
        List<EpubDiagnostic> diagnostics)
    {
        if (protection.HasRightsManagementDocument)
        {
            diagnostics.Add(new EpubDiagnostic(
                EpubDiagnosticCodes.RightsManagementMetadataPresent,
                EpubDiagnosticSeverity.Information,
                EpubDiagnosticCategory.Protection,
                "META-INF/rights.xml è presente. La sua presenza da sola non implica che il contenuto sia cifrato o DRM-protetto."));
        }

        int obfuscatedFonts = protection.Resources.Count(
            resource => resource.Kind == EpubProtectionKind.FontObfuscation);
        if (obfuscatedFonts > 0)
        {
            diagnostics.Add(new EpubDiagnostic(
                EpubDiagnosticCodes.FontObfuscationPresent,
                EpubDiagnosticSeverity.Information,
                EpubDiagnosticCategory.Protection,
                $"Sono dichiarati {obfuscatedFonts} font offuscati con l'algoritmo EPUB standard. L'offuscamento dei font non viene trattato come DRM e non è necessario per il rendering testuale CLI."));
        }
    }

    private static EpubDiagnostic ContainerDiagnostic(EpubContainerException exception) =>
        new(
            EnumCode("CONTAINER", (int)exception.ErrorCode),
            EpubDiagnosticSeverity.Error,
            EpubDiagnosticCategory.Container,
            exception.Message);

    private static EpubDiagnostic PackageDiagnostic(EpubPackageException exception) =>
        new(
            EnumCode("PACKAGE", (int)exception.ErrorCode),
            EpubDiagnosticSeverity.Error,
            EpubDiagnosticCategory.Package,
            exception.Message);

    private static EpubDiagnostic ContentDiagnostic(EpubContentException exception) =>
        new(
            EnumCode("CONTENT", (int)exception.ErrorCode),
            EpubDiagnosticSeverity.Error,
            EpubDiagnosticCategory.Content,
            exception.Message);

    private static string EnumCode(string area, int value) =>
        $"ER-EPUB-{area}-{value:D3}";

    private static EpubValidationResult Invalid(EpubDiagnostic diagnostic) =>
        new(EpubValidationStatus.Invalid, null, null, [diagnostic]);
}
