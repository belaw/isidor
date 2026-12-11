using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;
using Google.Apis.Services;
using Google.Apis.YouTube.v3;
using Google.Apis.YouTube.v3.Data;
using Microsoft.AspNetCore.Components;
using YouTubeComments.Model;
using Comment = YouTubeComments.Model.Comment;
using CommentThread = YouTubeComments.Model.CommentThread;

namespace YouTubeComments.Components.Pages;

public partial class Comments
{
    private bool isBusy;
    private string enteredId = "";

    [Inject] private HttpClient? httpClient { get; set; }
    [Inject] private NavigationManager? navigationManager { get; set; }
    [Inject] private IConfiguration? configuration { get; set; }

    private string YouTubeApiKey => configuration?["YouTube:ApiKey"] is { Length: > 0 } key
        ? key
        : throw new InvalidOperationException(
            "No YouTube API key configured. Set \"YouTube:ApiKey\" via user-secrets or the YouTube__ApiKey environment variable.");

    [Parameter] public string? id { get; set; }

    private List<CommentThread> youTubeComments { get; set; } = [];

    private Video metadata { get; set; } = new();
    
    private int totalResults => youTubeComments.Aggregate(0, (total, thread) => total + 1 + (thread.replies?.comments.Length ?? 0));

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
            
            var metadataPath = $".cache/{id}~metadata.json";
            if (File.Exists(metadataPath))
            {
                await using var metadataReadStream = File.OpenRead(metadataPath);
                metadata = await JsonSerializer.DeserializeAsync<Video>(metadataReadStream) ??
                           throw new Exception($"Couldn't deserialize contents of file {metadataPath}");
            }
            else
            {
                var metadataResult = await GetMetadata(id);
                if (metadataResult != null)
                {
                    metadata = metadataResult;
                    StateHasChanged();

                    await using var metadataWriteStream = File.OpenWrite(metadataPath);
                    await JsonSerializer.SerializeAsync(metadataWriteStream, metadata);
                }
            }
            
            var commentsPath = $".cache/{id}~comments.json";
            if (File.Exists(commentsPath))
            {
                await using var commentsReadStream = File.OpenRead(commentsPath);
                youTubeComments = await JsonSerializer.DeserializeAsync<List<CommentThread>>(commentsReadStream) ??
                                  throw new Exception($"Couldn't deserialize contents of file {commentsPath}");
            }
            else
            {
                await foreach (var comment in GetComments())
                {
                    youTubeComments.Add(comment);
                    StateHasChanged();
                }

                await using var commentsWriteStream = File.OpenWrite(commentsPath);
                await JsonSerializer.SerializeAsync(commentsWriteStream, youTubeComments);
            }
        }
        finally
        {
            isBusy = false;
        }
    }

    private async IAsyncEnumerable<CommentThread> GetComments()
    {
        var requestUrl =
            $"https://youtube.googleapis.com/youtube/v3/commentThreads?part=id%2Csnippet&videoId={id}&maxResults=100&key={YouTubeApiKey}";

        await foreach (var commentThreadsPage in GetPages<CommentThread>(requestUrl))
        {
            var threadsWithReplies = commentThreadsPage.items
                .Where(i => i.snippet.totalReplyCount > 0).ToList();
            foreach (var thread in threadsWithReplies)
            {
                var comments = new List<Comment>();
                await foreach (var commentsPage in GetPages<Comment>(
                                   $"https://www.googleapis.com/youtube/v3/comments?part=id%2Csnippet&parentId={thread.id}&maxResults=100&key={YouTubeApiKey}"))
                {
                    comments.AddRange(commentsPage.items);
                }

                thread.replies = new Replies(comments.ToArray());
            }

            foreach (var item in commentThreadsPage.items)
            {
                yield return item;
            }
        }
    }

    private async Task<Video?> GetMetadata(string videoId)
    {
        var youtubeService = new YouTubeService(new BaseClientService.Initializer
        {
            ApiKey = YouTubeApiKey,
            ApplicationName = "CommentDownloader"
        });
        
        var videoRequest = youtubeService.Videos.List("snippet,contentDetails,statistics");
        videoRequest.Id = videoId;

        var response = await videoRequest.ExecuteAsync();

        if (response.Items.Count <= 0) return null;
        
        var video = response.Items[0];
        return video;
    }

    private async IAsyncEnumerable<CommentThreadListResponse<T>> GetPages<T>(string url)
    {
        if (httpClient == null) throw new NullReferenceException("HttpClient is null");

        var requestUrl = url;

        while (true)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var response = await httpClient.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine(await response.Content.ReadAsStringAsync());
            }
            response.EnsureSuccessStatusCode();
            
            var commentThreadListResponse = await response.Content.ReadFromJsonAsync<CommentThreadListResponse<T>>() ??
                                              throw new NullReferenceException();
            
            yield return commentThreadListResponse;

            if (string.IsNullOrWhiteSpace(commentThreadListResponse.nextPageToken))
            {
                break;
            }

            var uri = new Uri(requestUrl);
            var qs = HttpUtility.ParseQueryString(uri.Query);
            qs.Set("pageToken", commentThreadListResponse.nextPageToken);
            var uriBuilder = new UriBuilder(uri)
            {
                Query = qs.ToString()
            };
            
            requestUrl = uriBuilder.ToString();
        }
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
