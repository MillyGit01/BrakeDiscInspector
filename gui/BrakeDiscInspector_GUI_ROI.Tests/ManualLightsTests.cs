using BrakeDiscInspector_GUI_ROI.Comms;

public sealed class ManualLightsTests
{
    [Fact]
    public void ReadbackRejectsUnknownSignaturesAndInvalidMasks()
    {
        Assert.Null(ManualLightsState.Decode(new byte[4]));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 1 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x31, 0x4C, 1, 7 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 2, 0 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 0, 8 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x32, 8, 0 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x32, 0, 8 }));
        Assert.Null(ManualLightsState.Decode(new byte[] { 0x4C, 0x33, 1, 1 }));
    }

    [Fact]
    public void TheFirstBitOnlyMeansLampOneWithTheIndependentProtocol()
    {
        Assert.Equal(new ManualLightsState(0, 5, Independent: false), ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 0, 5 }));
        Assert.Equal(new ManualLightsState(7, 7, Independent: false), ManualLightsState.Decode(new byte[] { 0x4C, 0x31, 1, 7 }));
        Assert.Equal(new ManualLightsState(1, 7), ManualLightsState.Decode(new byte[] { 0x4C, 0x32, 1, 7 }));
    }

    [Fact]
    public async Task EachLampCanBeChangedWithoutReplacingAnyOtherRequest()
    {
        using var plc = new SimulatedPlcClient(new PlcConfig("localhost", 0, 1));
        await plc.ConnectAsync();
        for (byte mask = 0; mask <= 7; mask++)
        {
            for (int lamp = 1; lamp <= 3; lamp++)
                await plc.SetManualLightAsync(lamp, (mask & (1 << (lamp - 1))) != 0);

            var expected = new ManualLightsState(mask, mask);
            Assert.Equal(expected, await plc.ReadManualLightsAsync());
            Assert.Equal(expected, ManualLightsState.Decode(new byte[] { 0x4C, 0x32, mask, mask }));
        }

        await plc.ReleaseManualLightsAsync();
        Assert.Equal(new ManualLightsState(0, 0), await plc.ReadManualLightsAsync());
    }

    [Fact]
    public async Task ConcurrentRequestsForDifferentLampsDoNotLoseUpdates()
    {
        using var plc = new SimulatedPlcClient(new PlcConfig("localhost", 0, 1));
        await plc.ConnectAsync();
        await plc.SetManualLightAsync(2, true);
        Assert.Equal(new ManualLightsState(2, 2), await plc.ReadManualLightsAsync());
        await Task.WhenAll(
            Task.Run(() => plc.SetManualLightAsync(1, true)),
            Task.Run(() => plc.SetManualLightAsync(2, false)),
            Task.Run(() => plc.SetManualLightAsync(3, true)));
        Assert.Equal(new ManualLightsState(5, 5), await plc.ReadManualLightsAsync());
    }

    [Fact]
    public async Task InvalidCancelledAndDisconnectedCommandsLeaveTheRequestsIntact()
    {
        using var plc = new SimulatedPlcClient(new PlcConfig("localhost", 0, 1));
        await plc.ConnectAsync();
        await plc.SetManualLightAsync(3, true);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => plc.SetManualLightAsync(0, true));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => plc.SetManualLightAsync(4, true));
        var cancelled = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plc.SetManualLightAsync(1, true, cancelled));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => plc.ReleaseManualLightsAsync(cancelled));
        await plc.DisconnectAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => plc.SetManualLightAsync(1, true));
        await Assert.ThrowsAsync<InvalidOperationException>(() => plc.ReleaseManualLightsAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => plc.ReadManualLightsAsync());
        await plc.ConnectAsync();
        Assert.Equal(new ManualLightsState(4, 4), await plc.ReadManualLightsAsync());
    }

    [Fact]
    public async Task ReleasingTheLightsPreservesActiveCaptureAndOtherPlcSignals()
    {
        using var plc = new SimulatedPlcClient(new PlcConfig("localhost", 0, 1));
        await plc.ConnectAsync();
        await plc.SetInputAsync(PlcSignalId.StartInspection, true);
        var before = await plc.ReadAsync();
        await plc.SetManualLightAsync(2, true);
        Assert.Equal(new ManualLightsState(2, 7), await plc.ReadManualLightsAsync());
        await plc.SetManualLightAsync(2, false);
        Assert.Equal(new ManualLightsState(0, 7), await plc.ReadManualLightsAsync());
        await plc.SetManualLightAsync(1, true);
        await plc.ReleaseManualLightsAsync();
        Assert.Equal(new ManualLightsState(0, 7), await plc.ReadManualLightsAsync());
        var after = await plc.ReadAsync();
        Assert.All(before, pair => Assert.Equal(pair.Value, after[pair.Key]));
        await plc.SetInputAsync(PlcSignalId.StartInspection, false);
        Assert.Equal(new ManualLightsState(0, 0), await plc.ReadManualLightsAsync());
    }
}
