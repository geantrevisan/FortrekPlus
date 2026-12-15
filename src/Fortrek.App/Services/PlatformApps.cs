using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Fortrek.App.Services;

/// <summary>
/// Which program is in the foreground and which programs have windows, per OS. Names follow the platform's
/// convention for executables: "cs2.exe" on Windows, the process name on Linux (Wine/Proton games keep ".exe")
/// and the executable name inside the bundle on macOS.
/// </summary>
public static class PlatformApps
{
    /// <summary>False where the foreground program cannot be detected (e.g. native Wayland windows).</summary>
    public static bool CanDetectForeground =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || (OperatingSystem.IsLinux() && X11.Available);

    public static string? ForegroundProcessName()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return Win32.Foreground();
            if (OperatingSystem.IsMacOS()) return Mac.Foreground();
            if (OperatingSystem.IsLinux()) return X11.Foreground();
        }
        catch (Exception)
        {
            // platform API unavailable
        }
        return null;
    }

    public static IReadOnlyList<string> WindowedProcessNames()
    {
        IEnumerable<string> names = [];
        try
        {
            if (OperatingSystem.IsWindows()) names = Win32.Windowed();
            else if (OperatingSystem.IsMacOS()) names = Mac.Windowed();
            else if (OperatingSystem.IsLinux()) names = X11.Windowed();
        }
        catch (Exception)
        {
            // platform API unavailable
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Full path of a running program with that name (for its icon), or null.</summary>
    public static string? FindExecutablePath(string name)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(name)))
            {
                using (p)
                {
                    try { if (p.MainModule?.FileName is { } f) return f; } catch { /* access denied (elevated / protected) */ }
                }
            }
        }
        catch { /* ignore */ }
        return null;
    }

    /// <summary>File name a user picks with "Procurar…" in the form the foreground detection reports.</summary>
    public static string NameFromPath(string path)
    {
        if (OperatingSystem.IsMacOS() && path.TrimEnd('/').EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            return Path.GetFileNameWithoutExtension(path.TrimEnd('/'));
        return Path.GetFileName(path);
    }

    private static string? NameFromPid(int pid)
    {
        if (pid <= 0 || pid == Environment.ProcessId) return null;
        if (OperatingSystem.IsLinux())
        {
            try
            {
                var comm = File.ReadAllText($"/proc/{pid}/comm").Trim();
                if (comm.Length < 15) return comm;
                // comm is truncated to 15 characters: take the full name from the command line
                var cmd = File.ReadAllText($"/proc/{pid}/cmdline").Split('\0')[0];
                var name = cmd[(Math.Max(cmd.LastIndexOf('/'), cmd.LastIndexOf('\\')) + 1)..];
                return name.Length > 0 ? name : comm;
            }
            catch (Exception)
            {
                return null;
            }
        }
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static class Win32
    {
        public static string? Foreground()
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return null;
            GetWindowThreadProcessId(hwnd, out var pid);
            return NameFromPid((int)pid) is { } n ? n + ".exe" : null;
        }

        public static IEnumerable<string> Windowed() => Process.GetProcesses()
            .Where(p => { try { return p.MainWindowHandle != IntPtr.Zero && p.Id != Environment.ProcessId; } catch { return false; } })
            .Select(p => p.ProcessName + ".exe");

        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    }

    /// <summary>EWMH properties through XCB (per-request errors, so a closed window never aborts the process).</summary>
    private static class X11
    {
        private const string Lib = "libxcb.so.1";
        private static readonly object Gate = new();
        private static IntPtr _conn;
        private static uint _root, _active, _pid, _clients;
        private static bool _tried;

        public static bool Available
        {
            get
            {
                lock (Gate) return Connect();
            }
        }

        private static bool Connect()
        {
            if (_tried) return _conn != IntPtr.Zero;
            _tried = true;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))) return false;
            try
            {
                var c = xcb_connect(null, out var screen);
                if (c == IntPtr.Zero || xcb_connection_has_error(c) != 0) return false;
                var it = xcb_setup_roots_iterator(xcb_get_setup(c));
                for (var i = 0; i < screen && it.rem > 0; i++) xcb_screen_next(ref it);
                _root = (uint)Marshal.ReadInt32(it.data);
                _active = Atom(c, "_NET_ACTIVE_WINDOW");
                _pid = Atom(c, "_NET_WM_PID");
                _clients = Atom(c, "_NET_CLIENT_LIST");
                _conn = c;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string? Foreground()
        {
            lock (Gate)
            {
                if (!Connect()) return null;
                var w = Property(_root, _active).FirstOrDefault();
                return w == 0 ? null : NameFromPid((int)Property(w, _pid).FirstOrDefault());
            }
        }

        public static IEnumerable<string> Windowed()
        {
            lock (Gate)
            {
                if (!Connect()) return [];
                return Property(_root, _clients)
                    .Select(w => NameFromPid((int)Property(w, _pid).FirstOrDefault()))
                    .OfType<string>()
                    .ToList();
            }
        }

        private static uint Atom(IntPtr c, string name)
        {
            var bytes = Encoding.ASCII.GetBytes(name);
            var cookie = xcb_intern_atom(c, 0, (ushort)bytes.Length, bytes);
            var reply = xcb_intern_atom_reply(c, cookie, out var err);
            if (err != IntPtr.Zero) free(err);
            if (reply == IntPtr.Zero) return 0;
            var atom = (uint)Marshal.ReadInt32(reply, 8);
            free(reply);
            return atom;
        }

        /// <summary>Reads a 32-bit list property (windows, PIDs); empty when the window or property is gone.</summary>
        private static uint[] Property(uint window, uint atom)
        {
            if (atom == 0) return [];
            var cookie = xcb_get_property(_conn, 0, window, atom, 0, 0, 4096);
            var reply = xcb_get_property_reply(_conn, cookie, out var err);
            if (err != IntPtr.Zero) free(err);
            if (reply == IntPtr.Zero) return [];
            try
            {
                var format = Marshal.ReadByte(reply, 1);
                var len = xcb_get_property_value_length(reply);
                if (format != 32 || len < 4) return [];
                var values = new int[len / 4];
                Marshal.Copy(xcb_get_property_value(reply), values, 0, values.Length);
                return Array.ConvertAll(values, v => (uint)v);
            }
            finally
            {
                free(reply);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenIterator { public IntPtr data; public int rem; public int index; }

        [DllImport(Lib)] private static extern IntPtr xcb_connect(string? display, out int screen);
        [DllImport(Lib)] private static extern int xcb_connection_has_error(IntPtr c);
        [DllImport(Lib)] private static extern IntPtr xcb_get_setup(IntPtr c);
        [DllImport(Lib)] private static extern ScreenIterator xcb_setup_roots_iterator(IntPtr setup);
        [DllImport(Lib)] private static extern void xcb_screen_next(ref ScreenIterator it);
        [DllImport(Lib)] private static extern uint xcb_intern_atom(IntPtr c, byte onlyIfExists, ushort len, byte[] name);
        [DllImport(Lib)] private static extern IntPtr xcb_intern_atom_reply(IntPtr c, uint cookie, out IntPtr error);
        [DllImport(Lib)] private static extern uint xcb_get_property(IntPtr c, byte delete, uint window, uint property, uint type, uint offset, uint length);
        [DllImport(Lib)] private static extern IntPtr xcb_get_property_reply(IntPtr c, uint cookie, out IntPtr error);
        [DllImport(Lib)] private static extern IntPtr xcb_get_property_value(IntPtr reply);
        [DllImport(Lib)] private static extern int xcb_get_property_value_length(IntPtr reply);
        [DllImport("libc")] private static extern void free(IntPtr p);
    }

    /// <summary>NSWorkspace through the Objective-C runtime.</summary>
    private static class Mac
    {
        private const string ObjC = "/usr/lib/libobjc.A.dylib";

        public static string? Foreground()
        {
            var app = Send(Workspace(), "frontmostApplication");
            return app == IntPtr.Zero ? null : AppName(app);
        }

        public static IEnumerable<string> Windowed()
        {
            var list = new List<string>();
            var apps = Send(Workspace(), "runningApplications");
            var count = (long)SendNUInt(apps, Sel("count"));
            for (long i = 0; i < count; i++)
            {
                var app = SendIndex(apps, Sel("objectAtIndex:"), (nuint)i);
                if (SendLong(app, Sel("activationPolicy")) != 0) continue; // 0 = regular app with a Dock icon
                if (AppName(app) is { } n) list.Add(n);
            }
            return list;
        }

        private static string? AppName(IntPtr app)
        {
            if (SendInt(app, Sel("processIdentifier")) == Environment.ProcessId) return null;
            var url = Send(app, "executableURL");
            var path = url == IntPtr.Zero ? null : Str(Send(url, "path"));
            return path is null ? Str(Send(app, "localizedName")) : Path.GetFileName(path);
        }

        private static IntPtr Workspace() => Send(objc_getClass("NSWorkspace"), "sharedWorkspace");
        private static IntPtr Send(IntPtr obj, string sel) => obj == IntPtr.Zero ? IntPtr.Zero : SendPtr(obj, Sel(sel));
        private static string? Str(IntPtr nsString) =>
            nsString == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(SendPtr(nsString, Sel("UTF8String")));
        private static IntPtr Sel(string name) => sel_registerName(name);

        [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
        [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendPtr(IntPtr obj, IntPtr sel);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendIndex(IntPtr obj, IntPtr sel, nuint index);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nuint SendNUInt(IntPtr obj, IntPtr sel);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern long SendLong(IntPtr obj, IntPtr sel);
        [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern int SendInt(IntPtr obj, IntPtr sel);
    }
}
