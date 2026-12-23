using System.Text;
using System.Text.RegularExpressions;

namespace EbookReader.Epub.Container;

/// <summary>
/// Best-effort bounded decoding of a text resource whose strict reading failed. Damaged, oversized or wrongly
/// encoded documents yield whatever text can be recovered; <see cref="IsBinary"/> marks data that is not text.
/// </summary>
internal sealed partial record TolerantText(string Text, bool IsBinary, string? Problem)
{
    private const int EncodingDeclarationSearchLength = 1024;
    private const double MaxUnreadableRatio = 0.10;

    public static TolerantText Read(Stream stream, int maximumBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using MemoryStream buffer = new();
        byte[] chunk = new byte[16 * 1024];
        string? problem = null;

        while (true)
        {
            int read;
            try
            {
                read = stream.Read(chunk, 0, chunk.Length);
            }
            catch (EpubContainerException) when (buffer.Length > 0)
            {
                problem = "file danneggiato, il testo può essere incompleto";
                break;
            }

            if (read == 0)
            {
                break;
            }

            int accepted = (int)Math.Min(read, maximumBytes - buffer.Length);
            buffer.Write(chunk, 0, accepted);
            if (accepted < read)
            {
                problem = $"file oltre {maximumBytes} byte, mostrata solo la prima parte";
                break;
            }
        }

        string decoded = Decode(buffer.ToArray(), out bool encodingRepaired);
        int unreadable = decoded.Count(IsUnreadable);
        string text = unreadable == 0
            ? decoded
            : string.Concat(decoded.Where(character => !IsForbiddenControl(character)));

        return new TolerantText(
            text,
            unreadable > decoded.Length * MaxUnreadableRatio,
            problem ?? (encodingRepaired ? "codifica dei caratteri non valida, testo decodificato per approssimazione" : null)
                ?? (unreadable > 0 ? "caratteri di controllo non ammessi rimossi" : null));
    }

    private static string Decode(byte[] bytes, out bool repaired)
    {
        repaired = false;
        if (bytes.Length >= 2)
        {
            switch (bytes[0], bytes[1])
            {
                case (0xFF, 0xFE):
                    return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
                case (0xFE, 0xFF):
                    return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
                case ((byte)'<', 0):
                    return Encoding.Unicode.GetString(bytes);
                case (0, (byte)'<'):
                    return Encoding.BigEndianUnicode.GetString(bytes);
            }
        }

        int offset = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? 3 : 0;
        try
        {
            return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true)
                .GetString(bytes, offset, bytes.Length - offset);
        }
        catch (DecoderFallbackException)
        {
            if (DeclaredEncoding(bytes) is Encoding declared)
            {
                return declared.GetString(bytes);
            }
        }

        // Undeclared or falsely declared encoding: mostly valid multi-byte text is damaged UTF-8, otherwise
        // the usual culprit is the Windows Western code page.
        repaired = true;
        string utf8 = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
        int invalid = utf8.Count(character => character == '\uFFFD');
        int validNonAscii = utf8.Count(character => character > '\u007F') - invalid;
        return validNonAscii >= invalid
            ? utf8
            : CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(bytes);
    }

    private static Encoding? DeclaredEncoding(byte[] bytes)
    {
        string prefix = Encoding.Latin1.GetString(bytes, 0, Math.Min(bytes.Length, EncodingDeclarationSearchLength));
        string name = EncodingDeclaration().Match(prefix).Groups["name"].Value;
        if (name.Length == 0 || name.StartsWith("utf", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(name) ?? Encoding.GetEncoding(name);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static bool IsUnreadable(char character) =>
        character == '\uFFFD' || (char.IsControl(character) && character is not ('\t' or '\n' or '\r'));

    private static bool IsForbiddenControl(char character) =>
        character < ' ' && character is not ('\t' or '\n' or '\r');

    [GeneratedRegex("""(?:encoding|charset)\s*=\s*["']?(?<name>[A-Za-z0-9._\-]+)""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EncodingDeclaration();
}
