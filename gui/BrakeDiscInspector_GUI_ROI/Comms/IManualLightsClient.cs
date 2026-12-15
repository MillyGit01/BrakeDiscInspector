using System;
using System.Buffers.Binary;
using System.Threading;
using System.Threading.Tasks;

namespace BrakeDiscInspector_GUI_ROI.Comms;

public readonly record struct ManualLightsState(byte RequestedMask, byte OutputMask, bool Independent = true)
{
    internal const int DbNumber = 161;
    internal const int RequestOffset = 2;
    internal const int BlockLength = 4;
    internal const byte AllLights = 0b111;

    internal static int RequestBit(int lampNumber)
    {
        if (lampNumber is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(lampNumber));

        return lampNumber - 1;
    }

    internal static ManualLightsState? Decode(ReadOnlySpan<byte> block)
    {
        if (block.Length != BlockLength || block[3] > AllLights)
            return null;

        byte request = block[RequestOffset];
        return BinaryPrimitives.ReadUInt16BigEndian(block) switch
        {
            0x4C32 when request <= AllLights => new ManualLightsState(request, block[3]),
            // In the old PLC program bit 0 requests all lamps. Only release is safe.
            0x4C31 when request <= 1 => new ManualLightsState(
                request == 1 ? AllLights : (byte)0, block[3], Independent: false),
            _ => null
        };
    }
}

public interface IManualLightsClient
{
    Task<ManualLightsState?> ReadManualLightsAsync(CancellationToken ct = default);
    Task SetManualLightAsync(int lampNumber, bool enabled, CancellationToken ct = default);
    Task ReleaseManualLightsAsync(CancellationToken ct = default);
}
