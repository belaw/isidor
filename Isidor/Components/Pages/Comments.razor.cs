using System.Diagnostics;
using System.Text.RegularExpressions;
using Google;
using Google.Apis.YouTube.v3.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Isidor.Services;

namespace Isidor.Components.Pages;

public partial class Comments : IDisposable
{
    private static readonly TimeSpan RenderInterval = TimeSpan.FromMilliseconds(250);

    // Typing waits this long for the next key before searching, so big videos aren't searched once per letter.
    private static readonly TimeSpan FindDelay = TimeSpan.FromMilliseconds(150);

    private bool isBusy;
    private string enteredId = "";
    private string statusText = "Ready";
    private string? errorMessage;
    private bool needsApiKey;
    private bool apiKeyRejected;
    private string? loadedId;
    private bool downloadAgainRequested;
    private CancellationTokenSource? loadCancellation;
    private readonly Stopwatch progressTimer = new();

    // The Find bar. Results are counted in the threads on the page, which lag behind
    // YouTubeComments until the next render; searchedThreads says how many were searched.
    private string findText = "";
    private string searchedText = "";
    private int findCount;
    private int findCurrent = -1;
    private bool findPending;
    private CancellationTokenSource? findDelay;
    private int renderedThreads;
    private int searchedThreads;

    [Inject] private YouTubeClient YouTubeClient { get; set; } = null!;
    [Inject] private VideoCache VideoCache { get; set; } = null!;
    [Inject] private Settings Settings { get; set; } = null!;
    [Inject] private NavigationManager NavigationManager { get; set; } = null!;

    [Parameter] public string? Id { get; set; }

    private List<CommentThread> YouTubeComments { get; set; } = [];

    private SavedVideo Metadata { get; set; } = new();

    private int TotalResults => YouTubeComments.Sum(thread => 1 + (thread.Replies?.Comments?.Count ?? 0));

    private string WindowTitle => Metadata.Snippet?.Title is { } title ? $"{title} - Isidor" : "Isidor";

    // YouTube's comment count includes comments the API doesn't return, so the download can
    // finish short of 100%; never show more than that either.
    private ulong? ExpectedComments => Metadata.Statistics?.CommentCount is > 0 and var count ? count : null;

    // Set while opening saved comments: the share of the file read so far.
    private double? openProgress;

    private double? Progress => openProgress ??
                                (ExpectedComments is { } expected ? Math.Clamp(TotalResults / (double)expected, 0, 1) : null);

    private string ProgressText => openProgress == null && ExpectedComments is { } expected
        ? $"{TotalResults:N0} of about {expected:N0} comments"
        : $"{TotalResults:N0} comments";

    private string TimeRemainingText
    {
        get
        {
            if (Progress is not { } done || !progressTimer.IsRunning) return "";
            var elapsed = progressTimer.Elapsed;
            if (elapsed < TimeSpan.FromSeconds(3) || done <= 0) return "Estimating time remaining…";
            if (done >= 1) return "Almost done…";

            var remaining = elapsed * ((1 - done) / done);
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

    // Shows the last search's results while typing, until the next search.
    private string FindResultsText => findText.Length == 0 || searchedText.Length == 0 ? ""
        : findCount == 0 ? "No results"
        : findCount == 1 ? "1 of 1 result"
        : $"{findCurrent + 1:N0} of {findCount:N0} results";

    protected override void OnInitialized()
    {
        Settings.ApiKeyChanged += OnApiKeyChanged;
        Settings.OutdatedWarningChanged += OnOutdatedWarningChanged;
    }

    // Home and every video share this page, so it stays open while the user goes from one video to the next.
    protected override async Task OnParametersSetAsync()
    {
        if (Id == loadedId) return;
        loadedId = Id;
        enteredId = string.IsNullOrWhiteSpace(Id) ? "" : $"https://www.youtube.com/watch?v={Id}";
        await LoadComments();
    }

    private async Task LoadComments()
    {
        loadCancellation?.Cancel();
        loadCancellation = new CancellationTokenSource();
        var cancellationToken = loadCancellation.Token;

        YouTubeComments = [];
        Metadata = new SavedVideo();
        ClearFind();
        errorMessage = null;
        needsApiKey = false;
        apiKeyRejected = false;
        isBusy = false;
        openProgress = null;
        progressTimer.Reset();
        statusText = "Ready";
        if (string.IsNullOrWhiteSpace(Id)) return;

        var videoId = Id;
        var downloadAgain = downloadAgainRequested;
        downloadAgainRequested = false;
        var renderTimer = new Stopwatch();
        try
        {
            isBusy = true;

            var savedMetadata = downloadAgain ? null : await VideoCache.GetMetadata(videoId);
            cancellationToken.ThrowIfCancellationRequested();
            if (savedMetadata != null)
            {
                Metadata = savedMetadata;
            }
            else if (Settings.HasApiKey)
            {
                await ShowStatus("Getting video details…");
                var downloadedMetadata = await YouTubeClient.GetMetadata(videoId, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                if (downloadedMetadata != null)
                {
                    Metadata = VideoCache.ToSavedVideo(downloadedMetadata);
                    await VideoCache.SaveMetadata(Metadata);
                }
            }

            var hasSavedComments = !downloadAgain && await VideoCache.HasComments(videoId);
            cancellationToken.ThrowIfCancellationRequested();
            if (hasSavedComments)
            {
                // Large videos take a while to read, so show the comments as they come.
                openProgress = 0;
                progressTimer.Restart();
                await ShowStatus("Opening saved comments…");
                cancellationToken.ThrowIfCancellationRequested();

                var savedComments = new List<CommentThread>();
                YouTubeComments = savedComments;
                renderTimer.Restart();
                await foreach (var (thread, fileProgress) in VideoCache.ReadComments(videoId))
                {
                    savedComments.Add(thread);
                    if (renderTimer.Elapsed < RenderInterval) continue;
                    openProgress = fileProgress;
                    StateHasChanged();
                    await Task.Delay(1, cancellationToken);
                    renderTimer.Restart();
                }

                openProgress = null;
                statusText = "Opened from cache";
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (!Settings.HasApiKey)
            {
                needsApiKey = true;
                statusText = "API key needed";
                return;
            }

            if (Metadata.Id == null)
            {
                errorMessage = $"There's no YouTube video with the ID \"{videoId}\". Check the URL and try again.";
                statusText = "Video not found";
                return;
            }

            progressTimer.Restart();
            await ShowStatus("Downloading comments…");
            renderTimer.Restart();

            var downloadedComments = new List<CommentThread>();
            YouTubeComments = downloadedComments;
            await foreach (var comment in YouTubeClient.GetComments(videoId, cancellationToken))
            {
                downloadedComments.Add(comment);
                if (renderTimer.Elapsed < RenderInterval) continue;
                StateHasChanged();
                renderTimer.Restart();
            }

            await VideoCache.SaveComments(videoId, downloadedComments);
            Metadata.DownloadedAt = DateTimeOffset.Now;
            await VideoCache.SaveMetadata(Metadata);
            cancellationToken.ThrowIfCancellationRequested();
            statusText = "Done";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The user went to another video; that load owns the page now.
        }
        catch (GoogleApiException exception) when (!cancellationToken.IsCancellationRequested)
        {
            var reason = exception.Error?.Errors?.FirstOrDefault()?.Reason;
            errorMessage = reason switch
            {
                "commentsDisabled" => "Comments are turned off for this video.",
                "quotaExceeded" => "The daily YouTube API quota is used up. Try again after it resets at midnight Pacific Time.",
                _ => exception.Error?.Message ?? exception.Message
            };
            // Invalid, restricted and disabled keys are all reported as 400 Bad Request or 403 Forbidden.
            apiKeyRejected = reason is not ("commentsDisabled" or "quotaExceeded") && (int)exception.HttpStatusCode is 400 or 403;
            statusText = "Download failed";
        }
        catch (HttpRequestException) when (!cancellationToken.IsCancellationRequested)
        {
            errorMessage = "YouTube couldn't be reached. Check your internet connection and try again.";
            statusText = "Download failed";
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                progressTimer.Stop();
                isBusy = false;
            }
        }
    }

    // Replaces the saved comments with new ones from YouTube.
    private async Task DownloadAgain()
    {
        if (!Settings.HasApiKey)
        {
            Settings.ShowOptions();
            return;
        }

        downloadAgainRequested = true;
        await LoadComments();
    }

    protected override void OnAfterRender(bool firstRender)
    {
        // Search the threads that loaded since, staying on the current result.
        renderedThreads = YouTubeComments.Count;
        if (findText.Length == 0 || findPending || searchedThreads == renderedThreads) return;
        var (count, current) = (findCount, findCurrent);
        RunFind(keepCurrent: true);
        if (findCount != count || findCurrent != current) StateHasChanged();
    }

    private async Task FindTextChanged()
    {
        findDelay?.Cancel();
        if (findText.Length > 0)
        {
            findDelay = new CancellationTokenSource();
            var token = findDelay.Token;
            findPending = true;
            try
            {
                await Task.Delay(FindDelay, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }

        RunFind(keepCurrent: false);
    }

    private void RunFind(bool keepCurrent)
    {
        findDelay?.Cancel();
        findPending = false;
        findCount = CommentSearch.Find(findText, keepCurrent);
        findCurrent = CommentSearch.GetCurrent();
        searchedText = findText;
        searchedThreads = renderedThreads;
    }

    // Like the browser's find bar: Enter goes to the next result, Shift+Enter to the previous one, Escape clears.
    private async Task FindKeyDown(KeyboardEventArgs e)
    {
        switch (e.Key)
        {
            case "Enter":
                MoveToResult(e.ShiftKey ? -1 : 1);
                break;
            case "Escape" when findText.Length > 0:
                findText = "";
                await FindTextChanged();
                break;
        }
    }

    private void MoveToResult(int delta)
    {
        // Enter before the search started runs it now, landing on the first result.
        if (findPending) RunFind(keepCurrent: false);
        else findCurrent = CommentSearch.Move(delta);
    }

    // The page is about to show other comments: forget the old ones and the search.
    private void ClearFind()
    {
        findDelay?.Cancel();
        findText = "";
        searchedText = "";
        findCount = 0;
        findCurrent = -1;
        findPending = false;
        searchedThreads = 0;
        CommentSearch.Reset();
    }

    private void HideOutdatedWarning() => Settings.ShowOutdatedWarning = false;

    // Options can turn the warning back on while a video is open.
    private void OnOutdatedWarningChanged() => InvokeAsync(StateHasChanged);

    private static string FormatAge(DateTimeOffset time) => (DateTimeOffset.Now.Date - time.Date).Days switch
    {
        <= 0 => "today",
        1 => "yesterday",
        var days => $"{days:N0} days ago"
    };

    // Lets the browser draw the new status before work that keeps it busy, like reading a large video.
    private async Task ShowStatus(string text)
    {
        statusText = text;
        StateHasChanged();
        await Task.Delay(1);
    }

    private async void OnApiKeyChanged()
    {
        if (!(needsApiKey || apiKeyRejected) || !Settings.HasApiKey) return;
        try
        {
            await InvokeAsync(async () =>
            {
                await LoadComments();
                StateHasChanged();
            });
        }
        catch (Exception exception)
        {
            await DispatchExceptionAsync(exception);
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

        // Entering the open video again retries it, e.g. after a failed download.
        if (youTubeId == Id && !isBusy) loadedId = null;
        NavigationManager.NavigateTo($"comments/{youTubeId}");
    }

    public void Dispose()
    {
        Settings.ApiKeyChanged -= OnApiKeyChanged;
        Settings.OutdatedWarningChanged -= OnOutdatedWarningChanged;
        loadCancellation?.Cancel();
        findDelay?.Cancel();
        CommentSearch.Reset();
    }
}
