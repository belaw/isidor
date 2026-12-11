using System.Diagnostics;
using System.Text.RegularExpressions;
using Google;
using Google.Apis.Json;
using Google.Apis.YouTube.v3;
using Google.Apis.YouTube.v3.Data;
using Microsoft.AspNetCore.Components;

namespace YouTubeComments.Components.Pages;

public partial class Comments
{
    private static readonly TimeSpan RenderInterval = TimeSpan.FromMilliseconds(250);

    private bool isBusy;
    private string enteredId = "";
    private string statusText = "Ready";
    private string? errorMessage;
    private readonly Stopwatch downloadTimer = new();

    [Inject] private YouTubeService youTubeService { get; set; } = null!;
    [Inject] private NavigationManager? navigationManager { get; set; }

    [Parameter] public string? id { get; set; }

    private List<CommentThread> youTubeComments { get; set; } = [];

    private Video metadata { get; set; } = new();

    private int totalResults => youTubeComments.Sum(thread => 1 + (thread.Replies?.Comments?.Count ?? 0));

    private string windowTitle => metadata.Snippet?.Title is { } title ? $"{title} - YouTube Comments" : "YouTube Comments";

    // YouTube's comment count includes comments the API doesn't return, so the download can
    // finish short of 100%; never show more than that either.
    private ulong? expectedComments => metadata.Statistics?.CommentCount is > 0 and var count ? count : null;

    private double progress => expectedComments is { } expected ? Math.Clamp(totalResults / (double)expected, 0, 1) : 0;

    private string progressText => expectedComments is { } expected
        ? $"{totalResults:N0} of about {expected:N0} comments"
        : $"{totalResults:N0} comments";

    private string timeRemainingText
    {
        get
        {
            if (expectedComments is not { } expected || !downloadTimer.IsRunning) return "";
            var elapsed = downloadTimer.Elapsed;
            if (elapsed < TimeSpan.FromSeconds(3) || totalResults == 0) return "Estimating time remaining…";
            if ((ulong)totalResults >= expected) return "Almost done…";

            var remaining = elapsed * ((expected - (double)totalResults) / totalResults);
            return remaining.TotalSeconds switch
            {
                < 10 => "A few seconds remaining",
                < 60 => $"About {Math.Ceiling(remaining.TotalSeconds / 5) * 5:0} seconds remaining",
                < 90 => "About 1 minute remaining",
                < 3600 => $"About {Math.Round(remaining.TotalMinutes):0} minutes remaining",
                _ => $"About {remaining.TotalHours:0.#} hours remaining"
            };
        }
    }

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();

        if (string.IsNullOrWhiteSpace(id) || isBusy) return;

        enteredId = $"https://www.youtube.com/watch?v={id}";
        await LoadComments();
    }

    private async Task LoadComments()
    {
        if (id is null) return;
        try
        {
            isBusy = true;
            errorMessage = null;
            youTubeComments = [];
            Directory.CreateDirectory(".cache");
            var serializer = NewtonsoftJsonSerializer.Instance;

            var metadataPath = $".cache/{id}~metadata.json";
            var commentsPath = $".cache/{id}~comments.json";

            if (File.Exists(metadataPath))
            {
                await using var metadataReadStream = File.OpenRead(metadataPath);
                metadata = await serializer.DeserializeAsync<Video>(metadataReadStream, CancellationToken.None) ??
                           throw new Exception($"Couldn't deserialize contents of file {metadataPath}");
            }
            else
            {
                statusText = "Getting video details…";
                StateHasChanged();

                var metadataResult = await GetMetadata(id);
                if (metadataResult != null)
                {
                    metadata = metadataResult;
                    await File.WriteAllTextAsync(metadataPath, serializer.Serialize(metadata));
                }
                else if (!File.Exists(commentsPath))
                {
                    errorMessage = $"There's no YouTube video with the ID \"{id}\". Check the URL and try again.";
                    statusText = "Video not found";
                    return;
                }
            }

            if (File.Exists(commentsPath))
            {
                statusText = "Opening saved comments…";
                StateHasChanged();

                await using var commentsReadStream = File.OpenRead(commentsPath);
                youTubeComments =
                    await serializer.DeserializeAsync<List<CommentThread>>(commentsReadStream, CancellationToken.None) ??
                    throw new Exception($"Couldn't deserialize contents of file {commentsPath}");
                statusText = "Opened from cache";
            }
            else
            {
                statusText = "Downloading comments…";
                downloadTimer.Restart();
                var renderTimer = Stopwatch.StartNew();
                StateHasChanged();

                await foreach (var comment in GetComments(id))
                {
                    youTubeComments.Add(comment);
                    if (renderTimer.Elapsed < RenderInterval) continue;
                    StateHasChanged();
                    renderTimer.Restart();
                }

                await File.WriteAllTextAsync(commentsPath, serializer.Serialize(youTubeComments));
                statusText = "Done";
            }
        }
        catch (GoogleApiException exception)
        {
            errorMessage = exception.Error?.Errors?.FirstOrDefault()?.Reason switch
            {
                "commentsDisabled" => "Comments are turned off for this video.",
                "quotaExceeded" => "The daily YouTube API quota is used up. Try again after it resets at midnight Pacific Time.",
                _ => exception.Error?.Message ?? exception.Message
            };
            statusText = "Download failed";
        }
        finally
        {
            downloadTimer.Stop();
            isBusy = false;
        }
    }

    private async IAsyncEnumerable<CommentThread> GetComments(string videoId)
    {
        var request = youTubeService.CommentThreads.List("id,snippet");
        request.VideoId = videoId;
        request.MaxResults = 100;

        do
        {
            var page = await request.ExecuteAsync();
            foreach (var thread in page.Items)
            {
                // The commentThreads endpoint only includes a few replies per thread, so fetch them all separately.
                if (thread.Snippet.TotalReplyCount > 0)
                {
                    thread.Replies = new CommentThreadReplies { Comments = await GetReplies(thread.Id) };
                }

                yield return thread;
            }

            request.PageToken = page.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));
    }

    private async Task<List<Comment>> GetReplies(string parentId)
    {
        var replies = new List<Comment>();
        var request = youTubeService.Comments.List("id,snippet");
        request.ParentId = parentId;
        request.MaxResults = 100;

        do
        {
            var page = await request.ExecuteAsync();
            replies.AddRange(page.Items);
            request.PageToken = page.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));

        return replies;
    }

    private async Task<Video?> GetMetadata(string videoId)
    {
        var request = youTubeService.Videos.List("snippet,contentDetails,statistics");
        request.Id = videoId;

        var response = await request.ExecuteAsync();
        return response.Items.FirstOrDefault();
    }

    private static string GetYouTubeId(string text)
    {
        var regex = YouTubeVideoIdRegex();
        var match = regex.Match(text);
        return match.Success ? match.Groups[1].Value : "";
    }

    [GeneratedRegex("(?:[^a-zA-Z0-9_-]|^)([a-zA-Z0-9_-]{11})(?:[^a-zA-Z0-9_-]|$)")]
    private static partial Regex YouTubeVideoIdRegex();

    private void FormSubmitted()
    {
        var youTubeId = GetYouTubeId(enteredId);
        if (string.IsNullOrWhiteSpace(youTubeId)) return;
        navigationManager?.NavigateTo($"/comments/{youTubeId}");
    }
}
