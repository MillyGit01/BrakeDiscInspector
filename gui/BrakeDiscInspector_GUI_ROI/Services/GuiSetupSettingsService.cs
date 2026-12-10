using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using BrakeDiscInspector_GUI_ROI.Properties;

namespace BrakeDiscInspector_GUI_ROI.Services
{
    public static class GuiSetupSettingsService
    {
        private const string AppBackgroundBrushKey = "BrushAppBackground";
        private const string AccentBrushKey = "UI.Brush.Accent";
        private const string AccentColorKey = "UI.Color.Accent";
        private const string DefaultLightAccentColor = "#FF0F6CBD";
        private const string DefaultDarkAccentColor = "#FF479EF5";

        private static readonly string[] FontFamilyKeys =
        {
            "UI.FontFamily.Body",
            "UI.FontFamily.Header"
        };

        private static readonly string[] FontSizeKeys =
        {
            "UI.FontSize.WindowTitle",
            "UI.FontSize.SectionTitle",
            "UI.FontSize.GroupHeader",
            "UI.FontSize.ControlLabel",
            "UI.FontSize.ControlText",
            "UI.FontSize.ButtonText",
            "UI.FontSize.CheckBox",
            "UI.FontSize.DiskStatusDetails"
        };

        private static readonly string[] BrushKeys =
        {
            "UI.Brush.Foreground",
            AccentBrushKey,
            "UI.Brush.ButtonForeground",
            "UI.Brush.ButtonBackground",
            "UI.Brush.ButtonBackgroundHover",
            "UI.Brush.GroupHeaderForeground"
        };

        private static readonly IReadOnlyDictionary<string, string> LightThemeBrushes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [AppBackgroundBrushKey] = "#FFF3F3F3",
                ["UI.Brush.Foreground"] = "#FF1A1A1A",
                ["UI.Brush.ForegroundMuted"] = "#FF5E5E5E",
                ["UI.Brush.Surface"] = "#FFFFFFFF",
                ["UI.Brush.SurfaceElevated"] = "#FFFFFFFF",
                ["UI.Brush.TopBarBackground"] = "#FFF3F3F3",
                ["UI.Brush.NavBackground"] = "#FFF3F3F3",
                ["UI.Brush.NavSelectedBackground"] = "#FFEAEAEA",
                ["UI.Brush.ControlBackground"] = "#FFF7F8FA",
                ["UI.Brush.ControlBackgroundHover"] = "#FFF6F6F6",
                ["UI.Brush.ControlBorder"] = "#FFE5E5E5",
                ["UI.Brush.ButtonForeground"] = "#FF1A1A1A",
                ["UI.Brush.ButtonBackground"] = "#FFFBFBFB",
                ["UI.Brush.ButtonBackgroundHover"] = "#FFF6F6F6",
                ["UI.Brush.GroupHeaderForeground"] = "#FF1A1A1A",
                ["UI.Brush.FocusRing"] = "#FF0F6CBD",
                ["UI.Brush.StatusOk"] = "#FF107C41",
                ["UI.Brush.StatusWarning"] = "#FFF59E0B",
                ["UI.Brush.StatusError"] = "#FFD13438",
                ["UI.Brush.StatusSimulated"] = "#FFF97316"
            };

        private static readonly IReadOnlyDictionary<string, string> DarkThemeBrushes =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [AppBackgroundBrushKey] = "#FF1A2030",
                ["UI.Brush.Foreground"] = "#FFFFFFFF",
                ["UI.Brush.ForegroundMuted"] = "#FFCFCFCF",
                ["UI.Brush.Surface"] = "#FF1F273A",
                ["UI.Brush.SurfaceElevated"] = "#FF222B40",
                ["UI.Brush.TopBarBackground"] = "#FF1A2030",
                ["UI.Brush.NavBackground"] = "#FF1A2030",
                ["UI.Brush.NavSelectedBackground"] = "#FF232B3F",
                ["UI.Brush.ControlBackground"] = "#FF20283A",
                ["UI.Brush.ControlBackgroundHover"] = "#FF283249",
                ["UI.Brush.ControlBorder"] = "#FF35415B",
                ["UI.Brush.ButtonForeground"] = "#FFFFFFFF",
                ["UI.Brush.ButtonBackground"] = "#FF20283A",
                ["UI.Brush.ButtonBackgroundHover"] = "#FF283249",
                ["UI.Brush.GroupHeaderForeground"] = "#FFFFFFFF",
                ["UI.Brush.FocusRing"] = "#FF479EF5",
                ["UI.Brush.StatusOk"] = "#FF22C55E",
                ["UI.Brush.StatusWarning"] = "#FFFBBF24",
                ["UI.Brush.StatusError"] = "#FFEF4444",
                ["UI.Brush.StatusSimulated"] = "#FFFB923C"
            };

        // Stored at %LOCALAPPDATA%\BrakeDiscInspector\gui_setup.json for easy diagnostics.
        public static string ConfigPath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BrakeDiscInspector",
            "gui_setup.json");

        public static string LogDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BrakeDiscInspector",
            "logs");

        public static string GuiSetupLogPath => Path.Combine(LogDirectory, "gui_setup.log");

        public static string GetSettingsPath() => ConfigPath;

        public static GuiSetupSettings LoadOrDefault()
        {
            try
            {
                Log($"[LOAD] start path={ConfigPath} exists={File.Exists(ConfigPath)}");
                if (!File.Exists(ConfigPath))
                {
                    Log("[LOAD] missing -> defaults");
                    return new GuiSetupSettings();
                }

                var json = File.ReadAllText(ConfigPath);
                var settings = JsonSerializer.Deserialize<GuiSetupSettings>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });

                var resolved = settings ?? new GuiSetupSettings();
                Log($"[LOAD] ok {BuildSnapshot(resolved)}");
                return resolved;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[gui-setup] Failed to load settings from '{ConfigPath}': {ex}");
                Log("[LOAD] FAIL -> defaults", ex);
                return new GuiSetupSettings();
            }
        }

        public static void Save(GuiSetupSettings settings)
        {
            if (settings == null)
            {
                Log("[SAVE] skipped (settings null)");
                return;
            }

            try
            {
                Log($"[SAVE] start path={ConfigPath} {BuildSnapshot(settings)}");
                var directory = Path.GetDirectoryName(ConfigPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions
                {
                    WriteIndented = true
                });

                File.WriteAllText(ConfigPath, json);
                var info = new FileInfo(ConfigPath);
                Log($"[SAVE] ok bytes={json.Length} lastWrite={info.LastWriteTime:O}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[gui-setup] Failed to save settings to '{ConfigPath}': {ex}");
                Log("[SAVE] FAIL", ex);
            }
        }

        public static GuiSetupSettings CaptureCurrent(Window? window)
            => CaptureCurrent(window, includeCustomColors: false);

        public static GuiSetupSettings CaptureCurrent(Window? window, bool includeCustomColors)
        {
            Log($"[CAPTURE] start includeCustomColors={includeCustomColors}");
            var settings = new GuiSetupSettings
            {
                Theme = Settings.Default.ThemePreference,
                CustomColorsEnabled = includeCustomColors
            };

            var fontFamilies = new Dictionary<string, string>();
            foreach (var key in FontFamilyKeys)
            {
                if (TryGetEffectiveResource(window, key, out var value, out var source) && value is FontFamily family)
                {
                    fontFamilies[key] = family.Source;
                    LogCapture(key, source, family.Source);
                }
                else
                {
                    LogCapture(key, source, value);
                }
            }

            if (fontFamilies.Count > 0)
            {
                settings.FontFamilies = fontFamilies;
            }

            var fontSizes = new Dictionary<string, double>();
            foreach (var key in FontSizeKeys)
            {
                if (TryGetEffectiveResource(window, key, out var value, out var source))
                {
                    if (value is double size)
                    {
                        fontSizes[key] = size;
                        LogCapture(key, source, size.ToString(CultureInfo.InvariantCulture));
                    }
                    else if (value is float floatSize)
                    {
                        fontSizes[key] = floatSize;
                        LogCapture(key, source, floatSize.ToString(CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        LogCapture(key, source, value);
                    }
                }
                else
                {
                    LogCapture(key, source, value);
                }
            }

            if (fontSizes.Count > 0)
            {
                settings.FontSizes = fontSizes;
            }

            if (includeCustomColors)
            {
                var brushes = new Dictionary<string, string>();
                foreach (var key in BrushKeys)
                {
                    if (TryGetEffectiveResource(window, key, out var value, out var source))
                    {
                        if (value is SolidColorBrush brush)
                        {
                            brushes[key] = brush.Color.ToString();
                            LogCapture(key, source, brush.Color.ToString());
                        }
                        else if (value is Color color)
                        {
                            brushes[key] = color.ToString();
                            LogCapture(key, source, color.ToString());
                        }
                        else
                        {
                            LogCapture(key, source, value);
                        }
                    }
                    else
                    {
                        LogCapture(key, source, value);
                    }
                }

                if (brushes.Count > 0)
                {
                    settings.Brushes = brushes;
                }

                if (TryGetEffectiveResource(window, AccentColorKey, out var accentValue, out var accentSource)
                    && accentValue is Color accentColor)
                {
                    settings.Accent = accentColor.ToString();
                    LogCapture(AccentColorKey, accentSource, accentColor.ToString());
                }
                else if (TryGetEffectiveResource(window, AccentBrushKey, out var accentBrush, out var accentBrushSource)
                         && accentBrush is SolidColorBrush accent)
                {
                    settings.Accent = accent.Color.ToString();
                    LogCapture(AccentBrushKey, accentBrushSource, accent.Color.ToString());
                }
                else if (settings.Brushes != null && settings.Brushes.TryGetValue(AccentBrushKey, out var accentHex))
                {
                    settings.Accent = accentHex;
                    LogCapture(AccentBrushKey, "Snapshot", accentHex);
                }
                else
                {
                    LogCapture(AccentBrushKey, "fallback", null);
                }
            }

            return settings;
        }

        public static void ApplyThemeBrushes(string? preference, Window? window = null)
        {
            if (Application.Current == null && window == null)
            {
                return;
            }

            var themeName = ResolveThemeName(preference);
            var palette = themeName.Equals("Dark", StringComparison.OrdinalIgnoreCase)
                ? DarkThemeBrushes
                : LightThemeBrushes;

            var updatedKeys = new List<string>();
            foreach (var pair in palette)
            {
                if (TryParseColor(pair.Value, out var color))
                {
                    SetBrushResource(pair.Key, color, window);
                    updatedKeys.Add(pair.Key);
                }
            }

            var accentHex = themeName.Equals("Dark", StringComparison.OrdinalIgnoreCase)
                ? DefaultDarkAccentColor
                : DefaultLightAccentColor;

            if (TryParseColor(accentHex, out var accentColor))
            {
                SetAccentResources(accentColor, window);
                updatedKeys.Add(AccentColorKey);
                updatedKeys.Add(AccentBrushKey);
            }

            Log($"[APPLY_THEME] theme={themeName} keys=[{string.Join(", ", updatedKeys)}]");
        }

        public static void Apply(GuiSetupSettings settings, Window? window = null)
        {
            if (settings == null || Application.Current == null)
            {
                return;
            }

            var updatedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (settings.FontFamilies != null)
            {
                foreach (var pair in settings.FontFamilies)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Value))
                    {
                        SetResourceValue(pair.Key, new FontFamily(pair.Value), window);
                        updatedKeys.Add(pair.Key);
                    }
                }
            }

            if (settings.FontSizes != null)
            {
                foreach (var pair in settings.FontSizes)
                {
                    SetResourceValue(pair.Key, pair.Value, window);
                    updatedKeys.Add(pair.Key);
                }
            }

            if (settings.CustomColorsEnabled && settings.Brushes != null)
            {
                foreach (var pair in settings.Brushes)
                {
                    if (TryParseColor(pair.Value, out var color))
                    {
                        if (string.Equals(pair.Key, AccentBrushKey, StringComparison.OrdinalIgnoreCase))
                        {
                            SetAccentResources(color, window);
                            updatedKeys.Add(AccentColorKey);
                            updatedKeys.Add(pair.Key);
                        }
                        else
                        {
                            SetBrushResource(pair.Key, color, window);
                            updatedKeys.Add(pair.Key);
                        }
                    }
                }
            }

            if (settings.CustomColorsEnabled
                && !string.IsNullOrWhiteSpace(settings.Accent)
                && TryParseColor(settings.Accent, out var accentColor))
            {
                SetAccentResources(accentColor, window);
                updatedKeys.Add(AccentColorKey);
                updatedKeys.Add(AccentBrushKey);
            }

            var summary = updatedKeys.Count > 0
                ? string.Join(", ", updatedKeys)
                : "none";
            Log($"[APPLY] dictionary=Application keys=[{summary}]");
        }

        public static bool TryGetEffectiveResource(Window? window, string key, out object? value, out string source)
        {
            value = null;
            source = "fallback";
            if (window != null)
            {
                if (window.Resources.Contains(key))
                {
                    var windowValue = window.Resources[key];
                    if (Application.Current != null && Application.Current.Resources.Contains(key))
                    {
                        var appValue = Application.Current.Resources[key];
                        if (!Equals(windowValue, appValue))
                        {
                            value = appValue;
                            source = "Application";
                            return true;
                        }
                    }

                    value = windowValue;
                    source = "Window";
                    return true;
                }
            }

            if (Application.Current != null)
            {
                if (Application.Current.Resources.Contains(key))
                {
                    value = Application.Current.Resources[key];
                    source = "Application";
                    return true;
                }
            }

            return false;
        }

        private static void SetBrushResource(string key, Color color, Window? window = null)
        {
            var brush = new SolidColorBrush(color);
            if (brush.CanFreeze)
            {
                brush.Freeze();
            }

            SetResourceValue(key, brush, window);
        }

        private static void SetAccentResources(Color color, Window? window = null)
        {
            SetResourceValue(AccentColorKey, color, window);
            SetBrushResource(AccentBrushKey, color, window);
        }

        private static void SetResourceValue(string key, object value, Window? window = null)
        {
            if (Application.Current != null)
            {
                Application.Current.Resources[key] = value;
            }

            if (window != null && window.Resources.Contains(key))
            {
                window.Resources[key] = value;
            }
        }

        private static string ResolveThemeName(string? preference)
        {
            if (string.Equals(preference, "Dark", StringComparison.OrdinalIgnoreCase))
            {
                return "Dark";
            }

            return "Light";
        }

        private static bool TryParseColor(string value, out Color color)
        {
            color = default;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            try
            {
                var converted = ColorConverter.ConvertFromString(value);
                if (converted is Color parsed)
                {
                    color = parsed;
                    return true;
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        public static void Log(string message, Exception? ex = null)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                var timestamp = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                var entry = $"[{timestamp}] {message}";
                if (ex != null)
                {
                    entry = $"{entry}{Environment.NewLine}{ex}";
                }

                File.AppendAllText(GuiSetupLogPath, entry + Environment.NewLine);
            }
            catch
            {
                // swallow logging failures
            }
        }

        public static void LogError(string message, Exception ex)
        {
            Log(message, ex);
        }

        private static void LogCapture(string key, string source, object? value)
        {
            var valueText = value switch
            {
                null => "<missing>",
                Color color => color.ToString(),
                SolidColorBrush brush => brush.Color.ToString(),
                FontFamily family => family.Source,
                _ => value.ToString() ?? "<unknown>"
            };
            Log($"[CAPTURE] key={key} source={source} value={valueText}");
        }

        private static string BuildSnapshot(GuiSetupSettings settings)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(settings.Theme))
            {
                parts.Add($"theme={settings.Theme}");
            }

            parts.Add($"customColors={settings.CustomColorsEnabled}");

            if (TryGetFontSize(settings, "UI.FontSize.WindowTitle", out var titleSize))
            {
                parts.Add($"title={titleSize.ToString("0.#", CultureInfo.InvariantCulture)}");
            }

            if (TryGetFontSize(settings, "UI.FontSize.ControlText", out var controlText))
            {
                parts.Add($"control={controlText.ToString("0.#", CultureInfo.InvariantCulture)}");
            }

            if (TryGetFontSize(settings, "UI.FontSize.ButtonText", out var buttonText))
            {
                parts.Add($"button={buttonText.ToString("0.#", CultureInfo.InvariantCulture)}");
            }

            if (settings.CustomColorsEnabled && TryGetBrush(settings, "UI.Brush.Foreground", out var foreground))
            {
                parts.Add($"fg={foreground}");
            }

            if (settings.CustomColorsEnabled && TryGetBrush(settings, "UI.Brush.ButtonBackground", out var buttonBg))
            {
                parts.Add($"btnBg={buttonBg}");
            }

            if (settings.CustomColorsEnabled && !string.IsNullOrWhiteSpace(settings.Accent))
            {
                parts.Add($"accent={settings.Accent}");
            }

            return parts.Count > 0 ? $"snapshot={string.Join(" ", parts)}" : "snapshot=empty";
        }

        private static bool TryGetFontSize(GuiSetupSettings settings, string key, out double value)
        {
            value = default;
            if (settings.FontSizes == null)
            {
                return false;
            }

            return settings.FontSizes.TryGetValue(key, out value);
        }

        private static bool TryGetBrush(GuiSetupSettings settings, string key, out string value)
        {
            value = string.Empty;
            if (settings.Brushes == null)
            {
                return false;
            }

            return settings.Brushes.TryGetValue(key, out value) && !string.IsNullOrWhiteSpace(value);
        }
    }
}
