using System.Diagnostics;
using System.Security.Cryptography;

namespace Slide.Browser.Engine;

/// <summary>Starts the engine, learns where it listens, and ends it with Slide.</summary>
public sealed class EngineHost : IDisposable
{
    private const string Listening = "DevTools listening on ";
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(15);

    private readonly Process _process;
    private readonly IDisposable? _job;
    private readonly Queue<string> _log;

    private EngineHost(Process process, IDisposable? job, Queue<string> log, Uri address, string token)
    {
        (_process, _job, _log, Address, Token, ProcessId) = (process, job, log, address, token, process.Id);
    }

    public Uri Address { get; }
    public string Token { get; }
    public int ProcessId { get; }
    public bool HasExited => _process.HasExited;

    /// <summary>The engine's last lines, for an error page.</summary>
    public string Log { get { lock (_log) return string.Join('\n', _log); } }

    public Task ExitedAsync(CancellationToken cancel = default) => _process.WaitForExitAsync(cancel);

    /// <summary>
    /// The engine to run: <c>SLIDE_ENGINE</c>, else beside Slide, else the one built in this
    /// repository. Null when there is none.
    /// </summary>
    public static string? Find()
    {
        var name = OperatingSystem.IsWindows() ? "blood-browser.exe" : "blood-browser";
        if (Environment.GetEnvironmentVariable("SLIDE_ENGINE") is { Length: > 0 } chosen)
            return File.Exists(chosen) ? chosen : null;
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            foreach (var path in (string[])[Path.Combine(folder.FullName, name), Path.Combine(folder.FullName, "artifacts", "engine", name)])
                if (File.Exists(path)) return path;
        }
        return null;
    }

    public static async Task<EngineHost> StartAsync(string executable, CancellationToken cancel = default,
        bool blockThirdPartyCookies = true)
    {
        var token = RandomNumberGenerator.GetHexString(64, lowercase: true);
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        // A token otherwise blocks localhost sites, hence --allow-private-networks. Uploads and downloads need
        // --allow-local-files; it lets us name files, and web pages still cannot read any (there is a test).
        foreach (var argument in (string[])["serve", "--cdp", "--port=0", "--no-first-page", "--allow-private-networks",
            "--allow-local-files"])
            start.ArgumentList.Add(argument);
        // Never on the command line, where other programs can read it.
        start.Environment["BLOOD_BROWSER_TOKEN"] = token;
        // The processes that run pages may not read or change the user's files: see engine/patches/slide.c.
        start.Environment["BLOOD_BROWSER_SANDBOX"] = "1";
        start.Environment["BLOOD_BROWSER_BLOCK_THIRD_PARTY_COOKIES"] = blockThirdPartyCookies ? "1" : "0";
        // Zone data for Windows builds of the engine, which have none of their own.
        var zones = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable))!, "zoneinfo");
        if (Directory.Exists(zones)) start.Environment["BLOOD_BROWSER_ZONEINFO"] = zones;

        var log = new Queue<string>();
        var address = new TaskCompletionSource<Uri>(TaskCreationOptions.RunContinuationsAsynchronously);
        var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        void Read(object sender, DataReceivedEventArgs line)
        {
            if (line.Data is not { } text) return;
            lock (log)
            {
                log.Enqueue(text);
                while (log.Count > 40) log.Dequeue();
            }
            var at = text.IndexOf(Listening, StringComparison.Ordinal);
            if (at >= 0 && Uri.TryCreate(text[(at + Listening.Length)..].Trim(), UriKind.Absolute, out var uri))
                address.TrySetResult(uri);
        }
        process.OutputDataReceived += Read;
        process.ErrorDataReceived += Read;
        process.Exited += (_, _) => address.TrySetException(new CdpException("The engine stopped while starting."));

        IDisposable? job = null;
        try
        {
            process.Start();
            if (OperatingSystem.IsWindows())
            {
                var windowsJob = new JobObject();
                job = windowsJob;
                windowsJob.Add(process);
            }
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var found = await address.Task.WaitAsync(StartTimeout, cancel).ConfigureAwait(false);
            return new EngineHost(process, job, log, found, token);
        }
        catch (Exception e)
        {
            Stop(process);
            job?.Dispose();
            string said;
            lock (log) said = string.Join('\n', log);
            if (e is OperationCanceledException) throw;
            throw new CdpException($"The engine did not start: {e.Message}\n{said}".TrimEnd());
        }
    }

    public void Dispose()
    {
        Stop(_process);
        _job?.Dispose();
    }

    private static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit(2000);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Never started, or already gone.
        }
        process.Dispose();
    }
}
