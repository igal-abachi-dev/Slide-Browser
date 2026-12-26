using System.Runtime.InteropServices;

namespace Slide.Browser.UI;

/// <summary>Whether the system wants things to move. Read on Windows; elsewhere not asked yet.</summary>
internal static class Motion
{
    private const uint GetClientAreaAnimation = 0x1042;

    public static bool Allowed
    {
        get
        {
            if (!OperatingSystem.IsWindows()) return true;
            var on = 0;
            return !SystemParametersInfo(GetClientAreaAnimation, 0, ref on, 0) || on != 0;
        }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint flags);
}
