using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Fortrek.App.Services;

/// <summary>A newer release found on GitHub.</summary>
public sealed class UpdateInfo(Version version, string tag, string notes, string pageUrl)
{
    public Version Version { get; } = version;
    public string Tag { get; } = tag;
    public string Notes { get; } = notes;
    public string PageUrl { get; } = pageUrl;

    /// <summary>The release file for this system and processor; null when there is none or this copy cannot replace itself.</summary>
    public string? AssetName { get; set; }
    public string? AssetUrl { get; set; }
    public long AssetSize { get; set; }

    /// <summary>The file is the Windows setup program (this copy was installed with it).</summary>
    public bool IsInstaller { get; set; }

    /// <summary>SHA256SUMS.txt published with the release, if any.</summary>
    public string? ChecksumsUrl { get; set; }

    public string VersionText => UpdateService.Format(Version);
}

/// <summary>
/// Checks the GitHub releases of Fortrek Plus and replaces this copy in place:
///  - Windows, installed with the setup program: FortrekPlus-Setup-x.y.z.exe runs silently (it closes the app,
///    keeps the folder and install mode, and reopens it);
///  - Windows, portable copy: FortrekPlus-x.y.z-win-x64.exe replaces the running FortrekPlus.exe (a running exe can be renamed);
///  - Linux: FortrekPlus-x.y.z-linux-{x64|arm64}.tar.gz, its FortrekPlus binary replaces the running one;
///  - macOS: FortrekPlus-x.y.z-macos-{arm64|x64}.zip, its "Fortrek Plus.app" replaces the running bundle.
/// The new version is staged beside this copy and finishes the swap after this process exits (see <see cref="HandleCommandLine"/>).
/// Downloads are checked against the size GitHub reports and, when published, SHA256SUMS.txt.
/// A copy that cannot write its own folder (system package, read-only volume, dotnet run) only gets the release page.
/// </summary>
public static class UpdateService
{
    public const string Repository = "geantrevisan/FortrekPlus";
    public static string ReleasesPage => $"https://github.com/{Repository}/releases";
    private const string OldSuffix = ".old";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"FortrekPlus/{Format(CurrentVersion)}");
        return http;
    }

    public static Version CurrentVersion
    {
        get
        {
            var v = typeof(UpdateService).Assembly.GetName().Version ?? new Version(1, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    public static string Format(Version v) => $"{v.Major}.{v.Minor}.{Math.Max(0, v.Build)}";

    /// <summary>The executable this process runs from (null under "dotnet FortrekPlus.dll").</summary>
    private static string? ExecutablePath
    {
        get
        {
            // any file name: the release's portable copy keeps its download name (FortrekPlus-1.1.0-win-x64.exe)
            var path = Environment.ProcessPath;
            if (path is null) return null;
            var name = Path.GetFileNameWithoutExtension(path);
            return name.Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? null : path;
        }
    }

    /// <summary>macOS: the .app folder this process runs from (…/Fortrek Plus.app/Contents/MacOS/FortrekPlus), or null.</summary>
    private static string? MacBundlePath
    {
        get
        {
            if (!OperatingSystem.IsMacOS() || ExecutablePath is not { } exe) return null;
            var macOs = Directory.GetParent(exe);
            var contents = macOs?.Parent;
            var bundle = contents?.Parent;
            if (macOs?.Name != "MacOS" || contents?.Name != "Contents" || bundle is null) return null;
            return bundle.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? bundle.FullName : null;
        }
    }

    /// <summary>True when this copy was installed with the setup program (Inno Setup leaves its uninstaller beside the exe).</summary>
    public static bool IsInstalledCopy =>
        OperatingSystem.IsWindows() && ExecutablePath is { } exe && File.Exists(Path.Combine(Path.GetDirectoryName(exe)!, "unins000.exe"));

    /// <summary>True when this copy can replace its own files (otherwise updates go through the release page).</summary>
    public static bool CanSelfUpdate
    {
        get
        {
            if (IsInstalledCopy) return true; // the setup asks for administrator rights by itself when needed
            if (OperatingSystem.IsMacOS())
                return MacBundlePath is { } bundle && CanWrite(Path.GetDirectoryName(bundle)!) && CanWrite(Path.Combine(bundle, "Contents", "MacOS"));
            return ExecutablePath is { } exe && CanWrite(Path.GetDirectoryName(exe)!);
        }
    }

    /// <summary>The release file for this system and processor (a regular expression on the asset name), or null.</summary>
    private static string? AssetPattern()
    {
        if (!CanSelfUpdate) return null;
        var arch = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        if (OperatingSystem.IsWindows())
            return IsInstalledCopy ? @"^FortrekPlus-Setup-[\d.]+\.exe$" : $@"^FortrekPlus-[\d.]+-win-{arch}\.exe$";
        if (OperatingSystem.IsLinux()) return $@"^FortrekPlus-[\d.]+-linux-{arch}\.tar\.gz$";
        if (OperatingSystem.IsMacOS()) return $@"^FortrekPlus-[\d.]+-macos-{arch}\.zip$";
        return null;
    }

    /// <summary>Returns the latest release when it is newer than this version, otherwise null.</summary>
    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));

        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Repository}/releases/latest");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await Http.SendAsync(request, timeout.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound) return null; // no release published yet
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var draft) && draft.GetBoolean()) return null;
        if (root.TryGetProperty("prerelease", out var pre) && pre.GetBoolean()) return null;

        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (ParseVersion(tag) is not { } latest || latest <= CurrentVersion) return null;

        var info = new UpdateInfo(latest, tag,
            root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "",
            root.TryGetProperty("html_url", out var page) ? page.GetString() ?? ReleasesPage : ReleasesPage);

        var pattern = AssetPattern();
        var installed = IsInstalledCopy;
        if (root.TryGetProperty("assets", out var assets))
        {
            foreach (var a in assets.EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                var url = a.GetProperty("browser_download_url").GetString() ?? "";
                if (!IsGitHubUrl(url)) continue;
                if (name.StartsWith("SHA256SUMS", StringComparison.OrdinalIgnoreCase))
                    info.ChecksumsUrl = url;
                else if (pattern is not null && Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase))
                {
                    info.AssetName = name;
                    info.AssetUrl = url;
                    info.AssetSize = a.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
                    info.IsInstaller = installed;
                }
            }
        }
        return info;
    }

    /// <summary>"v1.2.3", "1.2", "v1.2.3-beta" → 1.2.3.</summary>
    public static Version? ParseVersion(string tag)
    {
        var m = Regex.Match(tag ?? "", @"(\d+)\.(\d+)(?:\.(\d+))?");
        if (!m.Success) return null;
        return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
            m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
    }

    private static bool IsGitHubUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps &&
        (u.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) ||
         u.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase));

    /// <summary>Downloads the update file and verifies size and SHA-256. Returns the local path.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo info, IProgress<double>? progress, CancellationToken ct)
    {
        if (info.AssetUrl is null || info.AssetName is null)
            throw new InvalidOperationException("Esta versão não tem arquivo de atualização para esta instalação.");

        var assetName = info.AssetName;
        var dir = Path.Combine(Path.GetTempPath(), "FortrekPlus", "update", info.VersionText);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, Path.GetFileName(assetName));
        var part = path + ".part";

        using (var response = await Http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            response.EnsureSuccessStatusCode();
            var total = response.Content.Headers.ContentLength ?? info.AssetSize;
            await using var src = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using var dst = File.Create(part);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                done += read;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        if (info.AssetSize > 0 && new FileInfo(part).Length != info.AssetSize)
        {
            File.Delete(part);
            throw new InvalidDataException("O download veio incompleto. Tente novamente.");
        }

        if (info.ChecksumsUrl is not null)
        {
            var sums = await Http.GetStringAsync(info.ChecksumsUrl, ct).ConfigureAwait(false);
            var expected = sums.Split('\n')
                .Select(l => l.Trim())
                .Where(l => l.EndsWith(assetName, StringComparison.OrdinalIgnoreCase))
                .Select(l => Regex.Match(l, "[0-9a-fA-F]{64}").Value)
                .FirstOrDefault(h => h.Length == 64);
            if (expected is not null)
            {
                string actual;
                await using (var fs = File.OpenRead(part))
                    actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false));
                if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(part);
                    throw new InvalidDataException("O arquivo baixado não confere com o checksum publicado. A atualização foi cancelada.");
                }
            }
        }

        File.Move(part, path, overwrite: true);
        progress?.Report(1.0);
        return path;
    }

    /// <summary>
    /// Stages the downloaded version next to this copy and starts it as a helper (<c>--apply-update</c>).
    /// The caller must exit right after: the helper waits for this process to end, copies itself over this copy
    /// and starts it again. This copy's file is never touched while it runs, because a single-file app keeps
    /// reading its own executable after it has started.
    /// </summary>
    public static void Install(UpdateInfo info, string downloadedFile)
    {
        if (info.IsInstaller)
        {
            // Inno Setup reuses the previous folder and install mode (per user or all users); /SILENT shows only
            // a progress window, and the setup reopens Fortrek Plus when it finishes.
            Process.Start(new ProcessStartInfo(downloadedFile, "/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS")
            {
                UseShellExecute = true,
            })?.Dispose();
            return;
        }
        if (OperatingSystem.IsMacOS()) StageMac(downloadedFile);
        else StageExecutable(downloadedFile);
    }

    /// <summary>FortrekPlus.new.exe on Windows (CreateProcess wants an .exe), FortrekPlus.new elsewhere.</summary>
    private static string StagedExecutable(string exe) =>
        OperatingSystem.IsWindows() ? Path.ChangeExtension(exe, ".new.exe") : exe + ".new";

    private static string MacStagingFolder(string bundle) => Path.Combine(Path.GetDirectoryName(bundle)!, ".fortrekplus-update");

    /// <summary>Windows and Linux: the new single executable becomes FortrekPlus(.exe).new.</summary>
    private static void StageExecutable(string downloadedFile)
    {
        var exe = ExecutablePath ?? throw new InvalidOperationException("Esta cópia do Fortrek Plus não pode se atualizar sozinha.");
        var staged = StagedExecutable(exe);

        if (OperatingSystem.IsWindows())
        {
            File.Copy(downloadedFile, staged, overwrite: true);
        }
        else
        {
            var unpack = Path.Combine(Path.GetDirectoryName(downloadedFile)!, "files");
            if (Directory.Exists(unpack)) Directory.Delete(unpack, recursive: true);
            Directory.CreateDirectory(unpack);
            using (var fs = File.OpenRead(downloadedFile))
            using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                System.Formats.Tar.TarFile.ExtractToDirectory(gz, unpack, overwriteFiles: true);
            var binary = Directory.EnumerateFiles(unpack, "FortrekPlus", SearchOption.AllDirectories).FirstOrDefault()
                         ?? throw new InvalidDataException("O pacote baixado não contém o executável do Fortrek Plus.");
            File.Copy(binary, staged, overwrite: true);
            MakeExecutable(staged);
            Directory.Delete(unpack, recursive: true);
        }

        Launch(staged, "--apply-update", Environment.ProcessId.ToString(), exe);
    }

    /// <summary>macOS: the new bundle is unpacked into a hidden folder beside the installed one.</summary>
    private static void StageMac(string downloadedFile)
    {
        var bundle = MacBundlePath ?? throw new InvalidOperationException("Esta cópia do Fortrek Plus não pode se atualizar sozinha.");
        var staging = MacStagingFolder(bundle);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);

        // ditto keeps permissions, symbolic links and the code signature intact (the .NET zip reader does not)
        if (!Run("/usr/bin/ditto", "-x", "-k", downloadedFile, staging))
            throw new InvalidDataException("Não foi possível descompactar a atualização.");

        var newBundle = Directory.EnumerateDirectories(staging, "*.app", SearchOption.AllDirectories)
            .FirstOrDefault(b => File.Exists(Path.Combine(b, "Contents", "MacOS", "FortrekPlus")))
            ?? throw new InvalidDataException("O pacote baixado não contém o Fortrek Plus.app.");

        Launch(Path.Combine(newBundle, "Contents", "MacOS", "FortrekPlus"), "--apply-update", Environment.ProcessId.ToString(), bundle);
    }

    /// <summary>
    /// Handles the two command lines of the update hand-over, before any window exists. Returns true when this
    /// process was only the helper and must exit.
    /// <list type="bullet">
    /// <item><c>--apply-update &lt;pid&gt; &lt;target&gt;</c>: the staged new version. Waits for the old one to exit,
    /// copies itself over <c>target</c> (the executable, or the .app on macOS) and starts it with <c>--updated</c>.</item>
    /// <item><c>--updated</c>: the updated copy. Removes the staged files.</item>
    /// </list>
    /// </summary>
    public static bool HandleCommandLine(string[] args)
    {
        var i = Array.IndexOf(args, "--apply-update");
        if (i >= 0 && i + 2 < args.Length && int.TryParse(args[i + 1], out var pid))
        {
            WaitForExit(pid);
            var target = args[i + 2];
            try
            {
                if (OperatingSystem.IsMacOS()) ReplaceBundle(target);
                else ReplaceExecutable(target);
            }
            catch (Exception e)
            {
                // could not write: the previous version is still in place, is started again below and shows why
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(ErrorFile)!);
                    File.WriteAllText(ErrorFile, $"Não foi possível substituir \"{target}\": {e.Message}");
                }
                catch (Exception) { }
            }
            if (OperatingSystem.IsMacOS()) Run("/usr/bin/open", "-n", target, "--args", "--updated");
            else Launch(target, "--updated");
            return true;
        }

        if (args.Contains("--updated")) CleanUpStaging();
        return false;
    }

    private static void ReplaceExecutable(string target)
    {
        var self = Environment.ProcessPath ?? throw new InvalidOperationException();
        var temp = target + ".tmp";
        Retry(() => File.Copy(self, temp, overwrite: true));
        if (!OperatingSystem.IsWindows()) MakeExecutable(temp);

        // Windows refuses to overwrite a file someone still has open (the old process finishing, an antivirus scan),
        // but it does let a busy executable be renamed: move the old one aside first.
        var old = target + OldSuffix;
        if (File.Exists(old)) TryDelete(old);
        if (File.Exists(target)) Retry(() => File.Move(target, old, overwrite: true));
        try
        {
            Retry(() => File.Move(temp, target, overwrite: true));
        }
        catch
        {
            if (!File.Exists(target) && File.Exists(old)) File.Move(old, target);
            throw;
        }
        TryDelete(old);
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (Exception) { /* still in use: removed after the next start */ }
    }

    /// <summary>Where the helper leaves the reason of a failed update for the restarted app to show.</summary>
    private static string ErrorFile => Path.Combine(Path.GetTempPath(), "FortrekPlus", "update", "erro.txt");

    /// <summary>The reason the last update could not be applied, once; null when it worked.</summary>
    public static string? TakeLastError()
    {
        try
        {
            if (!File.Exists(ErrorFile)) return null;
            var text = File.ReadAllText(ErrorFile).Trim();
            File.Delete(ErrorFile);
            return text.Length == 0 ? null : text;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static void ReplaceBundle(string target)
    {
        var self = Environment.ProcessPath ?? throw new InvalidOperationException();
        var newBundle = Directory.GetParent(self)!.Parent!.Parent!.FullName; // …/X.app/Contents/MacOS/FortrekPlus
        var old = target + OldSuffix;
        if (Directory.Exists(old)) Directory.Delete(old, recursive: true);
        Directory.Move(target, old);
        if (Run("/usr/bin/ditto", newBundle, target))
        {
            Directory.Delete(old, recursive: true);
        }
        else
        {
            if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
            Directory.Move(old, target);
        }
    }

    /// <summary>Removes what the hand-over leaves behind; the helper may still be exiting, hence the retries.</summary>
    private static void CleanUpStaging()
    {
        try
        {
            if (MacBundlePath is { } bundle)
            {
                var staging = MacStagingFolder(bundle);
                if (Directory.Exists(staging)) Retry(() => Directory.Delete(staging, recursive: true));
            }
            else if (ExecutablePath is { } exe)
            {
                if (File.Exists(StagedExecutable(exe))) Retry(() => File.Delete(StagedExecutable(exe)));
                if (File.Exists(exe + OldSuffix)) TryDelete(exe + OldSuffix);
            }
        }
        catch (Exception)
        {
            // left for the next update, which overwrites it
        }
    }

    private static void WaitForExit(int pid)
    {
        try
        {
            using var old = Process.GetProcessById(pid);
            // it asked for this update and is closing; if it hangs, it would keep its files locked forever
            if (!old.WaitForExit(30_000))
            {
                old.Kill();
                old.WaitForExit(10_000);
            }
        }
        catch (ArgumentException) { /* already gone */ }
        catch (InvalidOperationException) { }
    }

    private static void Retry(Action action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (IOException) when (attempt < 20) { Thread.Sleep(500); }
            catch (UnauthorizedAccessException) when (attempt < 20) { Thread.Sleep(500); }
        }
    }

    private static void MakeExecutable(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(path, File.GetUnixFileMode(path)
            | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
    }

    private static void Launch(string exe, params string[] args)
    {
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        foreach (var a in args) psi.ArgumentList.Add(a);
        Process.Start(psi)?.Dispose();
    }

    private static bool Run(string exe, params string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            return p is not null && p.WaitForExit(120_000) && p.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool CanWrite(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, $".fortrekplus-write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
