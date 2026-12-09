using System.Buffers.Binary;
using BrakeDiscInspector_GUI_ROI.Comms;

public sealed class PlcTurningDiagnosticsSnapshotTests
{
    [Fact]
    public void FromDiagnosticDb_ReadsPrecisionDiagnosticsExtension()
    {
        var db = new byte[398];
        WriteReal(db, 372, 0.09f);
        BinaryPrimitives.WriteUInt16BigEndian(db.AsSpan(376, 2), 5);
        WriteReal(db, 378, 12.145f);
        WriteReal(db, 382, 89.91f);
        BinaryPrimitives.WriteUInt16BigEndian(db.AsSpan(386, 2), 810);
        db[388] = 0b0000_0001;
        BinaryPrimitives.WriteUInt16BigEndian(db.AsSpan(390, 2), 4);
        BinaryPrimitives.WriteUInt16BigEndian(db.AsSpan(392, 2), 100);
        WriteReal(db, 394, 2.0f);

        var snapshot = PlcTurningDiagnosticsSnapshot.FromDiagnosticDb(db);

        Assert.InRange(snapshot.GiroToleranciaDeg, 0.089f, 0.091f);
        Assert.Equal((ushort)5, snapshot.GiroVelocidadAproximacion);
        Assert.InRange(snapshot.GiroVentanaFrenadoActualDeg, 12.144f, 12.146f);
        Assert.InRange(snapshot.GiroObjetivoParadaActualDeg, 89.909f, 89.911f);
        Assert.Equal((ushort)810, snapshot.MovimientoVelocidadInicial);
        Assert.True(snapshot.MovimientoPendienteAsentamiento);
        Assert.Equal((ushort)4, snapshot.MovimientoAsentamientoCiclos);
        Assert.Equal((ushort)100, snapshot.GiroVelocidadFrenado);
        Assert.Equal(2.0f, snapshot.GiroVentanaAproximacionDeg);
    }

    private static void WriteReal(byte[] buffer, int offset, float value)
    {
        var raw = BitConverter.SingleToInt32Bits(value);
        BinaryPrimitives.WriteInt32BigEndian(buffer.AsSpan(offset, 4), raw);
    }
}
