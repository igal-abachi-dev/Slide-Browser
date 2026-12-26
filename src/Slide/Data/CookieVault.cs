using System.Runtime.InteropServices;
using System.Text;

namespace Slide.Browser.Data;

/// <summary>
/// The cookies that keep sites logged in, in a file only this Windows account can read (DPAPI). It
/// protects a copied or stolen file, not against other programs running as the same user.
/// </summary>
internal static class CookieVault
{
    private const int NoPrompts = 1;

    public static bool Available => OperatingSystem.IsWindows();

    public static void Save(string path, string cookies)
    {
        try
        {
            var sealedBytes = Crypt(Encoding.UTF8.GetBytes(cookies), protect: true);
            if (sealedBytes is null) return;
            var next = path + ".new";
            using (var file = new FileStream(next, FileMode.Create))
            {
                file.Write(sealedBytes);
                file.Flush(flushToDisk: true);
            }
            File.Move(next, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // The sites ask again.
    }

    /// <summary>Null when there is no file, or it is not ours to read.</summary>
    public static string? Load(string path)
    {
        try
        {
            return File.Exists(path) && Crypt(File.ReadAllBytes(path), protect: false) is { } clear
                ? Encoding.UTF8.GetString(clear)
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static void Delete(string path)
    {
        try
        {
            File.Delete(path);
            File.Delete(path + ".new");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static byte[]? Crypt(byte[] input, bool protect)
    {
        var pinned = GCHandle.Alloc(input, GCHandleType.Pinned);
        var output = default(Blob);
        try
        {
            var from = new Blob { Length = input.Length, Data = pinned.AddrOfPinnedObject() };
            var done = protect
                ? CryptProtectData(ref from, 0, 0, 0, 0, NoPrompts, ref output)
                : CryptUnprotectData(ref from, 0, 0, 0, 0, NoPrompts, ref output);
            if (!done) return null;
            var result = new byte[output.Length];
            Marshal.Copy(output.Data, result, 0, result.Length);
            return result;
        }
        finally
        {
            if (output.Data != 0) LocalFree(output.Data);
            pinned.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blob
    {
        public int Length;
        public nint Data;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref Blob input, nint description, nint entropy, nint reserved, nint prompt,
        int flags, ref Blob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref Blob input, nint description, nint entropy, nint reserved, nint prompt,
        int flags, ref Blob output);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
