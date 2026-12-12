using System.Runtime.InteropServices.JavaScript;

namespace Isidor.Services;

/// <summary>The Find bar's search in the comments on the page: the functions of wwwroot/js/search.js.</summary>
internal static partial class CommentSearch
{
    private const string Module = "search";

    public static Task Load() => JSHost.ImportAsync(Module, "../js/search.js");

    /// <summary>
    /// Searches the comments for the text, hides threads without a result and returns the number of results.
    /// Goes to the first result, or with <paramref name="keepCurrent"/> stays on the current one.
    /// </summary>
    [JSImport("find", Module)]
    public static partial int Find(string text, bool keepCurrent);

    /// <summary>The current result, counted from 0, or -1 if there is none.</summary>
    [JSImport("getCurrent", Module)]
    public static partial int GetCurrent();

    /// <summary>Goes to the next (1) or previous (-1) result, wrapping around, and returns it.</summary>
    [JSImport("move", Module)]
    public static partial int Move(int delta);

    /// <summary>Forgets the comments on the page and shows every thread again.</summary>
    [JSImport("reset", Module)]
    public static partial void Reset();
}
