using System.IO;
using System.Text.Json;

namespace KirDesktop.Models;

public sealed class AppSettings
{
    public const int DefaultPort = 47821;

    public int Port { get; set; } = DefaultPort;
    public bool ShowOverlay { get; set; } = true;
    public double OverlayOpacity { get; set; } = 0.85;
    public bool AutoStartReceiver { get; set; } = false;
    public string? SelectedAdapterAddress { get; set; }

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load(string path, Action<string>? logError = null)
    {
        var settings = new AppSettings();
        try
        {
            if (!File.Exists(path)) return settings;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;

            if (root.TryGetProperty("port", out var port) && port.TryGetInt32(out int p) && p is >= 1024 and <= 65535)
                settings.Port = p;

            if (root.TryGetProperty("overlay", out var overlay) && overlay.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.ShowOverlay = overlay.GetBoolean();

            if (root.TryGetProperty("overlayOpacity", out var opacity) && opacity.TryGetDouble(out double op) && double.IsFinite(op))
                settings.OverlayOpacity = Math.Clamp(op, 0.15, 1.0);

            if (root.TryGetProperty("autoStartReceiver", out var autoStart) && autoStart.ValueKind is JsonValueKind.True or JsonValueKind.False)
                settings.AutoStartReceiver = autoStart.GetBoolean();

            if (root.TryGetProperty("selectedAdapterAddress", out var adapter) && adapter.ValueKind == JsonValueKind.String)
                settings.SelectedAdapterAddress = adapter.GetString();
        }
        catch (Exception ex)
        {
            logError?.Invoke($"Saved settings could not be loaded; defaults restored ({ex.Message}).");
        }
        return settings;
    }

    public void Save(string path, Action<string>? logError = null)
    {
        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var payload = new
            {
                port = Port is >= 1024 and <= 65535 ? Port : DefaultPort,
                overlay = ShowOverlay,
                overlayOpacity = Math.Clamp(OverlayOpacity, 0.15, 1.0),
                autoStartReceiver = AutoStartReceiver,
                selectedAdapterAddress = SelectedAdapterAddress
            };
            File.WriteAllText(path, JsonSerializer.Serialize(payload, JsonOptions));
        }
        catch (Exception ex)
        {
            logError?.Invoke("Settings save failed: " + ex.Message);
        }
    }
}
