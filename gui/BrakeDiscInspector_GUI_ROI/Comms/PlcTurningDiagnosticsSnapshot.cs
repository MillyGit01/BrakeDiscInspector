using System;
using System.Buffers.Binary;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed class PlcTurningDiagnosticsSnapshot
    {
        public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;

        public int DiagnosticReadLength { get; init; }

        public string DiagnosticReadError { get; init; } = string.Empty;

        public bool RotateCommand { get; init; }

        public bool OriginCommand { get; init; }

        public bool SetOriginCommand { get; init; }

        public bool ResetEncoder { get; init; }

        public bool Marcha { get; init; }

        public bool OrigenSet { get; init; }

        public bool OrigenEnCurso { get; init; }

        public bool ManualAngleStop { get; init; }

        public byte PcSpeedByte { get; init; }

        public ushort? PcSpeedCommand { get; init; }

        public string PcSpeedCommandReadError { get; init; } = string.Empty;

        public uint PcAngleCommandDeg { get; init; }

        public int EncoderRaw { get; init; }

        public int? InputD1000Raw { get; init; }

        public string InputD1000ReadError { get; init; } = string.Empty;

        public byte? InputI0Byte { get; init; }

        public byte? InputI4Byte { get; init; }

        public string InputRawReadError { get; init; } = string.Empty;

        public int InputI0TransitionCount { get; init; }

        public int InputI4TransitionCount { get; init; }

        public int EncoderPrevRaw { get; init; }

        public int EncoderDeltaScan { get; init; }

        public uint CntEncoderChange { get; init; }

        public uint CntEncoderNoChangeWhileMarcha { get; init; }

        public float PulsosPorVuelta { get; init; }

        public int MovimientoStartPulsos { get; init; }

        public int UltimoDeltaPulsos { get; init; }

        public float UltimoDeltaDeg { get; init; }

        public float PosicionActualDeg { get; init; }

        public float PosicionAbsolutaDeg { get; init; }

        public uint OrigenObjetivoDeg { get; init; }

        public float OrigenRestanteDeg { get; init; }

        public float OrigenToleranciaDeg { get; init; }

        public float GiroToleranciaDeg { get; init; }

        public ushort GiroVelocidadAproximacion { get; init; }

        public float GiroVentanaFrenadoActualDeg { get; init; }

        public float GiroObjetivoParadaActualDeg { get; init; }

        public ushort MovimientoVelocidadInicial { get; init; }

        public bool MovimientoPendienteAsentamiento { get; init; }

        public ushort MovimientoAsentamientoCiclos { get; init; }

        public ushort GiroVelocidadFrenado { get; init; }

        public float GiroVentanaAproximacionDeg { get; init; }

        public ushort MotionDiagCode { get; init; }

        public uint CntOriginStart { get; init; }

        public uint CntOriginComplete { get; init; }

        public uint CntSetOrigin { get; init; }

        public uint CntManualAngleStop { get; init; }

        public uint PrevCntManualAngleStop { get; init; }

        public ushort LastEventCode { get; init; }

        public ushort ControlWord { get; init; }

        public ushort StatusWord { get; init; }

        public ushort SpeedSetpointWord { get; init; }

        public short ActualSpeed { get; init; }

        public uint CntPcGiroRise { get; init; }

        public uint CntPcGiroFall { get; init; }

        public uint CntMarchaRise { get; init; }

        public uint CntMarchaFall { get; init; }

        public bool RotateNoSpeed { get; init; }

        public bool ManualSpeedFallbackActive { get; init; }

        public static PlcTurningDiagnosticsSnapshot FromDiagnosticDb(
            byte[] db,
            string diagnosticReadError = "",
            int? inputD1000Raw = null,
            string inputD1000ReadError = "",
            byte? inputI0Byte = null,
            byte? inputI4Byte = null,
            string inputRawReadError = "",
            int inputI0TransitionCount = 0,
            int inputI4TransitionCount = 0,
            ushort? pcSpeedCommand = null,
            string pcSpeedCommandReadError = "")
        {
            db ??= Array.Empty<byte>();
            return new PlcTurningDiagnosticsSnapshot
            {
                TimestampUtc = DateTime.UtcNow,
                DiagnosticReadLength = db.Length,
                DiagnosticReadError = diagnosticReadError ?? string.Empty,
                InputD1000Raw = inputD1000Raw,
                InputD1000ReadError = inputD1000ReadError ?? string.Empty,
                InputI0Byte = inputI0Byte,
                InputI4Byte = inputI4Byte,
                InputRawReadError = inputRawReadError ?? string.Empty,
                InputI0TransitionCount = inputI0TransitionCount,
                InputI4TransitionCount = inputI4TransitionCount,
                PcSpeedCommand = pcSpeedCommand,
                PcSpeedCommandReadError = pcSpeedCommandReadError ?? string.Empty,
                RotateCommand = GetBit(db, 342, 2),
                OriginCommand = GetBit(db, 342, 1),
                SetOriginCommand = GetBit(db, 342, 0),
                ResetEncoder = GetBit(db, 342, 3),
                Marcha = GetBit(db, 64, 0),
                OrigenSet = GetBit(db, 328, 0),
                OrigenEnCurso = GetBit(db, 328, 1),
                ManualAngleStop = GetBit(db, 370, 0),
                PcSpeedByte = GetByte(db, 343),
                PcAngleCommandDeg = GetUInt32(db, 344),
                EncoderRaw = GetInt32(db, 284),
                EncoderPrevRaw = GetInt32(db, 288),
                EncoderDeltaScan = GetInt32(db, 292),
                CntEncoderChange = GetUInt32(db, 296),
                CntEncoderNoChangeWhileMarcha = GetUInt32(db, 300),
                PulsosPorVuelta = GetReal(db, 304),
                MovimientoStartPulsos = GetInt32(db, 308),
                UltimoDeltaPulsos = GetInt32(db, 312),
                UltimoDeltaDeg = GetReal(db, 316),
                PosicionActualDeg = GetReal(db, 320),
                PosicionAbsolutaDeg = GetReal(db, 324),
                OrigenObjetivoDeg = GetUInt32(db, 330),
                OrigenRestanteDeg = GetReal(db, 334),
                OrigenToleranciaDeg = GetReal(db, 338),
                GiroToleranciaDeg = GetReal(db, 372),
                GiroVelocidadAproximacion = GetUInt16(db, 376),
                GiroVentanaFrenadoActualDeg = GetReal(db, 378),
                GiroObjetivoParadaActualDeg = GetReal(db, 382),
                MovimientoVelocidadInicial = GetUInt16(db, 386),
                MovimientoPendienteAsentamiento = GetBit(db, 388, 0),
                MovimientoAsentamientoCiclos = GetUInt16(db, 390),
                GiroVelocidadFrenado = GetUInt16(db, 392),
                GiroVentanaAproximacionDeg = GetReal(db, 394),
                MotionDiagCode = GetUInt16(db, 348),
                CntOriginStart = GetUInt32(db, 350),
                CntOriginComplete = GetUInt32(db, 354),
                CntSetOrigin = GetUInt32(db, 358),
                CntManualAngleStop = GetUInt32(db, 362),
                PrevCntManualAngleStop = GetUInt32(db, 366),
                LastEventCode = GetUInt16(db, 130),
                ControlWord = GetUInt16(db, 136),
                StatusWord = GetUInt16(db, 138),
                SpeedSetpointWord = GetUInt16(db, 140),
                ActualSpeed = GetInt16(db, 62),
                CntPcGiroRise = GetUInt32(db, 28),
                CntPcGiroFall = GetUInt32(db, 32),
                CntMarchaRise = GetUInt32(db, 106),
                CntMarchaFall = GetUInt32(db, 110),
                ManualSpeedFallbackActive = GetBit(db, 26, 0),
                RotateNoSpeed = GetBit(db, 26, 1)
            };
        }

        public static PlcTurningDiagnosticsSnapshot ReadFailed(string error)
            => new()
            {
                TimestampUtc = DateTime.UtcNow,
                DiagnosticReadLength = 0,
                DiagnosticReadError = error ?? string.Empty
            };

        private static byte GetByte(byte[] db, int offset)
            => offset >= 0 && offset < db.Length ? db[offset] : (byte)0;

        private static bool GetBit(byte[] db, int byteOffset, int bitOffset)
            => byteOffset >= 0
               && bitOffset >= 0
               && bitOffset <= 7
               && byteOffset < db.Length
               && (db[byteOffset] & (1 << bitOffset)) != 0;

        private static short GetInt16(byte[] db, int offset)
            => HasBytes(db, offset, 2) ? BinaryPrimitives.ReadInt16BigEndian(db.AsSpan(offset, 2)) : (short)0;

        private static ushort GetUInt16(byte[] db, int offset)
            => HasBytes(db, offset, 2) ? BinaryPrimitives.ReadUInt16BigEndian(db.AsSpan(offset, 2)) : (ushort)0;

        private static int GetInt32(byte[] db, int offset)
            => HasBytes(db, offset, 4) ? BinaryPrimitives.ReadInt32BigEndian(db.AsSpan(offset, 4)) : 0;

        private static uint GetUInt32(byte[] db, int offset)
            => HasBytes(db, offset, 4) ? BinaryPrimitives.ReadUInt32BigEndian(db.AsSpan(offset, 4)) : 0;

        private static float GetReal(byte[] db, int offset)
        {
            if (!HasBytes(db, offset, 4))
            {
                return 0f;
            }

            var raw = BinaryPrimitives.ReadInt32BigEndian(db.AsSpan(offset, 4));
            return BitConverter.Int32BitsToSingle(raw);
        }

        private static bool HasBytes(byte[] db, int offset, int count)
            => offset >= 0 && count > 0 && offset + count <= db.Length;
    }
}
