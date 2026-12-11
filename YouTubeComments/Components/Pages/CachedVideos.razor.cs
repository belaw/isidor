using Google.Apis.Json;
using Google.Apis.YouTube.v3.Data;
using Microsoft.AspNetCore.Components;

namespace YouTubeComments.Components.Pages;

public partial class CachedVideos : ComponentBase
{
    private List<Video> videos = [];

    protected override void OnInitialized() => videos = LoadVideos().ToList();

    private static IEnumerable<Video> LoadVideos()
    {
        var fileGroups = Directory.Exists(".cache")
            ? Directory.EnumerateFiles(".cache", "*.json").GroupBy(path => Path.GetFileNameWithoutExtension(path).Split('~')[0]).ToList()
            : [];
        foreach (var fileGroup in fileGroups.Where(fileGroup => fileGroup.Any(path => path.EndsWith("~comments.json"))))
        {
            if (fileGroup.Count() == 1)
            {
                yield return new Video
                {
                    Id = fileGroup.Key, Snippet = new VideoSnippet { Title = fileGroup.Key, ChannelTitle = "" }
                };
            }
            else
            {
                using var metadataReadStream =
                    File.OpenRead(fileGroup.Single(path => path.EndsWith("~metadata.json")));
                yield return NewtonsoftJsonSerializer.Instance.Deserialize<Video>(metadataReadStream) ??
                             throw new Exception($"Couldn't deserialize contents of file {fileGroup}");
            }
        }
    }
}
