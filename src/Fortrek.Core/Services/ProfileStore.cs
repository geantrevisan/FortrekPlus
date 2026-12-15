using System.Text.Json;
using System.Text.Json.Nodes;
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
    /// <summary>The "still running in the tray" notice was shown once.</summary>
    public bool TrayNoticeShown { get; set; }
    public bool AutoSwitchProfiles { get; set; } = true;
    public bool ShowOsd { get; set; } = true;
    /// <summary>Charging speed learned from previous charges (% per minute).</summary>
    public double LearnedChargeRate { get; set; } = ChargeEstimator.DefaultRate;
    public int LowBatteryPercent { get; set; } = 15;
    public string DefaultProfile { get; set; } = "Padrão";
    /// <summary>Look for a new release on GitHub about once a day.</summary>
    public bool AutoCheckUpdates { get; set; } = true;
    public DateTime? LastUpdateCheckUtc { get; set; }
    /// <summary>A version the user chose to skip ("1.2.0"); a newer one is offered again.</summary>
    public string? SkippedUpdateVersion { get; set; }
}

public sealed class ProfileDocument
{
    public const int CurrentVersion = 2;
    public int Version { get; set; } = CurrentVersion;
    public string Device { get; set; } = "Fortrek 3554:F5D5";
    public AppOptions Options { get; set; } = new();
    public List<Profile> Profiles { get; set; } = [];
    /// <summary>Macro library (independent of profiles); assigning one to a button copies it into the profile.</summary>
    public List<MacroRecord> Macros { get; set; } = [];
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
                return Parse(File.ReadAllText(FilePath));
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
        Parse(File.ReadAllText(path));

    /// <summary>Deserializes a document, migrating older versions first.</summary>
    public static ProfileDocument Parse(string json)
    {
        var node = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("Arquivo de perfis vazio.");
        Migrate(node);
        return Normalize(node.Deserialize<ProfileDocument>(Json));
    }

    /// <summary>
    /// v1 → v2: the same flash bytes got their real names (main light is the 0xA0 block, 0x4C.. is the DPI indicator).
    /// Values are moved to the new property names unchanged.
    /// </summary>
    private static void Migrate(JsonObject doc)
    {
        var version = doc["version"]?.GetValue<int>() ?? 1;
        if (version >= 2) return;
        foreach (var p in doc["profiles"]?.AsArray() ?? [])
        {
            if (p?["settings"] is not JsonObject st) continue;
            JsonNode? Take(string n) { var v = st[n]; st.Remove(n); return v; }
            bool Flag(JsonNode? v) => v is not null && (v.GetValueKind() == JsonValueKind.True || (v.GetValueKind() == JsonValueKind.Number && v.GetValue<int>() != 0));
            var oldLightMode = Take("lightMode"); var oldBright = Take("lightBrightness"); var oldSpeed = Take("lightSpeed");
            var oldOption = Take("lightOption"); Take("lightColor");
            var mainMode = Take("dpiLightMode"); var mainColor = Take("dpiLightColor");
            var mainSpeed = Take("dpiLightParamA"); var mainBright = Take("dpiLightParamB"); var mainOn = Take("dpiLightEnabled");
            if (mainMode is not null) st["lightMode"] = mainMode.DeepClone();
            if (mainColor is not null) st["lightColor"] = mainColor.DeepClone();
            if (mainSpeed is not null) st["lightSpeed"] = mainSpeed.DeepClone();
            if (mainBright is not null) st["lightBrightness"] = mainBright.DeepClone();
            st["lightOn"] = mainOn is null || Flag(mainOn);
            if (oldLightMode is not null) st["dpiLightMode"] = oldLightMode.DeepClone();
            if (oldBright is not null) st["dpiLightBrightness"] = oldBright.DeepClone();
            if (oldSpeed is not null) st["dpiLightSpeed"] = oldSpeed.DeepClone();
            st["dpiLightOn"] = Flag(oldOption);
            if (Take("lightOffTime") is { } hp) st["highPerformanceTime"] = hp.DeepClone();
            st["lightOffWhileMoving"] = Flag(Take("unknownB3"));
            st["highPerformance"] = Flag(Take("unknownB5"));
            if (Take("unknownB9") is { } sm) st["sensorMode"] = sm.DeepClone();
            Take("unknownBB");
        }
        doc["version"] = ProfileDocument.CurrentVersion;
    }

    private static ProfileDocument Normalize(ProfileDocument? doc)
    {
        doc ??= new ProfileDocument();
        doc.Options ??= new AppOptions();
        doc.Profiles ??= [];
        doc.Macros ??= [];
        doc.Version = ProfileDocument.CurrentVersion;
        if (doc.Profiles.Count == 0) doc.Profiles.Add(new Profile());
        foreach (var p in doc.Profiles)
        {
            p.Apps ??= [];
            p.AppPaths ??= [];
            if (p.Settings is null) continue;
            if (p.Settings.Dpi is not { Length: MouseSettings.DpiSlots }) p.Settings.Dpi = new MouseSettings().Dpi;
            if (p.Settings.DpiColors is not { Length: MouseSettings.DpiSlots }) p.Settings.DpiColors = new RgbColor[MouseSettings.DpiSlots];
            if (p.Settings.Buttons is not { Length: MouseSettings.ButtonSlots }) p.Settings.Buttons = new ButtonAction[MouseSettings.ButtonSlots];
            if (p.Settings.Combos is not { Length: MouseSettings.ButtonSlots }) p.Settings.Combos = new KeyCombo?[MouseSettings.ButtonSlots];
            if (p.Settings.Macros is not { Length: MouseSettings.ButtonSlots }) p.Settings.Macros = new MacroRecord?[MouseSettings.ButtonSlots];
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
