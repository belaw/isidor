# Isidor

Comment search for YouTube: downloads every comment and reply on a video into one page, so the browser's Find
(Ctrl+F) searches the whole discussion. Blazor WebAssembly on .NET 10, runs entirely in the browser, deployed to
GitHub Pages at https://belaw.github.io/isidor/. The UI imitates classic Windows (95 / 98 / 2000).

## Layout

- `Isidor/` the app (`Isidor.csproj`, solution `Isidor.sln` in the root)
  - `Components/Pages/Comments.razor(.cs)` home page and video page (download, open saved, progress)
  - `Components/Pages/CachedVideos.razor(.cs)` saved videos, import and export
  - `Components/CommentBlock.razor` renders comments in blocks of 500
  - `Components/Layout/Window.razor` the window frame: title bar, toolbar, status bar
  - `Components/OptionsDialog.razor`, `AboutDialog.razor` modal dialogs
  - `Services/` `YouTubeClient` (API), `VideoCache` (saved videos), `Settings` (API key, warning), `BrowserStorage`
    and `CommentSearch` (`[JSImport]`)
  - `wwwroot/index.html` host page, startup screen, error box; `wwwroot/app.css` all styles
  - `wwwroot/js/storage.js` browser storage, import and export; `wwwroot/js/zip.js` ZIP reading and writing
  - `wwwroot/js/search.js` the Find bar: searches the rendered comment text, hides threads without results,
    marks results with the CSS Custom Highlight API (never edits Blazor's elements)
  - `wwwroot/js/app.js` pixel scaling, broken avatars
  - `wwwroot/icons/` pixel-art SVG icons
- `.github/workflows/pages.yml` builds and deploys on every push to `main`
- `.github/scripts/prepare-pages.py` sets the base path, adds the Content Security Policy, writes `404.html`

## Commands

```sh
dotnet build Isidor                      # must stay at 0 warnings
cd Isidor && dotnet run                  # http://localhost:5132
dotnet publish Isidor -c Release -o publish
```

Release builds are AOT-compiled and need the WebAssembly workload: `wasm-tools` on SDK 10, `wasm-tools-net10` on
newer SDKs (this machine and the GitHub runner use SDK 11). After a rebuild, restart `dotnet run`: a running dev
server keeps serving the old fingerprinted file names.

## Design rules

The app should look and behave like a real Windows 95–2000 program, not a modern page in retro colors.

- **System colors only.** Use the variables at the top of `app.css` (`--face`, `--shadow`, `--selection`, ...).
  Draw 3D edges with the `--bevel-*` box shadows, never borders or gradients. Title bars are the only gradient.
- **Real controls.** Copy how Windows did it: pressed buttons shift their content 1px down and right, progress
  bars show whole blocks, dialogs are modal with OK/Cancel at the bottom right, Escape closes them, the default
  button has the thick border, access keys are underlined (`<u>` plus `accesskey`). Messages use the 32×32 error,
  warning or app icon on the left.
- **Fonts.** `--font-ui` (11px/13px) for chrome, `--font-content` for comment text, `--font-mono` for JSON. Line
  heights are whole pixels.
- **Pixel grid.** `app.js` zooms the page so one CSS pixel is a whole number of screen pixels (2×2 on 150–249%
  displays). Everything must land on whole CSS pixels, or bevels and icons blur at 2x:
  - no `transform: translate(-50%)` centering, fractional sizes, `em` paddings or percentage offsets;
  - boxes that shrink to fit text are rounded up with `calc-size(fit-content, round(up, size, 1px))`; add new ones
    to that list in `app.css`;
  - centered things need even-sized containers (`round(down, 100%, 2px)`), like `.dialog-layer` and `.dialog`.
- **External images as-is.** Avatars and thumbnails from YouTube keep their original URL and smooth scaling: no
  `image-rendering: pixelated`, no fetching other sizes to fit the grid. Pixel tricks are for the app's own assets.
  They load with `loading="lazy"` and `referrerpolicy="no-referrer"`.
- **Icons are pixel art.** One `<rect>` per horizontal run of a color, `shape-rendering="crispEdges"`, in the
  Windows 16-color palette. Draw each icon at the size it's shown: 16×16 in toolbars and title bars, 32×32 in
  messages (`error.svg`, `warning.svg`). Toolbar icons are gray until hovered.
- **Copy.** Sentence case, plain verbs, name things by what users see (Options, Cached, Download again). Errors say
  what happened and what to do, with a button to do it (for example Options… when the key is missing or rejected).
  Keep the same name for an action everywhere.

## Things that must not break

- **Ctrl+F must find every comment.** Never virtualize or drop off-screen comments from the DOM: no `<Virtualize>`,
  no `content-visibility`. While the Find bar has a search, Ctrl+F doesn't matter: the page may show only what
  the search needs, however that's done. Once it's cleared every comment must be back. Make big videos fast by rendering less often instead: `CommentBlock` stops re-rendering
  once full (`ShouldRender`), and pages re-render at most every 250 ms while loading.
- **Saved data survives updates.** Videos are files in the Origin Private File System folder `cache/`, named
  `{video ID}~comments.json` and `{video ID}~metadata.json`. Exports are ZIP downloads of the same files, and
  import takes those ZIPs or their unzipped files, so the names are also the export format. The API key is in
  localStorage under `youtube-api-key`. Don't rename these: users would lose their key and videos.
- **Saved JSON is Google's format.** Read and write with the settings of `NewtonsoftJsonSerializer` from
  `Google.Apis` so the API's data types round-trip. Its `Serialize(value, stream)` closes the stream; write
  through a `JsonTextWriter` instead (see `VideoCache.Write`).
- **Google client in the browser** needs `GZipEnabled = false`: the browser already decompresses responses.
- **Content Security Policy.** Comment text is YouTube's HTML rendered with `MarkupString`, on the same page as the
  API key. So: no inline scripts or `on…` attributes (put script in `wwwroot/js/`), and new network hosts must be
  added to `connect-src` in `prepare-pages.py`. The import map's hash is computed there at deploy time.
- **YouTube's terms.** The About dialog, the notice on the home page and the README's terms section are required
  by YouTube's API policies; update them when what the app stores or sends changes. Saved videos record
  `DownloadedAt` and are marked after 30 days. Don't put "YouTube" in the app's name; "for YouTube" is fine.
- **Links are relative** (`cached`, `comments/{id}`, no leading slash): the site is served from `/isidor/`.

## Testing

- `dotnet build` with 0 warnings, then check the change in a browser. For anything that only shows on GitHub Pages,
  publish Release, run `prepare-pages.py` with `/isidor/` and serve the result under that path with a 404.html
  fallback.
- Big videos (50,000 comments, 51 MB) freeze automated Chrome tabs and give numbers far worse than real use. Measure
  them in headless Edge driven over the DevTools protocol, with a fresh profile and extensions disabled.
- Don't type a real API key anywhere. Use `not-a-real-key` to test the error path; the user tests real downloads.

## Git

- Conventional commits (`feat:`, `fix:`, `docs:`, `chore:`, `fix(ci):`), one topic per commit.
- Only `main` is published. Never push any other branch.
- Commits are signed and use the GitHub no-reply address set in this repo's git config; keep it that way.
