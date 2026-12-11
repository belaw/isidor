using System.Text.RegularExpressions;
using Google.Apis.Json;
using Google.Apis.YouTube.v3;
using Google.Apis.YouTube.v3.Data;
using Microsoft.AspNetCore.Components;

namespace YouTubeComments.Components.Pages;

public partial class Comments
{
    private bool isBusy;
    private string enteredId = "";

    [Inject] private YouTubeService youTubeService { get; set; } = null!;
    [Inject] private NavigationManager? navigationManager { get; set; }

    [Parameter] public string? id { get; set; }

    private List<CommentThread> youTubeComments { get; set; } = [];

    private Video metadata { get; set; } = new();

    private int totalResults => youTubeComments.Sum(thread => 1 + (thread.Replies?.Comments?.Count ?? 0));

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();

        if (string.IsNullOrWhiteSpace(id) || isBusy) return;

        await LoadComments();
    }

    private async Task LoadComments()
    {
        if (id is null) return;
        try
        {
            isBusy = true;
            youTubeComments = [];
            Directory.CreateDirectory(".cache");
            var serializer = NewtonsoftJsonSerializer.Instance;

            var metadataPath = $".cache/{id}~metadata.json";
            if (File.Exists(metadataPath))
            {
                await using var metadataReadStream = File.OpenRead(metadataPath);
                metadata = await serializer.DeserializeAsync<Video>(metadataReadStream, CancellationToken.None) ??
                           throw new Exception($"Couldn't deserialize contents of file {metadataPath}");
            }
            else
            {
                var metadataResult = await GetMetadata(id);
                if (metadataResult != null)
                {
                    metadata = metadataResult;
                    StateHasChanged();

                    await File.WriteAllTextAsync(metadataPath, serializer.Serialize(metadata));
                }
            }

            var commentsPath = $".cache/{id}~comments.json";
            if (File.Exists(commentsPath))
            {
                await using var commentsReadStream = File.OpenRead(commentsPath);
                youTubeComments =
                    await serializer.DeserializeAsync<List<CommentThread>>(commentsReadStream, CancellationToken.None) ??
                    throw new Exception($"Couldn't deserialize contents of file {commentsPath}");
            }
            else
            {
                await foreach (var comment in GetComments(id))
                {
                    youTubeComments.Add(comment);
                    StateHasChanged();
                }

                await File.WriteAllTextAsync(commentsPath, serializer.Serialize(youTubeComments));
            }
        }
        finally
        {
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
