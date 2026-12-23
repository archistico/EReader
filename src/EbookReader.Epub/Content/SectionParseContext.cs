using EbookReader.Domain.Reading;
using EbookReader.Epub.Validation;

namespace EbookReader.Epub.Content;

/// <summary>
/// Anchors and recovery notices collected while parsing one Content Document. They reach the book-wide view only
/// after the whole document has been parsed. In strict mode (<see cref="RecoversContent"/> false) local faults throw.
/// </summary>
internal sealed class SectionParseContext
{
    private const int MaxQuotedLength = 80;

    private readonly Dictionary<string, ReadingLocation> _anchors = new(StringComparer.Ordinal);
    private string? _firstDuplicateId;
    private int _duplicateCount;
    private string? _firstUnavailableImage;
    private int _unavailableImageCount;
    private string? _partialRecoveryReason;

    private readonly IReadOnlySet<string> _protectedPaths;

    public SectionParseContext(bool recoversContent, IReadOnlySet<string> protectedPaths)
    {
        RecoversContent = recoversContent;
        _protectedPaths = protectedPaths;
    }

    public bool RecoversContent { get; }

    public IReadOnlyDictionary<string, ReadingLocation> Anchors => _anchors;

    /// <summary>Encrypted or obfuscated resources: their bytes must never be shown as content.</summary>
    public bool IsProtected(string path) => _protectedPaths.Contains(path);

    /// <summary>Forgets a failed structured parse, whose anchors point to blocks that no longer exist.</summary>
    public void Restart()
    {
        _anchors.Clear();
        _firstDuplicateId = null;
        _duplicateCount = 0;
        _firstUnavailableImage = null;
        _unavailableImageCount = 0;
    }

    public void ReportPartialRecovery(string reason) => _partialRecoveryReason ??= reason;

    public bool TryAddAnchor(string key, ReadingLocation location) => _anchors.TryAdd(key, location);

    public void ReportDuplicateAnchor(string id)
    {
        _firstDuplicateId ??= id;
        _duplicateCount++;
    }

    public void ReportUnavailableImage(string source)
    {
        _firstUnavailableImage ??= source;
        _unavailableImageCount++;
    }

    /// <summary>One issue per kind and document, so a systematic fault cannot flood the diagnostics.</summary>
    public IEnumerable<EpubContentRecoveryIssue> CreateIssues(string sourcePath)
    {
        if (_partialRecoveryReason is not null)
        {
            yield return new EpubContentRecoveryIssue(
                EpubContentRecoveryKind.ContentPartiallyRecovered,
                $"'{sourcePath}' recuperato in parte: {_partialRecoveryReason}.");
        }

        if (_firstDuplicateId is not null)
        {
            yield return new EpubContentRecoveryIssue(
                EpubContentRecoveryKind.DuplicateAnchorIgnored,
                $"'{sourcePath}': {_duplicateCount} id duplicati ignorati (il primo è '{Quote(_firstDuplicateId)}'); i link portano alla prima occorrenza.");
        }

        if (_firstUnavailableImage is not null)
        {
            yield return new EpubContentRecoveryIssue(
                EpubContentRecoveryKind.UnavailableImageReplaced,
                $"'{sourcePath}': {_unavailableImageCount} immagini non utilizzabili sostituite da testo (la prima è '{Quote(_firstUnavailableImage)}').");
        }
    }

    private static string Quote(string value) => DiagnosticText.Bound(value, MaxQuotedLength);
}
