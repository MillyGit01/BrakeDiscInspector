using BrakeDiscInspector_GUI_ROI.Comms;

public sealed class ManualLightsTests
{
    [Fact]
    public void ReadbackRequiresTheRunningLightingProtocol()
    {
        Assert.Null(ManualLightsState.Decode(new byte[4]));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 1 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x31, 0x4C, 1, 7 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 2, 0 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 0, 8 }));
        Assert.Equal(new ManualLightsState(false, 5), ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 0, 5 }));
        Assert.Equal(new ManualLightsState(true, 7), ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 1, 7 }));
    }

    [Fact]
    public async Task ReleasingTheLightsPreservesActiveCaptureAndOtherPlcSignals()
    {
        using var plc = new SimulatedPlcClient(new PlcConfig("localhost", 0, 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => plc.SetManualLightsAsync(true));
        await plc.ConnectAsync();
        await plc.SetInputAsync(PlcSignalId.StartInspection, true);
        var before = await plc.ReadAsync();
        await plc.SetManualLightsAsync(true);
        Assert.Equal(new ManualLightsState(true, 7), await plc.ReadManualLightsAsync());
        await plc.SetManualLightsAsync(false);
        Assert.Equal(new ManualLightsState(false, 7), await plc.ReadManualLightsAsync());
        var after = await plc.ReadAsync();
        Assert.All(before, pair => Assert.Equal(pair.Value, after[pair.Key]));
        await plc.SetInputAsync(PlcSignalId.StartInspection, false);
        Assert.Equal(new ManualLightsState(false, 0), await plc.ReadManualLightsAsync());
        await plc.DisconnectAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => plc.ReadManualLightsAsync());
    }
}
