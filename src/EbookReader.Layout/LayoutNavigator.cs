using EbookReader.Domain.Books;
using EbookReader.Domain.Reading;

namespace EbookReader.Layout;

/// <summary>
/// Moves through the ephemeral visual projection while always returning stable logical locations.
/// </summary>
public static class LayoutNavigator
{
    public static ReadingLocation? NextLine(Book book, BookLayout layout, ReadingLocation current) =>
        MoveMappedLine(book, layout, current, +1);

    public static ReadingLocation? PreviousLine(Book book, BookLayout layout, ReadingLocation current) =>
        MoveMappedLine(book, layout, current, -1);

    public static ReadingLocation? NextPage(Book book, BookLayout layout, ReadingLocation current) =>
        MovePage(book, layout, current, +1);

    public static ReadingLocation? PreviousPage(Book book, BookLayout layout, ReadingLocation current) =>
        MovePage(book, layout, current, -1);

    private static ReadingLocation? MoveMappedLine(
        Book book,
        BookLayout layout,
        ReadingLocation current,
        int delta)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(current);

        LayoutPosition position = LayoutLocationResolver.Locate(book, layout, current);
        List<(LayoutPosition Position, VisualLine Line)> mapped = LayoutLocationResolver.EnumerateMappedLines(layout).ToList();
        int index = mapped.FindIndex(item => item.Position == position);
        if (index < 0)
        {
            return null;
        }

        // Adjacent lines can share one logical location; stopping on it again would trap the reader there.
        for (int destination = index + delta; destination >= 0 && destination < mapped.Count; destination += delta)
        {
            ReadingLocation? location = mapped[destination].Line.StartLocation;
            if (location != current)
            {
                return location;
            }
        }

        return null;
    }

    private static ReadingLocation? MovePage(
        Book book,
        BookLayout layout,
        ReadingLocation current,
        int delta)
    {
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(current);

        LayoutPosition position = LayoutLocationResolver.Locate(book, layout, current);
        for (int destinationPage = position.PageNumber + delta;
             destinationPage >= 1 && destinationPage <= layout.Pages.Count;
             destinationPage += delta)
        {
            foreach (VisualLine line in layout.Pages[destinationPage - 1].Lines)
            {
                // Accept only locations that resolve beyond the current page, otherwise the reader would not move.
                if (line.StartLocation is ReadingLocation location &&
                    Math.Sign(LayoutLocationResolver.Locate(book, layout, location).PageNumber - position.PageNumber) == delta)
                {
                    return location;
                }
            }
        }

        return null;
    }
}
