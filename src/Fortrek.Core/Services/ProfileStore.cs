using System.Text.Json;
using System.Text.Json.Serialization;
using Fortrek.Core.Model;

namespace Fortrek.Core.Services;

public sealed class Profile
{
    public string Name { get; set; } = "Padrão";
    /// <summary>Executable names (e.g. "cs2.exe") that activate this profile when in the foreground.</summary>
    public List<string> Apps { get; set; } = [];
    /// <summary>Optional full path per executable name, used only to show the program's icon.</summary>
    public Dictionary<string, string> AppPaths { get; set; } = [];
    /// <summary>Null until captured from the mouse (first connection) or copied from another profile.</summary>
    public MouseSettings? Settings { get; set; }
}

public sealed class AppOptions
{
    public bool StartWithWindows { get; set; }
    public bool StartMinimized { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool AutoSwitchProfiles { get; set; } = true;
    public bool ShowOsd { get; set; } = true;
    /// <summary>Charging speed learned from previous charges (% per minute).</summary>
    public double LearnedChargeRate { get; set; } = ChargeEstimator.DefaultRate;
    public int LowBatteryPercent { get; set; } = 15;
    public string DefaultProfile { get; set; } = "Padrão";
}

public sealed class ProfileDocument
{
    public int Version { get; set; } = 1;
    public string Device { get; set; } = "Fortrek 3554:F5D5";
    public AppOptions Options { get; set; } = new();
    public List<Profile> Profiles { get; set; } = [];
}

public static class ProfileStore
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FortrekPlus");

    public static string FilePath => Path.Combine(Folder, "profiles.json");

    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(), new RgbColorConverter(), new ButtonActionConverter() },
    };

    public static ProfileDocument Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return Normalize(JsonSerializer.Deserialize<ProfileDocument>(File.ReadAllText(FilePath), Json));
        }
        catch (Exception)
        {
            // corrupted file: keep a copy and start fresh
            try { File.Copy(FilePath, FilePath + ".bad", true); } catch { /* ignore */ }
        }
        return Normalize(null);
    }

    public static void Save(ProfileDocument doc)
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(doc, Json));
        File.Move(tmp, FilePath, true);
    }

    public static void Export(ProfileDocument doc, string path) => File.WriteAllText(path, JsonSerializer.Serialize(doc, Json));

    public static ProfileDocument Import(string path) =>
        Normalize(JsonSerializer.Deserialize<ProfileDocument>(File.ReadAllText(path), Json)
                  ?? throw new InvalidDataException("Arquivo de backup vazio."));

    private static ProfileDocument Normalize(ProfileDocument? doc)
    {
        doc ??= new ProfileDocument();
        doc.Options ??= new AppOptions();
        doc.Profiles ??= [];
        if (doc.Profiles.Count == 0) doc.Profiles.Add(new Profile());
        foreach (var p in doc.Profiles)
        {
            p.Apps ??= [];
            p.AppPaths ??= [];
            if (p.Settings is null) continue;
            if (p.Settings.Dpi is not { Length: MouseSettings.DpiSlots }) p.Settings.Dpi = new MouseSettings().Dpi;
            if (p.Settings.DpiColors is not { Length: MouseSettings.DpiSlots }) p.Settings.DpiColors = new RgbColor[MouseSettings.DpiSlots];
            if (p.Settings.Buttons is not { Length: MouseSettings.ButtonSlots }) p.Settings.Buttons = new ButtonAction[MouseSettings.ButtonSlots];
        }
        if (doc.Profiles.All(p => p.Name != doc.Options.DefaultProfile))
            doc.Options.DefaultProfile = doc.Profiles[0].Name;
        return doc;
    }

    private sealed class RgbColorConverter : JsonConverter<RgbColor>
    {
        public override RgbColor Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o) => RgbColor.Parse(reader.GetString() ?? "#FFFFFF");
        public override void Write(Utf8JsonWriter writer, RgbColor value, JsonSerializerOptions o) => writer.WriteStringValue(value.ToString());
    }

    private sealed class ButtonActionConverter : JsonConverter<ButtonAction>
    {
        public override ButtonAction Read(ref Utf8JsonReader reader, Type t, JsonSerializerOptions o)
        {
            var parts = (reader.GetString() ?? "00-00-00").Split('-');
            return new ButtonAction(Convert.ToByte(parts[0], 16), Convert.ToByte(parts[1], 16), Convert.ToByte(parts[2], 16));
        }

        public override void Write(Utf8JsonWriter writer, ButtonAction value, JsonSerializerOptions o) => writer.WriteStringValue(value.ToString());
    }
}
