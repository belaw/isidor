# Isidor

Comment search for YouTube.

Search every comment and reply on a YouTube video. The app downloads them all into one page, so your browser's Find (Ctrl+F) searches the whole discussion, in a window that looks like classic Windows (95 to 2000).

The app runs entirely in your browser (Blazor WebAssembly), so it can be hosted as static files on GitHub Pages. Your API key and the downloaded comments stay in your browser.

- Paste a video URL or ID to download all comment threads, including the full list of replies
- Comments appear as they download, with a progress bar and time estimate
- Downloaded videos are saved in the browser and listed under **Cached**, so they open again without using API quota
- Videos downloaded more than 30 days ago are marked, with a **Download again** button to update them
- Export saved videos to a folder as a backup or to move them to another browser, and import them again
- View the raw JSON of any comment

## Using it

1. Get a free YouTube Data API v3 key ([how](https://developers.google.com/youtube/v3/getting-started#before-you-start)).
   In the Google Cloud console, restrict the key to the YouTube Data API v3 and, under *Website restrictions*,
   to the address you use the app from, so nobody else can use your quota with it.
2. Open the app, click **Options** and enter the key. It's saved in this browser only and sent only to YouTube.
3. Paste a video URL into the Address bar and press Enter.

Downloading costs API quota: each page of up to 100 comment threads or replies is one request, and the default quota is 10,000 requests a day.

## Where data is kept

Saved videos are stored in the browser's private file storage for the site (the Origin Private File System), which can hold gigabytes. The app asks the browser to keep it even when disk space runs low, but clearing the site's data in the browser deletes it, so use **Cached → Export** for a backup. Exporting needs Chrome or Edge; importing works in every browser.

## Terms and privacy

This app uses YouTube API Services. By using it, you agree to the [YouTube Terms of Service](https://www.youtube.com/t/terms). It isn't made, endorsed or sponsored by YouTube or Google. YouTube is a trademark of Google LLC.

The app runs entirely in your browser. It has no server of its own and collects nothing about you: no accounts, cookies, analytics or ads.

- Your API key is kept in the browser's local storage, and the videos you download in the site's storage in the browser. Neither is sent anywhere except as described below, or to a folder you export to.
- Your browser sends the key and the IDs of the videos you open straight to Google's YouTube Data API, and loads thumbnails and profile pictures from YouTube. Google handles that data under the [Google Privacy Policy](https://policies.google.com/privacy).
- The site is hosted on GitHub Pages, which may log visits under the [GitHub Privacy Statement](https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement).
- To remove your key, clear it in **Options**. To delete everything, clear the site's data in your browser's settings.

YouTube's [Developer Policies](https://developers.google.com/youtube/terms/developer-policies) ask apps not to keep data from the API for more than 30 days without updating it. The app records when each video was downloaded, marks videos older than that under **Cached** and on the video's page, and offers **Download again**. The same notice is in the app under **About**.

## Development

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```sh
cd Isidor
dotnet run
```

Then open the URL printed in the console.

Release builds are compiled ahead of time to WebAssembly, which makes opening large videos about four times faster. They need the WebAssembly build tools:

```sh
dotnet workload install wasm-tools
dotnet publish Isidor -c Release -o publish
```

(With a newer SDK than .NET 10, install `wasm-tools-net10` instead.)

## Hosting on GitHub Pages

The workflow in `.github/workflows/pages.yml` builds the app and deploys it on every push to `main`. To turn it on, open the repository's **Settings → Pages** and set **Source** to **GitHub Actions**. The app is then served at `https://<user>.github.io/<repository>/`.

`.github/scripts/prepare-pages.py` adjusts the published files for that address and adds a Content Security Policy: comments contain HTML from YouTube, so only the app's own scripts may run and data may only be sent to Google's API.

## Name

Named after Isidore of Seville, who gathered the knowledge of his time into one encyclopedia, the *Etymologiae*.

## License

[MIT](LICENSE)
