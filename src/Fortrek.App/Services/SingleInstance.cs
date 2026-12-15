using System.IO.Pipes;
using Avalonia.Threading;

namespace Fortrek.App.Services;

/// <summary>
/// One instance per user: a named mutex decides who runs, and a named pipe (a Unix socket on Linux/macOS) lets a
/// second launch ask the running instance to show its window.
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

    public static void SignalFirstInstance()
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out);
            pipe.Connect(1500);
            pipe.WriteByte(1);
        }
        catch (Exception)
        {
            // the first instance is starting or not listening
        }
    }

    /// <summary>Calls <paramref name="show"/> on the UI thread whenever another launch is attempted.</summary>
    public static void Listen(Action show)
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
                    _ = server.ReadByte();
                    Dispatcher.UIThread.Post(show);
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
