using EbookReader.Domain.Content;
using EbookReader.Domain.Reading;
using EbookReader.Epub.Validation;

namespace EbookReader.Epub.Tests.Validation;

/// <summary>Valid XHTML shapes and local faults that must not hide text or reject the whole publication.</summary>
public sealed class LocalFaultRecoveryTests
{
    [Theory]
    [InlineData("<title/>")]
    [InlineData("<title>T</title><script src=\"x.js\"/>")]
    [InlineData("<title>T</title><style type='text/css' />")]
    [InlineData("<title>T</title><script>if (a < b) { x = \"<i/>\"; }</script>")]
    public void SelfClosingHeadElementsDoNotSwallowTheChapter(string head)
    {
        EpubValidationResult result = Validate("<h1 id=\"start\">One</h1><p>Testo.</p>", head);

        Assert.Equal(["One", "Testo."], Texts(result));
        Assert.Empty(result.Diagnostics);
    }

    [Fact]
    public void SelfClosingPageAnchorKeepsItsOwnPositionOnly()
    {
        EpubValidationResult result = Validate(
            "<h1 id=\"start\">One</h1><p>Uno <a id=\"p1\"/>due.</p><p>Tre.</p><p><a href=\"#p1\">vai</a></p>");

        Assert.Equal(["One", "Uno due.", "Tre.", "vai"], Texts(result));
        Assert.Empty(result.Diagnostics);
        ReadOnlySpan<ContentBlock> blocks = Blocks(result);
        HyperlinkSpan link = Assert.IsType<HyperlinkSpan>(Assert.Single(((ParagraphBlock)blocks[3]).Content));
        ReadingLocation target = Assert.IsType<InternalLinkTarget>(link.Target).Location;
        Assert.Equal(blocks[1].Id, target.BlockId);
        Assert.Equal("Uno ".Length, target.CharacterOffset);
    }

    [Fact]
    public void SelfClosingInlineElementDoesNotStyleFollowingContent()
    {
        EpubValidationResult result = Validate("<h1 id=\"start\">One</h1><p>Uno <i/>due.</p><p>Tre.</p>");

        Assert.All(
            Blocks(result).ToArray().OfType<ParagraphBlock>().SelectMany(block => block.Content),
            inline => Assert.IsType<TextRun>(inline));
    }

    [Theory]
    [InlineData("<p>a<br/>b</p><p>c</p>", "a\nb|c")]
    [InlineData("<p><b title=\"x>/\" />a</p><p>b</p>", "a|b")]
    [InlineData("<p><a href=mailto:x@y.z/>a</a></p><p>b</p>", "a|b")]
    [InlineData("<!-- <p/> ' \" --><p>a<i/>b</p><p>c</p>", "ab|c")]
    [InlineData("<?x y?><p>a<i/></p><p>b</p>", "a|b")]
    [InlineData("<script>if (a < b) { x = '<i/>'; }</script><p>a<b/></p><p>b</p>", "a|b")]
    [InlineData("<div id=\"e\"/><p>a</p><p/><p>b</p>", "a||b")]
    [InlineData("<p>a<i/></p><p>b</p><a id=\"mai chiuso/>", "a|b")]
    public void SelfClosingTagsAreRecognisedInContext(string body, string expected) =>
        Assert.Equal(expected.Split('|'), Texts(Validate("<h1 id=\"start\">One</h1>" + body))[1..]);

    [Fact]
    public void DuplicateIdsKeepFirstOccurrenceAndReportOneWarning()
    {
        EpubValidationResult result = Validate(
            "<h1 id=\"start\">One</h1><p id=\"d\">A</p><p id=\"d\">B</p><p id=\"d\">C</p><p><a href=\"#d\">vai</a></p>");

        Assert.Equal(["One", "A", "B", "C", "vai"], Texts(result));
        ReadOnlySpan<ContentBlock> blocks = Blocks(result);
        HyperlinkSpan link = Assert.IsType<HyperlinkSpan>(Assert.Single(((ParagraphBlock)blocks[4]).Content));
        Assert.Equal(blocks[1].Id, Assert.IsType<InternalLinkTarget>(link.Target).Location.BlockId);
        EpubDiagnostic diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(EpubDiagnosticCodes.DuplicateAnchorIgnored, diagnostic.Code);
        Assert.Equal(EpubDiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains("2 id duplicati", diagnostic.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("missing.png")]
    [InlineData("https://example.org/a.png")]
    [InlineData("data:image/png;base64,AAAA")]
    [InlineData("../../../../a.png")]
    [InlineData("ch1.xhtml")]
    public void UnusableImageBecomesReadablePlaceholder(string source)
    {
        EpubValidationResult result = Validate(
            $"<h1 id=\"start\">One</h1><figure id=\"f\"><img src=\"{source}\" alt=\"Mappa\"/><figcaption>Nord</figcaption></figure><img src=\"{source}\"/><p>Dopo.</p>");

        Assert.Equal(
            ["One", "[Immagine non disponibile: Mappa — Nord]", "[Immagine non disponibile]", "Dopo."],
            Texts(result));
        EpubDiagnostic diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(EpubDiagnosticCodes.UnavailableImageReplaced, diagnostic.Code);
        Assert.Contains("2 immagini", diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RecoveryDiagnosticBoundsBookControlledText()
    {
        EpubValidationResult result = Validate(
            $"<h1 id=\"start\">One</h1><div><img src=\"data:&#27;[31m{new string('A', 5_000)}\"/></div>");

        string message = Assert.Single(result.Diagnostics).Message;
        Assert.True(message.Length < 300);
        Assert.DoesNotContain(message, char.IsControl);
    }

    [Theory]
    [InlineData("<!DOCTYPE html>")]
    [InlineData("<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.1//EN\" \"http://www.w3.org/TR/xhtml11/DTD/xhtml11.dtd\">")]
    public void NavigationWithHtmlDoctypeKeepsTableOfContents(string doctype)
    {
        using MemoryStream stream = ValidationFixtureFactory.Create(navigationContent:
            doctype + "<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\"><head><title>N</title></head><body><nav epub:type=\"toc\"><ol><li><a href=\"Text/ch1.xhtml#start\">One</a></li></ol></nav></body></html>");

        EpubValidationResult result = EpubPublicationValidator.Validate(stream, leaveOpen: true);

        Assert.Equal(EpubValidationStatus.Valid, result.Status);
        Assert.Single(result.Book!.TableOfContents.Items);
        Assert.Empty(result.Diagnostics);
    }

    private static EpubValidationResult Validate(string body, string head = "<title>One</title>")
    {
        using MemoryStream stream = ValidationFixtureFactory.Create(chapterContent:
            $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><html xmlns=\"http://www.w3.org/1999/xhtml\"><head>{head}</head><body>{body}</body></html>");
        EpubValidationResult result = EpubPublicationValidator.Validate(stream, leaveOpen: true);
        Assert.Equal(EpubValidationStatus.Valid, result.Status);
        return result;
    }

    private static ReadOnlySpan<ContentBlock> Blocks(EpubValidationResult result) =>
        result.Book!.ReadingOrder[0].Blocks.ToArray();

    private static string[] Texts(EpubValidationResult result) =>
        Blocks(result).ToArray().Select(ContentText.GetPlainText).ToArray();
}
