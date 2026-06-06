using System.Text.Json;
using System.Text.RegularExpressions;

namespace UsageDisplayOverlay;

internal sealed class DisplaySettings
{
    private static readonly Regex HexColor = new("^#[0-9a-fA-F]{6}$", RegexOptions.Compiled);

    public string FiveHourColor { get; set; } = "#5FEBD3";
    public string SevenDayColor { get; set; } = "#AEB5FF";
    public string WarningColor { get; set; } = "#F4C95D";
    public string CriticalColor { get; set; } = "#FF6B6B";
    public string BackgroundColor { get; set; } = "#11141A";
    public string BorderColor { get; set; } = "#3A3F4B";
    public string TextColor { get; set; } = "#F5F8FF";
    public string TrackColor { get; set; } = "#2E3440";

    public static DisplaySettings Load(string appDirectory)
    {
        var path = Path.Combine(appDirectory, "display-settings.json");
        try
        {
            if (!File.Exists(path))
            {
                var defaults = new DisplaySettings();
                defaults.Save(appDirectory);
                return defaults;
            }

            var settings = JsonSerializer.Deserialize<DisplaySettings>(File.ReadAllText(path), JsonOptions)
                ?? new DisplaySettings();
            settings.Normalize();
            return settings;
        }
        catch
        {
            return new DisplaySettings();
        }
    }

    public void Save(string appDirectory)
    {
        Normalize();
        var path = Path.Combine(appDirectory, "display-settings.json");
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }

    public static bool IsValidHex(string value)
    {
        return HexColor.IsMatch(value.Trim());
    }

    public static Color ToColor(string value)
    {
        var hex = value.Trim().TrimStart('#');
        return Color.FromArgb(
            Convert.ToInt32(hex[..2], 16),
            Convert.ToInt32(hex.Substring(2, 2), 16),
            Convert.ToInt32(hex.Substring(4, 2), 16));
    }

    private void Normalize()
    {
        FiveHourColor = ValidOr(FiveHourColor, "#5FEBD3");
        SevenDayColor = ValidOr(SevenDayColor, "#AEB5FF");
        WarningColor = ValidOr(WarningColor, "#F4C95D");
        CriticalColor = ValidOr(CriticalColor, "#FF6B6B");
        BackgroundColor = ValidOr(BackgroundColor, "#11141A");
        BorderColor = ValidOr(BorderColor, "#3A3F4B");
        TextColor = ValidOr(TextColor, "#F5F8FF");
        TrackColor = ValidOr(TrackColor, "#2E3440");
    }

    private static string ValidOr(string value, string fallback)
    {
        return IsValidHex(value) ? value.ToUpperInvariant() : fallback;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };
}
