using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Slide.Browser.Tests.Engine;

/// <summary>One engine and its page processes, whatever other Slides are open on the same PC.</summary>
internal static class EngineTree
{
    /// <summary>The engine and its children that are still running. The caller disposes them.</summary>
    public static List<Process> Of(int engine, string path)
    {
        var tree = new List<Process>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
        {
            if (process.Id == engine || ParentOf(process) == engine) tree.Add(process);
            else process.Dispose();
        }
        return tree;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BasicInformation
    {
        public nint ExitStatus, Peb, Affinity, Priority, Id, Parent;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(nint process, int kind, ref BasicInformation info, int size, out int used);

    private static int? ParentOf(Process process)
    {
        try
        {
            var info = new BasicInformation();
            return NtQueryInformationProcess(process.Handle, 0, ref info, Marshal.SizeOf<BasicInformation>(), out _) == 0
                ? (int)info.Parent
                : null;
        }
        catch (System.ComponentModel.Win32Exception) { return null; }
        catch (InvalidOperationException) { return null; } // It has left.
    }
}
