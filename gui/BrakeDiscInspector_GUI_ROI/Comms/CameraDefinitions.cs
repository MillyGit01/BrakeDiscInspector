using System;

namespace BrakeDiscInspector_GUI_ROI.Comms
{
    public sealed class CameraConfig
    {
        public CameraConfig(
            string provider,
            string source,
            string outputDirectory,
            int timeoutMs = 5000,
            string alias = "",
            string serialNumber = "",
            int index = 1,
            NanoSettings? nano = null)
        {
            Provider = string.IsNullOrWhiteSpace(provider) ? CameraProviders.Disabled : provider.Trim();
            Source = source?.Trim() ?? string.Empty;
            OutputDirectory = outputDirectory?.Trim() ?? string.Empty;
            TimeoutMs = timeoutMs > 0 ? timeoutMs : 5000;
            Index = Math.Max(1, Math.Min(4, index));
            Alias = string.IsNullOrWhiteSpace(alias) ? $"Camera {Index}" : alias.Trim();
            SerialNumber = serialNumber?.Trim() ?? string.Empty;
            Nano = nano;
        }

        public string Provider { get; }

        public string Source { get; }

        public string OutputDirectory { get; }

        public int TimeoutMs { get; }

        public string Alias { get; }

        public string SerialNumber { get; }

        public NanoSettings? Nano { get; }

        public int Index { get; }

        public string ResolveCaptureDirectory(string? deviceSerial = null)
        {
            var root = OutputDirectory;
            if (string.IsNullOrWhiteSpace(root))
            {
                root = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "BrakeDiscInspector",
                    "captures");
            }

            var serial = !string.IsNullOrWhiteSpace(deviceSerial)
                ? deviceSerial
                : !string.IsNullOrWhiteSpace(SerialNumber)
                    ? SerialNumber
                    : $"camera-{Index}";

            var alias = string.IsNullOrWhiteSpace(Alias) ? $"Camera {Index}" : Alias;
            return System.IO.Path.Combine(root, $"{SanitizePathComponent(serial)}_{SanitizePathComponent(alias)}");
        }

        private static string SanitizePathComponent(string value)
        {
            var invalid = System.IO.Path.GetInvalidFileNameChars();
            foreach (var c in invalid)
            {
                value = value.Replace(c, '_');
            }

            return string.IsNullOrWhiteSpace(value) ? "camera" : value.Trim();
        }
    }

    public sealed class CameraFrame
    {
        public CameraFrame(string filePath, DateTimeOffset acquiredAt, string provider, System.Windows.Media.Imaging.BitmapSource? pixels = null)
        {
            FilePath = filePath ?? throw new ArgumentNullException(nameof(filePath));
            AcquiredAt = acquiredAt;
            Pixels = pixels;
            Provider = provider ?? string.Empty;
        }

        public string FilePath { get; }

        public DateTimeOffset AcquiredAt { get; }

        public System.Windows.Media.Imaging.BitmapSource? Pixels { get; }

        public string Provider { get; }
    }

    public static class CameraProviders
    {
        public const string Disabled = "Disabled";
        public const string Folder = "Folder";
        public const string FlirBlackfly = "FlirBlackfly";
        public const string TeledyneNano = "Teledyne Nano";
        public const string Cognex = "Cognex";

        public static readonly string[] All =
        {
            Disabled,
            Folder,
            FlirBlackfly,
            TeledyneNano,
            Cognex
        };
    }
}
