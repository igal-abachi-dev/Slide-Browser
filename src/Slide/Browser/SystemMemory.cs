using System.Runtime.InteropServices;

namespace Slide.Browser.Browser;

/// <summary>Whether the PC is running short of memory.</summary>
internal static class SystemMemory
{
    private const ulong Gigabyte = 1UL << 30;

    public static bool IsLow()
    {
        if (!OperatingSystem.IsWindows()) return false;
        var status = new Status { Length = (uint)Marshal.SizeOf<Status>() };
        return GlobalMemoryStatusEx(ref status)
            && status.AvailablePhysical < Math.Max(Gigabyte, status.TotalPhysical / 10);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Status
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPage, AvailablePage, TotalVirtual, AvailableVirtual,
            AvailableExtended;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref Status status);
}
