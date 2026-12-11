namespace Isidor.Services;

/// <summary>User settings, saved in the browser.</summary>
public sealed class Settings
{
    private const string ApiKeySetting = "youtube-api-key";
    private const string OutdatedWarningSetting = "outdated-warning";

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

    /// <summary>Whether a video downloaded over 30 days ago shows a warning above its comments. On until turned off.</summary>
    public bool ShowOutdatedWarning
    {
        get => BrowserStorage.GetSetting(OutdatedWarningSetting) != "off";
        set
        {
            if (value == ShowOutdatedWarning) return;
            BrowserStorage.SetSetting(OutdatedWarningSetting, value ? null : "off");
            OutdatedWarningChanged?.Invoke();
        }
    }

    public event Action? OutdatedWarningChanged;

    /// <summary>Raised by <see cref="ShowOptions"/>; the layout opens the Options dialog.</summary>
    public event Action? OptionsRequested;

    public void ShowOptions() => OptionsRequested?.Invoke();
}
