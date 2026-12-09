using System;
using System.Buffers.Binary;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed class PlcCellCycleDiagnosticsSnapshot
    {
        public const int CellCycleDbNumber = 160;
        public const int RequiredReadLength = 108;

        public const ushort ExpectedTraceSchemaVersion = 0x0101;

        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;

        public int DbReadLength { get; init; }

        public string DbReadError { get; init; } = string.Empty;

        public string IoReadError { get; init; } = string.Empty;

        public bool StartCycle { get; init; }

        public bool StopCycle { get; init; }

        public bool ResetCycle { get; init; }

        public bool SimulateRobot { get; init; }

        public bool EnableRobotOutput { get; init; }

        public bool EnableGripperOutput { get; init; }

        public bool Active { get; init; }

        public bool Done { get; init; }

        public bool Error { get; init; }

        public ushort State { get; init; }

        public ushort ErrorCode { get; init; }

        public uint CycleCounter { get; init; }

        public ushort LastState { get; init; }

        public uint StateChangeCounter { get; init; }

        public bool RobotCmdGoPickup { get; init; }

        public bool RobotCmdGoTable { get; init; }

        public bool RobotCmdClearTable { get; init; }

        public bool RobotCmdGoTablePick { get; init; }

        public bool RobotCmdGoReturn { get; init; }

        public bool RobotAtPickup { get; init; }

        public bool RobotAtTable { get; init; }

        public bool RobotClearTable { get; init; }

        public bool RobotAtTablePick { get; init; }

        public bool RobotAtReturn { get; init; }

        public bool RobotFault { get; init; }

        public bool RobotBusy { get; init; }

        public int RobotActualPart { get; init; }

        public bool GripperReleaseCmd { get; init; }

        public bool GripperReleaseOutput { get; init; }

        public bool AutoCamStartPulse { get; init; }

        public bool AutoCamWasActive { get; init; }

        public bool VisionActive { get; init; }

        public bool VisionFinishedOk { get; init; }

        public bool VisionError { get; init; }

        public byte VisionStep { get; init; }

        public byte VisionShotIndex { get; init; }

        public float EncoderDeg { get; init; }

        public ushort RequestedPart { get; init; }

        public ushort ActivePart { get; init; }

        public ushort RobotPartNumberCommand { get; init; }

        public ushort TraceSchemaVersion { get; init; }

        public ushort TraceLastEventCode { get; init; }

        public uint TraceEventSequence { get; init; }

        public uint ClearCommandRiseCount { get; init; }

        public uint ClearCommandFallCount { get; init; }

        public uint ClearAckRiseCount { get; init; }

        public uint ClearAckFallCount { get; init; }

        public uint AutoCamStartRiseCount { get; init; }

        public uint AutoCamStartFallCount { get; init; }

        public uint VisionActiveRiseCount { get; init; }

        public uint VisionActiveFallCount { get; init; }

        public uint GoTablePickRiseCount { get; init; }

        public byte? DirectRobotInputByte37 { get; init; }

        public int? DirectRobotActualPart { get; init; }

        public byte? DirectPlcOutputByte112 { get; init; }

        public int? DirectPlcPartNumber { get; init; }

        public byte? DirectOutputByte0 { get; init; }

        public bool? DirectPlcGoPickup => GetNullableBit(DirectPlcOutputByte112, 0);

        public bool? DirectPlcGoTable => GetNullableBit(DirectPlcOutputByte112, 1);

        public bool? DirectPlcClearTable => GetNullableBit(DirectPlcOutputByte112, 2);

        public bool? DirectPlcGoTablePick => GetNullableBit(DirectPlcOutputByte112, 3);

        public bool? DirectPlcGoReturn => GetNullableBit(DirectPlcOutputByte112, 4);

        public bool? DirectRobotAtPickup => GetNullableBit(DirectRobotInputByte37, 0);

        public bool? DirectRobotAtTable => GetNullableBit(DirectRobotInputByte37, 1);

        public bool? DirectRobotClearTable => GetNullableBit(DirectRobotInputByte37, 2);

        public bool? DirectRobotAtTablePick => GetNullableBit(DirectRobotInputByte37, 3);

        public bool? DirectRobotAtReturn => GetNullableBit(DirectRobotInputByte37, 4);

        public bool? DirectRobotFault => GetNullableBit(DirectRobotInputByte37, 5);

        public bool? DirectRobotBusy => GetNullableBit(DirectRobotInputByte37, 6);

        public bool? DirectGripperOutput => GetNullableBit(DirectOutputByte0, 4);

        public static PlcCellCycleDiagnosticsSnapshot FromBuffers(
            byte[] db,
            string dbReadError = "",
            byte? directRobotInputByte37 = null,
            int? directRobotActualPart = null,
            byte? directPlcOutputByte112 = null,
            int? directPlcPartNumber = null,
            byte? directOutputByte0 = null,
            string ioReadError = "")
        {
            db ??= Array.Empty<byte>();
            return new PlcCellCycleDiagnosticsSnapshot
            {
                TimestampUtc = DateTime.UtcNow,
                DbReadLength = db.Length,
                DbReadError = dbReadError ?? string.Empty,
                IoReadError = ioReadError ?? string.Empty,
                StartCycle = GetBit(db, 0, 0),
                StopCycle = GetBit(db, 0, 1),
                ResetCycle = GetBit(db, 0, 2),
                SimulateRobot = GetBit(db, 0, 3),
                EnableRobotOutput = GetBit(db, 0, 4),
                EnableGripperOutput = GetBit(db, 0, 5),
                Active = GetBit(db, 22, 0),
                Done = GetBit(db, 22, 1),
                Error = GetBit(db, 22, 2),
                State = GetUInt16(db, 24),
                ErrorCode = GetUInt16(db, 26),
                CycleCounter = GetUInt32(db, 28),
                LastState = GetUInt16(db, 32),
                StateChangeCounter = GetUInt32(db, 34),
                RobotCmdGoPickup = GetBit(db, 38, 1),
                RobotCmdGoTable = GetBit(db, 38, 2),
                RobotCmdClearTable = GetBit(db, 38, 3),
                RobotCmdGoTablePick = GetBit(db, 38, 4),
                RobotCmdGoReturn = GetBit(db, 38, 5),
                RobotAtPickup = GetBit(db, 38, 6),
                RobotAtTable = GetBit(db, 38, 7),
                RobotClearTable = GetBit(db, 39, 0),
                RobotAtTablePick = GetBit(db, 39, 1),
                RobotAtReturn = GetBit(db, 39, 2),
                RobotFault = GetBit(db, 39, 3),
                RobotBusy = GetBit(db, 39, 4),
                RobotActualPart = GetInt32(db, 40),
                GripperReleaseCmd = GetBit(db, 44, 0),
                GripperReleaseOutput = GetBit(db, 44, 1),
                AutoCamStartPulse = GetBit(db, 44, 2),
                AutoCamWasActive = GetBit(db, 44, 3),
                VisionActive = GetBit(db, 44, 4),
                VisionFinishedOk = GetBit(db, 44, 5),
                VisionError = GetBit(db, 44, 6),
                VisionStep = GetByte(db, 45),
                VisionShotIndex = GetByte(db, 46),
                EncoderDeg = GetReal(db, 48),
                RequestedPart = GetUInt16(db, 52),
                ActivePart = GetUInt16(db, 54),
                RobotPartNumberCommand = GetUInt16(db, 56),
                TraceSchemaVersion = GetUInt16(db, 62),
                TraceLastEventCode = GetUInt16(db, 66),
                TraceEventSequence = GetUInt32(db, 68),
                ClearCommandRiseCount = GetUInt32(db, 72),
                ClearCommandFallCount = GetUInt32(db, 76),
                ClearAckRiseCount = GetUInt32(db, 80),
                ClearAckFallCount = GetUInt32(db, 84),
                AutoCamStartRiseCount = GetUInt32(db, 88),
                AutoCamStartFallCount = GetUInt32(db, 92),
                VisionActiveRiseCount = GetUInt32(db, 96),
                VisionActiveFallCount = GetUInt32(db, 100),
                GoTablePickRiseCount = GetUInt32(db, 104),
                DirectRobotInputByte37 = directRobotInputByte37,
                DirectRobotActualPart = directRobotActualPart,
                DirectPlcOutputByte112 = directPlcOutputByte112,
                DirectPlcPartNumber = directPlcPartNumber,
                DirectOutputByte0 = directOutputByte0
            };
        }

        public static PlcCellCycleDiagnosticsSnapshot ReadFailed(string error)
            => new()
            {
                TimestampUtc = DateTime.UtcNow,
                DbReadError = error ?? string.Empty
            };

        private static byte GetByte(byte[] buffer, int offset)
            => offset >= 0 && offset < buffer.Length ? buffer[offset] : (byte)0;

        private static bool GetBit(byte[] buffer, int byteOffset, int bitOffset)
            => byteOffset >= 0
               && bitOffset >= 0
               && bitOffset <= 7
               && byteOffset < buffer.Length
               && (buffer[byteOffset] & (1 << bitOffset)) != 0;

        private static bool? GetNullableBit(byte? value, int bitOffset)
            => value.HasValue ? (value.Value & (1 << bitOffset)) != 0 : null;

        private static ushort GetUInt16(byte[] buffer, int offset)
            => HasBytes(buffer, offset, 2)
                ? BinaryPrimitives.ReadUInt16BigEndian(buffer.AsSpan(offset, 2))
                : (ushort)0;

        private static int GetInt32(byte[] buffer, int offset)
            => HasBytes(buffer, offset, 4)
                ? BinaryPrimitives.ReadInt32BigEndian(buffer.AsSpan(offset, 4))
                : 0;

        private static uint GetUInt32(byte[] buffer, int offset)
            => HasBytes(buffer, offset, 4)
                ? BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(offset, 4))
                : 0;

        private static float GetReal(byte[] buffer, int offset)
        {
            if (!HasBytes(buffer, offset, 4))
            {
                return 0f;
            }

            var raw = BinaryPrimitives.ReadInt32BigEndian(buffer.AsSpan(offset, 4));
            return BitConverter.Int32BitsToSingle(raw);
        }

        private static bool HasBytes(byte[] buffer, int offset, int count)
            => offset >= 0 && count > 0 && offset + count <= buffer.Length;
    }
}
