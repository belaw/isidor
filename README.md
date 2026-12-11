# YouTube Comments

A small Blazor Server app for downloading and browsing every comment and reply on a YouTube video.

- Paste a video URL or ID to fetch all comment threads, including the full list of replies
- Comments stream into the page as they load, with a progress bar
- Downloaded comments and video metadata are cached on disk, and cached videos are listed under **Cached**
- View the raw JSON of any comment

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- A YouTube Data API v3 key ([how to get one](https://developers.google.com/youtube/v3/getting-started))

## Getting started

Store your API key with [user secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) so it never ends up in the repository:

```sh
cd YouTubeComments
dotnet user-secrets set "YouTube:ApiKey" "<your-api-key>"
dotnet run
```

Then open the URL printed in the console.

The key can also be provided via the `YouTube__ApiKey` environment variable or any other ASP.NET Core configuration source.

## Notes

- Cached data is written to `.cache/` in the working directory. Delete a video's files there to fetch it again.
- Fetching comments costs API quota: each page of up to 100 comment threads or replies is one request.
