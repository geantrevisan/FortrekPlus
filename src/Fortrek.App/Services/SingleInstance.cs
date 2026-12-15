using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Avalonia.Threading;

namespace Fortrek.App.Services;

/// <summary>
/// One instance per user: a named mutex decides who runs, and a named pipe (a Unix socket on Linux/macOS) lets a
/// second launch ask the running instance to show its window, or, when the second launch is a newer version
/// (just installed or updated), to close so the new one takes over.
/// </summary>
public static class SingleInstance
{
    private static readonly string Name = $"FortrekPlus.{Environment.UserName}";
    private static Mutex? _mutex;
    private static CancellationTokenSource? _cts;

    public static bool TryAcquire()
    {
        try
        {
            _mutex = new Mutex(true, OperatingSystem.IsWindows() ? @"Local\" + Name : Name, out var first);
            if (first) return true;
            _mutex.Dispose();
            _mutex = null;
            return false;
        }
        catch (Exception)
        {
            return true; // named mutexes unavailable: run anyway
        }
    }

    private const byte ShowMessage = 1;
    /// <summary>Followed by the sender's version ("1.1.3"): close if it is newer than yours, otherwise show.</summary>
    private const byte NewerVersionMessage = 2;

    public static void SignalFirstInstance() => Send([ShowMessage]);

    /// <summary>First version that closes itself when a newer one asks; older ones are ended.</summary>
    private static readonly Version TakeOverSupported = new(1, 1, 3);

    /// <summary>
    /// Called when another instance already runs. If that instance is an older version it is closed and this
    /// one takes its place: returns true once this process owns the instance. Returns false when the running
    /// one is the same or a newer version; it is then asked to show its window.
    /// </summary>
    public static bool TakeOverOlderInstance()
    {
        var mine = UpdateService.CurrentVersion;

        // On Windows the running copies' versions are read from their executables, so an old one is closed
        // right away, without first popping up its window.
        if (OperatingSystem.IsWindows())
        {
            var others = RunningCopies();
            if (others.Count > 0)
            {
                if (others.Any(o => o.Version >= mine))
                {
                    Dispose(others);
                    Send([ShowMessage]);
                    return false;
                }
                if (others.Any(o => o.Version >= TakeOverSupported))
                {
                    Send(NewerMessage(mine));
                    if (WaitForMutex(TimeSpan.FromSeconds(8)))
                    {
                        Dispose(others);
                        return true;
                    }
                }
                foreach (var (p, _) in others)
                {
                    try
                    {
                        if (!p.HasExited) p.Kill();
                        p.WaitForExit(5000);
                    }
                    catch (Exception)
                    {
                        // already gone, or not ours
                    }
                }
                Dispose(others);
                return WaitForMutex(TimeSpan.FromSeconds(5));
            }
        }

        // Linux/macOS (or processes unreadable): a 1.1.3+ instance closes itself when the sender is newer,
        // otherwise it shows its window
        Send(NewerMessage(mine));
        return WaitForMutex(TimeSpan.FromSeconds(8));
    }

    private static byte[] NewerMessage(Version v) => [NewerVersionMessage, .. Encoding.UTF8.GetBytes(UpdateService.Format(v))];

    /// <summary>
    /// Other running copies of the app in this session (any file name), with their version. Only the app's own
    /// executable counts: the installer and the uninstaller carry the product name too.
    /// </summary>
    private static List<(Process Process, Version Version)> RunningCopies()
    {
        var found = new List<(Process, Version)>();
        int session;
        using (var me = Process.GetCurrentProcess()) session = me.SessionId;
        foreach (var p in Process.GetProcesses())
        {
            var keep = false;
            try
            {
                if (p.Id != Environment.ProcessId && p.SessionId == session && p.MainModule?.FileName is { } path)
                {
                    var info = FileVersionInfo.GetVersionInfo(path);
                    if (info.ProductName?.Trim() == "Fortrek Plus"
                        && string.Equals(info.OriginalFilename?.Trim(), "FortrekPlus.dll", StringComparison.OrdinalIgnoreCase))
                    {
                        found.Add((p, new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart)));
                        keep = true;
                    }
                }
            }
            catch (Exception)
            {
                // another user's or a protected process
            }
            if (!keep) p.Dispose();
        }
        return found;
    }

    private static void Dispose(List<(Process Process, Version Version)> list)
    {
        foreach (var (p, _) in list) p.Dispose();
    }

    private static bool WaitForMutex(TimeSpan timeout)
    {
        try
        {
            _mutex ??= new Mutex(false, OperatingSystem.IsWindows() ? @"Local\" + Name : Name);
            return _mutex.WaitOne(timeout);
        }
        catch (AbandonedMutexException)
        {
            return true; // the previous owner was ended: the mutex is ours now
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void Send(byte[] message)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            pipe.Connect(1500);
            pipe.Write(message);
        }
        catch (Exception)
        {
            // the first instance is starting or not listening
        }
    }

    /// <summary>
    /// Calls <paramref name="show"/> on the UI thread whenever another launch is attempted, or
    /// <paramref name="quit"/> when that launch is a newer version that takes over.
    /// </summary>
    public static void Listen(Action show, Action quit)
    {
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                    await server.WaitForConnectionAsync(ct);
                    var kind = server.ReadByte();
                    var rest = new MemoryStream();
                    await server.CopyToAsync(rest, ct);
                    var newer = kind == NewerVersionMessage
                        && UpdateService.ParseVersion(Encoding.UTF8.GetString(rest.ToArray())) is { } theirs
                        && theirs > UpdateService.CurrentVersion;
                    Dispatcher.UIThread.Post(newer ? quit : show);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception)
                {
                    await Task.Delay(1000, ct).ConfigureAwait(false);
                }
            }
        }, ct);
    }

    public static void Release()
    {
        _cts?.Cancel();
        if (_mutex is null) return;
        try { _mutex.ReleaseMutex(); } catch { /* not owner */ }
        _mutex.Dispose();
        _mutex = null;
    }
}
