namespace Fortrek.Core.Protocol;

/// <summary>
/// Command bytes of the Compx (VID 0x3554) vendor protocol, recovered from HIDUsb.dll.
/// Packet: [0x08, cmd, 0x00, addrHi, addrLo, len, data x10, checksum] (17 bytes),
/// checksum = 0x55 - sum(bytes[0..15]).
/// </summary>
public enum CompxCommand : byte
{
    SetPcDriverStatus = 0x02,
    ReadOnline = 0x03,
    ReadBattery = 0x04,
    WriteFlash = 0x07,
    ReadFlash = 0x08,
    ClearSetting = 0x09,
    ReadConfig = 0x0E,
    SetCurrentConfig = 0x0F,
    ReadVersion = 0x12,
}

public static class CompxChecksum
{
    /// <summary>0x55 minus the byte sum of buffer[start..end).</summary>
    public static byte Compute(ReadOnlySpan<byte> buffer, int start, int end)
    {
        byte sum = 0;
        for (var i = start; i < end; i++) sum += buffer[i];
        return (byte)(0x55 - sum);
    }

    /// <summary>Flash values are stored as (value, 0x55 - value) pairs.</summary>
    public static byte Pair(byte value) => (byte)(0x55 - value);
}
