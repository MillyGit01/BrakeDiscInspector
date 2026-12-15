using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using BrakeDiscInspector_GUI_ROI.Comms;

namespace BrakeDiscInspector_GUI_ROI
{
    public partial class MainWindow : Window
    {
        private CommsViewModel? _commsVm;

        private void InitComms()
        {
            try
            {
                if (_appConfig.Comms?.Enabled == false)
                {
                    Util.GuiLog.Info("[comms] Disabled by configuration");
                    return;
                }

                var plcSettings = _appConfig.Comms?.Plc ?? new AppConfig.PlcSettings();
                var cameraSettings = _appConfig.Comms?.Camera ?? new AppConfig.CameraSettings();
                var config = new PlcConfig(
                    plcSettings.IpAddress,
                    plcSettings.Rack,
                    plcSettings.Slot,
                    plcSettings.DbNumber,
                    plcSettings.PlcToPcDbNumber,
                    plcSettings.DiagnosticDbNumber);
                var cameraConfig = new CameraConfig(
                    cameraSettings.Provider,
                    cameraSettings.Source,
                    cameraSettings.OutputDirectory,
                    cameraSettings.TimeoutMs,
                    cameraSettings.Alias,
                    cameraSettings.SerialNumber,
                    index: 1,
                    nano: cameraSettings.Nano);

                _commsVm = new CommsViewModel(
                    config,
                    plcSettings.Mode,
                    CreatePlcClient,
                    cameraConfig,
                    CameraClientFactory.Create,
                    SaveCommsSettingsAsync,
                    null,
                    plcSettings.PollIntervalMs,
                    _appConfig.Comms?.RequirePartPresent ?? true,
                    _appConfig.Comms?.AutoConnectOnStartup ?? false,
                    _appConfig.Comms?.AutoRunInspectionOnTrigger ?? false,
                    _appConfig.Comms?.IgnoreInspectionResult ?? false,
                    _appConfig.Comms?.SaveCyclePhotos ?? false,
                    inspectFrameAsync: RunCommsInspectionAsync,
                    displayFrameAsync: DisplayCameraCaptureAsync);

                _commsVm.ActiveRecipeRequested += CommsVmOnActiveRecipeRequested;
                CommsRoot.DataContext = _commsVm;
                DashboardHome.Equipment = _commsVm;
                CommsPanel.DataContext = _commsVm;
                Util.GuiLog.Info($"[comms] DataContext assigned inputs={_commsVm.Inputs.Count} outputs={_commsVm.Outputs.Count} plc_mode={_commsVm.PlcMode} plc_ip={_commsVm.PlcIpAddress} camera_provider={_commsVm.CameraProvider}");
                SyncCommsWithCurrentLayout();

                if (_appConfig.Comms?.AutoConnectOnStartup == true)
                {
                    _ = _commsVm.ConnectAsync();
                    _ = _commsVm.ConnectCameraAsync();
                }
            }
            catch (Exception ex)
            {
                Util.GuiLog.Error("[comms] InitComms failed", ex);
            }
        }

        private void CommsRoot_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                var vm = CommsRoot?.DataContext as CommsViewModel;
                Util.GuiLog.Info(
                    $"[comms-ui] loaded root_width={CommsRoot?.ActualWidth:0.0} panel_width={CommsPanel?.ActualWidth:0.0} " +
                    $"root_dc={(CommsRoot?.DataContext?.GetType().Name ?? "<null>")} panel_dc={(CommsPanel?.DataContext?.GetType().Name ?? "<null>")} " +
                    $"inputs={vm?.Inputs.Count.ToString() ?? "<null>"} outputs={vm?.Outputs.Count.ToString() ?? "<null>"}");
            }
            catch (Exception ex)
            {
                Util.GuiLog.Error("[comms-ui] loaded diagnostics failed", ex);
            }
        }

        private void OpenPlcSetupButton_Click(object sender, RoutedEventArgs e)
        {
            OpenCommsSetupWindow(CommsSetupSection.Plc);
        }

        private void OpenCameraSetupButton_Click(object sender, RoutedEventArgs e)
        {
            OpenCommsSetupWindow(CommsSetupSection.Camera);
        }

        private void OpenCycleSetupButton_Click(object sender, RoutedEventArgs e)
        {
            OpenCommsSetupWindow(CommsSetupSection.Cycle);
        }

        private void OpenCommsSetupWindow(CommsSetupSection section)
        {
            if (_commsVm == null)
            {
                Snack("Comms are not initialized");
                return;
            }

            try
            {
                var window = new CommsSetupWindow(_commsVm, section)
                {
                    Owner = this
                };
                Services.DashboardResources.Apply(window, _dashboardMode, _dashboardDark);
                // A separate WPF window does not inherit the inspector's layout transform.
                var scale = InspectorScale.ScaleX;
                if (scale < 1 && window.Content is FrameworkElement content)
                {
                    content.LayoutTransform = new ScaleTransform(scale, scale);
                    window.MinWidth *= scale;
                    window.MinHeight *= scale;
                    window.Width *= scale;
                    window.Height *= scale;
                }
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                Util.GuiLog.Error($"[comms-ui] Failed to open {section} setup", ex);
                Snack($"Comms setup failed: {ex.Message}");
            }
        }

        private void CommsVmOnActiveRecipeRequested(object? sender, int recipeNumber)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => CommsVmOnActiveRecipeRequested(sender, recipeNumber));
                return;
            }

            try
            {
                var current = _layout?.RecipeNumber ?? 0;
                if (current == recipeNumber && _workflowViewModel?.HasLoadedLayout == true)
                {
                    return;
                }

                var profile = LayoutProfiles?.Profiles?
                    .Where(p => p != null && !p.IsLastLayout && !string.IsNullOrWhiteSpace(p.FilePath))
                    .FirstOrDefault(p => TryReadRecipeNumber(p.FilePath, out var number) && number == recipeNumber);

                if (profile == null)
                {
                    Util.GuiLog.Warn($"[plc] Active recipe {recipeNumber} requested, but no matching layout was found.");
                    Snack($"PLC selected layout {recipeNumber}, but it is not available");
                    return;
                }

                using var layoutIo = ViewModel?.BeginLayoutIo($"plc-layout:{recipeNumber}");
                var loaded = MasterLayoutManager.LoadFromFile(profile.FilePath);
                ApplyLayout(loaded ?? new MasterLayout(), $"plc-layout:{recipeNumber}", profile.FilePath);
                Snack($"PLC selected layout {recipeNumber}");
            }
            catch (Exception ex)
            {
                Util.GuiLog.Error($"[plc] Failed to load active recipe {recipeNumber}", ex);
                Snack($"PLC layout load failed: {ex.Message}");
            }
        }

        private Task SaveCommsSettingsAsync(CommsSettingsSnapshot settings, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();

            var comms = _appConfig.Comms ??= new AppConfig.CommsConfig();
            var plc = comms.Plc ??= new AppConfig.PlcSettings();
            var camera = comms.Camera ??= new AppConfig.CameraSettings();

            comms.AutoConnectOnStartup = settings.AutoConnectOnStartup;
            comms.AutoRunInspectionOnTrigger = settings.AutoRunInspection;
            comms.IgnoreInspectionResult = settings.IgnoreInspectionResult;
            comms.SaveCyclePhotos = settings.SaveCyclePhotos;
            comms.RequirePartPresent = settings.RequirePartPresent;

            plc.Mode = settings.PlcMode;
            plc.IpAddress = settings.PlcIpAddress;
            plc.Rack = settings.Rack;
            plc.Slot = settings.Slot;
            plc.DbNumber = settings.PcToPlcDbNumber;
            plc.PlcToPcDbNumber = settings.PlcToPcDbNumber;
            plc.DiagnosticDbNumber = settings.DiagnosticDbNumber;
            plc.PollIntervalMs = settings.PollIntervalMs;

            camera.Provider = settings.CameraProvider;
            camera.Source = settings.CameraSource;
            camera.OutputDirectory = settings.CameraOutputDirectory;
            camera.Alias = settings.CameraAlias;
            camera.SerialNumber = settings.CameraSerialNumber;
            camera.Nano = settings.CameraNano;

            AppConfigLoader.SaveUserConfig(_appConfig);
            if (Dispatcher.CheckAccess())
            {
                TryPersistLayout();
            }
            else
            {
                Dispatcher.Invoke(TryPersistLayout);
            }

            return Task.CompletedTask;
        }

        private static IPlcClient CreatePlcClient(PlcConfig config, string mode)
        {
            return string.Equals(mode, "S7", StringComparison.OrdinalIgnoreCase)
                ? new S7PlcClient(config)
                : new SimulatedPlcClient(config);
        }

        private void ShowUninspectedImage(string path, System.Windows.Media.Imaging.BitmapSource? pixels = null)
        {
            LoadImage(path, runAutoAnalyze: false, acquiredFrame: pixels);
            ViewModel?.ClearUninspectedFrameResults();
        }

        private Task DisplayCameraCaptureAsync(CameraFrame frame, CancellationToken ct)
        {
            return Dispatcher.InvokeAsync(() =>
            {
                ShowUninspectedImage(frame.FilePath, frame.Pixels);
                Util.GuiLog.Info($"[camera] Canvas updated provider={frame.Provider} size={_imgW}x{_imgH} file='{frame.FilePath}'");
            }, System.Windows.Threading.DispatcherPriority.Normal, ct).Task;
        }

        private async Task<bool?> RunCommsInspectionAsync(CameraFrame frame, CancellationToken ct)
        {
            var imagePath = frame.FilePath;
            if (frame.Pixels == null && (string.IsNullOrWhiteSpace(imagePath) || !System.IO.File.Exists(imagePath)))
            {
                Util.GuiLog.Warn($"[comms] inspection skipped: image not found '{imagePath}'");
                return null;
            }

            await Dispatcher.InvokeAsync(() => LoadImage(imagePath, runAutoAnalyze: false, acquiredFrame: frame.Pixels));
            await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);

            if (!HasAllMastersAndInspectionsDefined())
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    UpdateGlobalBadge(DiskStatusBadgeState.Error);
                    Snack("Master ROIs not ready. Inspection skipped.");
                });
                Util.GuiLog.Warn("[comms] inspection aborted: master/inspection ROIs are not ready; keeping ERR state.");
                return null;
            }

            var mastersOk = await Dispatcher.InvokeAsync(() => AnalyzeMastersAsync(showFailureDialog: false, ct)).Task.Unwrap().ConfigureAwait(false);
            if (!mastersOk)
            {
                Util.GuiLog.Warn("[comms] inspection aborted: master detection failed; keeping ERR state.");
                return null;
            }

            var vm = ViewModel;
            if (vm == null)
            {
                return null;
            }

            return await vm.EvaluateEnabledRoisForAutomationAsync(ct, groupRois: true).ConfigureAwait(false);
        }
    }
}
