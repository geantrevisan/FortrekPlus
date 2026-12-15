using Fortrek.Core.Hid;

namespace Fortrek.Core.Protocol;

/// <summary>Low-level transport for the Compx vendor protocol (report ID 0x08, 17-byte reports).</summary>
public sealed class CompxDevice : IDisposable
{
    public const ushort VendorId = 0x3554;
    public const byte ReportId = 0x08;
    public const int ReportLength = 17;
    public const int MaxChunk = 10;

    private readonly HidDevice _hid;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public HidDeviceInfo Info => _hid.Info;
    public bool IsWireless { get; }

    /// <summary>Sets bit 7 of the length byte (used by the original driver for some dongles).</summary>
    public bool LengthFlag { get; set; }

    private CompxDevice(HidDevice hid, bool wireless)
    {
        _hid = hid;
        IsWireless = wireless;
    }

    /// <summary>Known product IDs (from the original Config.ini): F511 = USB cable, F5D5 = 2.4G receiver.</summary>
    public static readonly IReadOnlyDictionary<ushort, string> KnownProducts = new Dictionary<ushort, string>
    {
        [0xF511] = "USB",
        [0xF5D5] = "2.4G",
    };

    public static IEnumerable<HidDeviceInfo> FindCandidates() =>
        HidDevice.Enumerate(VendorId)
            .Where(IsCandidate)
            .DistinctBy(d => d.Path)
            .OrderBy(d => KnownProducts.ContainsKey(d.ProductId) ? 0 : 1)
            .ThenBy(d => d.ProductId == 0xF511 ? 0 : 1) // prefer cable when both are present
            .ThenBy(d => d.InputReportLength == ReportLength && d.OutputReportLength == ReportLength ? 0 : 1);

    /// <summary>
    /// The vendor collection (usage page 0xFF00+) with 17-byte reports. Linux/macOS share one node per interface,
    /// where the reported lengths may be the interface maximum, so larger reports are accepted there too.
    /// </summary>
    internal static bool IsCandidate(HidDeviceInfo d) =>
        d.UsagePage >= 0xFF00 && (OperatingSystem.IsWindows()
            ? d.InputReportLength == ReportLength && d.OutputReportLength == ReportLength
            : d.InputReportLength >= ReportLength && d.OutputReportLength >= ReportLength);

    /// <summary>Why the last <see cref="OpenFirst"/> found a candidate but could not open it (e.g. missing udev rule), or null.</summary>
    public static string? LastOpenError { get; private set; }

    public static CompxDevice Open(HidDeviceInfo info) => new(HidDevice.Open(info), info.ProductId != 0xF511);

    public static CompxDevice? OpenFirst()
    {
        string? error = null;
        foreach (var info in FindCandidates())
        {
            try
            {
                var dev = new CompxDevice(HidDevice.Open(info), info.ProductId != 0xF511);
                LastOpenError = null;
                return dev;
            }
            catch (IOException e)
            {
                error ??= e.Message; // try next candidate
            }
        }
        LastOpenError = error;
        return null;
    }

    public static byte[] BuildPacket(CompxCommand cmd, int address, byte length, ReadOnlySpan<byte> data, bool lengthFlag = false)
    {
        var p = new byte[ReportLength];
        p[0] = ReportId;
        p[1] = (byte)cmd;
        p[2] = 0;
        p[3] = (byte)(address >> 8);
        p[4] = (byte)address;
        p[5] = (byte)(length | (lengthFlag ? 0x80 : 0));
        data[..Math.Min(data.Length, MaxChunk)].CopyTo(p.AsSpan(6));
        p[16] = CompxChecksum.Compute(p, 0, 16);
        return p;
    }

    /// <summary>Sends a packet and waits for the matching response (same command byte).</summary>
    public async Task<byte[]?> TransactAsync(CompxCommand cmd, int address, byte length, ReadOnlyMemory<byte> data,
        int retries = 3, CancellationToken ct = default)
    {
        var packet = BuildPacket(cmd, address, length, data.Span, LengthFlag);
        await _lock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            for (var attempt = 0; attempt < retries; attempt++)
            {
                _hid.FlushInput();
                await _hid.WriteAsync(packet, ct).ConfigureAwait(false);
                var deadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(300);
                while (DateTime.UtcNow < deadline)
                {
                    var resp = await _hid.ReadAsync(deadline - DateTime.UtcNow, ct).ConfigureAwait(false);
                    if (resp is null) break;
                    if (resp.Length >= ReportLength && resp[0] == ReportId && resp[1] == (byte)cmd
                        && (cmd is not (CompxCommand.ReadFlash or CompxCommand.WriteFlash) || (resp[3] == packet[3] && resp[4] == packet[4])))
                        return resp;
                }
            }
            return null;
        }
        finally
        {
            _lock.Release();
        }
    }

    public Task<byte[]?> SimpleCommandAsync(CompxCommand cmd, byte arg = 0, bool withArg = false, CancellationToken ct = default) =>
        TransactAsync(cmd, 0, (byte)(withArg ? 1 : 0), withArg ? new byte[] { arg } : Array.Empty<byte>(), ct: ct);

    /// <summary>Reads <paramref name="count"/> bytes of configuration flash starting at <paramref name="address"/>.</summary>
    public async Task<byte[]> ReadFlashAsync(int address, int count, CancellationToken ct = default)
    {
        var result = new byte[count];
        for (var offset = 0; offset < count; offset += MaxChunk)
        {
            var n = (byte)Math.Min(MaxChunk, count - offset);
            var resp = await TransactAsync(CompxCommand.ReadFlash, address + offset, n, Array.Empty<byte>(), ct: ct).ConfigureAwait(false)
                       ?? throw new TimeoutException($"Sem resposta ao ler flash 0x{address + offset:X4}.");
            Array.Copy(resp, 6, result, offset, n);
        }
        return result;
    }

    /// <summary>Writes bytes to configuration flash (chunked in 10-byte packets).</summary>
    public async Task WriteFlashAsync(int address, ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        for (var offset = 0; offset < data.Length; offset += MaxChunk)
        {
            var n = Math.Min(MaxChunk, data.Length - offset);
            var resp = await TransactAsync(CompxCommand.WriteFlash, address + offset, (byte)n, data.Slice(offset, n), ct: ct).ConfigureAwait(false)
                       ?? throw new TimeoutException($"Sem resposta ao gravar flash 0x{address + offset:X4}.");
            _ = resp;
        }
    }

    public void Dispose()
    {
        _hid.Dispose();
        _lock.Dispose();
    }
}
