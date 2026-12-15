using System;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    // Keep the text entered in the recipe (including an empty value for "use camera setting").
    public sealed record NanoSettings(string ExposureUs = "", string Gain = "")
    {
        internal (double? Exposure, double? Gain) Parse()
            => (Number(ExposureUs, "Exposición"), Number(Gain, "Ganancia"));

        private static double? Number(string? text, string label)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out double result) && double.IsFinite(result))
                return result;
            throw new InvalidOperationException($"{label} debe ser un número o quedar en blanco.");
        }
    }

    public sealed record NanoDevice(string Model, string Serial, string Ip)
    {
        public string Description => $"{Model}  ·  {Serial}  ·  {Ip}";

        internal bool Matches(string selector) => !string.IsNullOrWhiteSpace(selector)
            && (Serial.Equals(selector.Trim(), StringComparison.OrdinalIgnoreCase) || Ip == selector.Trim());

        internal static bool IsNano(string vendor, string model)
            => (vendor.Contains("DALSA", StringComparison.OrdinalIgnoreCase)
                || vendor.Contains("Teledyne", StringComparison.OrdinalIgnoreCase))
                && (model.StartsWith("Nano-", StringComparison.OrdinalIgnoreCase)
                    || model.StartsWith("Genie Nano", StringComparison.OrdinalIgnoreCase));

        internal void RequireEthernet()
        {
            if (!IPAddress.TryParse(Ip, out var address) || address.AddressFamily != AddressFamily.InterNetwork
                || GetBestInterface(BitConverter.ToUInt32(address.GetAddressBytes()), out var index) != 0
                || !NetworkInterface.GetAllNetworkInterfaces().Any(adapter =>
                    adapter.OperationalStatus == OperationalStatus.Up
                    && adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet
                    && adapter.GetIPProperties().GetIPv4Properties()?.Index == index))
                throw new InvalidOperationException($"La Nano {Serial} ({Ip}) necesita una ruta por Ethernet. Comprueba la subred en SpinView.");
        }

        [DllImport("iphlpapi.dll")]
        private static extern uint GetBestInterface(uint destination, out uint bestInterfaceIndex);
    }
}
