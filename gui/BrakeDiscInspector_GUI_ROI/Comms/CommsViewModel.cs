using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using BrakeDiscInspector_GUI_ROI.Helpers;
using BrakeDiscInspector_GUI_ROI.Util;
using BrakeDiscInspector_GUI_ROI.Workflow;
using Forms = System.Windows.Forms;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed record ManualLamp(int Number, bool Requested, bool? IsOn)
    {
        public string Name => $"Lámpara {Number}";
        public string ActionText => Requested ? "Apagar" : "Encender";
        public string AccessibleName => $"{ActionText} lámpara {Number}";
        public string Status => IsOn switch
        {
            null => "Sin lectura",
            true => Requested ? "Encendida · manual" : "Encendida · ciclo",
            false => Requested ? "Apagada · solicitada" : "Apagada"
        };
    }

    public sealed class PlcIoPointViewModel : INotifyPropertyChanged
    {
        private bool _isOn;

        public PlcIoPointViewModel(PlcSignalDefinition definition)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Id = definition.Id;
            DisplayName = definition.DisplayName;
            IsInput = definition.Direction == PlcSignalDirection.Input;
        }

        public PlcSignalDefinition Definition { get; }

        public PlcSignalId Id { get; }

        public string DisplayName { get; }

        public bool IsInput { get; }

        public bool IsOn
        {
            get => _isOn;
            set
            {
                if (_isOn != value)
                {
                    _isOn = value;
                    OnPropertyChanged();
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed class CommsSettingsSnapshot
    {
        public string PlcMode { get; set; } = "Emulating";

        public string PlcIpAddress { get; set; } = "192.168.0.1";

        public short Rack { get; set; }

        public short Slot { get; set; } = 1;

        public int PcToPlcDbNumber { get; set; } = PlcSignals.DefaultPcToPlcDbNumber;

        public int PlcToPcDbNumber { get; set; } = PlcSignals.DefaultPlcToPcDbNumber;

        public int DiagnosticDbNumber { get; set; } = PlcSignals.DefaultDiagnosticDbNumber;

        public int PollIntervalMs { get; set; } = 100;

        public bool AutoConnectOnStartup { get; set; }

        public bool AutoRunInspection { get; set; }

        public bool IgnoreInspectionResult { get; set; }

        public bool SaveCyclePhotos { get; set; }

        public bool RequirePartPresent { get; set; } = true;

        public string CameraProvider { get; set; } = CameraProviders.Disabled;

        public string CameraSource { get; set; } = string.Empty;

        public string CameraOutputDirectory { get; set; } = string.Empty;

        public string CameraAlias { get; set; } = "Camera 1";

        public string CameraSerialNumber { get; set; } = string.Empty;

        public NanoSettings? CameraNano { get; set; }
    }

    public sealed partial class CommsViewModel : INotifyPropertyChanged, IDisposable
    {
        private readonly Func<PlcConfig, string, IPlcClient> _clientFactory;
        private readonly Func<CameraConfig, ICameraClient> _cameraFactory;
        private readonly Func<CommsSettingsSnapshot, CancellationToken, Task>? _saveSettingsAsync;
        private readonly Func<string, CancellationToken, Task<bool?>>? _inspectImageAsync;
        private readonly Func<CameraFrame, CancellationToken, Task<bool?>>? _inspectFrameAsync;
        private readonly Func<CameraFrame, CancellationToken, Task>? _displayFrameAsync;
        private IPlcClient _client;
        private ICameraClient _camera;
        private readonly int _cameraTimeoutMs;
        private readonly SemaphoreSlim _cameraGate = new(1, 1);
        private string _clientMode;
        private readonly SynchronizationContext? _uiContext;
        private CancellationTokenSource? _pollingCts;
        private Task? _pollingTask;
        private int _pollIntervalMs;
        private bool _requirePartPresent;
        private readonly object _cycleSync = new();
        private readonly Dictionary<PlcSignalId, bool> _lastSignals = new();
        private CancellationTokenSource? _cycleCts;
        private string _plcIpAddress;
        private short _rack;
        private short _slot;
        private int _dbNumber;
        private int _plcToPcDbNumber;
        private int _diagnosticDbNumber;
        private string _plcMode;
        private string _connectionStatus = "Disconnected";
        private readonly object _manualLightsSync = new();
        private readonly SemaphoreSlim _manualLightsReadGate = new(1, 1);
        private ManualLightsState? _manualLightsState;
        private string _manualLightsReadback = "PLC desconectado";
        private string? _manualLightsNotice;
        private string _cameraProvider;
        private string _cameraSource;
        private string _cameraOutputDirectory;
        private string _cameraAlias;
        private string _cameraSerialNumber;
        private string _cameraStatus = "Camera disconnected";
        private string _lastAcquiredImagePath = string.Empty;
        private string _cycleStatus = "Idle";
        private string _settingsStatus = "Comms settings not saved";
        private bool _autoConnectOnStartup;
        private bool _autoRunInspection;
        private bool _ignoreInspectionResult;
        private bool _saveCyclePhotos;
        private bool _cycleInProgress;
        private LayoutCameraConfig? _selectedCamera;
        private string _currentLayoutName = "DefaultLayout";
        private int _recipeNumber = 1;
        private int _lightingNumber = 1;
        private readonly HashSet<int> _availableRecipeNumbers = new();
        private bool _syncingSelectedCamera;
        private ObservableCollection<LayoutCameraConfig>? _layoutCameraSource;
        private int _activeRecipeNumberFromPlc;
        private int _turningTableSpeed = 100;
        private int _turningTableAngleDeg = 90;
        private int _turningTablePartNumber = 14;
        private string _turningTableStatus = "Ready";
        private bool _turningTableRunLatched;
        private bool _turningTableOriginLatched;
        private bool _turningTableSawRotating;
        private readonly PlcTurningTraceLogger _turningTraceLogger = new();
        private readonly object _turningTraceSync = new();
        private string? _turningTraceSessionId;
        private DateTime _turningTraceStartedUtc;
        private int _turningTraceIdleSamples;
        private PlcTurningDiagnosticsSnapshot? _turningTracePreviousDiagnostics;
        private long _turningTracePreviousElapsedMs;
        private readonly PlcCellCycleTraceLogger _cellCycleTraceLogger = new();
        private readonly SemaphoreSlim _cellCycleTraceGate = new(1, 1);
        private string _cellCycleTraceSessionId = string.Empty;
        private DateTime _cellCycleTraceStartedUtc;
        private DateTime _cellCycleTraceLastWriteUtc;
        private PlcCellCycleDiagnosticsSnapshot? _cellCycleTracePrevious;
        private Dictionary<PlcSignalId, bool> _cellCycleTracePreviousSignals = new();
        private string _cellCycleTracePreviousAlerts = string.Empty;
        private const int TurningTraceMinCloseMs = 2500;
        private const int TurningTraceMaxMs = 10 * 60 * 1000;

        public CommsViewModel(
            PlcConfig config,
            string plcMode,
            Func<PlcConfig, string, IPlcClient> clientFactory,
            CameraConfig cameraConfig,
            Func<CameraConfig, ICameraClient> cameraFactory,
            Func<CommsSettingsSnapshot, CancellationToken, Task>? saveSettingsAsync,
            Func<string, CancellationToken, Task<bool?>>? inspectImageAsync,
            int pollIntervalMs,
            bool requirePartPresent,
            bool autoConnectOnStartup,
            bool autoRunInspection,
            bool ignoreInspectionResult = false,
            bool saveCyclePhotos = false,
            Func<CameraFrame, CancellationToken, Task<bool?>>? inspectFrameAsync = null,
            Func<CameraFrame, CancellationToken, Task>? displayFrameAsync = null)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            _clientFactory = clientFactory ?? throw new ArgumentNullException(nameof(clientFactory));
            _cameraFactory = cameraFactory ?? throw new ArgumentNullException(nameof(cameraFactory));
            _inspectImageAsync = inspectImageAsync;
            _inspectFrameAsync = inspectFrameAsync;
            _displayFrameAsync = displayFrameAsync;
            _clientMode = NormalizePlcMode(plcMode);
            _client = _clientFactory(config, _clientMode);
            var normalizedCameraConfig = NormalizeCameraConfig(cameraConfig);
            _cameraTimeoutMs = normalizedCameraConfig.TimeoutMs;
            _camera = _cameraFactory(normalizedCameraConfig);
            _saveSettingsAsync = saveSettingsAsync;
            _uiContext = SynchronizationContext.Current;
            _pollIntervalMs = Math.Max(50, pollIntervalMs);
            _requirePartPresent = requirePartPresent;
            _plcIpAddress = config.IpAddress;
            _rack = config.Rack;
            _slot = config.Slot;
            _dbNumber = config.DbNumber;
            _plcToPcDbNumber = config.PlcToPcDbNumber;
            _diagnosticDbNumber = config.DiagnosticDbNumber;
            _plcMode = _clientMode;
            _cameraProvider = normalizedCameraConfig.Provider;
            _cameraSource = normalizedCameraConfig.Source;
            _cameraOutputDirectory = normalizedCameraConfig.OutputDirectory;
            _cameraAlias = normalizedCameraConfig.Alias;
            _cameraSerialNumber = normalizedCameraConfig.SerialNumber;
            _autoConnectOnStartup = autoConnectOnStartup;
            _autoRunInspection = autoRunInspection;
            _ignoreInspectionResult = ignoreInspectionResult;
            _saveCyclePhotos = saveCyclePhotos;

            Inputs = new ObservableCollection<PlcIoPointViewModel>();
            Outputs = new ObservableCollection<PlcIoPointViewModel>();
            LayoutCameras = new ObservableCollection<LayoutCameraConfig>();
            LayoutCameras.Add(new LayoutCameraConfig
            {
                Index = 1,
                Alias = _cameraAlias,
                SerialNumber = _cameraSerialNumber,
                Nano = normalizedCameraConfig.Nano,
                Provider = _cameraProvider,
                Source = _cameraSource,
                Enabled = true
            });
            SelectedCamera = LayoutCameras[0];

            foreach (var definition in _client.SignalDefinitions)
            {
                var vm = new PlcIoPointViewModel(definition);
                if (definition.Direction == PlcSignalDirection.Input)
                {
                    Inputs.Add(vm);
                }
                else
                {
                    Outputs.Add(vm);
                }
            }

            GuiLog.Info($"[comms] ViewModel created mode={_plcMode} plc={_plcIpAddress} inputs={Inputs.Count} outputs={Outputs.Count} camera_provider={_cameraProvider} camera_source='{_cameraSource}'");

            ConnectCommand = new AsyncCommand(_ => ConnectAsync());
            DisconnectCommand = new AsyncCommand(_ => DisconnectAsync());
            SetManualLightsCommand = new AsyncCommand(SetManualLightsAsync, CanSetManualLights);
            SaveSettingsCommand = new AsyncCommand(_ => SaveSettingsCommandAsync());
            ToggleOutputCommand = new AsyncCommand(param => ToggleOutputAsync(param));
            ToggleInputCommand = new AsyncCommand(param => ToggleInputAsync(param));
            TriggerCameraViaPlcCommand = new AsyncCommand(_ => PulsePlcCameraTriggerAsync());
            StartAutoCam1Command = new AsyncCommand(_ => PulseAutoCam1StartAsync());
            SetOriginCommand = new AsyncCommand(_ => SetSelectedOriginAsync());
            GoOriginCommand = new AsyncCommand(_ => StartOriginAsync());
            ApplyTurningTableCommand = new AsyncCommand(_ => ApplyTurningTableParametersAsync());
            StartTurningTableCommand = new AsyncCommand(_ => StartTurningTableAsync());
            StopTurningTableCommand = new AsyncCommand(_ => StopTurningTableAsync());
            ResetTurningTableCommand = new AsyncCommand(_ => PulsePlcOutputAsync(PlcSignalId.ResetCommand, "Turning table reset pulse"));
            ConnectCameraCommand = new AsyncCommand(_ => ConnectCameraAsync());
            DiscoverNanoCommand = new AsyncCommand(_ => DiscoverNanoAsync());
            PreviewNanoCommand = new AsyncCommand(_ => PreviewNanoAsync());
            SelectNanoCommand = new AsyncCommand(device =>
            {
                if (device is NanoDevice nano && IsNanoCameraProvider)
                {
                    CameraSerialNumber = string.IsNullOrEmpty(nano.Serial) ? nano.Ip : nano.Serial;
                    ShowNanoMessage($"Seleccionada · {nano.Description}");
                }
                return Task.CompletedTask;
            });
            DisconnectCameraCommand = new AsyncCommand(_ => DisconnectCameraAsync());
            AcquireImageCommand = new AsyncCommand(_ => AcquireImageCycleAsync("manual"));
            BrowseCameraSourceCommand = new AsyncCommand(_ => BrowseCameraSourceAsync(), _ => IsFolderCameraProvider);
            AddCameraCommand = new AsyncCommand(_ => AddCameraAsync(), _ => LayoutCameras.Count < 4);
            RemoveCameraCommand = new AsyncCommand(_ => RemoveSelectedCameraAsync(), _ => LayoutCameras.Count > 1 && SelectedCamera != null);
        }

        public ObservableCollection<PlcIoPointViewModel> Inputs { get; }

        public ObservableCollection<PlcIoPointViewModel> Outputs { get; }

        public ObservableCollection<LayoutCameraConfig> LayoutCameras { get; }

        public IReadOnlyList<string> PlcModes { get; } = new[] { "Emulating", "S7" };

        public IReadOnlyList<string> CameraProviders { get; } = BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.All;

        public string DiagnosticsSummary
            => $"PLC {PlcMode} {PlcIpAddress} ({ConnectionStatus}) | inputs={Inputs.Count} outputs={Outputs.Count} | " +
               $"camera={CameraProvider} ({CameraStatus}) source='{CameraSourceDisplay}' | cycle={CycleStatus}";

        public LayoutCameraConfig? SelectedCamera
        {
            get => _selectedCamera;
            set
            {
                if (!ReferenceEquals(_selectedCamera, value))
                {
                    _selectedCamera = value;
                    OnPropertyChanged();
                    ApplySelectedCameraToEditor();
                    RemoveCameraCommand?.RaiseCanExecuteChanged();
                }
            }
        }

        public int RecipeNumber
        {
            get => _recipeNumber;
            private set
            {
                var normalized = Math.Max(1, value);
                if (_recipeNumber != normalized)
                {
                    _recipeNumber = normalized;
                    OnPropertyChanged();
                }
            }
        }

        public int LightingNumber
        {
            get => _lightingNumber;
            private set
            {
                var normalized = Math.Max(1, value);
                if (_lightingNumber != normalized)
                {
                    _lightingNumber = normalized;
                    OnPropertyChanged();
                }
            }
        }

        public string LayoutCaptureRoot
            => RecipePathHelper.GetCamerasFolder(_currentLayoutName);

        public string PlcMode
        {
            get => _plcMode;
            set
            {
                var normalized = NormalizePlcMode(value);
                if (_plcMode != normalized)
                {
                    _plcMode = normalized;
                    EnsureClientMatchesConfig();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DiagnosticsSummary));
                    RaiseConnectionIndicatorPropertiesChanged();
                }
            }
        }

        public string PlcIpAddress
        {
            get => _plcIpAddress;
            set
            {
                if (_plcIpAddress != value)
                {
                    _plcIpAddress = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DiagnosticsSummary));
                }
            }
        }

        public short Rack
        {
            get => _rack;
            set
            {
                if (_rack != value)
                {
                    _rack = value;
                    OnPropertyChanged();
                }
            }
        }

        public short Slot
        {
            get => _slot;
            set
            {
                if (_slot != value)
                {
                    _slot = value;
                    OnPropertyChanged();
                }
            }
        }

        public int DbNumber
        {
            get => _dbNumber;
            set
            {
                var normalized = Math.Max(1, value);
                if (_dbNumber != normalized)
                {
                    _dbNumber = normalized;
                    OnPropertyChanged();
                }
            }
        }

        public int PlcToPcDbNumber
        {
            get => _plcToPcDbNumber;
            set
            {
                var normalized = Math.Max(1, value);
                if (_plcToPcDbNumber != normalized)
                {
                    _plcToPcDbNumber = normalized;
                    OnPropertyChanged();
                }
            }
        }

        public int DiagnosticDbNumber
        {
            get => _diagnosticDbNumber;
            set
            {
                var normalized = Math.Max(1, value);
                if (_diagnosticDbNumber != normalized)
                {
                    _diagnosticDbNumber = normalized;
                    OnPropertyChanged();
                }
            }
        }

        public int PollIntervalMs
        {
            get => _pollIntervalMs;
            set
            {
                var normalized = Math.Max(50, value);
                if (_pollIntervalMs != normalized)
                {
                    _pollIntervalMs = normalized;
                    OnPropertyChanged();
                }
            }
        }

        public bool AutoConnectOnStartup
        {
            get => _autoConnectOnStartup;
            set
            {
                if (_autoConnectOnStartup != value)
                {
                    _autoConnectOnStartup = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool RequirePartPresent
        {
            get => _requirePartPresent;
            set
            {
                if (_requirePartPresent != value)
                {
                    _requirePartPresent = value;
                    OnPropertyChanged();
                }
            }
        }

        public string ConnectionStatus
        {
            get => _connectionStatus;
            private set
            {
                if (_connectionStatus != value)
                {
                    _connectionStatus = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DiagnosticsSummary));
                    RaiseConnectionIndicatorPropertiesChanged();
                }
            }
        }

        public string PlcConnectionIndicatorBrush
            => IsPlcSimulationMode ? "#F59E0B" : _client.IsConnected ? "#22C55E" : "#EF4444";

        public string PlcConnectionIndicatorText
            => IsPlcSimulationMode ? "PLC emulating" : _client.IsConnected ? "PLC communicating" : "PLC disconnected";

        public string ManualLightsStatus
        {
            get
            {
                lock (_manualLightsSync)
                    return _manualLightsNotice == null ? _manualLightsReadback : $"{_manualLightsReadback} · {_manualLightsNotice}";
            }
        }

        public IReadOnlyList<ManualLamp> ManualLamps
        {
            get
            {
                lock (_manualLightsSync)
                {
                    var state = _manualLightsState;
                    return Enumerable.Range(1, 3).Select(number =>
                    {
                        int bit = 1 << (number - 1);
                        return new ManualLamp(number, (state.GetValueOrDefault().RequestedMask & bit) != 0,
                            state.HasValue ? (state.Value.OutputMask & bit) != 0 : null);
                    }).ToArray();
                }
            }
        }

        public string CameraProvider
        {
            get => _cameraProvider;
            set
            {
                var normalized = string.IsNullOrWhiteSpace(value) ? BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Disabled : value.Trim();
                if (_cameraProvider != normalized)
                {
                    _cameraProvider = normalized;
                    if (!IsFolderProvider(_cameraProvider))
                    {
                        if (UsesSpinnaker(_cameraProvider)
                            && string.IsNullOrWhiteSpace(_cameraSerialNumber)
                            && !LooksLikeFileSystemPath(_cameraSource))
                        {
                            _cameraSerialNumber = _cameraSource.Trim();
                        }

                        _cameraSource = string.Empty;
                    }

                    UpdateSelectedCameraFromEditor();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CameraSource));
                    OnPropertyChanged(nameof(CameraSerialNumber));
                    OnPropertyChanged(nameof(DiagnosticsSummary));
                    OnPropertyChanged(nameof(IsFolderCameraProvider));
                    OnPropertyChanged(nameof(IsFlirBlackflyCameraProvider));
                    RefreshNanoEditor();
                    OnPropertyChanged(nameof(IsCameraSourceEditable));
                    OnPropertyChanged(nameof(IsCameraSourceTextEditable));
                    OnPropertyChanged(nameof(CameraSourceDisplay));
                    RaiseConnectionIndicatorPropertiesChanged();
                    BrowseCameraSourceCommand?.RaiseCanExecuteChanged();
                }
            }
        }

        public bool IsFolderCameraProvider
            => IsFolderProvider(CameraProvider);

        public bool IsFlirBlackflyCameraProvider
            => IsFlirBlackflyProvider(CameraProvider);

        public bool IsCameraSourceEditable => IsFolderCameraProvider;

        public bool IsCameraSourceTextEditable => false;

        public string CameraSource
        {
            get => _cameraSource;
            set
            {
                var normalized = IsFolderCameraProvider ? value ?? string.Empty : string.Empty;
                if (_cameraSource != normalized)
                {
                    _cameraSource = normalized;
                    UpdateSelectedCameraFromEditor();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CameraSourceDisplay));
                    OnPropertyChanged(nameof(DiagnosticsSummary));
                }
            }
        }

        public string CameraSourceDisplay
            => IsFolderCameraProvider
                ? (string.IsNullOrWhiteSpace(CameraSource) ? "No source folder selected" : CameraSource)
                : "Source is only used by Folder provider";

        public string CameraOutputDirectory
        {
            get => _cameraOutputDirectory;
            set
            {
                if (_cameraOutputDirectory != value)
                {
                    _cameraOutputDirectory = value ?? string.Empty;
                    UpdateSelectedCameraFromEditor();
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(CameraOutputDirectoryDisplay));
                }
            }
        }

        public string CameraOutputDirectoryDisplay
            => string.IsNullOrWhiteSpace(CameraOutputDirectory)
                ? LayoutCaptureRoot
                : CameraOutputDirectory;

        public string CameraAlias
        {
            get => _cameraAlias;
            set
            {
                var normalized = string.IsNullOrWhiteSpace(value)
                    ? $"Camera {SelectedCamera?.Index ?? 1}"
                    : value.Trim();
                if (_cameraAlias != normalized)
                {
                    _cameraAlias = normalized;
                    UpdateSelectedCameraFromEditor();
                    OnPropertyChanged();
                }
            }
        }

        public string CameraSerialNumber
        {
            get => _cameraSerialNumber;
            set
            {
                var normalized = value?.Trim() ?? string.Empty;
                if (_cameraSerialNumber != normalized)
                {
                    _cameraSerialNumber = normalized;
                    ClearNanoPreview();
                    UpdateSelectedCameraFromEditor();
                    OnPropertyChanged();
                }
            }
        }

        public bool AutoRunInspection
        {
            get => _autoRunInspection;
            set
            {
                if (_autoRunInspection != value)
                {
                    _autoRunInspection = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CameraStatus
        {
            get => _cameraStatus;
            private set
            {
                if (_cameraStatus != value)
                {
                    _cameraStatus = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DiagnosticsSummary));
                    RaiseConnectionIndicatorPropertiesChanged();
                }
            }
        }

        public bool IgnoreInspectionResult
        {
            get => _ignoreInspectionResult;
            set
            {
                if (_ignoreInspectionResult != value)
                {
                    _ignoreInspectionResult = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool SaveCyclePhotos
        {
            get => _saveCyclePhotos;
            set
            {
                if (_saveCyclePhotos != value)
                {
                    _saveCyclePhotos = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CameraConnectionIndicatorBrush
            => IsCameraSimulationProvider ? "#F59E0B" : _camera.IsConnected ? "#22C55E" : "#EF4444";

        public string CameraConnectionIndicatorText
            => IsCameraSimulationProvider ? "Camera simulated" : _camera.IsConnected ? "Camera communicating" : "Camera disconnected";

        public string LastAcquiredImagePath
        {
            get => _lastAcquiredImagePath;
            private set
            {
                if (_lastAcquiredImagePath != value)
                {
                    _lastAcquiredImagePath = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CycleStatus
        {
            get => _cycleStatus;
            private set
            {
                if (_cycleStatus != value)
                {
                    _cycleStatus = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(DiagnosticsSummary));
                }
            }
        }

        public int TurningTableSpeed
        {
            get => _turningTableSpeed;
            set
            {
                var normalized = Math.Clamp(value, 1, 1500);
                if (_turningTableSpeed != normalized)
                {
                    _turningTableSpeed = normalized;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TurningTableSummary));
                }
            }
        }

        public int TurningTableAngleDeg
        {
            get => _turningTableAngleDeg;
            set
            {
                var normalized = Math.Clamp(value, 1, 360);
                if (_turningTableAngleDeg != normalized)
                {
                    _turningTableAngleDeg = normalized;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TurningTableSummary));
                }
            }
        }

        public int TurningTablePartNumber
        {
            get => _turningTablePartNumber;
            set
            {
                var normalized = value == 15 ? 15 : 14;
                if (_turningTablePartNumber != normalized)
                {
                    _turningTablePartNumber = normalized;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TurningTableSummary));
                }
            }
        }

        public IReadOnlyList<int> TurningTablePartOptions { get; } = new[] { 14, 15 };

        public string TurningTableStatus
        {
            get => _turningTableStatus;
            private set
            {
                if (_turningTableStatus != value)
                {
                    _turningTableStatus = value;
                    OnPropertyChanged();
                    OnPropertyChanged(nameof(TurningTableSummary));
                }
            }
        }

        public string TurningTableSummary
            => $"Part {TurningTablePartNumber} | Speed {TurningTableSpeed} | Angle {TurningTableAngleDeg} deg | {TurningTableStatus}";

        public string SettingsStatus
        {
            get => _settingsStatus;
            private set
            {
                if (_settingsStatus != value)
                {
                    _settingsStatus = value;
                    OnPropertyChanged();
                }
            }
        }

        public AsyncCommand ConnectCommand { get; }

        public AsyncCommand DisconnectCommand { get; }

        public AsyncCommand SaveSettingsCommand { get; }

        public AsyncCommand ToggleOutputCommand { get; }

        public AsyncCommand ToggleInputCommand { get; }

        public AsyncCommand TriggerCameraViaPlcCommand { get; }

        public AsyncCommand StartAutoCam1Command { get; }

        public AsyncCommand SetOriginCommand { get; }

        public AsyncCommand GoOriginCommand { get; }

        public AsyncCommand ApplyTurningTableCommand { get; }

        public AsyncCommand SetManualLightsCommand { get; }

        public AsyncCommand StartTurningTableCommand { get; }

        public AsyncCommand StopTurningTableCommand { get; }

        public AsyncCommand ResetTurningTableCommand { get; }

        public AsyncCommand ConnectCameraCommand { get; }

        public AsyncCommand DisconnectCameraCommand { get; }

        public AsyncCommand AcquireImageCommand { get; }

        public AsyncCommand BrowseCameraSourceCommand { get; }

        public AsyncCommand AddCameraCommand { get; }

        public AsyncCommand RemoveCameraCommand { get; }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event EventHandler<int>? ActiveRecipeRequested;

        public async Task ConnectAsync()
        {
            EnsureClientMatchesConfig();

            if (_client.IsConnected)
            {
                ConnectionStatus = "Connected";
                if (_pollingTask == null || _pollingTask.IsCompleted)
                    StartPolling();
                return;
            }

            ConnectionStatus = "Connecting...";

            try
            {
                await _client.ConnectAsync().ConfigureAwait(false);
                if (!_client.IsConnected)
                {
                    ConnectionStatus = (_client as S7PlcClient)?.ConnectionFailureReason
                        ?? $"Disconnected: cannot reach PLC {PlcIpAddress}:102";
                    GuiLog.Warn($"[plc] Connection unavailable ip={PlcIpAddress} rack={Rack} slot={Slot} port=102");
                    return;
                }

                ConnectionStatus = "Connected";
                await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
                {
                    [PlcSignalId.SystemReady] = true,
                    [PlcSignalId.Busy] = false,
                    [PlcSignalId.Error] = false
                }).ConfigureAwait(false);
                await WriteLayoutAvailabilityOutputsAsync().ConfigureAwait(false);
                StartPolling();
            }
            catch (Exception ex)
            {
                ConnectionStatus = "Disconnected";
                GuiLog.Error("[plc] Connection failed", ex);
            }
        }

        public async Task DisconnectAsync()
        {
            StopPolling();

            try
            {
                CancelCycle("disconnect");
                await _client.DisconnectAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                GuiLog.Error("[plc] Disconnect failed", ex);
            }

            ConnectionStatus = "Disconnected";
        }

        private async Task SaveSettingsCommandAsync()
        {
            if (_saveSettingsAsync == null)
            {
                SettingsStatus = "Save unavailable";
                return;
            }

            try
            {
                foreach (var camera in LayoutCameras.Where(c => c.Provider == Comms.CameraProviders.TeledyneNano))
                    camera.Nano?.Parse();
                var snapshot = CreateSettingsSnapshot();
                await _saveSettingsAsync(snapshot, CancellationToken.None).ConfigureAwait(false);
                SettingsStatus = IsNanoCameraProvider
                    ? "Cámara de inicio guardada. Guarda la receta para conservar su lista de cámaras."
                    : $"Saved to {AppConfigLoader.UserConfigPath}";
                GuiLog.Info($"[comms] Settings saved to '{AppConfigLoader.UserConfigPath}'");
            }
            catch (Exception ex)
            {
                SettingsStatus = $"Save failed: {ex.Message}";
                GuiLog.Error("[comms] Save settings failed", ex);
            }
        }

        private Task ToggleOutputAsync(object? parameter)
        {
            EnsureClientMatchesConfig();

            if (parameter is not PlcSignalId signalId)
            {
                return Task.CompletedTask;
            }

            var vm = Outputs.FirstOrDefault(o => o.Id == signalId);
            if (vm == null)
            {
                return Task.CompletedTask;
            }

            if (RequiresConnectedPlcForWrites())
            {
                CycleStatus = "PLC is disconnected";
                ConnectionStatus = "PLC is disconnected";
                GuiLog.Warn($"[plc] Toggle output ignored because PLC is disconnected signal={signalId}");
                return Task.CompletedTask;
            }

            var newValue = !vm.IsOn;
            vm.IsOn = newValue;

            var payload = new Dictionary<PlcSignalId, bool>
            {
                [signalId] = newValue
            };

            return WriteOutputsSafeAsync(payload);
        }

        private Task ToggleInputAsync(object? parameter)
        {
            EnsureClientMatchesConfig();

            // Input toggling is currently a no-op; kept for potential simulation hooks.
            if (parameter is not PlcSignalId signalId)
            {
                return Task.CompletedTask;
            }

            var vm = Inputs.FirstOrDefault(i => i.Id == signalId);
            if (vm != null)
            {
                var newValue = !vm.IsOn;
                vm.IsOn = newValue;
                if (_client is ISimulatedPlcClient sim)
                {
                    return sim.SetInputAsync(signalId, newValue);
                }
            }

            return Task.CompletedTask;
        }

        private async Task PulsePlcCameraTriggerAsync()
        {
            EnsureClientMatchesConfig();

            if (RequiresConnectedPlcForWrites())
            {
                CycleStatus = "PLC camera trigger ignored: PLC disconnected";
                ConnectionStatus = "PLC is disconnected";
                return;
            }

            CycleStatus = "PLC camera trigger pulse";
            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.Trigger1] = true
            }).ConfigureAwait(false);

            await Task.Delay(150).ConfigureAwait(false);

            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.Trigger1] = false
            }).ConfigureAwait(false);
        }

        private async Task PulseAutoCam1StartAsync()
        {
            EnsureClientMatchesConfig();

            if (RequiresConnectedPlcForWrites())
            {
                CycleStatus = "AutoCam1 start ignored: PLC disconnected";
                ConnectionStatus = "PLC is disconnected";
                return;
            }

            CycleStatus = "AutoCam1 360 start pulse";
            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.AutoCam1Start] = true
            }).ConfigureAwait(false);

            await Task.Delay(150).ConfigureAwait(false);

            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.AutoCam1Start] = false
            }).ConfigureAwait(false);
        }

        private async Task PulsePlcOutputAsync(PlcSignalId signalId, string status)
        {
            EnsureClientMatchesConfig();
            var traceThisPulse = IsTurningTraceSignal(signalId);
            if (traceThisPulse)
            {
                BeginTurningTraceSession(signalId.ToString(), $"click pulse {signalId} status='{status}'");
                await CaptureTurningTraceAsync($"click-{signalId}-before-on", "before pulse on", force: true).ConfigureAwait(false);
            }

            if (RequiresConnectedPlcForWrites())
            {
                CycleStatus = $"{status} ignored: PLC disconnected";
                ConnectionStatus = "PLC is disconnected";
                UpdateTurningTablePulseStatus(signalId, "PLC is disconnected");
                return;
            }

            CycleStatus = status;
            UpdateTurningTablePulseStatus(signalId, status);
            GuiLog.Info($"[plc] Pulse output {signalId} on: {status}");
            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [signalId] = true
            }).ConfigureAwait(false);
            if (traceThisPulse)
            {
                await CaptureTurningTraceAsync($"click-{signalId}-after-on", "after pulse on", force: true).ConfigureAwait(false);
            }

            await Task.Delay(150).ConfigureAwait(false);

            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [signalId] = false
            }).ConfigureAwait(false);
            if (traceThisPulse)
            {
                await CaptureTurningTraceAsync($"click-{signalId}-after-off", "after pulse off", force: true).ConfigureAwait(false);
            }
            GuiLog.Info($"[plc] Pulse output {signalId} off: {status}");
        }

        private void UpdateTurningTablePulseStatus(PlcSignalId signalId, string status)
        {
            if (signalId == PlcSignalId.NewPosition ||
                signalId == PlcSignalId.OriginCommand ||
                signalId == PlcSignalId.ResetCommand)
            {
                TurningTableStatus = status;
            }
        }

        private bool IsTurningTraceSignal(PlcSignalId signalId)
            => signalId == PlcSignalId.NewPosition
               || signalId == PlcSignalId.ResetCommand
               || signalId == PlcSignalId.RotateCommand
               || signalId == PlcSignalId.OriginCommand;

        private void BeginTurningTraceSession(string action, string note)
        {
            var safeAction = new string((action ?? "event")
                .Where(ch => char.IsLetterOrDigit(ch) || ch == '-' || ch == '_')
                .ToArray());
            if (string.IsNullOrWhiteSpace(safeAction))
            {
                safeAction = "event";
            }

            var sessionId = $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_{safeAction}";
            lock (_turningTraceSync)
            {
                _turningTraceSessionId = sessionId;
                _turningTraceStartedUtc = DateTime.UtcNow;
                _turningTraceIdleSamples = 0;
                _turningTracePreviousDiagnostics = null;
                _turningTracePreviousElapsedMs = 0;
            }

            GuiLog.Info($"[plc-trace] session={sessionId} start action={action} note='{note}' file='{_turningTraceLogger.LogFilePath}'");
            _turningTraceLogger.Write(
                sessionId,
                "session-start",
                0,
                note,
                null,
                null,
                TurningTableSpeed,
                TurningTableAngleDeg,
                TurningTableStatus);
        }

        private void EnsureTurningTraceSession(string action, string note)
        {
            lock (_turningTraceSync)
            {
                if (!string.IsNullOrWhiteSpace(_turningTraceSessionId))
                {
                    return;
                }
            }

            BeginTurningTraceSession(action, note);
        }

        private async Task CaptureTurningTraceAsync(
            string eventName,
            string note,
            IDictionary<PlcSignalId, bool>? signals = null,
            bool force = false)
        {
            string? sessionId;
            DateTime startedUtc;
            lock (_turningTraceSync)
            {
                sessionId = _turningTraceSessionId;
                startedUtc = _turningTraceStartedUtc;
            }

            if (string.IsNullOrWhiteSpace(sessionId))
            {
                return;
            }

            var elapsedMs = Math.Max(0, (long)(DateTime.UtcNow - startedUtc).TotalMilliseconds);
            PlcTurningDiagnosticsSnapshot? diagnostics = null;
            try
            {
                if (_client.IsConnected)
                {
                    diagnostics = await _client.ReadTurningDiagnosticsAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                GuiLog.Warn($"[plc-trace] diagnostics read failed session={sessionId} event={eventName}: {ex.Message}");
            }

            var motion = BuildTurningTraceMotionMetrics(sessionId, elapsedMs, diagnostics);

            _turningTraceLogger.Write(
                sessionId,
                eventName,
                elapsedMs,
                note,
                signals,
                diagnostics,
                TurningTableSpeed,
                TurningTableAngleDeg,
                TurningTableStatus,
                motion);

            if (force)
            {
                return;
            }

            UpdateTurningTraceLifetime(sessionId, elapsedMs, eventName, note, signals, diagnostics, motion);
        }

        private PlcTurningTraceMotionMetrics? BuildTurningTraceMotionMetrics(
            string sessionId,
            long elapsedMs,
            PlcTurningDiagnosticsSnapshot? diagnostics)
        {
            if (diagnostics == null)
            {
                return null;
            }

            PlcTurningDiagnosticsSnapshot? previous;
            long previousElapsedMs;
            lock (_turningTraceSync)
            {
                if (_turningTraceSessionId != sessionId)
                {
                    return null;
                }

                previous = _turningTracePreviousDiagnostics;
                previousElapsedMs = _turningTracePreviousElapsedMs;
                _turningTracePreviousDiagnostics = diagnostics;
                _turningTracePreviousElapsedMs = elapsedMs;
            }

            var sampleIntervalMs = previous == null ? 0 : Math.Max(0, elapsedMs - previousElapsedMs);
            var encoderPulseDelta = previous == null
                ? 0
                : Math.Abs(diagnostics.EncoderRaw - previous.EncoderRaw);
            double? pulseRateHz = sampleIntervalMs > 0
                ? encoderPulseDelta * 1000d / sampleIntervalMs
                : null;
            double? angularRateDegPerSecond = pulseRateHz.HasValue && diagnostics.PulsosPorVuelta > 0f
                ? pulseRateHz.Value * 360d / diagnostics.PulsosPorVuelta
                : null;
            var targetStopDeg = Math.Max(0f, TurningTableAngleDeg - diagnostics.GiroToleranciaDeg);
            var remainingToStopDeg = Math.Max(0f, targetStopDeg - diagnostics.UltimoDeltaDeg);
            int? hscDifference = diagnostics.InputD1000Raw.HasValue
                ? diagnostics.InputD1000Raw.Value - diagnostics.EncoderRaw
                : null;
            var effectiveRequestedSpeed = GetTurningSpeedCommand(TurningTableSpeed);
            var plcCommandSpeed = diagnostics.PcSpeedCommand ?? diagnostics.PcSpeedByte;
            var inputI0Changed = previous?.InputI0Byte.HasValue == true
                                 && diagnostics.InputI0Byte.HasValue
                                 && previous.InputI0Byte.Value != diagnostics.InputI0Byte.Value;
            var inputI4Changed = previous?.InputI4Byte.HasValue == true
                                 && diagnostics.InputI4Byte.HasValue
                                 && previous.InputI4Byte.Value != diagnostics.InputI4Byte.Value;

            return new PlcTurningTraceMotionMetrics
            {
                EffectiveRequestedSpeed = effectiveRequestedSpeed,
                SampleIntervalMs = sampleIntervalMs,
                EncoderPulseDelta = encoderPulseDelta,
                EncoderPulseRateHz = pulseRateHz,
                EncoderAngularRateDegPerSecond = angularRateDegPerSecond,
                HscInputMinusDiagnosticPulses = hscDifference,
                InputI0Byte = diagnostics.InputI0Byte,
                InputI4Byte = diagnostics.InputI4Byte,
                InputI0Changed = inputI0Changed,
                InputI4Changed = inputI4Changed,
                InputI0TransitionCount = diagnostics.InputI0TransitionCount,
                InputI4TransitionCount = diagnostics.InputI4TransitionCount,
                TargetStopDeg = targetStopDeg,
                RemainingToStopDeg = remainingToStopDeg,
                DecelerationActive = diagnostics.RotateCommand
                                     && plcCommandSpeed > 0
                                     && plcCommandSpeed < effectiveRequestedSpeed,
                EncoderStalledWhileRunning = diagnostics.Marcha
                                             && sampleIntervalMs >= 300
                                             && encoderPulseDelta == 0,
                ManualStopDetected = previous != null
                                     && diagnostics.CntManualAngleStop > previous.CntManualAngleStop
            };
        }

        private void UpdateTurningTraceLifetime(
            string sessionId,
            long elapsedMs,
            string eventName,
            string note,
            IDictionary<PlcSignalId, bool>? signals,
            PlcTurningDiagnosticsSnapshot? diagnostics,
            PlcTurningTraceMotionMetrics? motion)
        {
            var rotating = signals != null
                           && signals.TryGetValue(PlcSignalId.Rotating, out var isRotating)
                           && isRotating;
            var commandFromSignals = signals != null
                                     && ((signals.TryGetValue(PlcSignalId.RotateCommand, out var rotate) && rotate)
                                         || (signals.TryGetValue(PlcSignalId.OriginCommand, out var origin) && origin));
            var commandFromDiagnostics = diagnostics != null
                                         && (diagnostics.RotateCommand
                                             || diagnostics.OriginCommand
                                             || diagnostics.Marcha
                                             || diagnostics.ActualSpeed != 0);
            var active = rotating || commandFromSignals || commandFromDiagnostics;

            bool close = false;
            string closeReason = string.Empty;
            lock (_turningTraceSync)
            {
                if (_turningTraceSessionId != sessionId)
                {
                    return;
                }

                if (active)
                {
                    _turningTraceIdleSamples = 0;
                }
                else
                {
                    _turningTraceIdleSamples++;
                }

                if (elapsedMs >= TurningTraceMaxMs)
                {
                    close = true;
                    closeReason = "session-timeout";
                }
                else if (elapsedMs >= TurningTraceMinCloseMs && _turningTraceIdleSamples >= 4)
                {
                    close = true;
                    closeReason = "session-idle";
                }

                if (close)
                {
                    _turningTraceSessionId = null;
                    _turningTraceIdleSamples = 0;
                    _turningTracePreviousDiagnostics = null;
                    _turningTracePreviousElapsedMs = 0;
                }
            }

            if (close)
            {
                _turningTraceLogger.Write(
                    sessionId,
                    closeReason,
                    elapsedMs,
                    $"closed after {eventName}: {note}",
                    signals,
                    diagnostics,
                    TurningTableSpeed,
                    TurningTableAngleDeg,
                    TurningTableStatus,
                    motion);
                GuiLog.Info($"[plc-trace] session={sessionId} closed reason={closeReason}");
            }
        }

        private async Task ApplyTurningTableParametersAsync()
        {
            BeginTurningTraceSession("Apply", $"click apply speed={TurningTableSpeed} angle={TurningTableAngleDeg}");
            await CaptureTurningTraceAsync("click-apply-before", "before parameter write", force: true).ConfigureAwait(false);
            await ApplyTurningTableParametersCoreAsync().ConfigureAwait(false);
            await CaptureTurningTraceAsync("click-apply-after", "after parameter write", force: true).ConfigureAwait(false);
        }

        private async Task<bool> ApplyTurningTableParametersCoreAsync()
        {
            EnsureClientMatchesConfig();

            if (IsPlcSimulationMode && !_client.IsConnected)
            {
                try
                {
                    await _client.ConnectAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    TurningTableStatus = "Emulating connect failed";
                    GuiLog.Error("[plc] Emulating auto-connect failed for turning table", ex);
                    return false;
                }
            }

            if (!_client.IsConnected)
            {
                TurningTableStatus = "PLC is disconnected";
                CycleStatus = "PLC is disconnected";
                ConnectionStatus = "PLC is disconnected";
                GuiLog.Warn("[plc] Turning table parameters skipped: PLC is disconnected");
                return false;
            }

            var requestedSpeed = Math.Clamp(TurningTableSpeed, 1, 1500);
            var speed = GetTurningSpeedCommand(requestedSpeed);
            var angle = (uint)Math.Clamp(TurningTableAngleDeg, 1, 360);

            try
            {
                await _client.WriteTurningTableAsync(speed, angle).ConfigureAwait(false);
                TurningTableStatus = FormatTurningTableApplyStatus(requestedSpeed, speed, angle);
                GuiLog.Info($"[plc] Turning table apply requested_speed={requestedSpeed} effective_speed={speed} angle_deg={angle}");
                return true;
            }
            catch (Exception ex)
            {
                if (IsDisconnectedException(ex) || !_client.IsConnected)
                {
                    TurningTableStatus = "PLC is disconnected";
                    CycleStatus = "PLC is disconnected";
                    ConnectionStatus = "PLC is disconnected";
                }
                else
                {
                    TurningTableStatus = $"Apply failed: {ex.Message}";
                    CycleStatus = TurningTableStatus;
                }

                GuiLog.Error("[plc] Turning table parameter write failed", ex);
                return false;
            }
        }

        private static ushort GetTurningSpeedCommand(int requestedSpeed)
            => (ushort)Math.Clamp(requestedSpeed, 1, 1500);

        private static string FormatTurningTableApplyStatus(int requestedSpeed, ushort effectiveSpeed, uint angleDeg)
            => requestedSpeed == effectiveSpeed
                ? $"Applied speed {effectiveSpeed}, angle {angleDeg} deg"
                : $"Applied speed {effectiveSpeed} (requested {requestedSpeed}), angle {angleDeg} deg";

        private async Task StartTurningTableAsync()
        {
            BeginTurningTraceSession("Start", $"click start speed={TurningTableSpeed} angle={TurningTableAngleDeg}");
            await CaptureTurningTraceAsync("click-start-before", "before clear commands", force: true).ConfigureAwait(false);
            EnsureClientMatchesConfig();

            if (RequiresConnectedPlcForWrites())
            {
                TurningTableStatus = "PLC is disconnected";
                CycleStatus = "PLC is disconnected";
                ConnectionStatus = "PLC is disconnected";
                GuiLog.Warn("[plc] Turning table start skipped: PLC is disconnected");
                return;
            }

            if (await IsTurningTableMotionActiveAsync().ConfigureAwait(false))
            {
                TurningTableStatus = "Turn already in progress";
                CycleStatus = TurningTableStatus;
                GuiLog.Warn("[plc] Turning table start ignored because the previous movement is still active");
                await CaptureTurningTraceAsync(
                    "click-start-rejected-active",
                    "previous movement is still active",
                    force: true).ConfigureAwait(false);
                return;
            }

            // Generate a clean falling/rising edge before every manual move.
            // The PLC uses that edge to latch the target angle and current HSC count.
            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.RotateCommand] = false,
                [PlcSignalId.OriginCommand] = false
            }).ConfigureAwait(false);
            SetOutputState(PlcSignalId.RotateCommand, false);
            SetOutputState(PlcSignalId.OriginCommand, false);
            await Task.Delay(150).ConfigureAwait(false);
            await CaptureTurningTraceAsync("click-start-after-clear", "after RotateCommand/OriginCommand false", force: true).ConfigureAwait(false);

            if (!await ApplyTurningTableParametersCoreAsync().ConfigureAwait(false))
            {
                return;
            }
            await CaptureTurningTraceAsync("click-start-after-params", "after speed/angle write", force: true).ConfigureAwait(false);

            var effectiveSpeed = GetTurningSpeedCommand(TurningTableSpeed);
            var status = TurningTableSpeed == effectiveSpeed
                ? $"Turning {TurningTableAngleDeg} deg at speed {effectiveSpeed}"
                : $"Turning {TurningTableAngleDeg} deg at speed {effectiveSpeed} (requested {TurningTableSpeed})";
            TurningTableStatus = status;
            CycleStatus = status;

            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.RotateCommand] = true
            }).ConfigureAwait(false);

            _turningTableRunLatched = true;
            _turningTableSawRotating = false;
            SetOutputState(PlcSignalId.RotateCommand, true);
            GuiLog.Info($"[plc] Turning table start requested_speed={TurningTableSpeed} effective_speed={effectiveSpeed} angle_deg={TurningTableAngleDeg}");
            await CaptureTurningTraceAsync("click-start-after-raise", "after RotateCommand true", force: true).ConfigureAwait(false);
        }

        private async Task SetSelectedOriginAsync()
        {
            EnsureClientMatchesConfig();
            if (RequiresConnectedPlcForWrites())
            {
                TurningTableStatus = "PLC is disconnected";
                CycleStatus = "PLC is disconnected";
                ConnectionStatus = "PLC is disconnected";
                return;
            }

            var partNumber = (ushort)TurningTablePartNumber;
            await _client.WriteTurningPartSelectionAsync(partNumber).ConfigureAwait(false);
            await PulsePlcOutputAsync(PlcSignalId.NewPosition, $"Set origin for part {partNumber}").ConfigureAwait(false);
            TurningTableStatus = $"Origin stored for part {partNumber}";
            GuiLog.Info($"[plc] Turning table origin teach requested part={partNumber}");
        }

        private async Task StartOriginAsync()
        {
            BeginTurningTraceSession("Origin", $"click origin speed={TurningTableSpeed}");
            await CaptureTurningTraceAsync("click-origin-before", "before clear commands", force: true).ConfigureAwait(false);
            EnsureClientMatchesConfig();

            if (RequiresConnectedPlcForWrites())
            {
                TurningTableStatus = "PLC is disconnected";
                CycleStatus = "PLC is disconnected";
                ConnectionStatus = "PLC is disconnected";
                GuiLog.Warn("[plc] Turning table origin skipped: PLC is disconnected");
                return;
            }

            if (await IsTurningTableMotionActiveAsync().ConfigureAwait(false))
            {
                TurningTableStatus = "Turn already in progress";
                CycleStatus = TurningTableStatus;
                GuiLog.Warn("[plc] Origin command ignored because the previous movement is still active");
                await CaptureTurningTraceAsync(
                    "click-origin-rejected-active",
                    "previous movement is still active",
                    force: true).ConfigureAwait(false);
                return;
            }

            await _client.WriteTurningPartSelectionAsync((ushort)TurningTablePartNumber).ConfigureAwait(false);

            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.RotateCommand] = false,
                [PlcSignalId.OriginCommand] = false
            }).ConfigureAwait(false);
            SetOutputState(PlcSignalId.RotateCommand, false);
            SetOutputState(PlcSignalId.OriginCommand, false);
            await Task.Delay(150).ConfigureAwait(false);
            await CaptureTurningTraceAsync("click-origin-after-clear", "after RotateCommand/OriginCommand false", force: true).ConfigureAwait(false);

            if (!await ApplyTurningTableParametersCoreAsync().ConfigureAwait(false))
            {
                return;
            }
            await CaptureTurningTraceAsync("click-origin-after-params", "after speed/angle write", force: true).ConfigureAwait(false);

            _turningTableRunLatched = false;
            _turningTableOriginLatched = true;
            _turningTableSawRotating = false;

            TurningTableStatus = $"Part {TurningTablePartNumber} origin return active";
            CycleStatus = $"Turning table returning to part {TurningTablePartNumber} origin";
            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.OriginCommand] = true
            }).ConfigureAwait(false);

            SetOutputState(PlcSignalId.OriginCommand, true);
            GuiLog.Info($"[plc] Turning table origin return started part={TurningTablePartNumber} speed={TurningTableSpeed}");
            await CaptureTurningTraceAsync("click-origin-after-raise", "after OriginCommand true", force: true).ConfigureAwait(false);

            // The PLC can complete immediately when the table is already inside
            // the origin tolerance, so there may be no Rotating edge to observe.
            await Task.Delay(250).ConfigureAwait(false);
            PlcTurningDiagnosticsSnapshot? diagnostics = null;
            try
            {
                diagnostics = await _client.ReadTurningDiagnosticsAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                GuiLog.Warn($"[plc] Unable to verify origin command result: {ex.Message}");
            }

            if (diagnostics != null &&
                !diagnostics.OrigenEnCurso &&
                !diagnostics.Marcha &&
                diagnostics.ActualSpeed == 0)
            {
                await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
                {
                    [PlcSignalId.OriginCommand] = false
                }).ConfigureAwait(false);
                SetOutputState(PlcSignalId.OriginCommand, false);
                _turningTableOriginLatched = false;
                _turningTableSawRotating = false;

                if (!diagnostics.OrigenSet)
                {
                    TurningTableStatus = $"Origin is not stored for part {TurningTablePartNumber}";
                    CycleStatus = TurningTableStatus;
                    GuiLog.Warn($"[plc] Origin return rejected: no origin stored for part {TurningTablePartNumber}");
                }
                else
                {
                    TurningTableStatus = $"Part {TurningTablePartNumber} already at origin";
                    CycleStatus = TurningTableStatus;
                    GuiLog.Info(
                        $"[plc] Origin return completed without movement part={TurningTablePartNumber} " +
                        $"encoder={diagnostics.EncoderRaw} tolerance_deg={diagnostics.OrigenToleranciaDeg:0.###}");
                }

                await CaptureTurningTraceAsync(
                    "click-origin-no-motion-complete",
                    TurningTableStatus,
                    force: true).ConfigureAwait(false);
            }
        }

        private async Task<bool> IsTurningTableMotionActiveAsync()
        {
            PlcTurningDiagnosticsSnapshot? diagnostics;
            try
            {
                diagnostics = await _client.ReadTurningDiagnosticsAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                GuiLog.Warn($"[plc] Unable to verify turning-table state before command: {ex.Message}");
                return _turningTableRunLatched || _turningTableOriginLatched;
            }

            if (diagnostics == null)
            {
                return _turningTableRunLatched || _turningTableOriginLatched;
            }

            var active = diagnostics.RotateCommand
                         || diagnostics.OriginCommand
                         || diagnostics.Marcha
                         || diagnostics.ActualSpeed != 0
                         || diagnostics.MovimientoPendienteAsentamiento;

            if (!active)
            {
                _turningTableRunLatched = false;
                _turningTableOriginLatched = false;
                _turningTableSawRotating = false;
            }

            return active;
        }

        private async Task StopTurningTableAsync()
        {
            EnsureTurningTraceSession("Stop", "click stop");
            await CaptureTurningTraceAsync("click-stop-before", "before stop command", force: true).ConfigureAwait(false);
            EnsureClientMatchesConfig();

            if (RequiresConnectedPlcForWrites())
            {
                _turningTableRunLatched = false;
                _turningTableOriginLatched = false;
                _turningTableSawRotating = false;
                TurningTableStatus = "PLC is disconnected";
                CycleStatus = "PLC is disconnected";
                ConnectionStatus = "PLC is disconnected";
                GuiLog.Warn("[plc] Turning table stop skipped: PLC is disconnected");
                return;
            }

            _turningTableRunLatched = false;
            _turningTableOriginLatched = false;
            _turningTableSawRotating = false;

            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.RotateCommand] = false,
                [PlcSignalId.OriginCommand] = false
            }).ConfigureAwait(false);

            SetOutputState(PlcSignalId.RotateCommand, false);
            SetOutputState(PlcSignalId.OriginCommand, false);
            TurningTableStatus = "Stopped";
            CycleStatus = "Turning table stopped";
            GuiLog.Info("[plc] Turning table stopped from GUI");
            await CaptureTurningTraceAsync("click-stop-after", "after stop command", force: true).ConfigureAwait(false);
        }

        private void SetOutputState(PlcSignalId signalId, bool value)
        {
            var vm = Outputs.FirstOrDefault(o => o.Id == signalId);
            if (vm != null)
            {
                vm.IsOn = value;
            }
        }

        public async Task ConnectCameraAsync()
        {
            await _cameraGate.WaitAsync().ConfigureAwait(false);
            try
            {
                EnsureCameraMatchesConfig();
                if (IsDisabledCameraProvider(CameraProvider))
                {
                    CameraStatus = "Camera provider is disabled";
                    return;
                }
                await ConnectCurrentCameraAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) { GuiLog.Error("[camera] Connection failed", ex); }
            finally { _cameraGate.Release(); }
        }

        private async Task ConnectCurrentCameraAsync(CancellationToken ct)
        {
            try
            {
                if (!_camera.IsConnected)
                {
                    CameraStatus = "Camera connecting...";
                    await _camera.ConnectAsync(ct).ConfigureAwait(false);
                }
                CameraStatus = _camera is SpinnakerCameraClient sdk && _camera.Config.Provider == Comms.CameraProviders.TeledyneNano
                    ? $"Conectada · {sdk.DeviceDescription} · {sdk.CaptureSettings}"
                    : "Camera connected";
            }
            catch (Exception ex)
            {
                CameraStatus = _camera.Config.Provider == Comms.CameraProviders.TeledyneNano
                    ? $"Nano desconectada · {ex.Message}" : $"Camera disconnected: {ex.Message}";
                throw;
            }
        }

        public async Task DisconnectCameraAsync()
        {
            await _cameraGate.WaitAsync().ConfigureAwait(false);
            try
            {
                await _camera.DisconnectAsync().ConfigureAwait(false);
                CameraStatus = "Camera disconnected";
                ClearNanoPreview();
            }
            catch (Exception ex)
            {
                GuiLog.Error("[camera] Disconnect failed", ex);
            }
            finally { _cameraGate.Release(); }
        }

        public async Task AcquireImageCycleAsync(string reason = "manual")
        {
            await RunInspectionCycleAsync(reason, CancellationToken.None).ConfigureAwait(false);
        }

        private Task BrowseCameraSourceAsync()
        {
            if (!IsFolderCameraProvider)
            {
                return Task.CompletedTask;
            }

            using var dialog = new Forms.FolderBrowserDialog
            {
                Description = "Select the folder used by the Folder camera provider.",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false
            };

            if (!string.IsNullOrWhiteSpace(CameraSource) && System.IO.Directory.Exists(CameraSource))
            {
                dialog.SelectedPath = CameraSource;
            }

            if (dialog.ShowDialog() == Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            {
                CameraSource = dialog.SelectedPath;
            }

            return Task.CompletedTask;
        }

        private Task AddCameraAsync()
        {
            if (LayoutCameras.Count >= 4)
            {
                return Task.CompletedTask;
            }

            var index = LayoutCameras.Count + 1;
            var camera = new LayoutCameraConfig
            {
                Index = index,
                Alias = $"Camera {index}",
                Provider = CameraProvider,
                Source = string.Empty,
                Enabled = true
            };
            LayoutCameras.Add(camera);
            if (_layoutCameraSource != null && !ReferenceEquals(_layoutCameraSource, LayoutCameras))
            {
                _layoutCameraSource.Add(camera);
            }
            RenumberLayoutCameras();
            SelectedCamera = camera;
            RaiseCameraCollectionState();
            return Task.CompletedTask;
        }

        private Task RemoveSelectedCameraAsync()
        {
            if (LayoutCameras.Count <= 1 || SelectedCamera == null)
            {
                return Task.CompletedTask;
            }

            var removedIndex = LayoutCameras.IndexOf(SelectedCamera);
            var removed = SelectedCamera;
            LayoutCameras.Remove(SelectedCamera);
            if (_layoutCameraSource != null && !ReferenceEquals(_layoutCameraSource, LayoutCameras))
            {
                _layoutCameraSource.Remove(removed);
            }
            RenumberLayoutCameras();
            SelectedCamera = LayoutCameras[Math.Max(0, Math.Min(removedIndex, LayoutCameras.Count - 1))];
            RaiseCameraCollectionState();
            return Task.CompletedTask;
        }

        public void SetLayoutContext(
            string layoutName,
            ObservableCollection<LayoutCameraConfig>? cameras,
            int recipeNumber,
            int lightingNumber,
            IEnumerable<int>? availableRecipeNumbers)
        {
            _currentLayoutName = string.IsNullOrWhiteSpace(layoutName) ? "DefaultLayout" : layoutName;
            _layoutCameraSource = cameras;
            RecipeNumber = recipeNumber;
            LightingNumber = lightingNumber;
            OnPropertyChanged(nameof(LayoutCaptureRoot));
            OnPropertyChanged(nameof(CameraOutputDirectoryDisplay));

            LayoutCameras.Clear();
            if (cameras != null)
            {
                foreach (var camera in cameras.Take(4))
                {
                    if (camera != null)
                    {
                        LayoutCameras.Add(camera);
                    }
                }
            }

            if (LayoutCameras.Count == 0)
            {
                var defaultCamera = new LayoutCameraConfig
                {
                    Index = 1,
                    Alias = "Camera 1",
                    SerialNumber = CameraSerialNumber,
                    Nano = _camera.Config.Nano,
                    Provider = CameraProvider,
                    Source = EffectiveCameraSource(),
                    Enabled = true
                };
                LayoutCameras.Add(defaultCamera);
                _layoutCameraSource?.Add(defaultCamera);
            }

            if (LayoutCameras.Count == 1
                && IsDefaultLayoutCameraPlaceholder(LayoutCameras[0])
                && !IsDisabledCameraProvider(_cameraProvider))
            {
                SeedCameraFromCurrentEditor(LayoutCameras[0]);
            }

            RenumberLayoutCameras();
            SelectedCamera = LayoutCameras.FirstOrDefault();
            SetAvailableRecipeNumbers(availableRecipeNumbers);
            RaiseCameraCollectionState();
        }

        public void SetAvailableRecipeNumbers(IEnumerable<int>? availableRecipeNumbers)
        {
            _availableRecipeNumbers.Clear();
            if (availableRecipeNumbers != null)
            {
                foreach (var number in availableRecipeNumbers)
                {
                    if (number is >= 1 and <= 4)
                    {
                        _availableRecipeNumbers.Add(number);
                    }
                }
            }

            if (_availableRecipeNumbers.Count == 0 && RecipeNumber is >= 1 and <= 4)
            {
                _availableRecipeNumbers.Add(RecipeNumber);
            }

            _ = WriteLayoutAvailabilityOutputsAsync().ContinueWith(task =>
            {
                if (task.Exception != null)
                {
                    GuiLog.Error("[plc] Layout availability write failed", task.Exception.GetBaseException());
                }
            }, TaskScheduler.Default);
        }

        private void ApplySelectedCameraToEditor()
        {
            if (SelectedCamera == null)
            {
                return;
            }

            _syncingSelectedCamera = true;
            try
            {
                _cameraProvider = string.IsNullOrWhiteSpace(SelectedCamera.Provider)
                    ? BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Disabled
                    : SelectedCamera.Provider;
                var selectedSource = SelectedCamera.Source ?? string.Empty;
                if (!IsFolderProvider(_cameraProvider))
                {
                    if (UsesSpinnaker(_cameraProvider)
                        && string.IsNullOrWhiteSpace(SelectedCamera.SerialNumber)
                        && !LooksLikeFileSystemPath(selectedSource))
                    {
                        SelectedCamera.SerialNumber = selectedSource.Trim();
                    }

                    SelectedCamera.Source = string.Empty;
                }

                _cameraSource = IsFolderProvider(_cameraProvider) ? selectedSource : string.Empty;
                _cameraAlias = string.IsNullOrWhiteSpace(SelectedCamera.Alias)
                    ? $"Camera {SelectedCamera.Index}"
                    : SelectedCamera.Alias;
                _cameraSerialNumber = SelectedCamera.SerialNumber ?? string.Empty;
                _cameraOutputDirectory = LayoutCaptureRoot;
            }
            finally
            {
                _syncingSelectedCamera = false;
            }

            OnPropertyChanged(nameof(CameraProvider));
            OnPropertyChanged(nameof(CameraSource));
            OnPropertyChanged(nameof(CameraAlias));
            OnPropertyChanged(nameof(CameraSerialNumber));
            OnPropertyChanged(nameof(CameraOutputDirectory));
            OnPropertyChanged(nameof(CameraOutputDirectoryDisplay));
            OnPropertyChanged(nameof(IsFolderCameraProvider));
            OnPropertyChanged(nameof(IsFlirBlackflyCameraProvider));
            RefreshNanoEditor();
            OnPropertyChanged(nameof(IsCameraSourceEditable));
            OnPropertyChanged(nameof(IsCameraSourceTextEditable));
            OnPropertyChanged(nameof(CameraSourceDisplay));
            BrowseCameraSourceCommand?.RaiseCanExecuteChanged();
            if (_cameraGate.Wait(0))
            {
                try { EnsureCameraMatchesConfig(); }
                finally { _cameraGate.Release(); }
            }
        }

        private void SeedCameraFromCurrentEditor(LayoutCameraConfig camera)
        {
            camera.Provider = CameraProvider;
            camera.Source = EffectiveCameraSource();
            camera.Alias = string.IsNullOrWhiteSpace(CameraAlias) ? $"Camera {camera.Index}" : CameraAlias;
            camera.SerialNumber = CameraSerialNumber;
            camera.Nano = _camera.Config.Nano;
            camera.Enabled = true;
        }

        private void UpdateSelectedCameraFromEditor()
        {
            if (_syncingSelectedCamera || SelectedCamera == null)
            {
                return;
            }

            SelectedCamera.Provider = CameraProvider;
            SelectedCamera.Source = EffectiveCameraSource();
            SelectedCamera.Alias = CameraAlias;
            SelectedCamera.SerialNumber = CameraSerialNumber;
        }

        private void RenumberLayoutCameras()
        {
            var index = 1;
            foreach (var camera in LayoutCameras.Take(4))
            {
                camera.Index = index;
                if (string.IsNullOrWhiteSpace(camera.Alias))
                {
                    camera.Alias = $"Camera {index}";
                }

                index++;
            }
        }

        private void RaiseCameraCollectionState()
        {
            AddCameraCommand?.RaiseCanExecuteChanged();
            RemoveCameraCommand?.RaiseCanExecuteChanged();
            OnPropertyChanged(nameof(LayoutCameras));
        }

        public async Task NotifyInspectionStarted()
        {
            var payload = new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.Busy] = true,
                [PlcSignalId.Error] = false,
                [PlcSignalId.InspectionComplete] = false,
                [PlcSignalId.ResultOk] = false,
                [PlcSignalId.ResultNg] = false
            };

            await WriteOutputsSafeAsync(payload).ConfigureAwait(false);
        }

        public async Task NotifyInspectionFinished(bool ok)
        {
            var payload = new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.Busy] = false,
                [PlcSignalId.InspectionComplete] = true,
                [PlcSignalId.ResultOk] = ok,
                [PlcSignalId.ResultNg] = !ok
            };

            GuiLog.Info($"[plc] inspection result outputs complete=True ok={ok} ng={!ok}");
            await WriteOutputsSafeAsync(payload).ConfigureAwait(false);
        }

        public async Task NotifyError(bool active)
        {
            var payload = new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.Error] = active
            };

            await WriteOutputsSafeAsync(payload).ConfigureAwait(false);
        }

        private async Task WriteOutputsSafeAsync(IDictionary<PlcSignalId, bool> outputs)
        {
            EnsureClientMatchesConfig();
            var traceNote = string.Join(", ", outputs.Select(kvp => $"{kvp.Key}={kvp.Value}"));

            if (IsPlcSimulationMode && !_client.IsConnected)
            {
                try
                {
                    await _client.ConnectAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    GuiLog.Error("[plc] Emulating auto-connect failed", ex);
                }
            }

            if (!_client.IsConnected)
            {
                CycleStatus = "PLC is disconnected";
                ConnectionStatus = "PLC is disconnected";
                GuiLog.Warn("[plc] WriteOutputsAsync skipped: PLC is disconnected");
                return;
            }

            try
            {
                await CaptureCellCycleTraceAsync(
                    "gui-write-before",
                    $"before GUI PLC write: {traceNote}",
                    force: true).ConfigureAwait(false);
                await _client.WriteOutputsAsync(outputs).ConfigureAwait(false);
                await CaptureCellCycleTraceAsync(
                    "gui-write-after",
                    $"after GUI PLC write: {traceNote}",
                    force: true).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                if (IsDisconnectedException(ex) || !_client.IsConnected)
                {
                    CycleStatus = "PLC is disconnected";
                    ConnectionStatus = "PLC is disconnected";
                }
                else
                {
                    CycleStatus = $"PLC write failed: {ex.Message}";
                }

                GuiLog.Error("[plc] WriteOutputsAsync failed", ex);
            }
        }

        private bool CanSetManualLights(object? parameter)
        {
            lock (_manualLightsSync)
            {
                if (_manualLightsState is not { } state || !_client.IsConnected)
                    return false;
                if (parameter is "off")
                    return true;
                if (!state.Independent || parameter is not ManualLamp { Number: >= 1 and <= 3 } lamp)
                    return false;
                // Ignore clicks from a row that was replaced after a new PLC reading.
                return lamp.Requested == ((state.RequestedMask & (1 << (lamp.Number - 1))) != 0);
            }
        }

        private async Task SetManualLightsAsync(object? parameter)
        {
            IPlcClient client;
            CancellationToken token;
            lock (_manualLightsSync)
            {
                if (!CanSetManualLights(parameter) || _client is not IManualLightsClient ||
                    _pollingCts == null || _pollingCts.IsCancellationRequested)
                    return;
                client = _client;
                token = _pollingCts.Token;
            }

            var lights = (IManualLightsClient)client;
            SetManualLightsNotice("Enviando orden…", token);
            try
            {
                if (parameter is ManualLamp lamp)
                    await lights.SetManualLightAsync(lamp.Number, !lamp.Requested, token).ConfigureAwait(false);
                else if (parameter is "off")
                    await lights.ReleaseManualLightsAsync(token).ConfigureAwait(false);
                await RefreshManualLightsAsync(client, token).ConfigureAwait(false);
                SetManualLightsNotice(null, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex)
            {
                SetManualLightsNotice($"Fallo al enviar la orden: {ex.Message}", token);
                GuiLog.Warn($"[plc-lights] Manual request failed: {ex.Message}");
            }
        }

        private void SetManualLightsNotice(string? notice, CancellationToken token)
        {
            lock (_manualLightsSync)
            {
                if (token.IsCancellationRequested) return;
                _manualLightsNotice = notice;
            }
            NotifyManualLightsStatus();
        }

        private void NotifyManualLightsStatus(bool lampsChanged = false)
        {
            void Notify()
            {
                OnPropertyChanged(nameof(ManualLightsStatus));
                if (lampsChanged)
                {
                    OnPropertyChanged(nameof(ManualLamps));
                    SetManualLightsCommand.RaiseCanExecuteChanged();
                }
            }
            if (_uiContext != null && _uiContext != SynchronizationContext.Current)
                _uiContext.Post(_ => Notify(), null);
            else
                Notify();
        }

        private void UpdateManualLightsReadback(string status, ManualLightsState? state, CancellationToken token)
        {
            bool lampsChanged;
            lock (_manualLightsSync)
            {
                if (token.IsCancellationRequested || (_manualLightsReadback == status && _manualLightsState == state))
                    return;
                lampsChanged = _manualLightsState != state;
                _manualLightsReadback = status;
                _manualLightsState = state;
            }
            NotifyManualLightsStatus(lampsChanged);
        }

        private async Task<TimeSpan> RefreshManualLightsAsync(IPlcClient client, CancellationToken token)
        {
            // Serialize the immediate read after a click with the periodic PLC read.
            await _manualLightsReadGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (!client.IsConnected)
                {
                    UpdateManualLightsReadback("PLC desconectado", null, token);
                    return TimeSpan.FromMilliseconds(500);
                }
                var state = client is IManualLightsClient lights
                    ? await lights.ReadManualLightsAsync(token).ConfigureAwait(false) : null;
                if (state is not { } actual)
                {
                    UpdateManualLightsReadback("Control de lámparas no disponible en este programa de PLC", null, token);
                    return TimeSpan.FromSeconds(5);
                }

                var status = actual.Independent
                    ? "Apagar devuelve la lámpara al control del ciclo."
                    : "Actualiza FC_ManualLights en el PLC para controlar cada lámpara.";
                UpdateManualLightsReadback(status, actual, token);
                return TimeSpan.FromMilliseconds(250);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                UpdateManualLightsReadback($"Estado de salidas desconocido: {ex.Message}", null, token);
                return TimeSpan.FromSeconds(1);
            }
            finally { _manualLightsReadGate.Release(); }
        }

        private void StartPolling()
        {
            StopPolling();

            _cellCycleTraceSessionId = $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_monitor";
            _cellCycleTraceStartedUtc = DateTime.UtcNow;
            _cellCycleTraceLastWriteUtc = DateTime.MinValue;
            _cellCycleTracePrevious = null;
            _cellCycleTracePreviousSignals = new Dictionary<PlcSignalId, bool>();
            _cellCycleTracePreviousAlerts = string.Empty;
            GuiLog.Info($"[cell-trace] Automatic trace started path='{_cellCycleTraceLogger.LogFilePath}' session={_cellCycleTraceSessionId}");

            _pollingCts = new CancellationTokenSource();
            var token = _pollingCts.Token;
            var polledClient = _client;
            UpdateManualLightsReadback("Consultando las salidas del PLC…", null, token);

            _pollingTask = Task.Run(async () =>
            {
                var nextLightsRead = DateTime.MinValue;
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        var values = await _client.ReadAsync(token).ConfigureAwait(false);
                        if (!IsPlcSimulationMode && !_client.IsConnected)
                        {
                            ConnectionStatus = "PLC is disconnected";
                        }

                        UpdateSignals(values);
                        await HandleInputTransitionsAsync(values, token).ConfigureAwait(false);
                        if (DateTime.UtcNow >= nextLightsRead)
                        {
                            var delay = await RefreshManualLightsAsync(polledClient, token).ConfigureAwait(false);
                            nextLightsRead = DateTime.UtcNow + delay;
                        }
                        await CaptureTurningTraceAsync("poll", "polling sample", values).ConfigureAwait(false);
                        await CaptureCellCycleTraceAsync(
                            "poll",
                            "automatic PLC/robot exchange sample",
                            values).ConfigureAwait(false);
                        await Task.Delay(PollIntervalMs, token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        GuiLog.Error("[plc] Polling failed", ex);
                        UpdateManualLightsReadback("Estado de salidas desconocido: error de comunicación con el PLC", null, token);
                        await Task.Delay(500, token).ConfigureAwait(false);
                    }
                }
            }, token);
        }

        private async Task CaptureCellCycleTraceAsync(
            string requestedEventName,
            string note,
            IDictionary<PlcSignalId, bool>? guiSignals = null,
            bool force = false)
        {
            if (!_client.IsConnected)
            {
                return;
            }

            await _cellCycleTraceGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var snapshot = await _client.ReadCellCycleDiagnosticsAsync().ConfigureAwait(false);
                if (snapshot == null)
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(_cellCycleTraceSessionId))
                {
                    _cellCycleTraceSessionId = $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_monitor";
                    _cellCycleTraceStartedUtc = DateTime.UtcNow;
                }

                var changes = PlcCellCycleTraceLogger.DescribeChanges(
                    _cellCycleTracePrevious,
                    snapshot,
                    _cellCycleTracePreviousSignals,
                    guiSignals);
                var alerts = PlcCellCycleTraceLogger.BuildAlerts(snapshot);
                var alertSignature = string.Join(" | ", alerts);
                var alertsChanged = !string.Equals(
                    alertSignature,
                    _cellCycleTracePreviousAlerts,
                    StringComparison.Ordinal);
                var nowUtc = DateTime.UtcNow;
                var heartbeatDue = _cellCycleTraceLastWriteUtc == DateTime.MinValue
                                   || nowUtc - _cellCycleTraceLastWriteUtc >= TimeSpan.FromSeconds(1);
                var shouldWrite = force
                                  || _cellCycleTracePrevious == null
                                  || changes.Count > 0
                                  || alertsChanged
                                  || heartbeatDue;

                if (shouldWrite)
                {
                    var eventName = requestedEventName;
                    if (!force && _cellCycleTracePrevious != null && _cellCycleTracePrevious.State != snapshot.State)
                    {
                        eventName = $"state-{_cellCycleTracePrevious.State}-to-{snapshot.State}";
                    }
                    else if (!force && snapshot.Error && (_cellCycleTracePrevious == null || !_cellCycleTracePrevious.Error))
                    {
                        eventName = "cycle-error";
                    }
                    else if (!force && changes.Count == 0)
                    {
                        eventName = "heartbeat";
                    }

                    _cellCycleTraceLogger.Write(
                        _cellCycleTraceSessionId,
                        eventName,
                        (long)(nowUtc - _cellCycleTraceStartedUtc).TotalMilliseconds,
                        note,
                        snapshot,
                        changes,
                        alerts,
                        guiSignals);
                    _cellCycleTraceLastWriteUtc = nowUtc;

                    if (_cellCycleTracePrevious != null && _cellCycleTracePrevious.State != snapshot.State)
                    {
                        GuiLog.Info($"[cell-trace] State {_cellCycleTracePrevious.State}->{snapshot.State} cycle={snapshot.CycleCounter}");
                    }

                    if (alertsChanged && alerts.Count > 0)
                    {
                        GuiLog.Warn($"[cell-trace] {alertSignature}");
                    }
                }

                _cellCycleTracePrevious = snapshot;
                if (guiSignals != null)
                {
                    _cellCycleTracePreviousSignals = new Dictionary<PlcSignalId, bool>(guiSignals);
                }
                _cellCycleTracePreviousAlerts = alertSignature;
            }
            catch (Exception ex)
            {
                GuiLog.Warn($"[cell-trace] capture failed: {ex.Message}");
            }
            finally
            {
                _cellCycleTraceGate.Release();
            }
        }

        private void StopPolling()
        {
            try
            {
                _pollingCts?.Cancel();
            }
            catch
            {
                // Ignore cancellation errors
            }

            _pollingTask = null;
            SetManualLightsNotice(null, CancellationToken.None);
            UpdateManualLightsReadback("PLC desconectado", null, CancellationToken.None);
        }

        private void UpdateSignals(IDictionary<PlcSignalId, bool> values)
        {
            void Apply()
            {
                foreach (var input in Inputs)
                {
                    if (values.TryGetValue(input.Id, out var on))
                    {
                        input.IsOn = on;
                    }
                }

                foreach (var output in Outputs)
                {
                    if (values.TryGetValue(output.Id, out var on))
                    {
                        output.IsOn = on;
                    }
                }
            }

            if (_uiContext != null)
            {
                _uiContext.Post(_ => Apply(), null);
            }
            else
            {
                Apply();
            }
        }

        private async Task HandleInputTransitionsAsync(IDictionary<PlcSignalId, bool> values, CancellationToken ct)
        {
            var startNow = values.TryGetValue(PlcSignalId.StartInspection, out var start) && start;
            var startWas = _lastSignals.TryGetValue(PlcSignalId.StartInspection, out var previousStart) && previousStart;
            var legacyStartNow = values.TryGetValue(PlcSignalId.LegacyCapture1, out var legacyStart) && legacyStart;
            var legacyStartWas = _lastSignals.TryGetValue(PlcSignalId.LegacyCapture1, out var previousLegacyStart) && previousLegacyStart;
            var stopNow = values.TryGetValue(PlcSignalId.StopInspection, out var stop) && stop;
            var stopWas = _lastSignals.TryGetValue(PlcSignalId.StopInspection, out var previousStop) && previousStop;
            var partPresent = values.TryGetValue(PlcSignalId.PartPresent, out var present) && present;
            var resetError = values.TryGetValue(PlcSignalId.ResetError, out var reset) && reset;

            foreach (var kvp in values)
            {
                _lastSignals[kvp.Key] = kvp.Value;
            }

            if (resetError)
            {
                await NotifyError(false).ConfigureAwait(false);
            }

            await HandleTurningTableMotionAsync(values).ConfigureAwait(false);
            HandleActiveRecipeFromPlc(values);

            if (stopNow && !stopWas)
            {
                CancelCycle("plc-stop");
            }

            if ((!startNow || startWas) && (!legacyStartNow || legacyStartWas))
            {
                return;
            }

            if (RequirePartPresent && !partPresent)
            {
                CycleStatus = "Start ignored: part not present";
                GuiLog.Warn("[plc] StartInspection ignored because PartPresent is false");
                return;
            }

            StartCycleFromPolling("plc-start", ct);
            await Task.CompletedTask.ConfigureAwait(false);
        }

        private async Task HandleTurningTableMotionAsync(IDictionary<PlcSignalId, bool> values)
        {
            if (!_turningTableRunLatched && !_turningTableOriginLatched)
            {
                return;
            }

            var rotating = values.TryGetValue(PlcSignalId.Rotating, out var isRotating) && isRotating;
            if (rotating)
            {
                _turningTableSawRotating = true;
                return;
            }

            if (!_turningTableSawRotating)
            {
                return;
            }

            var wasOrigin = _turningTableOriginLatched;
            _turningTableRunLatched = false;
            _turningTableOriginLatched = false;
            _turningTableSawRotating = false;
            await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.RotateCommand] = false,
                [PlcSignalId.OriginCommand] = false
            }).ConfigureAwait(false);
            SetOutputState(PlcSignalId.RotateCommand, false);
            SetOutputState(PlcSignalId.OriginCommand, false);
            TurningTableStatus = wasOrigin ? "Origin complete" : "Turn complete";
            CycleStatus = wasOrigin ? "Turning table origin complete" : "Turning table complete";
            GuiLog.Info("[plc] Turning table completed; movement commands released");
        }

        private void HandleActiveRecipeFromPlc(IDictionary<PlcSignalId, bool> values)
        {
            var active = ResolveActiveRecipeNumber(values);
            if (active <= 0 || active == _activeRecipeNumberFromPlc)
            {
                return;
            }

            _activeRecipeNumberFromPlc = active;
            CycleStatus = $"PLC selected layout {active}";

            void Raise() => ActiveRecipeRequested?.Invoke(this, active);
            if (_uiContext != null)
            {
                _uiContext.Post(_ => Raise(), null);
            }
            else
            {
                Raise();
            }
        }

        private static int ResolveActiveRecipeNumber(IDictionary<PlcSignalId, bool> values)
        {
            if (values.TryGetValue(PlcSignalId.Layout1Active, out var l1) && l1) return 1;
            if (values.TryGetValue(PlcSignalId.Layout2Active, out var l2) && l2) return 2;
            if (values.TryGetValue(PlcSignalId.Layout3Active, out var l3) && l3) return 3;
            if (values.TryGetValue(PlcSignalId.Layout4Active, out var l4) && l4) return 4;
            return 0;
        }

        private void StartCycleFromPolling(string reason, CancellationToken pollingToken)
        {
            lock (_cycleSync)
            {
                if (_cycleInProgress)
                {
                    CycleStatus = "Cycle already running";
                    GuiLog.Warn($"[comms] cycle ignored reason={reason}: already running");
                    return;
                }

                _cycleCts?.Dispose();
                _cycleCts = CancellationTokenSource.CreateLinkedTokenSource(pollingToken);
                var cycleToken = _cycleCts.Token;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await RunInspectionCycleAsync(reason, cycleToken).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        GuiLog.Error("[comms] background cycle failed", ex);
                    }
                }, CancellationToken.None);
            }
        }

        private void CancelCycle(string reason)
        {
            try
            {
                _cycleCts?.Cancel();
                CycleStatus = $"Cycle cancel requested ({reason})";
            }
            catch
            {
                // Ignore cancellation errors.
            }
        }

        private async Task RunInspectionCycleAsync(string reason, CancellationToken ct)
        {
            lock (_cycleSync)
            {
                if (_cycleInProgress)
                {
                    CycleStatus = "Cycle already running";
                    GuiLog.Warn($"[comms] cycle ignored reason={reason}: already running");
                    return;
                }

                _cycleInProgress = true;
            }

            try
            {
                CycleStatus = $"Cycle starting ({reason})";
                await NotifyInspectionStarted().ConfigureAwait(false);

                var cyclePosition = await ReadCurrentCyclePositionAsync(ct).ConfigureAwait(false);
                var cameras = GetCycleCameras();
                bool? aggregateOk = null;
                CameraFrame? lastFrame = null;

                foreach (var camera in cameras)
                {
                    ct.ThrowIfCancellationRequested();
                    bool inspectFrame = AutoRunInspection && _inspectFrameAsync != null;
                    CameraFrame frame;
                    await _cameraGate.WaitAsync(ct).ConfigureAwait(false);
                    try
                    {
                        EnsureCameraMatchesConfig(camera);
                        await ConnectCurrentCameraAsync(ct).ConfigureAwait(false);
                        CycleStatus = $"Acquiring {camera.Alias}";
                        frame = inspectFrame ? await _camera.AcquireForInspectionAsync(ct).ConfigureAwait(false)
                            : await _camera.AcquireAsync(ct).ConfigureAwait(false);
                    }
                    finally { _cameraGate.Release(); }
                    if (SaveCyclePhotos && frame.Pixels == null)
                    {
                        frame = ArchiveFrameForTablePosition(frame, cyclePosition);
                    }
                    lastFrame = frame;
                    LastAcquiredImagePath = frame.Pixels == null ? frame.FilePath : string.Empty;
                    CycleStatus = $"Image acquired: {System.IO.Path.GetFileName(frame.FilePath)}";

                    if (inspectFrame || (AutoRunInspection && _inspectImageAsync != null))
                    {
                        CycleStatus = $"Inspection running: {camera.Alias}";
                        var archive = SaveCyclePhotos && frame.Pixels != null
                            ? Task.Run(() => ArchiveFrameForTablePosition(frame, cyclePosition)) : null;
                        bool? cameraOk;
                        try
                        {
                            cameraOk = inspectFrame ? await _inspectFrameAsync!(frame, ct).ConfigureAwait(false)
                                : await _inspectImageAsync!(frame.FilePath, ct).ConfigureAwait(false);
                        }
                        finally
                        {
                            if (archive != null)
                                LastAcquiredImagePath = (await archive.ConfigureAwait(false)).FilePath;
                        }
                        if (cameraOk.HasValue)
                        {
                            aggregateOk = aggregateOk.HasValue
                                ? aggregateOk.Value && cameraOk.Value
                                : cameraOk.Value;
                        }
                    }
                    else
                    {
                        // Inspection already displays its own frame. Standalone captures need the same canvas.
                        await DisplayCaptureAsync(frame, ct).ConfigureAwait(false);
                    }
                }

                if (aggregateOk.HasValue)
                {
                    await NotifyInspectionFinished(aggregateOk.Value).ConfigureAwait(false);
                    CycleStatus = aggregateOk.Value ? "Cycle finished: OK" : "Cycle finished: NG";
                }
                else
                {
                    if (IgnoreInspectionResult)
                    {
                        await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
                        {
                            [PlcSignalId.Busy] = false,
                            [PlcSignalId.Error] = false,
                            [PlcSignalId.InspectionComplete] = true,
                            [PlcSignalId.ResultOk] = false,
                            [PlcSignalId.ResultNg] = false
                        }).ConfigureAwait(false);
                        GuiLog.Warn("[plc] inspection result ignored; completion acknowledged so the table cycle can continue");
                        CycleStatus = "Cycle continued: result ignored";
                    }
                    else
                    {
                        await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
                        {
                            [PlcSignalId.Busy] = false,
                            [PlcSignalId.Error] = true,
                            [PlcSignalId.InspectionComplete] = false,
                            [PlcSignalId.ResultOk] = false,
                            [PlcSignalId.ResultNg] = false
                        }).ConfigureAwait(false);
                        GuiLog.Warn("[plc] inspection finished without a valid result; error output set and completion withheld");
                        CycleStatus = AutoRunInspection ? "Cycle finished: result unknown" : lastFrame != null ? "Images acquired" : "No camera acquired";
                    }
                }
            }
            catch (OperationCanceledException)
            {
                CycleStatus = "Cycle cancelled";
                await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
                {
                    [PlcSignalId.Busy] = false
                }).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                CycleStatus = $"Cycle error: {ex.Message}";
                GuiLog.Error("[comms] Inspection cycle failed", ex);
                if (IgnoreInspectionResult)
                {
                    await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
                    {
                        [PlcSignalId.Busy] = false,
                        [PlcSignalId.Error] = false,
                        [PlcSignalId.InspectionComplete] = true,
                        [PlcSignalId.ResultOk] = false,
                        [PlcSignalId.ResultNg] = false
                    }).ConfigureAwait(false);
                    CycleStatus = "Cycle continued: acquisition error ignored";
                    GuiLog.Warn("[plc] acquisition error ignored; completion acknowledged so the table cycle can continue");
                }
                else
                {
                    await WriteOutputsSafeAsync(new Dictionary<PlcSignalId, bool>
                    {
                        [PlcSignalId.Busy] = false,
                        [PlcSignalId.Error] = true,
                        [PlcSignalId.InspectionComplete] = false,
                        [PlcSignalId.ResultOk] = false,
                        [PlcSignalId.ResultNg] = false
                    }).ConfigureAwait(false);
                }
            }
            finally
            {
                lock (_cycleSync)
                {
                    _cycleInProgress = false;
                }
            }
        }

        private async Task DisplayCaptureAsync(CameraFrame frame, CancellationToken ct)
        {
            if (_displayFrameAsync == null) return;
            try
            {
                await _displayFrameAsync(frame, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // A display error must not change the result of the PLC cycle.
                GuiLog.Error($"[camera] Canvas failed for '{frame.FilePath}'", ex);
                CameraStatus = $"Captura obtenida. Error al mostrarla en el visor: {ex.Message}";
            }
        }

        private async Task<int> ReadCurrentCyclePositionAsync(CancellationToken ct)
        {
            try
            {
                var snapshot = await _client.ReadCellCycleDiagnosticsAsync(ct).ConfigureAwait(false);
                if (snapshot != null)
                {
                    _cellCycleTracePrevious = snapshot;
                    return Math.Clamp((int)snapshot.VisionShotIndex, 1, 4);
                }
            }
            catch (Exception ex)
            {
                GuiLog.Warn($"[camera] Could not read current table position; using last known position. {ex.Message}");
            }

            return Math.Clamp((int)(_cellCycleTracePrevious?.VisionShotIndex ?? 1), 1, 4);
        }

        private CameraFrame ArchiveFrameForTablePosition(CameraFrame frame, int position)
        {
            var sourceDirectory = System.IO.Path.GetDirectoryName(frame.FilePath)
                ?? _camera.Config.ResolveCaptureDirectory(_camera.Config.SerialNumber);
            for (var index = 1; index <= 4; index++)
            {
                System.IO.Directory.CreateDirectory(
                    System.IO.Path.Combine(sourceDirectory, $"Position {index}"));
            }

            var positionDirectory = System.IO.Path.Combine(sourceDirectory, $"Position {position}");

            var destination = System.IO.Path.Combine(
                positionDirectory,
                System.IO.Path.GetFileName(frame.FilePath));
            if (!string.Equals(frame.FilePath, destination, StringComparison.OrdinalIgnoreCase))
            {
                if (System.IO.File.Exists(destination))
                {
                    var extension = System.IO.Path.GetExtension(destination);
                    var name = System.IO.Path.GetFileNameWithoutExtension(destination);
                    destination = System.IO.Path.Combine(
                        positionDirectory,
                        $"{name}_{DateTime.Now:HHmmssfff}{extension}");
                }

                if (frame.Pixels == null)
                    System.IO.File.Move(frame.FilePath, destination);
                else
                {
                    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(frame.Pixels));
                    using var output = new System.IO.FileStream(destination, System.IO.FileMode.CreateNew);
                    encoder.Save(output);
                }
            }

            GuiLog.Info($"[camera] Saved cycle photo position={position} path='{destination}'");
            return new CameraFrame(destination, frame.AcquiredAt, frame.Provider);
        }

        private IReadOnlyList<LayoutCameraConfig> GetCycleCameras()
        {
            var configured = LayoutCameras
                .Where(c => c.Enabled && !string.Equals(c.Provider, BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Disabled, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.Index)
                .Take(4)
                .ToList();

            if (configured.Count > 0)
            {
                return configured;
            }

            return new[]
            {
                new LayoutCameraConfig
                {
                    Index = SelectedCamera?.Index ?? 1,
                    Alias = CameraAlias,
                    SerialNumber = CameraSerialNumber,
                    Nano = SelectedCamera?.Nano,
                    Provider = CameraProvider,
                    Source = EffectiveCameraSource(),
                    Enabled = true
                }
            };
        }

        private void EnsureClientMatchesConfig()
        {
            var desiredMode = NormalizePlcMode(PlcMode);
            var desired = new PlcConfig(PlcIpAddress, Rack, Slot, DbNumber, PlcToPcDbNumber, DiagnosticDbNumber);

            if (_client.Config.IpAddress == desired.IpAddress &&
                _client.Config.Rack == desired.Rack &&
                _client.Config.Slot == desired.Slot &&
                _client.Config.DbNumber == desired.DbNumber &&
                _client.Config.PlcToPcDbNumber == desired.PlcToPcDbNumber &&
                _client.Config.DiagnosticDbNumber == desired.DiagnosticDbNumber &&
                string.Equals(_clientMode, desiredMode, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            StopPolling();
            _client.Dispose();
            _clientMode = desiredMode;
            _client = _clientFactory(desired, desiredMode);
            _lastSignals.Clear();
            ConnectionStatus = _client.IsConnected ? "Connected" : "Disconnected";
            RaiseConnectionIndicatorPropertiesChanged();
        }

        private CommsSettingsSnapshot CreateSettingsSnapshot()
        {
            return new CommsSettingsSnapshot
            {
                PlcMode = PlcMode,
                PlcIpAddress = PlcIpAddress,
                Rack = Rack,
                Slot = Slot,
                PcToPlcDbNumber = DbNumber,
                PlcToPcDbNumber = PlcToPcDbNumber,
                DiagnosticDbNumber = DiagnosticDbNumber,
                PollIntervalMs = PollIntervalMs,
                AutoConnectOnStartup = AutoConnectOnStartup,
                AutoRunInspection = AutoRunInspection,
                IgnoreInspectionResult = IgnoreInspectionResult,
                SaveCyclePhotos = SaveCyclePhotos,
                RequirePartPresent = RequirePartPresent,
                CameraProvider = CameraProvider,
                CameraSource = EffectiveCameraSource(),
                CameraOutputDirectory = CameraOutputDirectoryDisplay,
                CameraAlias = CameraAlias,
                CameraSerialNumber = CameraSerialNumber,
                CameraNano = IsNanoCameraProvider ? SelectedCamera?.Nano : null
            };
        }

        internal CameraConfig GetCameraConfig(LayoutCameraConfig? camera = null)
        {
            // A cycle can use a different camera from the one being edited.
            return NormalizeCameraConfig(new CameraConfig(
                camera?.Provider ?? CameraProvider,
                camera?.Source ?? EffectiveCameraSource(),
                camera != null ? LayoutCaptureRoot : CameraOutputDirectoryDisplay,
                _cameraTimeoutMs,
                camera?.Alias ?? CameraAlias,
                camera?.SerialNumber ?? CameraSerialNumber,
                camera?.Index ?? SelectedCamera?.Index ?? 1,
                camera != null ? camera.Nano : SelectedCamera?.Nano));
        }

        private void EnsureCameraMatchesConfig(LayoutCameraConfig? camera = null)
        {
            var desired = GetCameraConfig(camera);
            if (string.Equals(_camera.Config.Provider, desired.Provider, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_camera.Config.Source, desired.Source, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_camera.Config.OutputDirectory, desired.OutputDirectory, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_camera.Config.Alias, desired.Alias, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_camera.Config.SerialNumber, desired.SerialNumber, StringComparison.OrdinalIgnoreCase) &&
                _camera.Config.Index == desired.Index && _camera.Config.Nano == desired.Nano)
            {
                return;
            }

            _camera.Dispose();
            _camera = _cameraFactory(desired);
            CameraStatus = "Camera disconnected";
            RaiseConnectionIndicatorPropertiesChanged();
        }

        private async Task WriteLayoutAvailabilityOutputsAsync()
        {
            EnsureClientMatchesConfig();

            var payload = new Dictionary<PlcSignalId, bool>
            {
                [PlcSignalId.Layout1Available] = _availableRecipeNumbers.Contains(1),
                [PlcSignalId.Layout2Available] = _availableRecipeNumbers.Contains(2),
                [PlcSignalId.Layout3Available] = _availableRecipeNumbers.Contains(3),
                [PlcSignalId.Layout4Available] = _availableRecipeNumbers.Contains(4)
            };

            foreach (var output in Outputs)
            {
                if (payload.TryGetValue(output.Id, out var value))
                {
                    output.IsOn = value;
                }
            }

            if (RequiresConnectedPlcForWrites())
            {
                GuiLog.Warn("[plc] Layout availability outputs updated in UI only: PLC is disconnected");
                return;
            }

            await WriteOutputsSafeAsync(payload).ConfigureAwait(false);
        }

        private bool IsPlcSimulationMode
            => string.Equals(PlcMode, "Emulating", StringComparison.OrdinalIgnoreCase)
               || string.Equals(PlcMode, "Simulation", StringComparison.OrdinalIgnoreCase);

        private bool IsCameraSimulationProvider
            => string.Equals(CameraProvider, BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Folder, StringComparison.OrdinalIgnoreCase);

        private string EffectiveCameraSource()
            => IsFolderProvider(CameraProvider) ? CameraSource : string.Empty;

        private static CameraConfig NormalizeCameraConfig(CameraConfig? config)
        {
            config ??= new CameraConfig(BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Disabled, string.Empty, string.Empty);

            var provider = string.IsNullOrWhiteSpace(config.Provider)
                ? BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Disabled
                : config.Provider.Trim();
            var source = config.Source ?? string.Empty;
            var serialNumber = config.SerialNumber ?? string.Empty;

            if (!IsFolderProvider(provider))
            {
                if (UsesSpinnaker(provider)
                    && string.IsNullOrWhiteSpace(serialNumber)
                    && !LooksLikeFileSystemPath(source))
                {
                    serialNumber = source.Trim();
                }

                source = string.Empty;
            }

            return new CameraConfig(
                provider,
                source,
                config.OutputDirectory,
                config.TimeoutMs,
                config.Alias,
                serialNumber,
                config.Index,
                provider == Comms.CameraProviders.TeledyneNano ? config.Nano : null);
        }

        private bool RequiresConnectedPlcForWrites()
            => !IsPlcSimulationMode && !_client.IsConnected;

        private static bool IsDisconnectedException(Exception ex)
            => ex is InvalidOperationException
               && ex.Message.Contains("not connected", StringComparison.OrdinalIgnoreCase);

        private static bool IsDefaultLayoutCameraPlaceholder(LayoutCameraConfig camera)
            => camera != null
               && IsDisabledCameraProvider(camera.Provider)
               && string.IsNullOrWhiteSpace(camera.Source)
               && string.IsNullOrWhiteSpace(camera.SerialNumber);

        private static bool IsDisabledCameraProvider(string? provider)
            => string.IsNullOrWhiteSpace(provider)
               || string.Equals(provider, BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Disabled, StringComparison.OrdinalIgnoreCase);

        private static bool IsFolderProvider(string? provider)
            => string.Equals(provider, BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.Folder, StringComparison.OrdinalIgnoreCase);

        private static bool UsesSpinnaker(string? provider)
            => IsFlirBlackflyProvider(provider) || provider == Comms.CameraProviders.TeledyneNano;

        private static bool IsFlirBlackflyProvider(string? provider)
            => string.Equals(provider, BrakeDiscInspector_GUI_ROI.Comms.CameraProviders.FlirBlackfly, StringComparison.OrdinalIgnoreCase);

        private static bool LooksLikeFileSystemPath(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var text = value.Trim();
            return System.IO.Path.IsPathRooted(text)
                   || text.Contains('\\')
                   || text.Contains('/')
                   || text.Contains(":\\", StringComparison.Ordinal);
        }

        private void RaiseConnectionIndicatorPropertiesChanged()
        {
            OnPropertyChanged(nameof(PlcConnectionIndicatorBrush));
            OnPropertyChanged(nameof(PlcConnectionIndicatorText));
            OnPropertyChanged(nameof(CameraConnectionIndicatorBrush));
            OnPropertyChanged(nameof(CameraConnectionIndicatorText));
        }

        private static string NormalizePlcMode(string? mode)
            => string.Equals(mode, "S7", StringComparison.OrdinalIgnoreCase)
                || string.Equals(mode, "SiemensS7", StringComparison.OrdinalIgnoreCase)
                    ? "S7"
                    : "Emulating";

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public void Dispose()
        {
            StopPolling();
            CancelCycle("dispose");
            _pollingCts?.Dispose();
            _cycleCts?.Dispose();
            _client.Dispose();
            _camera.Dispose();
        }
    }
}
