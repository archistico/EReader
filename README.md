<h1><img src="assets/icon.svg" width="48" align="center" alt=""> EReader</h1>

Read your EPUB books in the terminal.

![EReader showing the first chapter of Pinocchio](assets/screenshot.png)

EReader is a fullscreen console reader for EPUB 2 and EPUB 3. It remembers where you stopped, keeps your bookmarks, highlights and notes, and never modifies the book. Damaged EPUBs open too: EReader shows everything it can read and tells you what is missing.

It does not open DRM-protected books, PDF, MOBI, AZW3 or FB2. The interface is in Italian.

## Quick start

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and a terminal on Windows or Linux. From the project folder:

```sh
dotnet run --project src/EbookReader.Cli -- "path/to/book.epub"
```

No book at hand? Try `test-books/m1.0-smoke.epub`.

### Create a standalone executable

```sh
dotnet publish src/EbookReader.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/ereader
```

This creates `artifacts/ereader/ereader.exe`, which runs without installing .NET. On Linux use `-r linux-x64`.

## Commands

| Command | What it does |
|---|---|
| `ereader book.epub` | Open a book |
| `ereader --resume` | Continue the last book |
| `ereader --library` | Choose from your recent books |
| `ereader --history` | Print the recent books |
| `ereader --plain book.epub` | Print the text, without the fullscreen interface |
| `ereader --help` | Show every option |

In PowerShell, type `.\ereader.exe` from the folder that contains it. On Linux, type `./ereader`.

## Keys

| Key | Action |
|---|---|
| `↑` `↓` | Move by line |
| `PgUp` `PgDn` | Move by page (`Space` also goes forward) |
| `[` `]` | Previous or next chapter |
| `g` `G` | Start or end of the chapter |
| `t` | Table of contents |
| `/`, then `n` `N` | Search, then next or previous result |
| `b` `B` | Toggle a bookmark, list bookmarks |
| `F2` `F3` `F4` | Highlight, write a note, list annotations |
| `Enter` | Follow a link or note, or open an image |
| `Backspace` | Go back after a link |
| `m` | Book details |
| `c` | Change theme |
| `F1` | Help |
| `q` | Save and quit |

Letter and symbol keys can be changed: see [configuration](docs/CONFIGURATION_KEYMAP.md). Your data stays on your computer, in `%LOCALAPPDATA%\EReader` on Windows.

## Tests

```sh
dotnet test --solution EbookReader.sln
```

For the full check (build, tests and sample books), run `.\validate.cmd` on Windows or `./validate.sh` on Linux.

## Learn more

- [Supported EPUB features](docs/EPUB_COMPATIBILITY.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Release packages and portable setup](docs/RELEASE.md)
- [All documentation](docs/README.md) (in Italian)

---

Created by Emilie Rollandin. The [book icon](https://openclipart.org/detail/171262/libro) is also by Emilie, published on Openclipart.
