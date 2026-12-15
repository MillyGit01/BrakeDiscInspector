using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BrakeDiscInspector_GUI_ROI.Util;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed class SimulatedPlcClient : IPlcClient, ISimulatedPlcClient, IManualLightsClient
    {
        private const int InputPulseMs = 350;
        private const int MotionPulseMs = 800;

        private readonly object _sync = new();
        private readonly Dictionary<PlcSignalId, bool> _signals = new();
        private readonly CancellationTokenSource _emulationCts = new();
        private bool _disposed;
        private bool _isConnected;
        private byte _manualLightsRequestedMask;
        private ushort _turningSpeed = 100;
        private uint _turningAngleDeg = 90;

        public SimulatedPlcClient(PlcConfig config)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            foreach (var definition in PlcSignals.Definitions)
            {
                _signals[definition.Id] = false;
            }
        }

        public PlcConfig Config { get; }

        public bool IsConnected
        {
            get
            {
                lock (_sync)
                {
                    return !_disposed && _isConnected;
                }
            }
        }

        public IReadOnlyList<PlcSignalDefinition> SignalDefinitions => PlcSignals.Definitions;

        public Task ConnectAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                ThrowIfDisposed();
                _isConnected = true;
                _signals[PlcSignalId.SystemReady] = true;
                _signals[PlcSignalId.PartPresent] = true;
                _signals[PlcSignalId.ManualAuto] = true;
                _signals[PlcSignalId.PlcAlarm] = false;
                _signals[PlcSignalId.AutoCam1Error] = false;
                _signals[PlcSignalId.GripperOpen] = true;
                _signals[PlcSignalId.GripperClosed] = false;
            }

            GuiLog.Info($"[plc-emu] Connected pc_to_plc_db={Config.PcToPlcDbNumber} plc_to_pc_db={Config.PlcToPcDbNumber} diag_db={Config.DiagnosticDbNumber}");
            return Task.CompletedTask;
        }

        public Task DisconnectAsync()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return Task.CompletedTask;
                }

                _isConnected = false;
            }

            GuiLog.Info("[plc-emu] Disconnected");
            return Task.CompletedTask;
        }

        public Task<IDictionary<PlcSignalId, bool>> ReadAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                EnsureConnected();
                return Task.FromResult((IDictionary<PlcSignalId, bool>)_signals.ToDictionary(kvp => kvp.Key, kvp => kvp.Value));
            }
        }

        public Task<PlcTurningDiagnosticsSnapshot?> ReadTurningDiagnosticsAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                EnsureConnected();
                var rotating = _signals.TryGetValue(PlcSignalId.Rotating, out var isRotating) && isRotating;
                var rotate = _signals.TryGetValue(PlcSignalId.RotateCommand, out var rotateCommand) && rotateCommand;
                var origin = _signals.TryGetValue(PlcSignalId.OriginCommand, out var originCommand) && originCommand;
                var setOrigin = _signals.TryGetValue(PlcSignalId.NewPosition, out var newPosition) && newPosition;
                var reset = _signals.TryGetValue(PlcSignalId.ResetCommand, out var resetCommand) && resetCommand;
                var motionPulses = rotating ? (int)Math.Round(_turningAngleDeg / 360.0 * 2048.0) : 0;

                return Task.FromResult<PlcTurningDiagnosticsSnapshot?>(new PlcTurningDiagnosticsSnapshot
                {
                    TimestampUtc = DateTime.UtcNow,
                    RotateCommand = rotate,
                    OriginCommand = origin,
                    SetOriginCommand = setOrigin,
                    ResetEncoder = reset,
                    Marcha = rotating,
                    OrigenSet = true,
                    OrigenEnCurso = origin && rotating,
                    PcSpeedByte = (byte)Math.Min(_turningSpeed, byte.MaxValue),
                    PcSpeedCommand = _turningSpeed,
                    PcAngleCommandDeg = _turningAngleDeg,
                    EncoderRaw = motionPulses,
                    InputD1000Raw = motionPulses,
                    EncoderPrevRaw = motionPulses,
                    PulsosPorVuelta = 2048f,
                    MovimientoStartPulsos = 0,
                    UltimoDeltaPulsos = motionPulses,
                    UltimoDeltaDeg = _turningAngleDeg,
                    PosicionActualDeg = _turningAngleDeg,
                    PosicionAbsolutaDeg = _turningAngleDeg,
                    ControlWord = rotating ? (ushort)15 : (ushort)7,
                    StatusWord = 563,
                    SpeedSetpointWord = rotating ? _turningSpeed : (ushort)0,
                    ActualSpeed = rotating ? (short)_turningSpeed : (short)0
                });
            }
        }

        public Task<PlcCellCycleDiagnosticsSnapshot?> ReadCellCycleDiagnosticsAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                EnsureConnected();
                return Task.FromResult<PlcCellCycleDiagnosticsSnapshot?>(new PlcCellCycleDiagnosticsSnapshot
                {
                    TimestampUtc = DateTime.UtcNow,
                    SimulateRobot = true,
                    EnableRobotOutput = false,
                    Active = _signals.TryGetValue(PlcSignalId.Busy, out var busy) && busy,
                    VisionActive = _signals.TryGetValue(PlcSignalId.AutoCam1Active, out var visionActive) && visionActive,
                    VisionFinishedOk = _signals.TryGetValue(PlcSignalId.InspectionCompleteCam1, out var visionDone) && visionDone,
                    VisionError = _signals.TryGetValue(PlcSignalId.AutoCam1Error, out var visionError) && visionError
                });
            }
        }

        public Task<ManualLightsState?> ReadManualLightsAsync(CancellationToken ct = default)
        {
            lock (_sync)
            {
                ct.ThrowIfCancellationRequested();
                if (!IsConnected)
                    throw new InvalidOperationException("PLC desconectado.");

                byte outputs = _signals[PlcSignalId.StartInspection] ? ManualLightsState.AllLights : _manualLightsRequestedMask;
                return Task.FromResult<ManualLightsState?>(new ManualLightsState(_manualLightsRequestedMask, outputs));
            }
        }

        public Task SetManualLightAsync(int lampNumber, bool enabled, CancellationToken ct = default)
        {
            int mask = 1 << ManualLightsState.RequestBit(lampNumber);
            lock (_sync)
            {
                ct.ThrowIfCancellationRequested();
                if (!IsConnected)
                    throw new InvalidOperationException("PLC desconectado.");

                _manualLightsRequestedMask = enabled
                    ? (byte)(_manualLightsRequestedMask | mask)
                    : (byte)(_manualLightsRequestedMask & ~mask);
                return Task.CompletedTask;
            }
        }

        public Task ReleaseManualLightsAsync(CancellationToken ct = default)
        {
            lock (_sync)
            {
                ct.ThrowIfCancellationRequested();
                if (!IsConnected)
                    throw new InvalidOperationException("PLC desconectado.");

                _manualLightsRequestedMask = 0;
                return Task.CompletedTask;
            }
        }

        public Task WriteOutputsAsync(IDictionary<PlcSignalId, bool> outputs, CancellationToken ct = default)
        {
            if (outputs == null || outputs.Count == 0)
            {
                return Task.CompletedTask;
            }

            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                EnsureConnected();
                foreach (var kvp in outputs)
                {
                    var definition = PlcSignals.Definitions.FirstOrDefault(d => d.Id == kvp.Key);
                    if (definition?.Direction == PlcSignalDirection.Output)
                    {
                        var previous = _signals.TryGetValue(kvp.Key, out var oldValue) && oldValue;
                        _signals[kvp.Key] = kvp.Value;
                        ApplyOutputLevelEffectsNoLock(kvp.Key, kvp.Value);

                        if (!previous && kvp.Value)
                        {
                            ApplyOutputRisingEdgeNoLock(kvp.Key);
                        }
                    }
                }
            }

            return Task.CompletedTask;
        }

        public Task WriteTurningTableAsync(ushort speed, uint angleDeg, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                EnsureConnected();
                _turningSpeed = speed;
                _turningAngleDeg = angleDeg;
            }

            GuiLog.Info($"[plc-emu] Turning table params speed={speed} angle_deg={angleDeg}");
            return Task.CompletedTask;
        }

        public Task WriteTurningPartSelectionAsync(ushort partNumber, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            if (partNumber != 14 && partNumber != 15)
            {
                throw new ArgumentOutOfRangeException(nameof(partNumber));
            }

            lock (_sync)
            {
                EnsureConnected();
            }

            GuiLog.Info($"[plc-emu] Turning part selected part={partNumber}");
            return Task.CompletedTask;
        }

        public Task SetInputAsync(PlcSignalId signalId, bool value, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            lock (_sync)
            {
                EnsureConnected();
                var definition = PlcSignals.Definitions.FirstOrDefault(d => d.Id == signalId);
                if (definition?.Direction == PlcSignalDirection.Input)
                {
                    _signals[signalId] = value;
                    ApplyManualInputEffectsNoLock(signalId, value);
                }
            }

            return Task.CompletedTask;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _emulationCts.Cancel();
                _disposed = true;
                _isConnected = false;
            }
        }

        private void ApplyOutputLevelEffectsNoLock(PlcSignalId signalId, bool value)
        {
            switch (signalId)
            {
                case PlcSignalId.Error:
                    SetInputNoLock(PlcSignalId.PlcAlarm, value);
                    SetInputNoLock(PlcSignalId.AutoCam1Error, value);
                    break;

                case PlcSignalId.ManualAutoCommand:
                    SetInputNoLock(PlcSignalId.ManualAuto, value);
                    break;

                case PlcSignalId.InspectionComplete:
                    SetInputNoLock(PlcSignalId.InspectionCompleteCam1, value);
                    SetInputNoLock(PlcSignalId.DataSaved, value);
                    if (!value)
                    {
                        SetInputNoLock(PlcSignalId.PlcReportedOkCam1, false);
                        SetInputNoLock(PlcSignalId.PlcReportedNgCam1, false);
                    }
                    break;

                case PlcSignalId.ResultOk:
                    SetInputNoLock(PlcSignalId.PlcReportedOkCam1, value);
                    if (value)
                    {
                        SetInputNoLock(PlcSignalId.PlcReportedNgCam1, false);
                    }
                    break;

                case PlcSignalId.ResultNg:
                    SetInputNoLock(PlcSignalId.PlcReportedNgCam1, value);
                    if (value)
                    {
                        SetInputNoLock(PlcSignalId.PlcReportedOkCam1, false);
                    }
                    break;
            }
        }

        private void ApplyOutputRisingEdgeNoLock(PlcSignalId signalId)
        {
            switch (signalId)
            {
                case PlcSignalId.OpenGripper:
                    SetInputNoLock(PlcSignalId.GripperOpen, true);
                    SetInputNoLock(PlcSignalId.GripperClosed, false);
                    GuiLog.Info("[plc-emu] Open gripper acknowledged");
                    break;

                case PlcSignalId.CloseGripper:
                    SetInputNoLock(PlcSignalId.GripperClosed, true);
                    SetInputNoLock(PlcSignalId.GripperOpen, false);
                    GuiLog.Info("[plc-emu] Close gripper acknowledged");
                    break;

                case PlcSignalId.NewPosition:
                    GuiLog.Info("[plc-emu] Origin taught");
                    break;

                case PlcSignalId.OriginCommand:
                case PlcSignalId.RotateCommand:
                    SetInputNoLock(PlcSignalId.Rotating, true);
                    ScheduleInput(PlcSignalId.Rotating, false, MotionPulseMs);
                    GuiLog.Info($"[plc-emu] Rotation pulse started by {signalId} speed={_turningSpeed} angle_deg={_turningAngleDeg}");
                    break;

                case PlcSignalId.Trigger1:
                    PulseInputNoLock(PlcSignalId.StartInspection, InputPulseMs);
                    GuiLog.Info("[plc-emu] Trigger1 generated StartInspection pulse");
                    break;

                case PlcSignalId.AutoCam1Start:
                    SetInputNoLock(PlcSignalId.AutoCam1Active, true);
                    PulseInputNoLock(PlcSignalId.StartInspection, InputPulseMs);
                    ScheduleInput(PlcSignalId.AutoCam1Active, false, MotionPulseMs);
                    GuiLog.Info("[plc-emu] AutoCam1Start generated cycle start pulse");
                    break;

                case PlcSignalId.ResetCommand:
                    SetInputNoLock(PlcSignalId.PlcAlarm, false);
                    SetInputNoLock(PlcSignalId.AutoCam1Error, false);
                    _signals[PlcSignalId.Error] = false;
                    PulseInputNoLock(PlcSignalId.ResetError, InputPulseMs);
                    GuiLog.Info("[plc-emu] Reset command acknowledged");
                    break;

                case PlcSignalId.AbortCommand:
                    PulseInputNoLock(PlcSignalId.StopInspection, InputPulseMs);
                    GuiLog.Info("[plc-emu] Abort command generated StopInspection pulse");
                    break;
            }
        }

        private void ApplyManualInputEffectsNoLock(PlcSignalId signalId, bool value)
        {
            if (!value)
            {
                return;
            }

            switch (signalId)
            {
                case PlcSignalId.Layout1Active:
                    ClearOtherLayoutInputsNoLock(PlcSignalId.Layout1Active);
                    break;
                case PlcSignalId.Layout2Active:
                    ClearOtherLayoutInputsNoLock(PlcSignalId.Layout2Active);
                    break;
                case PlcSignalId.Layout3Active:
                    ClearOtherLayoutInputsNoLock(PlcSignalId.Layout3Active);
                    break;
                case PlcSignalId.Layout4Active:
                    ClearOtherLayoutInputsNoLock(PlcSignalId.Layout4Active);
                    break;
            }
        }

        private void ClearOtherLayoutInputsNoLock(PlcSignalId selected)
        {
            foreach (var id in new[]
            {
                PlcSignalId.Layout1Active,
                PlcSignalId.Layout2Active,
                PlcSignalId.Layout3Active,
                PlcSignalId.Layout4Active
            })
            {
                if (id != selected)
                {
                    _signals[id] = false;
                }
            }
        }

        private void PulseInputNoLock(PlcSignalId signalId, int durationMs)
        {
            SetInputNoLock(signalId, true);
            ScheduleInput(signalId, false, durationMs);
        }

        private void SetInputNoLock(PlcSignalId signalId, bool value)
        {
            var definition = PlcSignals.Definitions.FirstOrDefault(d => d.Id == signalId);
            if (definition?.Direction == PlcSignalDirection.Input)
            {
                _signals[signalId] = value;
            }
        }

        private void ScheduleInput(PlcSignalId signalId, bool value, int delayMs)
        {
            var token = _emulationCts.Token;
            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(Math.Max(1, delayMs), token).ConfigureAwait(false);
                    lock (_sync)
                    {
                        if (_disposed || !_isConnected)
                        {
                            return;
                        }

                        SetInputNoLock(signalId, value);
                    }
                }
                catch (OperationCanceledException)
                {
                    // Normal during dispose.
                }
            }, token);
        }

        private void EnsureConnected()
        {
            ThrowIfDisposed();
            if (!_isConnected)
            {
                _isConnected = true;
                _signals[PlcSignalId.SystemReady] = true;
                _signals[PlcSignalId.PartPresent] = true;
                _signals[PlcSignalId.ManualAuto] = true;
                GuiLog.Info("[plc-emu] Auto-connected");
            }
        }

        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(SimulatedPlcClient));
            }
        }
    }
}
