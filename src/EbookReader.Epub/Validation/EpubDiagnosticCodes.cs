namespace EbookReader.Epub.Validation;

/// <summary>
/// Stable diagnostic identifiers that are not direct projections of parser error-code enums.
/// </summary>
public static class EpubDiagnosticCodes
{
    public const string RightsManagementMetadataPresent = "ER-EPUB-PROTECTION-INFO-001";
    public const string FontObfuscationPresent = "ER-EPUB-PROTECTION-INFO-002";
    public const string EncryptedResourcesNotRead = "ER-EPUB-PROTECTION-INFO-003";
    public const string UnsupportedEncryption = "ER-EPUB-PROTECTION-UNSUPPORTED-001";

    public const string ArchiveEntryIgnored = "ER-EPUB-SECURITY-ENTRY-001";
    public const string FormalDefectsIgnored = "ER-EPUB-RECOVERY-STRUCTURE-001";
    public const string PackageReconstructed = "ER-EPUB-RECOVERY-STRUCTURE-002";

    public const string NavigationUnavailable = "ER-EPUB-RECOVERY-NAVIGATION-001";
    public const string TableOfContentsDropped = "ER-EPUB-RECOVERY-NAVIGATION-002";
    public const string SupplementarySpineItemSkipped = "ER-EPUB-RECOVERY-CONTENT-001";
    public const string DuplicateAnchorIgnored = "ER-EPUB-RECOVERY-CONTENT-002";
    public const string PrimaryContentUnavailable = "ER-EPUB-RECOVERY-CONTENT-003";
    public const string ContentPartiallyRecovered = "ER-EPUB-RECOVERY-CONTENT-004";
    public const string MissingReferencedImage = "ER-EPUB-RECOVERY-RESOURCE-001";
    public const string MissingOptionalResource = "ER-EPUB-RECOVERY-RESOURCE-002";
    public const string UnavailableImageReplaced = "ER-EPUB-RECOVERY-RESOURCE-003";
    public const string BrokenInternalHyperlink = "ER-EPUB-RECOVERY-LINK-001";
    public const string UnsafeExternalHyperlinkSuppressed = "ER-EPUB-SECURITY-LINK-001";
    public const string NavigationTargetDropped = "ER-EPUB-RECOVERY-NAVIGATION-003";
    public const string NavigationRepaired = "ER-EPUB-RECOVERY-NAVIGATION-004";
}
