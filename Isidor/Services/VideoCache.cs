using Google.Apis.Json;
using Google.Apis.YouTube.v3.Data;
using Newtonsoft.Json;

namespace Isidor.Services;

/// <summary>Videos and their comments saved in the browser, so they open without using the API again.</summary>
public sealed class VideoCache
{
    private static readonly NewtonsoftJsonSerializer Serializer = NewtonsoftJsonSerializer.Instance;

    // The same settings as Serializer, for reading a file one item at a time and writing to an open stream.
    private static readonly JsonSerializer ItemSerializer = JsonSerializer.Create(NewtonsoftJsonSerializer.CreateDefaultSettings());

    private bool persistenceRequested;

    /// <summary>
    /// The saved details of a video. Videos saved before the download time was recorded get the time their
    /// comments file was written instead.
    /// </summary>
    public static async Task<SavedVideo?> GetMetadata(string videoId)
    {
        var metadata = await Read<SavedVideo>(MetadataFile(videoId));
        if (metadata is { DownloadedAt: null }) metadata.DownloadedAt = await GetFileTime(CommentsFile(videoId));
        return metadata;
    }

    /// <summary>Video details from the API, ready to save.</summary>
    public static SavedVideo ToSavedVideo(Video video) => Serializer.Deserialize<SavedVideo>(Serializer.Serialize(video));

    /// <summary>
    /// Reads the saved comment threads one by one, so the page can show them while the rest are read.
    /// Each comes with the share of the file read so far, from 0 to 1.
    /// </summary>
    public static async IAsyncEnumerable<(CommentThread Thread, double Progress)> ReadComments(string videoId)
    {
        var bytes = await ReadBytes(CommentsFile(videoId));
        if (bytes == null) yield break;

        using var stream = new MemoryStream(bytes);
        await using var reader = new JsonTextReader(new StreamReader(stream));
        if (!await reader.ReadAsync() || reader.TokenType != JsonToken.StartArray) yield break;

        while (await reader.ReadAsync() && reader.TokenType == JsonToken.StartObject)
        {
            var thread = ItemSerializer.Deserialize<CommentThread>(reader)!;
            yield return (thread, stream.Position / (double)bytes.Length);
        }
    }

    public static Task<bool> HasComments(string videoId) => BrowserStorage.FileExists(CommentsFile(videoId));

    public Task SaveMetadata(SavedVideo metadata) => Write(MetadataFile(metadata.Id), metadata);

    public Task SaveComments(string videoId, List<CommentThread> comments) => Write(CommentsFile(videoId), comments);

    /// <summary>The videos whose comments are saved. Videos saved without details only have their ID.</summary>
    public static async Task<List<SavedVideo>> GetVideos()
    {
        var names = (await BrowserStorage.ListFiles()).Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var videos = new List<SavedVideo>();
        foreach (var videoId in names.Where(name => name.EndsWith("~comments.json")).Select(name => name.Split('~')[0]))
        {
            var metadata = names.Contains(MetadataFile(videoId)) ? await GetMetadata(videoId) : null;
            videos.Add(metadata ?? new SavedVideo
            {
                Id = videoId,
                Snippet = new VideoSnippet { Title = videoId, ChannelTitle = "" },
                DownloadedAt = await GetFileTime(CommentsFile(videoId))
            });
        }

        return videos;
    }

    public static async Task<int> GetVideoCount() =>
        (await BrowserStorage.ListFiles()).Split('\n').Count(name => name.EndsWith("~comments.json"));

    public static async Task<long> GetStorageUsage() => (long)await BrowserStorage.GetStorageUsage();

    public static bool CanExport => BrowserStorage.CanExport();

    /// <summary>
    /// Copies all saved videos to a folder the user picks. Returns the number of videos, or -1 if the user
    /// closed the folder picker. <paramref name="onProgress"/> gets the files copied so far and the total.
    /// </summary>
    public static Task<int> Export(Action<int, int> onProgress) => BrowserStorage.ExportFiles(onProgress);

    /// <summary>Opens the folder picker of the folder input with the given ID, for <see cref="Import"/>.</summary>
    public static void OpenFolderPicker(string inputId) => BrowserStorage.OpenFolderPicker(inputId);

    /// <summary>
    /// Copies the videos in the folder chosen in the folder input with the given ID, replacing saved ones.
    /// Returns the number of videos. <paramref name="onProgress"/> gets the files copied so far and the total.
    /// </summary>
    public static Task<int> Import(string inputId, Action<int, int> onProgress) => BrowserStorage.ImportFiles(inputId, onProgress);

    private static string MetadataFile(string videoId) => $"{videoId}~metadata.json";

    private static string CommentsFile(string videoId) => $"{videoId}~comments.json";

    private static async Task<DateTimeOffset?> GetFileTime(string name) =>
        await BrowserStorage.GetLastModified(name) is >= 0 and var time
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)time).ToLocalTime()
            : null;

    private static async Task<T?> Read<T>(string name)
    {
        var bytes = await ReadBytes(name);
        if (bytes == null) return default;

        using var stream = new MemoryStream(bytes);
        return Serializer.Deserialize<T>(stream);
    }

    private static async Task<byte[]?> ReadBytes(string name)
    {
        var length = await BrowserStorage.ReadFile(name);
        if (length < 0) return null;

        var bytes = new byte[length];
        BrowserStorage.TakeFile(name, bytes);
        return bytes;
    }

    private async Task Write(string name, object value)
    {
        // Serializer.Serialize(value, stream) closes the stream, so write through a writer that leaves it open.
        using var stream = new MemoryStream();
        await using (var writer = new JsonTextWriter(new StreamWriter(stream, leaveOpen: true)))
        {
            ItemSerializer.Serialize(writer, value);
        }

        BrowserStorage.StageFile(name, stream.GetBuffer().AsSpan(0, (int)stream.Length));
        await BrowserStorage.WriteFile(name);

        if (!persistenceRequested)
        {
            persistenceRequested = true;
            await BrowserStorage.RequestPersistence();
        }
    }
}
