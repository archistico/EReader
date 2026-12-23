namespace EbookReader.Epub.Validation;

/// <summary>Bounds book-controlled text quoted by diagnostics and strips terminal control characters.</summary>
internal static class DiagnosticText
{
    public static string Bound(string value, int maximumLength)
    {
        ArgumentNullException.ThrowIfNull(value);
        string shortened = value.Length <= maximumLength ? value : value[..maximumLength] + "…";
        return string.Concat(shortened.Select(character =>
            char.IsControl(character) || char.IsSurrogate(character) ? '\uFFFD' : character));
    }
}
