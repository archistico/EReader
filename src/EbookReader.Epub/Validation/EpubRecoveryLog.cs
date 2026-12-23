namespace EbookReader.Epub.Validation;

/// <summary>
/// Collects what the tolerant reading path had to ignore or repair. Formal defects and discarded archive entries
/// are aggregated, so a systematically malformed publication produces few diagnostics.
/// </summary>
internal sealed class EpubRecoveryLog
{
    private const int MaxListedMessages = 3;
    private const int MaxMessageLength = 300;

    private readonly List<string> _formalDefects = [];
    private readonly List<string> _ignoredEntries = [];
    private readonly List<EpubDiagnostic> _diagnostics = [];

    public void AddFormalDefect(string message) => _formalDefects.Add(message);

    public void AddIgnoredEntry(string message) => _ignoredEntries.Add(message);

    public void Add(
        string code,
        EpubDiagnosticSeverity severity,
        EpubDiagnosticCategory category,
        string message) =>
        _diagnostics.Add(new EpubDiagnostic(code, severity, category, message));

    public IEnumerable<EpubDiagnostic> CreateDiagnostics()
    {
        if (_ignoredEntries.Count > 0)
        {
            yield return new EpubDiagnostic(
                EpubDiagnosticCodes.ArchiveEntryIgnored,
                EpubDiagnosticSeverity.Warning,
                EpubDiagnosticCategory.Container,
                $"Entry dell'archivio ignorate e mai aperte: {Summarize(_ignoredEntries)}");
        }

        if (_formalDefects.Count > 0)
        {
            yield return new EpubDiagnostic(
                EpubDiagnosticCodes.FormalDefectsIgnored,
                EpubDiagnosticSeverity.Warning,
                EpubDiagnosticCategory.Package,
                $"Difetti formali dell'EPUB ignorati: {Summarize(_formalDefects)}");
        }

        foreach (EpubDiagnostic diagnostic in _diagnostics)
        {
            yield return diagnostic;
        }
    }

    private static string Summarize(List<string> messages)
    {
        string listed = string.Join(
            " ",
            messages.Take(MaxListedMessages).Select(message => DiagnosticText.Bound(message, MaxMessageLength)));
        return messages.Count <= MaxListedMessages
            ? listed
            : $"{listed} (e altri {messages.Count - MaxListedMessages})";
    }
}
