using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BrakeDiscInspector_GUI_ROI.Util;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    internal sealed class PlcTurningTraceLogger
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = false
        };

        private readonly object _sync = new();

        public string LogFilePath { get; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BrakeDiscInspector",
            "logs",
            "plc_turning_trace.jsonl");

        public void Write(
            string sessionId,
            string eventName,
            long elapsedMs,
            string note,
            IDictionary<PlcSignalId, bool>? signals,
            PlcTurningDiagnosticsSnapshot? diagnostics,
            int requestedSpeed,
            int requestedAngleDeg,
            string status,
            PlcTurningTraceMotionMetrics? motion = null)
        {
            if (string.IsNullOrWhiteSpace(sessionId))
            {
                return;
            }

            try
            {
                var record = new
                {
                    ts_local = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"),
                    ts_utc = DateTime.UtcNow.ToString("O"),
                    session_id = sessionId,
                    event_name = eventName,
                    elapsed_ms = elapsedMs,
                    note,
                    requested_speed = requestedSpeed,
                    requested_angle_deg = requestedAngleDeg,
                    status,
                    signals = signals == null ? null : RenderSignals(signals),
                    plc = diagnostics,
                    motion
                };

                var line = JsonSerializer.Serialize(record, JsonOptions);
                lock (_sync)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogFilePath)!);
                    File.AppendAllText(LogFilePath, line + Environment.NewLine);
                }
            }
            catch (Exception ex)
            {
                GuiLog.Warn($"[plc-trace] write failed: {ex.Message}");
            }
        }

        private static Dictionary<string, bool> RenderSignals(IDictionary<PlcSignalId, bool> signals)
        {
            var result = new Dictionary<string, bool>();
            foreach (var kvp in signals)
            {
                result[kvp.Key.ToString()] = kvp.Value;
            }

            return result;
        }
    }

    public sealed class PlcTurningTraceMotionMetrics
    {
        public int EffectiveRequestedSpeed { get; init; }

        public long SampleIntervalMs { get; init; }

        public int EncoderPulseDelta { get; init; }

        public double? EncoderPulseRateHz { get; init; }

        public double? EncoderAngularRateDegPerSecond { get; init; }

        public int? HscInputMinusDiagnosticPulses { get; init; }

        public byte? InputI0Byte { get; init; }

        public byte? InputI4Byte { get; init; }

        public bool InputI0Changed { get; init; }

        public bool InputI4Changed { get; init; }

        public int InputI0TransitionCount { get; init; }

        public int InputI4TransitionCount { get; init; }

        public float TargetStopDeg { get; init; }

        public float RemainingToStopDeg { get; init; }

        public bool DecelerationActive { get; init; }

        public bool EncoderStalledWhileRunning { get; init; }

        public bool ManualStopDetected { get; init; }
    }
}
