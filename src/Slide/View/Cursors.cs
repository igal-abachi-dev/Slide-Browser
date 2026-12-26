using Avalonia.Input;

namespace Slide.Browser.View;

/// <summary>The page's CSS cursor names as system cursors, each made once.</summary>
internal static class Cursors
{
    private static readonly Dictionary<StandardCursorType, Cursor> Made = [];

    public static Cursor For(string css) => Get(css switch
    {
        "pointer" or "grab" or "grabbing" => StandardCursorType.Hand,
        "text" or "vertical-text" => StandardCursorType.Ibeam,
        "wait" => StandardCursorType.Wait,
        "progress" => StandardCursorType.AppStarting,
        "crosshair" or "cell" => StandardCursorType.Cross,
        "help" => StandardCursorType.Help,
        "move" or "all-scroll" => StandardCursorType.SizeAll,
        "not-allowed" or "no-drop" => StandardCursorType.No,
        "col-resize" or "ew-resize" or "e-resize" or "w-resize" => StandardCursorType.SizeWestEast,
        "row-resize" or "ns-resize" or "n-resize" or "s-resize" => StandardCursorType.SizeNorthSouth,
        "none" => StandardCursorType.None,
        _ => StandardCursorType.Arrow,
    });

    private static Cursor Get(StandardCursorType type) =>
        Made.TryGetValue(type, out var cursor) ? cursor : Made[type] = new Cursor(type);
}
