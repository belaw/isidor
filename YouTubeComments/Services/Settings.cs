namespace YouTubeComments.Services;

/// <summary>User settings, saved in the browser.</summary>
public sealed class Settings
{
    private const string ApiKeySetting = "youtube-api-key";

    public string? ApiKey
    {
        get => BrowserStorage.GetSetting(ApiKeySetting);
        set
        {
            var key = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            if (key == ApiKey) return;
            BrowserStorage.SetSetting(ApiKeySetting, key);
            ApiKeyChanged?.Invoke();
        }
    }

    public bool HasApiKey => !string.IsNullOrEmpty(ApiKey);

    public event Action? ApiKeyChanged;

    /// <summary>Raised by <see cref="ShowOptions"/>; the layout opens the Options dialog.</summary>
    public event Action? OptionsRequested;

    public void ShowOptions() => OptionsRequested?.Invoke();
}
