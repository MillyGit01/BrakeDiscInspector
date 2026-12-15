using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using BrakeDiscInspector_GUI_ROI;
using BrakeDiscInspector_GUI_ROI.Comms;

public sealed class CommsViewModelTests
{
    [Fact]
    public async Task NanoProviderIsAvailableWithoutLoadingSdkAndRequiresASelector()
    {
        Assert.Contains(CameraProviders.TeledyneNano, CameraProviders.All);
        using var camera = CameraClientFactory.Create(new CameraConfig(CameraProviders.TeledyneNano, "", ""));
        Assert.IsType<SpinnakerCameraClient>(camera);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => camera.ConnectAsync());
        Assert.Contains("Buscar Nano", error.Message);
        Assert.False(camera.IsConnected);
    }

    [Fact]
    public void NanoSelectorAcceptsOnlyMatchingSerialOrIpAndFiltersOtherCameras()
    {
        Assert.True(NanoDevice.IsNano("Teledyne DALSA", "Nano-M2590"));
        Assert.True(NanoDevice.IsNano("DALSA", "Genie Nano-M2590"));
        Assert.False(NanoDevice.IsNano("Teledyne FLIR", "BFS-PGE-120S4M"));
        Assert.False(NanoDevice.IsNano("Other", "Nano-M2590"));
        var camera = new NanoDevice("Nano-M2590", "S123", "192.0.2.15");
        Assert.True(camera.Matches(" s123 "));
        Assert.True(camera.Matches("192.0.2.15"));
        Assert.False(camera.Matches(""));
        Assert.False(camera.Matches("S1234"));
        Assert.False(camera.Matches("Nano-M2590"));
    }

    [Fact]
    public void NanoOverridesAreOptionalAndSupportDecimalComma()
    {
        var defaults = new NanoSettings().Parse();
        Assert.Null(defaults.Exposure);
        Assert.Null(defaults.Gain);
        var settings = new NanoSettings("11150", "1,5").Parse();
        Assert.Equal(11150d, settings.Exposure);
        Assert.Equal(1.5d, settings.Gain);
        Assert.Throws<InvalidOperationException>(() => new NanoSettings("bad").Parse());
        Assert.Throws<InvalidOperationException>(() => new NanoSettings("", "NaN").Parse());
    }

    [Fact]
    public async Task NanoEditorSavesSettingsAndPreviewsOnlySelectedDeviceWithoutPlcWrites()
    {
        var plc = new RecordingPlcClient(new PlcConfig("localhost", 0, 1), isConnected: true);
        CommsSettingsSnapshot? saved = null;
        var captured = new List<CameraConfig>();
        var displayed = new List<CameraFrame>();
        using var vm = new CommsViewModel(plc.Config, "S7", (_, _) => plc,
            new CameraConfig(CameraProviders.Folder, @"C:\Photos", "", timeoutMs: 2345),
            config => new PreviewClient(config, captured),
            (snapshot, _) => { saved = snapshot; return Task.CompletedTask; }, null, 100, true, false, false,
            displayFrameAsync: (frame, _) => { displayed.Add(frame); return Task.CompletedTask; });
        vm.AddCameraCommand.Execute(null);
        vm.CameraProvider = CameraProviders.TeledyneNano;
        vm.SelectNanoCommand.Execute(new NanoDevice("Nano-M2590", "S42", "192.0.2.42"));
        vm.NanoExposureUs = "11150";
        vm.NanoGain = "1,5";
        vm.SaveSettingsCommand.Execute(null);
        Assert.Equal("S42", saved?.CameraSerialNumber);
        Assert.Equal(new NanoSettings("11150", "1,5"), saved?.CameraNano);
        Assert.Equal("", saved?.CameraSource);
        var clone = vm.LayoutCameras[1].Clone();
        Assert.Equal(saved?.CameraNano, clone.Nano);
        Assert.Null(vm.LayoutCameras[0].Nano);
        vm.SelectedCamera = vm.LayoutCameras[0];
        Assert.False(vm.IsNanoCameraProvider);
        Assert.Equal(@"C:\Photos", vm.CameraSource);
        vm.SelectedCamera = vm.LayoutCameras[1];
        Assert.True(vm.IsNanoCameraProvider);
        await vm.PreviewNanoAsync();
        var capture = Assert.Single(captured);
        Assert.Equal("S42", capture.SerialNumber);
        Assert.Equal(2345, capture.TimeoutMs);
        Assert.Equal(2, capture.Index);
        Assert.Equal(clone.Nano, capture.Nano);
        Assert.NotNull(vm.NanoPreview);
        Assert.Same(vm.NanoPreview, Assert.Single(displayed).Pixels);
        Assert.Empty(plc.WriteHistory);
        Assert.Empty(plc.TurningTableHistory);
        vm.CameraSerialNumber = "S43";
        Assert.Null(vm.NanoPreview);
    }

    private sealed class PreviewClient(CameraConfig config, List<CameraConfig> captured) : ICameraClient
    {
        public CameraConfig Config => config;
        public bool IsConnected { get; private set; }
        public Task ConnectAsync(CancellationToken ct = default) { IsConnected = true; return Task.CompletedTask; }
        public Task DisconnectAsync() { IsConnected = false; return Task.CompletedTask; }
        public Task<CameraFrame> AcquireAsync(CancellationToken ct = default)
            => throw new InvalidOperationException("Preview should use the in-memory path.");
        public Task<CameraFrame> AcquireForInspectionAsync(CancellationToken ct)
        {
            captured.Add(config);
            var pixels = SpinnakerCameraClient.CopyMono8Frame(new { Width = 2, Height = 1, Stride = 2, ManagedData = new byte[] { 1, 2 } });
            return Task.FromResult(new CameraFrame("", DateTimeOffset.UtcNow, config.Provider, pixels));
        }
        public void Dispose() => IsConnected = false;
    }

    [Fact]
    public async Task PlcMenuTogglesOnlyTheSelectedLampAndCanReleaseAll()
    {
        var config = new PlcConfig("localhost", 0, 1);
        using var plc = new SimulatedPlcClient(config);
        using var vm = new CommsViewModel(config, "Simulation", (_, _) => plc,
            new CameraConfig(CameraProviders.Disabled, "", ""), CameraClientFactory.Create,
            null, null, 50, true, false, false);
        var command = vm.SetManualLightsCommand;
        Assert.False(command.CanExecute(vm.ManualLamps[0]));
        await vm.ConnectAsync();
        await WaitForAsync(() => command.CanExecute(vm.ManualLamps[0]));
        Assert.False(command.CanExecute("on"));
        Assert.False(command.CanExecute(new ManualLamp(4, false, false)));
        var firstClick = vm.ManualLamps[1];
        command.Execute(firstClick);
        await WaitForAsync(() => vm.ManualLamps[1].Requested && !command.IsExecuting);
        Assert.Equal(new ManualLightsState(2, 2), await plc.ReadManualLightsAsync());
        Assert.Equal("Apagar", vm.ManualLamps[1].ActionText);
        Assert.False(command.CanExecute(firstClick));
        command.Execute(vm.ManualLamps[2]);
        await WaitForAsync(() => vm.ManualLamps[2].Requested && !command.IsExecuting);
        Assert.Equal(new ManualLightsState(6, 6), await plc.ReadManualLightsAsync());
        command.Execute(vm.ManualLamps[1]);
        await WaitForAsync(() => !vm.ManualLamps[1].Requested && !command.IsExecuting);
        Assert.Equal(new ManualLightsState(4, 4), await plc.ReadManualLightsAsync());
        command.Execute(vm.ManualLamps[0]);
        await WaitForAsync(() => vm.ManualLamps[0].Requested && !command.IsExecuting);
        Assert.Equal(new ManualLightsState(5, 5), await plc.ReadManualLightsAsync());
        command.Execute("off");
        await WaitForAsync(() => vm.ManualLamps.All(lamp => lamp.IsOn == false) && !command.IsExecuting);
        Assert.Equal(new ManualLightsState(0, 0), await plc.ReadManualLightsAsync());
        await vm.DisconnectAsync();
        Assert.All(vm.ManualLamps, lamp =>
        {
            Assert.Null(lamp.IsOn);
            Assert.False(command.CanExecute(lamp));
        });
        Assert.False(command.CanExecute("off"));
    }

    [Fact]
    public async Task LegacyLightingProtocolAllowsReleaseButNeverTurnsAllLampsOn()
    {
        var config = new PlcConfig("localhost", 0, 1);
        using var plc = new LegacyLightsPlc(config);
        using var vm = new CommsViewModel(config, "S7", (_, _) => plc,
            new CameraConfig(CameraProviders.Disabled, "", ""), CameraClientFactory.Create,
            null, null, 50, true, false, false);
        await vm.ConnectAsync();
        var command = vm.SetManualLightsCommand;
        await WaitForAsync(() => command.CanExecute("off"));
        Assert.All(vm.ManualLamps, lamp => Assert.False(command.CanExecute(lamp)));
        command.Execute("off");
        await WaitForAsync(() => !command.IsExecuting && vm.ManualLamps.All(lamp => lamp.IsOn == false));
        Assert.False(command.CanExecute("on"));
        Assert.All(vm.ManualLamps, lamp => Assert.False(command.CanExecute(lamp)));
        await vm.DisconnectAsync();
    }

    [Fact]
    public async Task OlderPlcWithoutLightingCanConnectWithLightingButtonsDisabled()
    {
        var config = new PlcConfig("localhost", 0, 1);
        using var plc = new RecordingPlcClient(config, isConnected: true);
        using var vm = new CommsViewModel(config, "S7", (_, _) => plc,
            new CameraConfig(CameraProviders.Disabled, "", ""), CameraClientFactory.Create,
            null, null, 50, true, false, false);
        await vm.ConnectAsync();
        await WaitForAsync(() => vm.ManualLightsStatus.Contains("no disponible"));
        Assert.All(vm.ManualLamps, lamp => Assert.False(vm.SetManualLightsCommand.CanExecute(lamp)));
        Assert.False(vm.SetManualLightsCommand.CanExecute("off"));
        await vm.DisconnectAsync();
    }

    [Fact]
    public async Task ToggleOutput_WhenS7Disconnected_DoesNotWriteAndReportsDisconnected()
    {
        var plcConfig = new PlcConfig("192.168.0.1", 0, 1);
        var cameraConfig = new CameraConfig(CameraProviders.Disabled, string.Empty, string.Empty);
        var plcClient = new RecordingPlcClient(plcConfig, isConnected: false);

        using var vm = new CommsViewModel(
            plcConfig,
            "S7",
            (_, _) => plcClient,
            cameraConfig,
            _ => new NoopCameraClient(cameraConfig),
            saveSettingsAsync: null,
            inspectImageAsync: null,
            pollIntervalMs: 100,
            requirePartPresent: true,
            autoConnectOnStartup: false,
            autoRunInspection: false);

        vm.ToggleOutputCommand.Execute(PlcSignalId.OpenGripper);

        await WaitForAsync(() => vm.ConnectionStatus == "PLC is disconnected");

        Assert.Empty(plcClient.WriteHistory);
        Assert.Equal("PLC is disconnected", vm.CycleStatus);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task StartInspection_InspectsBothCameraFramesInOrderAndPublishesAggregate(
        bool firstOk, bool secondOk, bool expectedOk)
    {
        var plcConfig = new PlcConfig("localhost", 0, 1);
        var plc = new SimulatedPlcClient(plcConfig);
        var frames = new ConcurrentQueue<(string Path, bool Busy, bool Complete)>();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var vm = new CommsViewModel(
            plcConfig, "Emulating", (_, _) => plc,
            new CameraConfig(CameraProviders.Folder, "", ""), config => new FrameCameraClient(config),
            saveSettingsAsync: null,
            inspectImageAsync: async (path, ct) =>
            {
                var signals = await plc.ReadAsync(ct);
                frames.Enqueue((path, signals[PlcSignalId.Busy], signals[PlcSignalId.InspectionComplete]));
                return path == "front.png" ? firstOk : secondOk;
            },
            pollIntervalMs: 50, requirePartPresent: true, autoConnectOnStartup: false, autoRunInspection: true);

        await vm.ConnectAsync();
        vm.SetLayoutContext("inspection", new ObservableCollection<LayoutCameraConfig>
        {
            new() { Alias = "front", Provider = CameraProviders.Folder, Enabled = true },
            new() { Alias = "back", Provider = CameraProviders.Folder, Enabled = true }
        }, recipeNumber: 1, lightingNumber: 1, availableRecipeNumbers: new[] { 1 });
        // Reverse collection order after layout indexing: the PLC cycle still uses the assigned camera indices.
        vm.LayoutCameras.Move(1, 0);
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.CycleStatus) && vm.CycleStatus.StartsWith("Cycle finished:"))
                finished.TrySetResult();
        };
        await plc.SetInputAsync(PlcSignalId.StartInspection, true);
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(new[] { ("front.png", true, false), ("back.png", true, false) }, frames.ToArray());
        Assert.Equal("front", vm.CameraAlias);
        var finalSignals = await plc.ReadAsync();
        Assert.False(finalSignals[PlcSignalId.Busy]);
        Assert.False(finalSignals[PlcSignalId.Error]);
        Assert.True(finalSignals[PlcSignalId.InspectionComplete]);
        Assert.Equal(expectedOk, finalSignals[PlcSignalId.ResultOk]);
        Assert.Equal(!expectedOk, finalSignals[PlcSignalId.ResultNg]);
        Assert.Equal(expectedOk ? "Cycle finished: OK" : "Cycle finished: NG", vm.CycleStatus);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CameraCycle_DisplaysUninspectedCapturesAndDoesNotReloadInspectedFrames(bool inspect)
    {
        var config = new PlcConfig("localhost", 0, 1);
        var plc = new RecordingPlcClient(config, isConnected: true);
        var displayed = new List<string>();
        var inspected = new List<string>();
        using var vm = new CommsViewModel(config, "S7", (_, _) => plc,
            new CameraConfig(CameraProviders.TeledyneNano, "", "", alias: "Nano", serialNumber: "S42"),
            camera => new FrameCameraClient(camera), null, null, 100, false, false, inspect,
            inspectFrameAsync: (frame, _) => { inspected.Add(frame.FilePath); return Task.FromResult<bool?>(true); },
            displayFrameAsync: (frame, _) => { displayed.Add(frame.FilePath); return Task.CompletedTask; });

        await vm.AcquireImageCycleAsync();
        Assert.Equal("Nano.png", vm.LastAcquiredImagePath);
        Assert.Equal(inspect ? Array.Empty<string>() : new[] { "Nano.png" }, displayed);
        Assert.Equal(inspect ? new[] { "Nano.png" } : Array.Empty<string>(), inspected);
    }

    [Theory]
    [InlineData(0, 1154, 693, 2592, 2048)]
    [InlineData(90, 1154, 693, 2592, 2048)]
    [InlineData(180, 1154, 693, 2592, 2048)]
    [InlineData(270, 1154, 693, 2592, 2048)]
    [InlineData(90, 640, 960, 2592, 2048)]
    [InlineData(90, 1280, 720, 600, 900)]
    public void RotatedCanvasFitsWholeImage(int angle, double width, double height, double iw, double ih)
    {
        var scale = Math.Min(width / iw, height / ih) * MainWindow.RotatedFitScale(width, height, iw, ih, angle);
        var drawnWidth = scale * (angle % 180 == 0 ? iw : ih);
        var drawnHeight = scale * (angle % 180 == 0 ? ih : iw);
        Assert.True(drawnWidth <= width + 0.001 && drawnHeight <= height + 0.001);
        Assert.True(Math.Abs(drawnWidth - width) < 0.001 || Math.Abs(drawnHeight - height) < 0.001);
    }

    private sealed class FrameCameraClient(CameraConfig config) : ICameraClient
    {
        public CameraConfig Config => config;
        public bool IsConnected => true;
        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task DisconnectAsync() => Task.CompletedTask;
        public Task<CameraFrame> AcquireAsync(CancellationToken ct = default)
            => Task.FromResult(new CameraFrame(config.Alias + ".png", DateTimeOffset.UtcNow, config.Provider));
        public void Dispose() { }
    }

    [Fact]
    public void Mono8CaptureOwnsPixelsAndHonorsRowPaddingAfterSdkRelease()
    {
        byte[] sdk = { 1, 2, 255, 255, 3, 4, 255, 255 };
        var pixels = FlirBlackflyCameraClient.CopyMono8Frame(new { Width = 2, Height = 2, Stride = 4, ManagedData = sdk });
        Assert.NotNull(pixels);
        Assert.True(pixels.IsFrozen);
        Array.Clear(sdk);
        var actual = new byte[4];
        pixels.CopyPixels(actual, 2, 0);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, actual);
        Assert.Null(FlirBlackflyCameraClient.CopyMono8Frame(new { Width = 4, Height = 4, Stride = 4, ManagedData = sdk }));
    }

    [Fact]
    public void FlirProvider_IgnoresLegacyFolderSource()
    {
        var plcConfig = new PlcConfig("192.168.0.1", 0, 1);
        var cameraConfig = new CameraConfig(
            CameraProviders.FlirBlackfly,
            @"C:\Users\corre\source\repos\BrakeDiscInspector\Fotos Samples",
            string.Empty,
            alias: "Blackfly",
            serialNumber: string.Empty);
        CameraConfig? createdCameraConfig = null;

        using var vm = new CommsViewModel(
            plcConfig,
            "Simulation",
            (_, _) => new RecordingPlcClient(plcConfig, isConnected: true),
            cameraConfig,
            config =>
            {
                createdCameraConfig = config;
                return new NoopCameraClient(config);
            },
            saveSettingsAsync: null,
            inspectImageAsync: null,
            pollIntervalMs: 100,
            requirePartPresent: true,
            autoConnectOnStartup: false,
            autoRunInspection: false);

        Assert.Equal(CameraProviders.FlirBlackfly, vm.CameraProvider);
        Assert.Equal(string.Empty, vm.CameraSource);
        Assert.Equal(string.Empty, createdCameraConfig?.Source);
        Assert.Equal("Source is only used by Folder provider", vm.CameraSourceDisplay);
    }

    [Fact]
    public void LegacySimulationMode_NormalizesToEmulating()
    {
        var plcConfig = new PlcConfig("192.168.0.1", 0, 1);
        var cameraConfig = new CameraConfig(CameraProviders.Disabled, string.Empty, string.Empty);

        using var vm = new CommsViewModel(
            plcConfig,
            "Simulation",
            (_, _) => new RecordingPlcClient(plcConfig, isConnected: true),
            cameraConfig,
            _ => new NoopCameraClient(cameraConfig),
            saveSettingsAsync: null,
            inspectImageAsync: null,
            pollIntervalMs: 100,
            requirePartPresent: true,
            autoConnectOnStartup: false,
            autoRunInspection: false);

        Assert.Equal("Emulating", vm.PlcMode);
        Assert.Contains("Emulating", vm.PlcModes);
        Assert.DoesNotContain("Simulation", vm.PlcModes);
        Assert.Equal("PLC emulating", vm.PlcConnectionIndicatorText);
    }

    [Fact]
    public async Task EmulatedPlc_OutputsProduceCellLikeInputResponses()
    {
        var plcConfig = new PlcConfig("192.168.0.1", 0, 1);
        using var plc = new SimulatedPlcClient(plcConfig);

        await plc.ConnectAsync();
        await plc.WriteOutputsAsync(new Dictionary<PlcSignalId, bool>
        {
            [PlcSignalId.Trigger1] = true,
            [PlcSignalId.RotateCommand] = true,
            [PlcSignalId.CloseGripper] = true
        });

        var values = await plc.ReadAsync();
        Assert.True(values[PlcSignalId.StartInspection]);
        Assert.True(values[PlcSignalId.Rotating]);
        Assert.True(values[PlcSignalId.GripperClosed]);
        Assert.False(values[PlcSignalId.GripperOpen]);

        await Task.Delay(950);

        values = await plc.ReadAsync();
        Assert.False(values[PlcSignalId.StartInspection]);
        Assert.False(values[PlcSignalId.Rotating]);
        Assert.True(values[PlcSignalId.GripperClosed]);
    }

    [Fact]
    public async Task TriggerCameraViaPlcCommand_PulsesTrigger1Output()
    {
        var plcConfig = new PlcConfig("192.168.0.1", 0, 1);
        var cameraConfig = new CameraConfig(CameraProviders.Disabled, string.Empty, string.Empty);
        var plcClient = new RecordingPlcClient(plcConfig, isConnected: true);

        using var vm = new CommsViewModel(
            plcConfig,
            "S7",
            (_, _) => plcClient,
            cameraConfig,
            _ => new NoopCameraClient(cameraConfig),
            saveSettingsAsync: null,
            inspectImageAsync: null,
            pollIntervalMs: 100,
            requirePartPresent: true,
            autoConnectOnStartup: false,
            autoRunInspection: false);

        vm.TriggerCameraViaPlcCommand.Execute(null);

        await WaitForAsync(() => plcClient.WriteHistory.Count >= 2);

        Assert.True(plcClient.WriteHistory[0][PlcSignalId.Trigger1]);
        Assert.False(plcClient.WriteHistory[1][PlcSignalId.Trigger1]);
        Assert.Equal("PLC camera trigger pulse", vm.CycleStatus);
    }

    [Fact]
    public async Task ApplyTurningTable_WritesSpeedAndAngleToPlcClient()
    {
        var plcConfig = new PlcConfig("192.168.0.1", 0, 1);
        var cameraConfig = new CameraConfig(CameraProviders.Disabled, string.Empty, string.Empty);
        var plcClient = new RecordingPlcClient(plcConfig, isConnected: true);

        using var vm = new CommsViewModel(
            plcConfig,
            "S7",
            (_, _) => plcClient,
            cameraConfig,
            _ => new NoopCameraClient(cameraConfig),
            saveSettingsAsync: null,
            inspectImageAsync: null,
            pollIntervalMs: 100,
            requirePartPresent: true,
            autoConnectOnStartup: false,
            autoRunInspection: false)
        {
            TurningTableSpeed = 1500,
            TurningTableAngleDeg = 180
        };

        vm.ApplyTurningTableCommand.Execute(null);

        await WaitForAsync(() => plcClient.TurningTableHistory.Count == 1);

        Assert.Equal(((ushort)1500, 180u), plcClient.TurningTableHistory[0]);
        Assert.Equal("Applied speed 1500, angle 180 deg", vm.TurningTableStatus);
    }

    [Fact]
    public async Task StartTurningTable_WhenPreviousMoveIsActive_DoesNotInterruptIt()
    {
        var plcConfig = new PlcConfig("192.168.0.1", 0, 1);
        var cameraConfig = new CameraConfig(CameraProviders.Disabled, string.Empty, string.Empty);
        var plcClient = new RecordingPlcClient(plcConfig, isConnected: true)
        {
            TurningDiagnostics = new PlcTurningDiagnosticsSnapshot
            {
                Marcha = true,
                ActualSpeed = 250
            }
        };

        using var vm = new CommsViewModel(
            plcConfig,
            "S7",
            (_, _) => plcClient,
            cameraConfig,
            _ => new NoopCameraClient(cameraConfig),
            saveSettingsAsync: null,
            inspectImageAsync: null,
            pollIntervalMs: 100,
            requirePartPresent: true,
            autoConnectOnStartup: false,
            autoRunInspection: false)
        {
            TurningTableSpeed = 900,
            TurningTableAngleDeg = 90
        };

        vm.StartTurningTableCommand.Execute(null);

        await WaitForAsync(() => vm.TurningTableStatus == "Turn already in progress");

        Assert.Empty(plcClient.WriteHistory);
        Assert.Empty(plcClient.TurningTableHistory);
    }

    private static async Task WaitForAsync(Func<bool> predicate)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!predicate())
        {
            cts.Token.ThrowIfCancellationRequested();
            await Task.Delay(25, cts.Token);
        }
    }

    private sealed class LegacyLightsPlc : RecordingPlcClient, IManualLightsClient
    {
        private bool _on = true;

        public LegacyLightsPlc(PlcConfig config) : base(config, isConnected: true) { }

        public Task<ManualLightsState?> ReadManualLightsAsync(CancellationToken ct = default)
            => Task.FromResult(ManualLightsState.Decode(new byte[] { 0x4C, 0x31, (byte)(_on ? 1 : 0), (byte)(_on ? 7 : 0) }));

        public Task SetManualLightAsync(int lampNumber, bool enabled, CancellationToken ct = default)
            => throw new InvalidOperationException("The legacy PLC cannot control individual lights.");

        public Task ReleaseManualLightsAsync(CancellationToken ct = default)
        {
            _on = false;
            return Task.CompletedTask;
        }
    }

    private class RecordingPlcClient : IPlcClient
    {
        private readonly bool _isConnected;

        public RecordingPlcClient(PlcConfig config, bool isConnected)
        {
            Config = config;
            _isConnected = isConnected;
        }

        public PlcConfig Config { get; }

        public bool IsConnected => _isConnected;

        public IReadOnlyList<PlcSignalDefinition> SignalDefinitions => PlcSignals.Definitions;

        public List<Dictionary<PlcSignalId, bool>> WriteHistory { get; } = new();

        public List<(ushort Speed, uint AngleDeg)> TurningTableHistory { get; } = new();

        public PlcTurningDiagnosticsSnapshot? TurningDiagnostics { get; init; }

        public PlcCellCycleDiagnosticsSnapshot? CellCycleDiagnostics { get; init; }

        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task DisconnectAsync() => Task.CompletedTask;

        public Task<IDictionary<PlcSignalId, bool>> ReadAsync(CancellationToken ct = default)
            => Task.FromResult((IDictionary<PlcSignalId, bool>)new Dictionary<PlcSignalId, bool>());

        public Task<PlcTurningDiagnosticsSnapshot?> ReadTurningDiagnosticsAsync(CancellationToken ct = default)
            => Task.FromResult(TurningDiagnostics);

        public Task<PlcCellCycleDiagnosticsSnapshot?> ReadCellCycleDiagnosticsAsync(CancellationToken ct = default)
            => Task.FromResult(CellCycleDiagnostics);

        public Task WriteOutputsAsync(IDictionary<PlcSignalId, bool> outputs, CancellationToken ct = default)
        {
            WriteHistory.Add(new Dictionary<PlcSignalId, bool>(outputs));
            return Task.CompletedTask;
        }

        public Task WriteTurningTableAsync(ushort speed, uint angleDeg, CancellationToken ct = default)
        {
            TurningTableHistory.Add((speed, angleDeg));
            return Task.CompletedTask;
        }

        public Task WriteTurningPartSelectionAsync(ushort partNumber, CancellationToken ct = default)
            => Task.CompletedTask;

        public void Dispose()
        {
        }
    }

    private sealed class NoopCameraClient : ICameraClient
    {
        public NoopCameraClient(CameraConfig config)
        {
            Config = config;
        }

        public CameraConfig Config { get; }

        public bool IsConnected => false;

        public Task ConnectAsync(CancellationToken ct = default) => Task.CompletedTask;

        public Task DisconnectAsync() => Task.CompletedTask;

        public Task<CameraFrame> AcquireAsync(CancellationToken ct = default)
            => throw new InvalidOperationException("Camera acquisition is not used by this test.");

        public void Dispose()
        {
        }
    }
}
