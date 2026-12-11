using Google.Apis.YouTube.v3.Data;
using Newtonsoft.Json;

namespace Isidor.Services;

/// <summary>A video's details as saved in the browser, with the time its comments were downloaded.</summary>
public sealed class SavedVideo : Video
{
    /// <summary>
    /// YouTube's API policies ask apps not to keep data from the API for more than 30 days without
    /// downloading it again, so the app suggests that once saved comments are this old.
    /// </summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(30);

    /// <summary>When the comments were last downloaded, or null if they haven't been.</summary>
    [JsonProperty("downloadedAt")]
    public DateTimeOffset? DownloadedAt { get; set; }

    public bool IsOutdated => DownloadedAt is { } downloadedAt && DateTimeOffset.Now - downloadedAt > MaxAge;
}
