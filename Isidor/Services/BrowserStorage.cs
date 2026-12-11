using System.Runtime.InteropServices.JavaScript;

namespace Isidor.Services;

/// <summary>The functions of wwwroot/js/storage.js.</summary>
internal static partial class BrowserStorage
{
    private const string Module = "storage";

    public static Task Load() => JSHost.ImportAsync(Module, "../js/storage.js");

    /// <summary>Loads a file and returns its size in bytes, or -1 if there is no such file.</summary>
    [JSImport("readFile", Module)]
    public static partial Task<int> ReadFile(string name);

    [JSImport("fileExists", Module)]
    public static partial Task<bool> FileExists(string name);

    /// <summary>When a file was last written, in milliseconds since 1970, or -1 if there is no such file.</summary>
    [JSImport("getLastModified", Module)]
    public static partial Task<double> GetLastModified(string name);

    /// <summary>Copies the file loaded by <see cref="ReadFile"/> into a buffer of its size.</summary>
    [JSImport("takeFile", Module)]
    public static partial void TakeFile(string name, [JSMarshalAs<JSType.MemoryView>] Span<byte> buffer);

    /// <summary>Hands the contents of a file to <see cref="WriteFile"/>.</summary>
    [JSImport("stageFile", Module)]
    public static partial void StageFile(string name, [JSMarshalAs<JSType.MemoryView>] Span<byte> buffer);

    [JSImport("writeFile", Module)]
    public static partial Task WriteFile(string name);

    /// <summary>The names of all saved files, one per line.</summary>
    [JSImport("listFiles", Module)]
    public static partial Task<string> ListFiles();

    [JSImport("getStorageUsage", Module)]
    public static partial Task<double> GetStorageUsage();

    [JSImport("requestPersistence", Module)]
    public static partial Task<bool> RequestPersistence();

    [JSImport("getSetting", Module)]
    public static partial string? GetSetting(string key);

    [JSImport("setSetting", Module)]
    public static partial void SetSetting(string key, string? value);

    [JSImport("canExport", Module)]
    public static partial bool CanExport();

    [JSImport("exportFiles", Module)]
    public static partial Task<int> ExportFiles(
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number>>] Action<int, int> onProgress);

    [JSImport("openFolderPicker", Module)]
    public static partial void OpenFolderPicker(string inputId);

    [JSImport("importFiles", Module)]
    public static partial Task<int> ImportFiles(string inputId,
        [JSMarshalAs<JSType.Function<JSType.Number, JSType.Number>>] Action<int, int> onProgress);
}
