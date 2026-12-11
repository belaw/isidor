using System.Runtime.CompilerServices;
using Google.Apis.Services;
using Google.Apis.YouTube.v3;
using Google.Apis.YouTube.v3.Data;

namespace YouTubeComments.Services;

/// <summary>Calls the YouTube Data API with the key from <see cref="Settings"/>.</summary>
public sealed class YouTubeClient(Settings settings)
{
    private YouTubeService? service;
    private string? serviceApiKey;

    private YouTubeService Service
    {
        get
        {
            var apiKey = settings.ApiKey;
            if (service == null || apiKey != serviceApiKey)
            {
                service?.Dispose();
                service = new YouTubeService(new BaseClientService.Initializer
                {
                    ApiKey = apiKey,
                    ApplicationName = "YouTubeComments",
                    // The browser already decompresses responses; the library would try to do it again.
                    GZipEnabled = false
                });
                serviceApiKey = apiKey;
            }

            return service;
        }
    }

    /// <summary>The video's details, or null if there's no video with this ID.</summary>
    public async Task<Video?> GetMetadata(string videoId, CancellationToken cancellationToken)
    {
        var request = Service.Videos.List("snippet,contentDetails,statistics");
        request.Id = videoId;

        var response = await request.ExecuteAsync(cancellationToken);
        return response.Items.FirstOrDefault();
    }

    /// <summary>All comment threads of the video, each with all of its replies.</summary>
    public async IAsyncEnumerable<CommentThread> GetComments(string videoId,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var request = Service.CommentThreads.List("id,snippet");
        request.VideoId = videoId;
        request.MaxResults = 100;

        do
        {
            var page = await request.ExecuteAsync(cancellationToken);
            foreach (var thread in page.Items)
            {
                // The commentThreads endpoint only includes a few replies per thread, so fetch them all separately.
                if (thread.Snippet.TotalReplyCount > 0)
                {
                    thread.Replies = new CommentThreadReplies { Comments = await GetReplies(thread.Id, cancellationToken) };
                }

                yield return thread;
            }

            request.PageToken = page.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));
    }

    private async Task<List<Comment>> GetReplies(string parentId, CancellationToken cancellationToken)
    {
        var replies = new List<Comment>();
        var request = Service.Comments.List("id,snippet");
        request.ParentId = parentId;
        request.MaxResults = 100;

        do
        {
            var page = await request.ExecuteAsync(cancellationToken);
            replies.AddRange(page.Items);
            request.PageToken = page.NextPageToken;
        } while (!string.IsNullOrEmpty(request.PageToken));

        return replies;
    }
}
