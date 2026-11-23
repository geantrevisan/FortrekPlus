using Fortrek.Core.Model;
using Fortrek.Core.Protocol;

namespace Fortrek.Core.Services;

public enum ConnectionState { Disconnected, ReceiverOnly, Connected }

/// <param name="Charging">Status byte of the battery report (the original driver's "IsCharg"), or cable connected and not full.</param>
/// <param name="Wired">Connected through the USB cable (PID F511).</param>
public sealed record BatteryStatus(int Percent, int Millivolts, bool Charging, bool Wired);

/// <summary>
/// Keeps a connection to the mouse, polls status and applies settings with minimal flash writes.
/// All public members are thread-safe; events are raised on a thread-pool thread.
/// </summary>
public sealed class MouseService : IAsyncDisposable
{
    private readonly DpiCodec _codec = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CompxDevice? _device;
    private byte[]? _image;
    private Task? _loop;

    public DpiCodec Codec => _codec;
    public ConnectionState State { get; private set; }
    public BatteryStatus? Battery { get; private set; }
    public string? FirmwareVersion { get; private set; }
    public string? DeviceName => _device is null ? null : (_device.IsWireless ? "Fortrek (2.4G)" : "Fortrek (USB)");
    public MouseSettings? Current { get; private set; }
    public byte[]? RawImage => _image?.ToArray();

    public event EventHandler? StateChanged;
    public event EventHandler<MouseSettings>? SettingsLoaded;
    public event EventHandler<BatteryStatus>? BatteryChanged;
    /// <summary>Raised when the active DPI stage changes on the device (e.g. via the DPI button).</summary>
    public event EventHandler<int>? DpiStageChanged;

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(800);
    public TimeSpan BatteryInterval { get; set; } = TimeSpan.FromSeconds(15);

    public void Start() => _loop ??= Task.Run(() => RunAsync(_cts.Token));

    private DateTime _lastBattery = DateTime.MinValue;

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await _gate.WaitAsync(ct);
                try
                {
                    await TickAsync(ct);
                }
                finally
                {
                    _gate.Release();
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                DropDevice();
            }
            try { await Task.Delay(PollInterval, ct); } catch (OperationCanceledException) { break; }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        if (_device is null)
        {
            _device = CompxDevice.OpenFirst();
            if (_device is null)
            {
                SetState(ConnectionState.Disconnected);
                return;
            }
        }

        var online = await _device.SimpleCommandAsync(CompxCommand.ReadOnline, ct: ct);
        if (online is null)
        {
            DropDevice();
            return;
        }
        var isOnline = !_device.IsWireless || online[6] == 1;
        if (_device.IsWireless && CompxDevice.FindCandidates().Any(d => d.ProductId == 0xF511))
        {
            // the USB cable was plugged in: switch to the wired interface (reopened on the next tick)
            DropDevice();
            return;
        }
        if (!isOnline)
        {
            SetState(ConnectionState.ReceiverOnly);
            return;
        }

        if (State != ConnectionState.Connected || _image is null)
        {
            await LoadAsync(ct);
            SetState(ConnectionState.Connected);
            _lastBattery = DateTime.MinValue;
        }

        else
        {
            await SyncDpiStageAsync(ct);
        }

        if (DateTime.UtcNow - _lastBattery >= BatteryInterval)
        {
            await RefreshBatteryCoreAsync(ct);
            _lastBattery = DateTime.UtcNow;
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        var ver = await _device!.SimpleCommandAsync(CompxCommand.ReadVersion, ct: ct);
        if (ver is not null) FirmwareVersion = $"{ver[6]:X2}.{ver[7]:X2}";
        _image = await _device.ReadFlashAsync(0, FlashLayout.ImageSize, ct);
        Current = FlashLayout.Decode(_image, _codec);
        await LoadKeyTablesAsync(Current, ct);
        SettingsLoaded?.Invoke(this, Current.Clone());
    }

    /// <summary>Reads the combo/macro records referenced by the button slots (other records are never read).</summary>
    private async Task LoadKeyTablesAsync(MouseSettings s, CancellationToken ct)
    {
        for (var i = 0; i < MouseSettings.ButtonSlots; i++)
        {
            var b = s.Buttons[i];
            if (b.IsCombo)
            {
                var raw = await _device!.ReadFlashAsync(KeyTables.ComboAddress(i), KeyTables.ComboReadLength, ct);
                s.Combos[i] = KeyTables.DecodeCombo(raw);
            }
            else if (b.IsMacro && b.P1 < MouseSettings.ButtonSlots)
            {
                var addr = KeyTables.MacroAddress(b.P1);
                var head = await _device!.ReadFlashAsync(addr, KeyTables.MacroHeaderLength, ct);
                int count = head[0x1F];
                if (count is 0 or > MacroRecord.MaxEvents) continue;
                var full = await _device.ReadFlashAsync(addr, KeyTables.MacroLength(count), ct);
                s.Macros[b.P1] = KeyTables.DecodeMacro(full);
            }
        }
    }

    /// <summary>Writes (and verifies) the combo/macro records that the new settings need and that differ from the mouse.</summary>
    private async Task<int> WriteKeyTablesAsync(MouseSettings settings, MouseSettings? current, CancellationToken ct)
    {
        var written = 0;
        for (var i = 0; i < MouseSettings.ButtonSlots; i++)
        {
            var b = settings.Buttons[i];
            if (b.IsCombo && settings.Combos[i] is { Keys.Count: > 0 } combo
                && !(current?.Buttons[i].IsCombo == true && combo.Equals(current.Combos[i])))
            {
                await WriteVerifiedAsync(KeyTables.ComboAddress(i), KeyTables.EncodeCombo(combo), ct);
                written++;
            }
            if (b.IsMacro && b.P1 < MouseSettings.ButtonSlots && settings.Macros[b.P1] is { Events.Count: > 0 } macro
                && !macro.Equals(current?.Macros[b.P1]))
            {
                await WriteVerifiedAsync(KeyTables.MacroAddress(b.P1), KeyTables.EncodeMacro(macro), ct);
                written++;
            }
        }
        return written;
    }

    private async Task WriteVerifiedAsync(int addr, byte[] data, CancellationToken ct)
    {
        await _device!.WriteFlashAsync(addr, data, ct);
        var back = await _device.ReadFlashAsync(addr, data.Length, ct);
        if (!back.AsSpan().SequenceEqual(data))
            throw new IOException($"Verificação falhou em 0x{addr:X3}: esperado {Convert.ToHexString(data)}, lido {Convert.ToHexString(back)}.");
    }

    private async Task SyncDpiStageAsync(CancellationToken ct)
    {
        var b = await _device!.ReadFlashAsync(0x04, 2, ct);
        if (b[1] != CompxChecksum.Pair(b[0]) || _image is null) return;
        if (_image[0x04] == b[0]) return;
        _image[0x04] = b[0];
        _image[0x05] = b[1];
        if (Current is not null) Current.CurrentDpiStage = b[0];
        DpiStageChanged?.Invoke(this, b[0]);
    }

    private async Task RefreshBatteryCoreAsync(CancellationToken ct)
    {
        var b = await _device!.SimpleCommandAsync(CompxCommand.ReadBattery, ct: ct);
        if (b is null) return;
        var pct = Math.Clamp((int)b[6], 0, 100);
        var mv = (b[8] << 8) | b[9];
        var wired = !_device.IsWireless;
        var status = new BatteryStatus(pct, mv, b[7] != 0 || (wired && pct < 100), wired);
        Battery = status;
        BatteryChanged?.Invoke(this, status);
    }

    public async Task RefreshBatteryAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_device is not null && State == ConnectionState.Connected)
                await RefreshBatteryCoreAsync(ct);
        }
        finally { _gate.Release(); }
    }

    /// <summary>Re-reads the configuration from the mouse.</summary>
    public async Task<MouseSettings> ReloadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            EnsureConnected();
            await LoadAsync(ct);
            return Current!.Clone();
        }
        finally { _gate.Release(); }
    }

    /// <summary>Writes only the groups that changed and verifies them by reading back.</summary>
    /// <returns>Number of groups written.</returns>
    /// <param name="keepDeviceDpiStage">Keep the stage currently selected on the mouse instead of the one in <paramref name="settings"/>.</param>
    public async Task<int> ApplyAsync(MouseSettings settings, bool keepDeviceDpiStage = true, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            EnsureConnected();
            await SyncDpiStageAsync(ct);
            var oldImg = _image!;
            if (keepDeviceDpiStage)
            {
                settings = settings.Clone();
                settings.CurrentDpiStage = Math.Min(oldImg[0x04], settings.DpiStageCount - 1);
            }
            // records first, so a button never points at a stale combo/macro
            var tables = await WriteKeyTablesAsync(settings, Current, ct);
            var newImg = FlashLayout.Encode(settings, _codec, oldImg);
            var changed = FlashLayout.ChangedGroups(oldImg, newImg).ToList();
            foreach (var (addr, len) in changed)
            {
                await _device!.WriteFlashAsync(addr, newImg.AsMemory(addr, len), ct);
                var back = await _device.ReadFlashAsync(addr, len, ct);
                if (!back.AsSpan().SequenceEqual(newImg.AsSpan(addr, len)))
                    throw new IOException($"Verificação falhou em 0x{addr:X2}: esperado {Convert.ToHexString(newImg, addr, len)}, lido {Convert.ToHexString(back)}.");
                Array.Copy(back, 0, oldImg, addr, len);
            }
            var previous = Current;
            Current = FlashLayout.Decode(oldImg, _codec);
            for (var i = 0; i < MouseSettings.ButtonSlots; i++)
            {
                Current.Combos[i] = settings.Combos[i] ?? previous?.Combos[i];
                Current.Macros[i] = settings.Macros[i]?.Clone() ?? previous?.Macros[i];
            }
            return changed.Count + tables;
        }
        finally { _gate.Release(); }
    }

    /// <summary>Restores factory settings (command 0x09) and reloads.</summary>
    public async Task<MouseSettings> FactoryResetAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            EnsureConnected();
            _ = await _device!.SimpleCommandAsync(CompxCommand.ClearSetting, ct: ct)
                ?? throw new TimeoutException("O mouse não respondeu ao comando de restauração.");
            await Task.Delay(500, ct);
            await LoadAsync(ct);
            return Current!.Clone();
        }
        finally { _gate.Release(); }
    }

    private void EnsureConnected()
    {
        if (_device is null || State != ConnectionState.Connected || _image is null)
            throw new InvalidOperationException("Mouse não conectado.");
    }

    private void DropDevice()
    {
        _device?.Dispose();
        _device = null;
        _image = null;
        SetState(ConnectionState.Disconnected);
    }

    private void SetState(ConnectionState s)
    {
        if (State == s) return;
        State = s;
        if (s != ConnectionState.Connected) _image = s == ConnectionState.Disconnected ? null : _image;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        if (_loop is not null)
        {
            try { await _loop; } catch { /* ignore */ }
        }
        _device?.Dispose();
        _cts.Dispose();
    }
}
