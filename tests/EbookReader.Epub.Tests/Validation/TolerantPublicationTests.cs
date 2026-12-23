using System.Text;
using EbookReader.Domain.Books;
using EbookReader.Domain.Content;
using EbookReader.Domain.Navigation;
using EbookReader.Epub.Resources;
using EbookReader.Epub.Tests.Container;
using EbookReader.Epub.Tests.Package;
using EbookReader.Epub.Validation;

namespace EbookReader.Epub.Tests.Validation;

/// <summary>A book is rejected only when nothing readable can be extracted; everything else is shown.</summary>
public sealed class TolerantPublicationTests
{
    private const string Aes = "http://www.w3.org/2001/04/xmlenc#aes256-cbc";

    private const string TwoChapterManifest =
        "<item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\" />" +
        "<item id=\"c1\" href=\"Text/ch1.xhtml\" media-type=\"application/xhtml+xml\" />" +
        "<item id=\"c2\" href=\"Text/ch2.xhtml\" media-type=\"application/xhtml+xml\" />";

    private const string TwoChapterSpine = "<itemref idref=\"c1\" /><itemref idref=\"c2\" />";

    // ---- container ----

    [Theory]
    [InlineData("application/epub+zip\n", true, false)]
    [InlineData("text/plain", true, false)]
    [InlineData("application/epub+zip", false, false)]
    [InlineData("application/epub+zip", true, true)]
    public void MimeTypeDefectsAreOnlyAWarning(string mimeType, bool first, bool compressed)
    {
        using MemoryStream stream = EpubFixtureFactory.CreateValid(
            mimeTypeContent: mimeType,
            mimeTypeFirst: first,
            compressMimeType: compressed,
            packageContent: Package(),
            additionalEntries: DefaultEntries());

        AssertReadable(stream, EpubDiagnosticCodes.FormalDefectsIgnored, EpubDiagnosticSeverity.Warning);
    }

    [Fact]
    public void WrongRootfilePathFallsBackToTheOnlyPackageInTheArchive()
    {
        using MemoryStream stream = EpubFixtureFactory.CreateValid(
            containerXml: EpubFixtureFactory.CreateContainerXml("OPS/other.opf"),
            packageContent: Package(),
            additionalEntries: DefaultEntries());

        EpubValidationResult result = AssertReadable(
            stream, EpubDiagnosticCodes.FormalDefectsIgnored, EpubDiagnosticSeverity.Warning);

        Assert.Equal("Titolo di prova", result.Book!.Metadata.Title);
        Assert.Single(result.Book.TableOfContents.Items);
    }

    // ---- package ----

    [Theory]
    [InlineData("missing title", "<dc:identifier id=\"book-id\">x</dc:identifier><dc:language>it</dc:language>", "Titolo sconosciuto")]
    [InlineData("missing language", "<dc:identifier id=\"book-id\">x</dc:identifier><dc:title>T</dc:title>", "T")]
    [InlineData("missing identifier", "<dc:title>T</dc:title><dc:language>it</dc:language>", "T")]
    [InlineData("undeclared entity", "<dc:title>Uno & due</dc:title>", "Uno & due")]
    public void IncompleteMetadataStillOpensTheBook(string reason, string metadata, string expectedTitle)
    {
        Assert.NotEmpty(reason);
        string package = OpfFixtureFactory.CreateEpub3Package(
            metadata, TwoChapterManifest, TwoChapterSpine);

        EpubValidationResult first = Validate(package);
        EpubValidationResult second = Validate(package);

        Assert.Equal(expectedTitle, first.Book!.Metadata.Title);
        Assert.Equal(["One", "Two"], first.Book.ReadingOrder.Select(section => section.Title));
        Assert.Equal(first.Book.Id, second.Book!.Id);
        Assert.Equal([EpubDiagnosticCodes.FormalDefectsIgnored], Codes(first));
    }

    [Theory]
    [InlineData("<item id=\"bad\" media-type=\"text/css\" />")]
    [InlineData("<item id=\"c1\" href=\"other.css\" media-type=\"text/css\" />")]
    [InlineData("<item id=\"again\" href=\"Text/ch1.xhtml\" media-type=\"application/xhtml+xml\" />")]
    [InlineData("<item id=\"out\" href=\"../../../x.css\" media-type=\"text/css\" />")]
    [InlineData("<item id=\"js\" href=\"javascript:alert(1)\" media-type=\"text/css\" />")]
    [InlineData("<item id=\"f\" href=\"f.css\" media-type=\"text/css\" fallback=\"nope\" />")]
    public void OneBadManifestItemDoesNotHideTheOthers(string item)
    {
        EpubValidationResult result = Validate(Package(TwoChapterManifest + item));

        Assert.Equal(["One", "Two"], result.Book!.ReadingOrder.Select(section => section.Title));
        Assert.Contains(EpubDiagnosticCodes.FormalDefectsIgnored, Codes(result));
    }

    [Theory]
    [InlineData("<itemref idref=\"c1\" /><itemref idref=\"nope\" /><itemref idref=\"c2\" />")]
    [InlineData("<itemref idref=\"c1\" linear=\"boh\" /><itemref idref=\"c2\" />")]
    [InlineData("<itemref idref=\"c1\" linear=\"no\" /><itemref idref=\"c2\" linear=\"no\" />")]
    [InlineData("")]
    public void DefectiveSpineKeepsEveryUsableChapter(string spine)
    {
        EpubValidationResult result = Validate(Package(spine: spine));

        Assert.Equal(["One", "Two"], result.Book!.ReadingOrder.Select(section => section.Title));
        Assert.All(result.Book.ReadingOrder, section => Assert.Equal(ReadingSectionRole.Primary, section.Role));
    }

    [Fact]
    public void ReconstructedOrderIsNaturalAndIgnoresPlatformMetadata()
    {
        using MemoryStream stream = EpubFixtureFactory.CreateValid(
            packageContent: "not xml",
            additionalEntries:
            [
                ("EPUB/ch10.xhtml", Chapter("Ten")),
                ("EPUB/ch2.xhtml", Chapter("Two")),
                ("__MACOSX/EPUB/ch1.xhtml", Chapter("Junk")),
            ]);

        EpubValidationResult result = Validate(stream);

        Assert.Equal(["Two", "Ten"], result.Book!.ReadingOrder.Select(section => section.Title));
        Assert.Contains(EpubDiagnosticCodes.PackageReconstructed, Codes(result));
    }

    // ---- content ----

    [Fact]
    public void MissingChapterLeavesANoticeInItsPlace()
    {
        EpubValidationResult result = Validate(Package(), secondChapter: null);

        Assert.Equal(2, result.Book!.ReadingOrder.Count);
        Assert.Equal("[Capitolo non disponibile]", Assert.Single(Texts(result.Book.ReadingOrder[1])));
        EpubDiagnostic diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(EpubDiagnosticCodes.PrimaryContentUnavailable, diagnostic.Code);
        Assert.Equal(EpubDiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("1 capitoli su 2", diagnostic.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("application/xml")]
    [InlineData("application/octet-stream")]
    public void WrongChapterMediaTypeIsShown(string mediaType)
    {
        using MemoryStream stream = ValidationFixtureFactory.Create(chapterMediaType: mediaType);

        Assert.Equal(["One", "Hello world."], Texts(Validate(stream).Book!.ReadingOrder[0]));
    }

    [Fact]
    public void ImageUsedAsPageIsShownAsImage()
    {
        EpubValidationResult result = Validate(Package(
            TwoChapterManifest + "<item id=\"cover\" href=\"cover.png\" media-type=\"image/png\" />",
            "<itemref idref=\"cover\" />" + TwoChapterSpine),
            extra: ("EPUB/cover.png", "png"));

        Assert.IsType<ImageBlock>(Assert.Single(result.Book!.ReadingOrder[0].Blocks));
        Assert.Equal(3, result.Book.ReadingOrder.Count);
    }

    [Theory]
    [InlineData("windows-1252", "Perché è così", 0)]
    [InlineData("utf-8", "Perché è così", 1)]
    public void LegacyEncodingIsDecoded(string declared, string text, int expectedDiagnostics)
    {
        byte[] chapter = Encoding.Latin1.GetBytes(
            $"<?xml version=\"1.0\" encoding=\"{declared}\"?>{Chapter("One", $"<p>{text}</p>")}");

        EpubValidationResult result = ValidateBinaryChapter(chapter);

        Assert.Equal(["One", text], Texts(result.Book!.ReadingOrder[0]));
        Assert.Equal(expectedDiagnostics, result.Diagnostics.Count);
    }

    [Fact]
    public void BinaryChapterIsNeverShownAsText()
    {
        byte[] noise = Enumerable.Range(0, 4_000).Select(index => (byte)(index * 7 % 251)).ToArray();

        EpubValidationResult result = ValidateBinaryChapter(noise);

        Assert.Equal(EpubValidationStatus.Invalid, result.Status);
        Assert.Null(result.Book);
    }

    [Fact]
    public void ExcessiveNestingFallsBackToPlainText()
    {
        string nested = string.Concat(Enumerable.Repeat("<div>", 400)) + "<p>Dentro <b>tutto</b>.</p>" +
            string.Concat(Enumerable.Repeat("</div>", 400));

        EpubValidationResult result = Validate(Package(), firstChapter: Chapter("One", nested + "<p>Fine.</p>"));

        Assert.Equal(["One", "Dentro tutto.", "Fine."], Texts(result.Book!.ReadingOrder[0]));
        Assert.Contains(EpubDiagnosticCodes.ContentPartiallyRecovered, Codes(result));
    }

    // ---- protection ----

    [Fact]
    public void EncryptedChapterIsReplacedWhileTheRestIsReadable()
    {
        EpubValidationResult result = Validate(
            Package(),
            secondChapter: Chapter("Two", "<p>SEGRETO</p>"),
            encryption: ValidationFixtureFactory.EncryptionXml("EPUB/Text/ch2.xhtml", Aes));

        Assert.Equal(["[Capitolo non disponibile]"], Texts(result.Book!.ReadingOrder[1]));
        Assert.Equal(
            [EpubDiagnosticCodes.EncryptedResourcesNotRead, EpubDiagnosticCodes.PrimaryContentUnavailable],
            Codes(result));
    }

    [Fact]
    public void EncryptedImageIsReplacedByText()
    {
        EpubValidationResult result = Validate(
            Package(TwoChapterManifest + "<item id=\"i\" href=\"i.png\" media-type=\"image/png\" />"),
            firstChapter: Chapter("One", "<img src=\"../i.png\" alt=\"Mappa\"/>"),
            encryption: ValidationFixtureFactory.EncryptionXml("EPUB/i.png", Aes),
            extra: ("EPUB/i.png", "cipher"));

        Assert.Equal(["One", "[Immagine non disponibile: Mappa]"], Texts(result.Book!.ReadingOrder[0]));
    }

    [Theory]
    [InlineData("application/x-font-ttf")]
    [InlineData("application/x-font-otf")]
    [InlineData("application/font-woff")]
    [InlineData("application/octet-stream")]
    public void ObfuscatedFontNeverBlocksReading(string mediaType)
    {
        using MemoryStream stream = ValidationFixtureFactory.Create(
            encryptionXml: ValidationFixtureFactory.EncryptionXml(ValidationFixtureFactory.FontPath),
            includeFontFile: true,
            declareFont: true,
            fontMediaType: mediaType);

        Assert.Equal([EpubDiagnosticCodes.FontObfuscationPresent], Codes(Validate(stream)));
    }

    // ---- navigation ----

    [Theory]
    [InlineData("<nav epub:type=\"toc\"><p>x</p><ol><li><a href=\"Text/ch1.xhtml\">Uno</a></li><li><a href=\"Text/ch2.xhtml\">Due</a></li></ol></nav>")]
    [InlineData("<nav epub:type=\"toc\"><ol><li><a href=\"Text/ch1.xhtml\">Uno</a></li><li><a href=\"https://example.org/\">Sito</a></li><li><a href=\"Text/ch2.xhtml\">Due</a></li></ol></nav>")]
    [InlineData("<nav epub:type=\"toc\"><ol><li><a href=\"Text/ch1.xhtml\">Uno</a></li><li><a href=\"Text/ch2.xhtml\">Due</a></li></ol></nav><nav epub:type=\"landmarks\"><ol><li><a epub:type=\"cover\" href=\"cover.jpg\">C</a></li></ol></nav>")]
    [InlineData("<nav epub:type=\"toc\"><ol><li><a href=\"Text/ch1.xhtml\">Uno</a><li><a href=\"Text/ch2.xhtml\">Due</a></ol></nav>")]
    [InlineData("<nav><ul><li><a href=\"Text/ch1.xhtml\">Uno</a></li><li><a href=\"Text/ch2.xhtml\">Due</a></li></ul></nav>")]
    public void DefectiveNavigationKeepsUsableEntries(string nav)
    {
        EpubValidationResult result = Validate(Package(), navigation: Navigation(nav));

        Assert.Equal(["Uno", "Due"], result.Book!.TableOfContents.Items.Select(item => item.Label));
        Assert.Equal([EpubDiagnosticCodes.NavigationRepaired], Codes(result));
    }

    [Fact]
    public void ChildrenOfAnUnusableEntryAreKept()
    {
        EpubValidationResult result = Validate(Package(), navigation: Navigation(
            "<nav epub:type=\"toc\"><ol><li><span></span><ol><li><a href=\"Text/ch1.xhtml\">Uno</a></li></ol></li></ol></nav>"));

        Assert.Equal("Uno", Assert.Single(result.Book!.TableOfContents.Items).Label);
    }

    [Fact]
    public void UnusableNavFallsBackToNcx()
    {
        const string ncx = """
            <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/"><navMap>
              <navPoint><navLabel><text>Uno & mezzo</text></navLabel><content src="Text/ch1.xhtml"/>
                <navPoint><navLabel><text>Due</text></navLabel><content src="Text/ch2.xhtml"/></navPoint>
              </navPoint></navMap></ncx>
            """;

        EpubValidationResult result = Validate(
            Package(TwoChapterManifest + "<item id=\"ncx\" href=\"toc.ncx\" media-type=\"application/x-dtbncx+xml\" />"),
            navigation: Navigation("<p>vuoto</p>"),
            extra: ("EPUB/toc.ncx", ncx));

        NavigationItem item = Assert.Single(result.Book!.TableOfContents.Items);
        Assert.Equal("Uno & mezzo", item.Label);
        Assert.Equal("Due", Assert.Single(item.Children).Label);
        Assert.Equal([EpubDiagnosticCodes.NavigationRepaired], Codes(result));
    }

    // ---- images of a tolerantly opened book ----

    [Fact]
    public void ImageBytesAreReadableFromAFormallyDefectiveBook()
    {
        byte[] png = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        string path = Path.Combine(Path.GetTempPath(), $"ereader-{Guid.NewGuid():N}.epub");
        try
        {
            using (MemoryStream stream = EpubFixtureFactory.CreateValid(
                       mimeTypeContent: "wrong",
                       packageContent: Package(),
                       additionalEntries: [.. DefaultEntries(Chapter("One", "<img src=\"../i.png\" alt=\"A\"/>"))],
                       additionalBinaryEntries: [("EPUB/i.png", png)]))
            {
                File.WriteAllBytes(path, stream.ToArray());
            }

            Book book = EpubPublicationValidator.Validate(path).Book!;
            ImageBlock image = Assert.Single(book.ReadingOrder[0].Blocks.OfType<ImageBlock>());

            Assert.Equal(png, EpubImageResourceReader.Read(path, image.ResourceId).Data.ToArray());
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string Package(string manifest = TwoChapterManifest, string spine = TwoChapterSpine) =>
        OpfFixtureFactory.CreateEpub3Package(manifest: manifest, spine: spine);

    private static string Chapter(string title, string body = "") =>
        $"<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>{title}</title></head><body><h1 id=\"start\">{title}</h1>{body}</body></html>";

    private static string Navigation(string body) =>
        $"<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\"><head><title>N</title></head><body>{body}</body></html>";

    private static List<(string Path, string Content)> DefaultEntries(
        string? firstChapter = null,
        string? secondChapter = "",
        string? navigation = null)
    {
        List<(string, string)> entries =
        [
            ("EPUB/nav.xhtml", navigation ?? Navigation("<nav epub:type=\"toc\"><ol><li><a href=\"Text/ch1.xhtml\">One</a></li></ol></nav>")),
            ("EPUB/Text/ch1.xhtml", firstChapter ?? Chapter("One")),
        ];
        if (secondChapter is not null)
        {
            entries.Add(("EPUB/Text/ch2.xhtml", secondChapter.Length == 0 ? Chapter("Two") : secondChapter));
        }

        return entries;
    }

    private static EpubValidationResult Validate(
        string package,
        string? firstChapter = null,
        string? secondChapter = "",
        string? navigation = null,
        string? encryption = null,
        (string Path, string Content)? extra = null)
    {
        List<(string Path, string Content)> entries = DefaultEntries(firstChapter, secondChapter, navigation);
        if (encryption is not null)
        {
            entries.Add(("META-INF/encryption.xml", encryption));
        }

        if (extra is not null)
        {
            entries.Add(extra.Value);
        }

        using MemoryStream stream = EpubFixtureFactory.CreateValid(packageContent: package, additionalEntries: entries);
        return Validate(stream);
    }

    private static EpubValidationResult Validate(Stream stream)
    {
        EpubValidationResult result = EpubPublicationValidator.Validate(stream, leaveOpen: true);
        Assert.Equal(EpubValidationStatus.Valid, result.Status);
        return result;
    }

    private static EpubValidationResult ValidateBinaryChapter(byte[] chapter)
    {
        using MemoryStream stream = EpubFixtureFactory.CreateValid(
            packageContent: Package(
                "<item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\" />" +
                "<item id=\"c1\" href=\"Text/ch1.xhtml\" media-type=\"application/xhtml+xml\" />",
                "<itemref idref=\"c1\" />"),
            additionalEntries: [("EPUB/nav.xhtml", Navigation("<nav epub:type=\"toc\"><ol><li><a href=\"Text/ch1.xhtml\">One</a></li></ol></nav>"))],
            additionalBinaryEntries: [("EPUB/Text/ch1.xhtml", chapter)]);
        return EpubPublicationValidator.Validate(stream, leaveOpen: true);
    }

    private static EpubValidationResult AssertReadable(Stream stream, string code, EpubDiagnosticSeverity severity)
    {
        EpubValidationResult result = Validate(stream);
        EpubDiagnostic diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(code, diagnostic.Code);
        Assert.Equal(severity, diagnostic.Severity);
        return result;
    }

    private static string[] Codes(EpubValidationResult result) =>
        result.Diagnostics.Select(diagnostic => diagnostic.Code).ToArray();

    private static string[] Texts(ReadingSection section) =>
        section.Blocks.Select(ContentText.GetPlainText).ToArray();
}
