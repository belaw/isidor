using System.Runtime.InteropServices.JavaScript;
using Microsoft.AspNetCore.Components;
using Isidor.Services;

namespace Isidor.Components.Pages;

public partial class CachedVideos : ComponentBase
{
    private const string ImportInputId = "import-folder";

    private List<SavedVideo>? videos;
    private bool canExport;
    private string statusText = "";

    // The copy in progress, shown in a dialog once the folder is chosen.
    private string? transferTitle;
    private string? transferText;
    private int transferDone;
    private int? transferTotal;

    private string? errorTitle;
    private string? errorText;

    [Inject] private VideoCache videoCache { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        canExport = videoCache.CanExport;
        await LoadVideos();
    }

    private async Task LoadVideos()
    {
        statusText = "Opening…";
        videos = await videoCache.GetVideos();
        statusText = videos.Count == 1 ? "1 object" : $"{videos.Count:N0} objects";
        var outdated = videos.Count(video => video.IsOutdated);
        if (outdated > 0) statusText += $" (* {outdated:N0} downloaded over 30 days ago)";
    }

    private void OpenImportPicker() => videoCache.OpenFolderPicker(ImportInputId);

    private async Task Import()
    {
        await Transfer("Importing", "Copying videos into this browser…", "Import failed",
            async () =>
            {
                var count = await videoCache.Import(ImportInputId, ShowProgress);
                await LoadVideos();
                statusText = count switch
                {
                    0 => "The folder has no exported videos",
                    1 => "Imported 1 video",
                    _ => $"Imported {count:N0} videos"
                };
            });
    }

    private async Task Export()
    {
        await Transfer("Exporting", "Copying the saved videos into the folder…", "Export failed",
            async () =>
            {
                var count = await videoCache.Export(ShowProgress);
                if (count >= 0) statusText = count == 1 ? "Exported 1 video" : $"Exported {count:N0} videos";
            });
    }

    private async Task Transfer(string title, string text, string failedTitle, Func<Task> copy)
    {
        transferTitle = title;
        transferText = text;
        transferDone = 0;
        transferTotal = null;
        try
        {
            await copy();
        }
        catch (JSException exception)
        {
            errorTitle = failedTitle;
            errorText = exception.Message.Contains("QuotaExceeded")
                ? "There isn't enough free disk space for the videos."
                : $"The videos couldn't be copied. {exception.Message}";
            statusText = failedTitle;
        }
        finally
        {
            transferTitle = null;
        }
    }

    private void ShowProgress(int done, int total)
    {
        transferDone = done;
        transferTotal = total;
        StateHasChanged();
    }
}
