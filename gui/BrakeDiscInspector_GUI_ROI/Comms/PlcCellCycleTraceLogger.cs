using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using BrakeDiscInspector_GUI_ROI.Util;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    internal sealed class PlcCellCycleTraceLogger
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
            "plc_cell_cycle_trace.jsonl");

        public void Write(
            string sessionId,
            string eventName,
            long elapsedMs,
            string note,
            PlcCellCycleDiagnosticsSnapshot snapshot,
            IReadOnlyList<string> changes,
            IReadOnlyList<string> alerts,
            IDictionary<PlcSignalId, bool>? guiSignals)
        {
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
                    cycle_counter = snapshot.CycleCounter,
                    state = snapshot.State,
                    changes,
                    alerts,
                    plc = snapshot,
                    gui_signals = guiSignals == null
                        ? null
                        : guiSignals.ToDictionary(kvp => kvp.Key.ToString(), kvp => kvp.Value)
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
                GuiLog.Warn($"[cell-trace] write failed: {ex.Message}");
            }
        }

        public static List<string> DescribeChanges(
            PlcCellCycleDiagnosticsSnapshot? previous,
            PlcCellCycleDiagnosticsSnapshot current,
            IReadOnlyDictionary<PlcSignalId, bool>? previousGuiSignals,
            IDictionary<PlcSignalId, bool>? currentGuiSignals)
        {
            var changes = new List<string>();
            if (previous == null)
            {
                changes.Add("monitor-start");
                return changes;
            }

            AddChange(changes, "state", previous.State, current.State);
            AddChange(changes, "active", previous.Active, current.Active);
            AddChange(changes, "done", previous.Done, current.Done);
            AddChange(changes, "error", previous.Error, current.Error);
            AddChange(changes, "error-code", previous.ErrorCode, current.ErrorCode);
            AddChange(changes, "plc-go-pickup", previous.RobotCmdGoPickup, current.RobotCmdGoPickup);
            AddChange(changes, "plc-go-table", previous.RobotCmdGoTable, current.RobotCmdGoTable);
            AddChange(changes, "plc-clear-table", previous.RobotCmdClearTable, current.RobotCmdClearTable);
            AddChange(changes, "plc-go-table-pick", previous.RobotCmdGoTablePick, current.RobotCmdGoTablePick);
            AddChange(changes, "plc-go-return", previous.RobotCmdGoReturn, current.RobotCmdGoReturn);
            AddChange(changes, "robot-at-pickup", previous.RobotAtPickup, current.RobotAtPickup);
            AddChange(changes, "robot-at-table", previous.RobotAtTable, current.RobotAtTable);
            AddChange(changes, "robot-clear-table", previous.RobotClearTable, current.RobotClearTable);
            AddChange(changes, "robot-at-table-pick", previous.RobotAtTablePick, current.RobotAtTablePick);
            AddChange(changes, "robot-at-return", previous.RobotAtReturn, current.RobotAtReturn);
            AddChange(changes, "robot-busy", previous.RobotBusy, current.RobotBusy);
            AddChange(changes, "robot-fault", previous.RobotFault, current.RobotFault);
            AddChange(changes, "gripper-release", previous.GripperReleaseOutput, current.GripperReleaseOutput);
            AddChange(changes, "autocam-request", previous.AutoCamStartPulse, current.AutoCamStartPulse);
            AddChange(changes, "vision-active", previous.VisionActive, current.VisionActive);
            AddChange(changes, "vision-step", previous.VisionStep, current.VisionStep);
            AddChange(changes, "vision-shot", previous.VisionShotIndex, current.VisionShotIndex);
            AddChange(changes, "vision-finished", previous.VisionFinishedOk, current.VisionFinishedOk);
            AddChange(changes, "vision-error", previous.VisionError, current.VisionError);
            AddChange(changes, "q112.2-clear", previous.DirectPlcClearTable, current.DirectPlcClearTable);
            AddChange(changes, "i37.2-clear-ack", previous.DirectRobotClearTable, current.DirectRobotClearTable);

            if (previousGuiSignals != null && currentGuiSignals != null)
            {
                foreach (var signalId in new[]
                {
                    PlcSignalId.StartInspection,
                    PlcSignalId.InspectionCompleteCam1,
                    PlcSignalId.AutoCam1Active,
                    PlcSignalId.AutoCam1Error,
                    PlcSignalId.Busy,
                    PlcSignalId.InspectionComplete,
                    PlcSignalId.ResultOk,
                    PlcSignalId.ResultNg,
                    PlcSignalId.Error
                })
                {
                    var oldValue = previousGuiSignals.TryGetValue(signalId, out var oldSignal) && oldSignal;
                    var newValue = currentGuiSignals.TryGetValue(signalId, out var newSignal) && newSignal;
                    AddChange(changes, $"gui-{signalId}", oldValue, newValue);
                }
            }

            return changes;
        }

        public static List<string> BuildAlerts(PlcCellCycleDiagnosticsSnapshot snapshot)
        {
            var alerts = new List<string>();
            if (snapshot.TraceSchemaVersion != PlcCellCycleDiagnosticsSnapshot.ExpectedTraceSchemaVersion)
            {
                alerts.Add($"DB160 trace schema is 0x{snapshot.TraceSchemaVersion:X4}; expected 0x{PlcCellCycleDiagnosticsSnapshot.ExpectedTraceSchemaVersion:X4}");
            }

            if (snapshot.ResetCycle)
            {
                alerts.Add("ResetCycle is held high; cycle start is blocked");
            }

            if (snapshot.StopCycle)
            {
                alerts.Add("StopCycle is held high; cycle start is blocked");
            }

            if ((snapshot.StartCycle || snapshot.Active) && snapshot.SimulateRobot)
            {
                alerts.Add("Robot simulation is enabled during a cycle request");
            }

            if ((snapshot.StartCycle || snapshot.Active) && !snapshot.EnableRobotOutput)
            {
                alerts.Add("Robot output is disabled during a cycle request");
            }

            if ((snapshot.StartCycle || snapshot.Active) && !snapshot.EnableGripperOutput)
            {
                alerts.Add("Gripper output is disabled during a cycle request");
            }

            if (snapshot.ActivePart != 0
                && snapshot.DirectRobotActualPart.HasValue
                && snapshot.DirectRobotActualPart.Value != snapshot.ActivePart)
            {
                alerts.Add($"Robot actual part is {snapshot.DirectRobotActualPart.Value}; PLC cycle expects {snapshot.ActivePart}");
            }

            if (snapshot.State != 70 && snapshot.RobotCmdClearTable)
            {
                alerts.Add("DB clear-table command is high outside state 70");
            }

            if (snapshot.State != 70 && snapshot.DirectPlcClearTable == true)
            {
                alerts.Add("Physical Q112.2 is high outside state 70");
            }

            if (snapshot.DirectPlcClearTable.HasValue
                && snapshot.DirectPlcClearTable.Value != snapshot.RobotCmdClearTable)
            {
                alerts.Add("DB clear-table command and Q112.2 disagree");
            }

            if (snapshot.DirectRobotClearTable.HasValue
                && snapshot.DirectRobotClearTable.Value != snapshot.RobotClearTable)
            {
                alerts.Add("DB robot clear acknowledgement and I37.2 disagree");
            }

            if (snapshot.State == 90
                && !snapshot.VisionActive
                && !snapshot.AutoCamStartPulse
                && !snapshot.AutoCamWasActive)
            {
                alerts.Add("State 90 is waiting but AutoCam request is not held");
            }

            if (snapshot.State < 100 && snapshot.DirectPlcGoTablePick == true)
            {
                alerts.Add("Robot table-pick command is high before state 100");
            }

            if (!string.IsNullOrWhiteSpace(snapshot.DbReadError))
            {
                alerts.Add($"DB160 read: {snapshot.DbReadError}");
            }

            if (!string.IsNullOrWhiteSpace(snapshot.IoReadError))
            {
                alerts.Add($"Direct I/O read: {snapshot.IoReadError}");
            }

            return alerts;
        }

        private static void AddChange<T>(ICollection<string> changes, string name, T previous, T current)
        {
            if (!EqualityComparer<T>.Default.Equals(previous, current))
            {
                changes.Add($"{name}:{previous}->{current}");
            }
        }
    }
}
