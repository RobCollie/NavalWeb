using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace NavalWeb;

/// <summary>The few things only the browser can do. Everything else is C#.</summary>
[SupportedOSPlatform("browser")]
internal static partial class Browser
{
    public static Task Load() => JSHost.ImportAsync("browser", "../browser.js");

    [JSImport("present", "browser")]
    internal static partial void Present([JSMarshalAs<JSType.MemoryView>] Span<int> pixels, int width, int height);

    [JSImport("windowSize", "browser")]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] WindowSize();

    [JSImport("save", "browser")]
    internal static partial void Save(string data);

    [JSImport("load", "browser")]
    internal static partial string? Saved();

    [JSImport("focusOrder", "browser")]
    internal static partial void FocusOrder();

    [JSImport("watchPointer", "browser")]
    internal static partial void WatchPointer();

    /// <summary>State, position and where the press began, in CSS pixels on the picture, then wheel steps.</summary>
    [JSImport("readPointer", "browser")]
    [return: JSMarshalAs<JSType.Array<JSType.Number>>]
    internal static partial double[] ReadPointer();

    [JSImport("setCursor", "browser")]
    internal static partial void SetCursor(string name);

    [JSImport("guardKeys", "browser")]
    internal static partial void GuardKeys();

    [JSImport("followLog", "browser")]
    internal static partial void FollowLog();
}
