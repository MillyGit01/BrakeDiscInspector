using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed class PlcConfig
    {
        public PlcConfig(
            string ipAddress,
            short rack,
            short slot,
            int dbNumber = PlcSignals.DefaultPcToPlcDbNumber,
            int plcToPcDbNumber = PlcSignals.DefaultPlcToPcDbNumber,
            int diagnosticDbNumber = PlcSignals.DefaultDiagnosticDbNumber)
        {
            IpAddress = ipAddress;
            Rack = rack;
            Slot = slot;
            DbNumber = NormalizeDbNumber(dbNumber, PlcSignals.DefaultPcToPlcDbNumber);
            PlcToPcDbNumber = NormalizeDbNumber(plcToPcDbNumber, PlcSignals.DefaultPlcToPcDbNumber);
            DiagnosticDbNumber = NormalizeDbNumber(diagnosticDbNumber, PlcSignals.DefaultDiagnosticDbNumber);
        }

        public string IpAddress { get; }

        public short Rack { get; }

        public short Slot { get; }

        public int PcToPlcDbNumber => DbNumber;

        public int DbNumber { get; }

        public int PlcToPcDbNumber { get; }

        public int DiagnosticDbNumber { get; }

        private static int NormalizeDbNumber(int value, int fallback)
            => value > 0 ? value : fallback;
    }

    public interface IPlcClient : IDisposable
    {
        PlcConfig Config { get; }

        bool IsConnected { get; }

        IReadOnlyList<PlcSignalDefinition> SignalDefinitions { get; }

        Task ConnectAsync(CancellationToken ct = default);

        Task DisconnectAsync();

        Task<IDictionary<PlcSignalId, bool>> ReadAsync(CancellationToken ct = default);

        Task<PlcTurningDiagnosticsSnapshot?> ReadTurningDiagnosticsAsync(CancellationToken ct = default);

        Task<PlcCellCycleDiagnosticsSnapshot?> ReadCellCycleDiagnosticsAsync(CancellationToken ct = default);

        Task WriteOutputsAsync(IDictionary<PlcSignalId, bool> outputs, CancellationToken ct = default);

        Task WriteTurningTableAsync(ushort speed, uint angleDeg, CancellationToken ct = default);

        Task WriteTurningPartSelectionAsync(ushort partNumber, CancellationToken ct = default);
    }
}
