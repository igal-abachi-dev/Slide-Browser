using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Slide.Browser.Engine;

/// <summary>
/// A Windows job that ends its processes when Slide goes away, however it goes: the handle closes
/// with our process. The engine's own page processes are born inside the same job. Each of them may
/// hold only so much memory, so that one runaway page ends alone rather than with the whole PC.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class JobObject : IDisposable
{
    private const int ExtendedLimitInformation = 9;
    private const uint KillOnJobClose = 0x2000, LimitProcessMemory = 0x100;
    /// <summary>Room for a large web app, and for the engine to hold a large download.</summary>
    private const int DefaultLimitMb = 4096;

    private readonly SafeFileHandle _handle;

    public JobObject()
    {
        _handle = CreateJobObjectW(0, 0);
        if (_handle.IsInvalid) throw new Win32Exception();
        // SLIDE_PAGE_MEMORY_MB changes the cap, for tests and for unusual machines.
        var megabytes = int.TryParse(Environment.GetEnvironmentVariable("SLIDE_PAGE_MEMORY_MB"), out var set) && set >= 256
            ? set
            : DefaultLimitMb;
        var limits = new ExtendedLimits
        {
            Basic = { LimitFlags = KillOnJobClose | LimitProcessMemory },
            ProcessMemoryLimit = (nuint)megabytes * 1024 * 1024,
        };
        if (!SetInformationJobObject(_handle, ExtendedLimitInformation, ref limits, (uint)Marshal.SizeOf<ExtendedLimits>()))
            throw new Win32Exception();
    }

    public void Add(Process process)
    {
        if (!AssignProcessToJobObject(_handle, process.SafeHandle)) throw new Win32Exception();
    }

    public void Dispose() => _handle.Dispose();

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimits
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize;
        public nuint MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimits
    {
        public BasicLimits Basic;
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [DllImport("kernel32", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObjectW(nint attributes, nint name);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref ExtendedLimits limits, uint size);

    [DllImport("kernel32", SetLastError = true)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);
}
