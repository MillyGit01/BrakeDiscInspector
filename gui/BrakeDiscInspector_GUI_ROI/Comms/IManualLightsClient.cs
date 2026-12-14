using System;
using System.Buffers.Binary;
using System.Threading;
using System.Threading.Tasks;

namespace BrakeDiscInspector_GUI_ROI.Comms;

public readonly record struct ManualLightsState(bool Requested, byte OutputMask)
{
    internal const int DbNumber = 161;
    internal const int RequestOffset = 2;
    internal const int BlockLength = 4;
    internal const byte AllLights = 0b111;

    internal static ManualLightsState? Decode(ReadOnlySpan<byte> block)
    {
        if (block.Length != BlockLength || BinaryPrimitives.ReadUInt16BigEndian(block) != 0x4C31
            || block[RequestOffset] > 1 || block[3] > AllLights)
            return null;

        return new ManualLightsState(block[RequestOffset] == 1, block[3]);
    }
}

public interface IManualLightsClient
{
    Task<ManualLightsState?> ReadManualLightsAsync(CancellationToken ct = default);
    Task SetManualLightsAsync(bool enabled, CancellationToken ct = default);
}
