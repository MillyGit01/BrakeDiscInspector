using System.Buffers.Binary;
using BrakeDiscInspector_GUI_ROI.Comms;

public sealed class PlcCellCycleDiagnosticsSnapshotTests
{
    [Fact]
    public void FromBuffers_ReadsCellStateTraceAndPhysicalIo()
    {
        var db = new byte[PlcCellCycleDiagnosticsSnapshot.RequiredReadLength];
        db[22] = 0b0000_0001;
        BinaryPrimitives.WriteUInt16BigEndian(db.AsSpan(24, 2), 90);
        db[38] = 0b0001_1000;
        db[39] = 0b0001_1100;
        BinaryPrimitives.WriteInt32BigEndian(db.AsSpan(40, 4), 14);
        db[44] = 0b0001_0100;
        db[45] = 3;
        db[46] = 2;
        BinaryPrimitives.WriteUInt16BigEndian(db.AsSpan(62, 2), PlcCellCycleDiagnosticsSnapshot.ExpectedTraceSchemaVersion);
        BinaryPrimitives.WriteUInt16BigEndian(db.AsSpan(66, 2), 803);
        BinaryPrimitives.WriteUInt32BigEndian(db.AsSpan(68, 4), 12);
        BinaryPrimitives.WriteUInt32BigEndian(db.AsSpan(72, 4), 4);
        BinaryPrimitives.WriteUInt32BigEndian(db.AsSpan(80, 4), 4);
        BinaryPrimitives.WriteUInt32BigEndian(db.AsSpan(88, 4), 3);
        BinaryPrimitives.WriteUInt32BigEndian(db.AsSpan(96, 4), 3);
        BinaryPrimitives.WriteUInt32BigEndian(db.AsSpan(104, 4), 2);

        var snapshot = PlcCellCycleDiagnosticsSnapshot.FromBuffers(
            db,
            directRobotInputByte37: 0b0100_0100,
            directRobotActualPart: 14,
            directPlcOutputByte112: 0b0000_1100,
            directPlcPartNumber: 14,
            directOutputByte0: 0b0001_0000);

        Assert.True(snapshot.Active);
        Assert.Equal((ushort)90, snapshot.State);
        Assert.True(snapshot.RobotCmdClearTable);
        Assert.True(snapshot.RobotCmdGoTablePick);
        Assert.True(snapshot.RobotFault);
        Assert.True(snapshot.RobotBusy);
        Assert.Equal(14, snapshot.RobotActualPart);
        Assert.True(snapshot.AutoCamStartPulse);
        Assert.True(snapshot.VisionActive);
        Assert.Equal((byte)3, snapshot.VisionStep);
        Assert.Equal((byte)2, snapshot.VisionShotIndex);
        Assert.Equal(PlcCellCycleDiagnosticsSnapshot.ExpectedTraceSchemaVersion, snapshot.TraceSchemaVersion);
        Assert.Equal((ushort)803, snapshot.TraceLastEventCode);
        Assert.Equal((uint)12, snapshot.TraceEventSequence);
        Assert.Equal((uint)4, snapshot.ClearCommandRiseCount);
        Assert.Equal((uint)4, snapshot.ClearAckRiseCount);
        Assert.Equal((uint)3, snapshot.AutoCamStartRiseCount);
        Assert.Equal((uint)3, snapshot.VisionActiveRiseCount);
        Assert.Equal((uint)2, snapshot.GoTablePickRiseCount);
        Assert.True(snapshot.DirectPlcClearTable);
        Assert.True(snapshot.DirectPlcGoTablePick);
        Assert.True(snapshot.DirectRobotClearTable);
        Assert.True(snapshot.DirectRobotBusy);
        Assert.True(snapshot.DirectGripperOutput);
    }
}
