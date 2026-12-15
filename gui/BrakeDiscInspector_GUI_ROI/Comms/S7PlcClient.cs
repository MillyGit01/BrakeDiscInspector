using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using BrakeDiscInspector_GUI_ROI.Util;
using S7.Net;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed class S7PlcClient : IPlcClient, IManualLightsClient
    {
        private readonly Plc _plc;
        private readonly object _sync = new();
        private bool _disposed;
        private int _lastDiagnosticReadLength = -1;
        private string _lastDiagnosticReadError = string.Empty;
        private string _lastInputD1000ReadError = string.Empty;
        private string _lastRawInputReadError = string.Empty;
        private int _lastCellCycleReadLength = -1;
        private string _lastCellCycleReadError = string.Empty;

        public S7PlcClient(PlcConfig config)
        {
            Config = config ?? throw new ArgumentNullException(nameof(config));
            _plc = new Plc(CpuType.S71200, config.IpAddress, config.Rack, config.Slot);
        }

        public PlcConfig Config { get; }

        internal string? ConnectionFailureReason { get; private set; }

        public bool IsConnected => !_disposed && _plc.IsConnected;

        public IReadOnlyList<PlcSignalDefinition> SignalDefinitions => PlcSignals.Definitions;

        public Task ConnectAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();

                lock (_sync)
                {
                    if (_disposed || _plc.IsConnected)
                    {
                        return;
                    }

                    ConnectionFailureReason = null;
                    try
                    {
                        _plc.Open();
                        GuiLog.Info($"[plc] Connected to {Config.IpAddress} rack={Config.Rack} slot={Config.Slot} pc_to_plc_db={Config.PcToPlcDbNumber} plc_to_pc_db={Config.PlcToPcDbNumber} diag_db={Config.DiagnosticDbNumber}");
                    }
                    catch (Exception ex)
                    {
                        if (ex.GetBaseException() is SocketException { SocketErrorCode: SocketError.AccessDenied })
                        {
                            ConnectionFailureReason = "Windows ha bloqueado la conexión al PLC. Comprueba que la ruta usa Ethernet.";
                        }
                        GuiLog.Error($"[plc] Connect failed to {Config.IpAddress}", ex);
                        try
                        {
                            _plc.Close();
                        }
                        catch
                        {
                            // Keep the connection failure non-fatal for the GUI.
                        }
                    }
                }
            }, ct);
        }

        public Task DisconnectAsync()
        {
            return Task.Run(() =>
            {
                lock (_sync)
                {
                    if (_disposed)
                    {
                        return;
                    }

                    try
                    {
                        _plc.Close();
                        GuiLog.Info("[plc] Disconnected");
                    }
                    catch (Exception ex)
                    {
                        GuiLog.Error("[plc] Disconnect failed", ex);
                    }
                }
            });
        }

        public Task<IDictionary<PlcSignalId, bool>> ReadAsync(CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureConnected("read"))
                {
                    return PlcSignals.Decode(
                        new byte[PlcSignals.PlcToPcReadLength],
                        new byte[PlcSignals.PcToPlcBoolWriteLength]);
                }

                byte[] plcToPcBytes;
                byte[] pcToPlcBytes;
                lock (_sync)
                {
                    plcToPcBytes = _plc.ReadBytes(DataType.DataBlock, Config.PlcToPcDbNumber, 0, PlcSignals.PlcToPcReadLength) ?? Array.Empty<byte>();
                    pcToPlcBytes = _plc.ReadBytes(DataType.DataBlock, Config.PcToPlcDbNumber, 0, PlcSignals.PcToPlcBoolWriteLength) ?? Array.Empty<byte>();
                }

                return PlcSignals.Decode(
                    EnsureLength(plcToPcBytes, PlcSignals.PlcToPcReadLength),
                    EnsureLength(pcToPlcBytes, PlcSignals.PcToPlcBoolWriteLength));
            }, ct);
        }

        public Task<PlcTurningDiagnosticsSnapshot?> ReadTurningDiagnosticsAsync(CancellationToken ct = default)
        {
            return Task.Run<PlcTurningDiagnosticsSnapshot?>(() =>
            {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureConnected("read turning diagnostics"))
                {
                    return null;
                }

                try
                {
                    var (diagnosticBytes, readError) = ReadDiagnosticDbBestEffort();
                    var (inputD1000Raw, inputD1000Error) = ReadInputD1000BestEffort();
                    var (inputI0Byte, inputI4Byte, inputRawError, inputI0Transitions, inputI4Transitions) =
                        ReadRawInputBurstBestEffort();
                    var (pcSpeedCommand, pcSpeedCommandReadError) = ReadTurningSpeedCommandBestEffort();
                    return PlcTurningDiagnosticsSnapshot.FromDiagnosticDb(
                        diagnosticBytes,
                        readError,
                        inputD1000Raw,
                        inputD1000Error,
                        inputI0Byte,
                        inputI4Byte,
                        inputRawError,
                        inputI0Transitions,
                        inputI4Transitions,
                        pcSpeedCommand,
                        pcSpeedCommandReadError);
                }
                catch (Exception ex)
                {
                    var message = ex.Message ?? ex.GetType().Name;
                    if (!string.Equals(_lastDiagnosticReadError, message, StringComparison.Ordinal))
                    {
                        _lastDiagnosticReadError = message;
                        GuiLog.Warn($"[plc] Turning diagnostics read failed db={Config.DiagnosticDbNumber}: {message}");
                    }

                    return PlcTurningDiagnosticsSnapshot.ReadFailed(message);
                }
            }, ct);
        }

        public Task<PlcCellCycleDiagnosticsSnapshot?> ReadCellCycleDiagnosticsAsync(CancellationToken ct = default)
        {
            return Task.Run<PlcCellCycleDiagnosticsSnapshot?>(() =>
            {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureConnected("read cell-cycle diagnostics"))
                {
                    return null;
                }

                try
                {
                    var (db, dbError) = ReadCellCycleDbBestEffort();
                    var ioErrors = new List<string>();
                    var input37 = ReadAreaBestEffort(DataType.Input, 37, 1, "I37", ioErrors);
                    var input264 = ReadAreaBestEffort(DataType.Input, 264, 4, "ID264", ioErrors);
                    var output112 = ReadAreaBestEffort(DataType.Output, 112, 8, "Q112..Q119", ioErrors);
                    var output0 = ReadAreaBestEffort(DataType.Output, 0, 1, "Q0", ioErrors);

                    return PlcCellCycleDiagnosticsSnapshot.FromBuffers(
                        db,
                        dbError,
                        input37.Length >= 1 ? input37[0] : null,
                        input264.Length >= 4 ? BinaryPrimitives.ReadInt32BigEndian(input264.AsSpan(0, 4)) : null,
                        output112.Length >= 1 ? output112[0] : null,
                        output112.Length >= 8 ? BinaryPrimitives.ReadInt32BigEndian(output112.AsSpan(4, 4)) : null,
                        output0.Length >= 1 ? output0[0] : null,
                        string.Join(" | ", ioErrors));
                }
                catch (Exception ex)
                {
                    var message = ex.Message ?? ex.GetType().Name;
                    if (!string.Equals(_lastCellCycleReadError, message, StringComparison.Ordinal))
                    {
                        _lastCellCycleReadError = message;
                        GuiLog.Warn($"[plc] Cell-cycle diagnostics read failed: {message}");
                    }

                    return PlcCellCycleDiagnosticsSnapshot.ReadFailed(message);
                }
            }, ct);
        }

        private (byte[] Bytes, string Error) ReadCellCycleDbBestEffort()
        {
            var requestedLengths = _lastCellCycleReadLength > 0
                ? new[] { _lastCellCycleReadLength }
                : new[] { PlcCellCycleDiagnosticsSnapshot.RequiredReadLength, 62 };
            Exception? lastError = null;

            foreach (var length in requestedLengths)
            {
                try
                {
                    byte[] bytes;
                    lock (_sync)
                    {
                        bytes = _plc.ReadBytes(
                            DataType.DataBlock,
                            PlcCellCycleDiagnosticsSnapshot.CellCycleDbNumber,
                            0,
                            length) ?? Array.Empty<byte>();
                    }

                    var error = length < PlcCellCycleDiagnosticsSnapshot.RequiredReadLength
                        ? $"DB160 shorter than trace schema: read {length} of {PlcCellCycleDiagnosticsSnapshot.RequiredReadLength} bytes"
                        : string.Empty;
                    if (_lastCellCycleReadLength != length
                        || !string.Equals(_lastCellCycleReadError, error, StringComparison.Ordinal))
                    {
                        _lastCellCycleReadLength = length;
                        _lastCellCycleReadError = error;
                        GuiLog.Info($"[plc] Cell-cycle diagnostics read length={length} db={PlcCellCycleDiagnosticsSnapshot.CellCycleDbNumber}");
                    }

                    return (bytes, error);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw lastError ?? new InvalidOperationException("DB160 read failed");
        }

        private byte[] ReadAreaBestEffort(
            DataType dataType,
            int startByte,
            int count,
            string label,
            ICollection<string> errors)
        {
            try
            {
                byte[] bytes;
                lock (_sync)
                {
                    bytes = _plc.ReadBytes(dataType, 0, startByte, count) ?? Array.Empty<byte>();
                }

                if (bytes.Length < count)
                {
                    errors.Add($"{label} returned {bytes.Length}/{count} bytes");
                }

                return bytes;
            }
            catch (Exception ex)
            {
                errors.Add($"{label}: {ex.Message}");
                return Array.Empty<byte>();
            }
        }

        private (byte[] Bytes, string Error) ReadDiagnosticDbBestEffort()
        {
            var fallbackLengths = new[]
            {
                398, 392, 372, 368, 364, 360, 352, 348, 344, 338, 334, 330, 328,
                324, 320, 316, 312, 308, 304, 300, 296, 292, 288, 284,
                144, 112, 72, 64, 32
            };
            var requestedLengths = _lastDiagnosticReadLength >= fallbackLengths[0]
                ? new[] { _lastDiagnosticReadLength }
                : fallbackLengths;

            Exception? lastError = null;
            foreach (var length in requestedLengths)
            {
                try
                {
                    byte[] bytes;
                    lock (_sync)
                    {
                        bytes = _plc.ReadBytes(DataType.DataBlock, Config.DiagnosticDbNumber, 0, length) ?? Array.Empty<byte>();
                    }

                    var readError = length < fallbackLengths[0]
                        ? $"Diagnostic DB shorter than expected: read {length} of {fallbackLengths[0]} bytes. Download updated DB_Diag_AutoCam1_360 to PLC for full trace."
                        : string.Empty;

                    if (_lastDiagnosticReadLength != length || !string.Equals(_lastDiagnosticReadError, readError, StringComparison.Ordinal))
                    {
                        _lastDiagnosticReadLength = length;
                        _lastDiagnosticReadError = readError;
                        if (string.IsNullOrWhiteSpace(readError))
                        {
                            GuiLog.Info($"[plc] Turning diagnostics read length={length} db={Config.DiagnosticDbNumber}");
                        }
                        else
                        {
                            GuiLog.Warn($"[plc] {readError}");
                        }
                    }

                    return (EnsureLength(bytes, length), readError);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }
            }

            throw lastError ?? new InvalidOperationException("Diagnostic DB read failed");
        }

        private (int? Value, string Error) ReadInputD1000BestEffort()
        {
            try
            {
                byte[] bytes;
                lock (_sync)
                {
                    bytes = _plc.ReadBytes(DataType.Input, 0, 1000, 4) ?? Array.Empty<byte>();
                }

                if (bytes.Length < 4)
                {
                    return (null, $"Input D1000 read returned {bytes.Length} bytes");
                }

                if (!string.IsNullOrWhiteSpace(_lastInputD1000ReadError))
                {
                    _lastInputD1000ReadError = string.Empty;
                    GuiLog.Info("[plc] Input D1000 direct read recovered");
                }

                return (BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(0, 4)), string.Empty);
            }
            catch (Exception ex)
            {
                var message = ex.Message ?? ex.GetType().Name;
                if (!string.Equals(_lastInputD1000ReadError, message, StringComparison.Ordinal))
                {
                    _lastInputD1000ReadError = message;
                    GuiLog.Warn($"[plc] Input D1000 direct read failed: {message}");
                }

                return (null, message);
            }
        }

        private (byte? I0, byte? I4, string Error) ReadRawInputBytesBestEffort()
        {
            try
            {
                byte[] bytes;
                lock (_sync)
                {
                    bytes = _plc.ReadBytes(DataType.Input, 0, 0, 5) ?? Array.Empty<byte>();
                }

                if (bytes.Length < 5)
                {
                    return (null, null, $"Input byte read returned {bytes.Length} bytes");
                }

                if (!string.IsNullOrWhiteSpace(_lastRawInputReadError))
                {
                    _lastRawInputReadError = string.Empty;
                    GuiLog.Info("[plc] Raw input byte read recovered");
                }

                return (bytes[0], bytes[4], string.Empty);
            }
            catch (Exception ex)
            {
                var message = ex.Message ?? ex.GetType().Name;
                if (!string.Equals(_lastRawInputReadError, message, StringComparison.Ordinal))
                {
                    _lastRawInputReadError = message;
                    GuiLog.Warn($"[plc] Raw input byte read failed: {message}");
                }

                return (null, null, message);
            }
        }

        private (byte? I0, byte? I4, string Error, int I0Transitions, int I4Transitions) ReadRawInputBurstBestEffort()
        {
            const int sampleCount = 8;
            var sampleDelaysMs = new[] { 7, 11, 13, 17, 19, 23, 29 };
            byte? firstI0 = null;
            byte? firstI4 = null;
            byte? previousI0 = null;
            byte? previousI4 = null;
            var i0Transitions = 0;
            var i4Transitions = 0;

            for (var sampleIndex = 0; sampleIndex < sampleCount; sampleIndex++)
            {
                var (i0, i4, error) = ReadRawInputBytesBestEffort();
                if (!string.IsNullOrWhiteSpace(error) || !i0.HasValue || !i4.HasValue)
                {
                    return (i0, i4, error, i0Transitions, i4Transitions);
                }

                firstI0 ??= i0;
                firstI4 ??= i4;
                if (previousI0.HasValue && previousI0.Value != i0.Value)
                {
                    i0Transitions++;
                }

                if (previousI4.HasValue && previousI4.Value != i4.Value)
                {
                    i4Transitions++;
                }

                previousI0 = i0;
                previousI4 = i4;
                if (sampleIndex < sampleCount - 1)
                {
                    Thread.Sleep(sampleDelaysMs[sampleIndex]);
                }
            }

            return (previousI0 ?? firstI0, previousI4 ?? firstI4, string.Empty, i0Transitions, i4Transitions);
        }

        // Called with _sync held. The signature is set by the running lamp logic.
        private ManualLightsState? ReadManualLightsBlock()
        {
            if (!IsConnected)
                throw new InvalidOperationException("PLC desconectado.");

            try
            {
                var bytes = _plc.ReadBytes(DataType.DataBlock, ManualLightsState.DbNumber, 0, ManualLightsState.BlockLength);
                return ManualLightsState.Decode(bytes);
            }
            catch (PlcException ex) when (ex.ErrorCode == ErrorCode.ReadData && _plc.IsConnected)
            {
                // Older PLC programs do not expose this optional DB.
                return null;
            }
        }

        public Task<ManualLightsState?> ReadManualLightsAsync(CancellationToken ct = default) =>
            Task.Run(() =>
            {
                lock (_sync)
                {
                    ct.ThrowIfCancellationRequested();
                    return ReadManualLightsBlock();
                }
            }, ct);

        public Task SetManualLightAsync(int lampNumber, bool enabled, CancellationToken ct = default) =>
            Task.Run(() =>
            {
                int bit = ManualLightsState.RequestBit(lampNumber);
                lock (_sync)
                {
                    ct.ThrowIfCancellationRequested();
                    if (ReadManualLightsBlock() is not { Independent: true })
                        throw new InvalidOperationException("El PLC no ha confirmado el control individual de lámparas.");

                    ct.ThrowIfCancellationRequested();
                    _plc.WriteBit(DataType.DataBlock, ManualLightsState.DbNumber, ManualLightsState.RequestOffset, bit, enabled);
                }
            }, ct);

        public Task ReleaseManualLightsAsync(CancellationToken ct = default) =>
            Task.Run(() =>
            {
                lock (_sync)
                {
                    ct.ThrowIfCancellationRequested();
                    if (ReadManualLightsBlock() is null)
                        throw new InvalidOperationException("El PLC no ha confirmado el control manual de iluminación.");

                    ct.ThrowIfCancellationRequested();
                    _plc.WriteBytes(DataType.DataBlock, ManualLightsState.DbNumber, ManualLightsState.RequestOffset, new byte[] { 0 });
                }
            }, ct);

        public Task WriteOutputsAsync(IDictionary<PlcSignalId, bool> outputs, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                if (outputs == null || outputs.Count == 0)
                {
                    return;
                }

                ct.ThrowIfCancellationRequested();
                if (!TryEnsureConnected("write"))
                {
                    return;
                }

                byte[] buffer;
                lock (_sync)
                {
                    buffer = _plc.ReadBytes(DataType.DataBlock, Config.PcToPlcDbNumber, 0, PlcSignals.PcToPlcBoolWriteLength) ?? new byte[PlcSignals.PcToPlcBoolWriteLength];
                }

                if (buffer.Length < PlcSignals.PcToPlcBoolWriteLength)
                {
                    Array.Resize(ref buffer, PlcSignals.PcToPlcBoolWriteLength);
                }

                PlcSignals.EncodeOutputs(buffer, outputs);

                lock (_sync)
                {
                    _plc.WriteBytes(DataType.DataBlock, Config.PcToPlcDbNumber, 0, buffer);
                }
            }, ct);
        }

        public Task WriteTurningTableAsync(ushort speed, uint angleDeg, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureConnected("write turning table"))
                {
                    return;
                }

                var legacySpeed = (byte)Math.Min(speed, byte.MaxValue);
                var legacyBuffer = new[]
                {
                    (byte)(angleDeg >> 24),
                    (byte)(angleDeg >> 16),
                    (byte)(angleDeg >> 8),
                    (byte)angleDeg,
                    legacySpeed
                };
                var extendedSpeedBuffer = new byte[2];
                BinaryPrimitives.WriteUInt16BigEndian(extendedSpeedBuffer, speed);

                lock (_sync)
                {
                    _plc.WriteBytes(DataType.DataBlock, Config.PcToPlcDbNumber, PlcSignals.PcToPlcTurningAngleOffset, legacyBuffer);
                    _plc.WriteBytes(DataType.DataBlock, Config.PcToPlcDbNumber, PlcSignals.PcToPlcTurningSpeedOffset, extendedSpeedBuffer);
                }

                GuiLog.Info($"[plc] Turning table params written speed={speed} legacy_speed={legacySpeed} angle_deg={angleDeg} pc_to_plc_db={Config.PcToPlcDbNumber}");
            }, ct);
        }

        public Task WriteTurningPartSelectionAsync(ushort partNumber, CancellationToken ct = default)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                if (!TryEnsureConnected("write turning part selection"))
                {
                    return;
                }

                if (partNumber != 14 && partNumber != 15)
                {
                    throw new ArgumentOutOfRangeException(nameof(partNumber), "Part number must be 14 or 15.");
                }

                var buffer = new byte[2];
                BinaryPrimitives.WriteUInt16BigEndian(buffer, partNumber);
                lock (_sync)
                {
                    _plc.WriteBytes(
                        DataType.DataBlock,
                        Config.PcToPlcDbNumber,
                        PlcSignals.PcToPlcTurningPartOffset,
                        buffer);
                }

                GuiLog.Info($"[plc] Turning part selected part={partNumber} pc_to_plc_db={Config.PcToPlcDbNumber}");
            }, ct);
        }

        private (ushort? Speed, string Error) ReadTurningSpeedCommandBestEffort()
        {
            try
            {
                byte[] bytes;
                lock (_sync)
                {
                    bytes = _plc.ReadBytes(
                        DataType.DataBlock,
                        Config.PcToPlcDbNumber,
                        PlcSignals.PcToPlcTurningSpeedOffset,
                        2) ?? Array.Empty<byte>();
                }

                return bytes.Length >= 2
                    ? (BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(0, 2)), string.Empty)
                    : (null, $"Extended speed read returned {bytes.Length} bytes");
            }
            catch (Exception ex)
            {
                return (null, ex.Message ?? ex.GetType().Name);
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                try
                {
                    _plc.Close();
                    if (_plc is IDisposable disposablePlc)
                    {
                        disposablePlc.Dispose();
                    }
                }
                catch
                {
                    // Ignore dispose errors
                }

                _disposed = true;
            }
        }

        private static byte[] EnsureLength(byte[] buffer, int length)
        {
            if (buffer.Length >= length)
            {
                return buffer;
            }

            Array.Resize(ref buffer, length);
            return buffer;
        }

        private void EnsureConnected()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(S7PlcClient));
            }

            if (!_plc.IsConnected)
            {
                throw new InvalidOperationException("PLC is not connected");
            }
        }

        private bool TryEnsureConnected(string operation)
        {
            try
            {
                EnsureConnected();
                return true;
            }
            catch (ObjectDisposedException)
            {
                throw;
            }
            catch (Exception ex)
            {
                GuiLog.Warn($"[plc] S7 {operation} skipped: {ex.Message}");
                return false;
            }
        }
    }
}
