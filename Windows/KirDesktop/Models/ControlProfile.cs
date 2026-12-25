using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KirDesktop.Models;

public sealed record ControlPoint(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y,
    [property: JsonPropertyName("kind")] string Kind = "action");

public sealed class ControlProfile
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    [JsonPropertyName("profile")]
    public string ProfileName { get; set; } = "Free Fire – visual reference only";

    [JsonPropertyName("screenCoordinateSpace")]
    public string ScreenCoordinateSpace { get; set; } = "normalized-0-to-1";

    [JsonPropertyName("controls")]
    public List<ControlPoint> Controls { get; set; } = DefaultControls();

    [JsonPropertyName("warning")]
    public string Warning { get; set; } = "Overlay only. No touch injection or game input is performed.";

    public static List<ControlPoint> DefaultControls() =>
    [
        new("W", 0.18, 0.78, "movement"),
        new("A", 0.12, 0.84, "movement"),
        new("S", 0.18, 0.90, "movement"),
        new("D", 0.24, 0.84, "movement"),
        new("FIRE", 0.88, 0.72, "action"),
        new("JUMP", 0.83, 0.88, "action"),
        new("CROUCH", 0.72, 0.90, "action"),
        new("GLOO", 0.91, 0.53, "action")
    ];

    public static ControlProfile Load(string path, Action<string>? log = null)
    {
        try
        {
            if (!File.Exists(path))
            {
                log?.Invoke("Profile file not found; using built-in default layout.");
                return new ControlProfile();
            }

            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("controls", out JsonElement controlsNode) ||
                controlsNode.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("Profile must contain a controls array.");
            }

            var parsed = new List<ControlPoint>();
            foreach (var item in controlsNode.EnumerateArray())
            {
                if (!item.TryGetProperty("label", out var labelNode) ||
                    !item.TryGetProperty("x", out var xNode) ||
                    !item.TryGetProperty("y", out var yNode))
                    continue;

                string label = (labelNode.GetString() ?? "?").Trim();
                if (string.IsNullOrEmpty(label) || label.Length > 16) continue;

                if (!xNode.TryGetDouble(out double x) || !yNode.TryGetDouble(out double y)) continue;
                if (!double.IsFinite(x) || !double.IsFinite(y)) continue;
                if (x is < 0 or > 1 || y is < 0 or > 1) continue;

                string kind = item.TryGetProperty("kind", out var kindNode) && kindNode.ValueKind == JsonValueKind.String
                    ? (kindNode.GetString() ?? "action")
                    : "action";

                parsed.Add(new ControlPoint(label, x, y, kind));
            }

            return new ControlProfile
            {
                ProfileName = doc.RootElement.TryGetProperty("profile", out var nameNode) && nameNode.ValueKind == JsonValueKind.String
                    ? nameNode.GetString() ?? "Free Fire – visual reference only"
                    : "Free Fire – visual reference only",
                Controls = parsed.Count > 0 ? parsed : DefaultControls()
            };
        }
        catch (Exception ex)
        {
            log?.Invoke("Profile load failed; default layout active: " + ex.Message);
            return new ControlProfile();
        }
    }

    public void Save(string path)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }
}
