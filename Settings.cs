using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WindowsTimeWidget;

internal sealed record Place(string Label, string TimeZoneId);

internal sealed class WidgetSettings
{
    public List<Place> Places { get; set; } = [];
    public string TimeFormat { get; set; } = "HH:mm:ss";
    public bool AlwaysOnTop { get; set; }
    public int? X { get; set; }
    public int? Y { get; set; }
    public double Width { get; set; } = 300;
    public double Height { get; set; }
    public int TimeFontSize { get; set; } = 23;
    public int PlaceFontSize { get; set; } = 13;
    public int DetailsFontSize { get; set; } = 10;
    public string Layout { get; set; } = "Vertical";
    public string Theme { get; set; } = "Glass";
    public bool RunAtStartup { get; set; }
    public bool KeepVisibleOnShowDesktop { get; set; }

    internal bool IsHorizontal => Layout == "Horizontal";
    internal int PrimaryLineHeight => Math.Max(TimeFontSize, PlaceFontSize) + 11;
    internal int RowHeight => Math.Max(68, PrimaryLineHeight + DetailsFontSize + 23);
    internal int CardWidth => Math.Max(180, TimeFontSize * 8 + 32);
    internal int CardHeight => PlaceFontSize + TimeFontSize + DetailsFontSize * 2 + 44;

    internal void FitToLayout(int chromeHeight, double? measuredCardWidth = null)
    {
        Width = IsHorizontal ? Math.Max(240, (measuredCardWidth ?? CardWidth) * Places.Count) : 300;
        Height = chromeHeight + (IsHorizontal ? CardHeight : RowHeight * Places.Count);
    }

    internal static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WindowsTimeWidget", "settings.json");

    internal static WidgetSettings Defaults()
    {
        WidgetSettings settings = new();
        settings.Places.Add(new("Local", TimeZoneInfo.Local.Id));
        foreach (Place place in new Place[]
        {
            new("London", "GMT Standard Time"),
            new("New York", "Eastern Standard Time"),
            new("Tokyo", "Tokyo Standard Time")
        })
            if (settings.Places.All(p => p.TimeZoneId != place.TimeZoneId))
                settings.Places.Add(place);
        return settings;
    }

    internal static WidgetSettings Load()
    {
        if (!File.Exists(FilePath))
            return Defaults();
        WidgetSettings settings = JsonSerializer.Deserialize(
            File.ReadAllText(FilePath), SettingsJsonContext.Default.WidgetSettings)
            ?? throw new InvalidDataException("The settings file is empty.");
        settings.Validate();
        return settings;
    }

    internal void Validate()
    {
        if (Places is null || Places.Count == 0)
            throw new InvalidDataException("Add at least one place.");
        foreach (Place? place in Places)
        {
            if (place is null || string.IsNullOrWhiteSpace(place.Label) ||
                place.Label.Length > 80 || place.Label.Any(char.IsControl) ||
                string.IsNullOrWhiteSpace(place.TimeZoneId))
                throw new InvalidDataException("Every place needs a name of 1-80 characters and a Windows time zone.");
            _ = TimeZoneInfo.FindSystemTimeZoneById(place.TimeZoneId);
        }
        ValidateFormat(TimeFormat);
        if (TimeFontSize is < 10 or > 72 || PlaceFontSize is < 8 or > 48 || DetailsFontSize is < 8 or > 32)
            throw new InvalidDataException("Font sizes must be: time 10-72, place names 8-48, details 8-32.");
        if (Layout is not ("Vertical" or "Horizontal"))
            throw new InvalidDataException("Choose a Vertical or Horizontal layout.");
        if (!WidgetTheme.Names.Contains(Theme, StringComparer.Ordinal))
            throw new InvalidDataException("Choose one of the five built-in themes.");
        if (!double.IsFinite(Width) || !double.IsFinite(Height) ||
            Width < 240 || Width > 10000 || Height < 0 || Height > 10000)
            throw new InvalidDataException("The saved widget size is outside the supported range.");
    }

    internal static void ValidateFormat(string format)
    {
        if (string.IsNullOrWhiteSpace(format) || format.Length > 80 || format.Any(char.IsControl))
            throw new FormatException("Enter a time format of 1-80 characters.");
        Span<char> buffer = stackalloc char[256];
        if (!DateTime.Now.TryFormat(buffer, out int length, format, CultureInfo.CurrentCulture) || length == 0)
            throw new FormatException("The time format is too long or produces no text.");
    }

    internal void Save()
    {
        Validate();
        string directory = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(directory);
        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, SettingsJsonContext.Default.WidgetSettings));
        File.Move(temporary, FilePath, overwrite: true);
    }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(WidgetSettings))]
internal partial class SettingsJsonContext : JsonSerializerContext;
