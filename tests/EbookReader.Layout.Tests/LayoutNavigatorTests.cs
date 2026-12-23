using EbookReader.Domain.Books;
using EbookReader.Domain.Content;
using EbookReader.Domain.Reading;
using EbookReader.Domain.Resources;

namespace EbookReader.Layout.Tests;

public sealed class LayoutNavigatorTests
{
    [Fact]
    public void NextAndPreviousLineReturnLogicalLocations()
    {
        ParagraphBlock paragraph = new(new BlockId("p"), [new TextRun("alpha beta gamma")]);
        ReadingSection section = new(new SectionId("chapter"), [paragraph]);
        Book book = CreateBook(section);
        BookLayout layout = DeterministicLayoutEngine.Layout(book, new LayoutViewport(6, 10));
        ReadingLocation start = new(section.Id, paragraph.Id, 0);

        ReadingLocation? second = LayoutNavigator.NextLine(book, layout, start);
        ReadingLocation? third = LayoutNavigator.NextLine(book, layout, second!);
        ReadingLocation? back = LayoutNavigator.PreviousLine(book, layout, third!);

        Assert.Equal(new ReadingLocation(section.Id, paragraph.Id, 6), second);
        Assert.Equal(new ReadingLocation(section.Id, paragraph.Id, 11), third);
        Assert.Equal(second, back);
    }

    [Fact]
    public void LineNavigationReturnsNullAtBookBoundaries()
    {
        ParagraphBlock paragraph = new(new BlockId("p"), [new TextRun("alpha beta")]);
        ReadingSection section = new(new SectionId("chapter"), [paragraph]);
        Book book = CreateBook(section);
        BookLayout layout = DeterministicLayoutEngine.Layout(book, new LayoutViewport(6, 10));

        Assert.Null(LayoutNavigator.PreviousLine(book, layout, new ReadingLocation(section.Id, paragraph.Id, 0)));
        Assert.Null(LayoutNavigator.NextLine(book, layout, new ReadingLocation(section.Id, paragraph.Id, 6)));
    }

    [Fact]
    public void PageNavigationReturnsFirstLogicalLineOfAdjacentPage()
    {
        ParagraphBlock paragraph = new(
            new BlockId("p"),
            [new TextRun("one two three four five six seven eight nine ten")]);
        ReadingSection section = new(new SectionId("chapter"), [paragraph]);
        Book book = CreateBook(section);
        BookLayout layout = DeterministicLayoutEngine.Layout(book, new LayoutViewport(8, 2));
        ReadingLocation start = new(section.Id, paragraph.Id, 0);

        ReadingLocation? next = LayoutNavigator.NextPage(book, layout, start);
        ReadingLocation? previous = LayoutNavigator.PreviousPage(book, layout, next!);

        Assert.NotNull(next);
        Assert.NotEqual(start, next);
        Assert.Equal(start, previous);
    }

    [Fact]
    public void PageNavigationReturnsNullBeyondFirstAndLastPage()
    {
        ParagraphBlock paragraph = new(new BlockId("p"), [new TextRun("one two three four")]);
        ReadingSection section = new(new SectionId("chapter"), [paragraph]);
        Book book = CreateBook(section);
        BookLayout layout = DeterministicLayoutEngine.Layout(book, new LayoutViewport(8, 1));
        ReadingLocation start = new(section.Id, paragraph.Id, 0);
        ReadingLocation last = LayoutLocationResolver.GetLineStart(
            layout,
            new LayoutPosition(layout.Pages.Count, 0));

        Assert.Null(LayoutNavigator.PreviousPage(book, layout, start));
        Assert.Null(LayoutNavigator.NextPage(book, layout, last));
    }

    [Theory]
    [InlineData(12, 2)]
    [InlineData(12, 1)]
    [InlineData(9, 3)]
    [InlineData(4, 2)]
    [InlineData(40, 5)]
    public void RepeatedMovementTraversesWrappedImageDescriptions(int width, int height)
    {
        ReadingSection section = new(new SectionId("chapter"),
        [
            new ParagraphBlock(new BlockId("before"), [new TextRun("prima")]),
            new ImageBlock(new BlockId("image"), new ResourceId("r"), "una descrizione molto lunga della mappa", "didascalia estesa"),
            new ImageBlock(new BlockId("bare"), new ResourceId("r"), null, null),
            new ParagraphBlock(new BlockId("after"), [new TextRun("dopo")]),
        ]);
        Book book = new(
            new BookId("book"),
            new BookMetadata("Book"),
            [section],
            resources: [new BookResource(new ResourceId("r"), ResourceKind.Image, "image/png")]);
        BookLayout layout = DeterministicLayoutEngine.Layout(book, new LayoutViewport(width, height));
        ReadingLocation first = new(section.Id, new BlockId("before"), 0);
        BlockId last = new("after");

        foreach ((Func<Book, BookLayout, ReadingLocation, ReadingLocation?> forward, Func<Book, BookLayout, ReadingLocation, ReadingLocation?> backward) in
                 new (Func<Book, BookLayout, ReadingLocation, ReadingLocation?>, Func<Book, BookLayout, ReadingLocation, ReadingLocation?>)[]
                 {
                     (LayoutNavigator.NextLine, LayoutNavigator.PreviousLine),
                     (LayoutNavigator.NextPage, LayoutNavigator.PreviousPage),
                 })
        {
            ReadingLocation end = Exhaust(forward, book, layout, first);
            Assert.Equal(layout.Pages.Count, LayoutLocationResolver.Locate(book, layout, end).PageNumber);
            if (forward == LayoutNavigator.NextLine)
            {
                Assert.Equal(last, end.BlockId);
            }

            Assert.Equal(1, LayoutLocationResolver.Locate(book, layout, Exhaust(backward, book, layout, end)).PageNumber);
        }
    }

    private static ReadingLocation Exhaust(
        Func<Book, BookLayout, ReadingLocation, ReadingLocation?> move,
        Book book,
        BookLayout layout,
        ReadingLocation current)
    {
        for (int step = 0; step < 200; step++)
        {
            if (move(book, layout, current) is not ReadingLocation next)
            {
                return current;
            }

            current = next;
        }

        throw new InvalidOperationException("Navigation does not terminate.");
    }

    private static Book CreateBook(params ReadingSection[] sections) =>
        new(new BookId("book"), new BookMetadata("Book"), sections);
}
