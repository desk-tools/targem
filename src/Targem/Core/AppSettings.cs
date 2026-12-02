using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Targem.Core;

public enum ThemePreference { System, Light, Dark }

public sealed class EngineConfig
{
    /// <summary>Participates in automatic fallback when the primary engine fails.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>API key, DPAPI-protected (base64). Never stored in plain text.</summary>
    public string? ProtectedKey { get; set; }

    public string? Region { get; set; }
    public string? Endpoint { get; set; }
    public string? Email { get; set; }

    [JsonIgnore]
    public string? ApiKey
    {
        get => Secrets.Unprotect(ProtectedKey);
        set => ProtectedKey = Secrets.Protect(value);
    }

    public EngineConfig Clone() => (EngineConfig)MemberwiseClone();
}

public sealed class AppSettings
{
    public string Hotkey { get; set; } = "Ctrl+Alt+T";
    public string ClipboardHotkey { get; set; } = "";

    public string SourceLanguage { get; set; } = Languages.Auto;
    public string TargetLanguage { get; set; } = "he";
    /// <summary>When the text is already in the target language, translate it to <see cref="ReverseLanguage"/>.</summary>
    public bool ReverseWhenSameLanguage { get; set; } = true;
    public string ReverseLanguage { get; set; } = "en";

    public string PrimaryEngine { get; set; } = "google-free";
    public bool UseFallback { get; set; } = true;
    public bool ProtectTechnicalTerms { get; set; } = true;

    public bool StartWithWindows { get; set; } = true;
    public bool CloseOnFocusLoss { get; set; } = true;
    public bool ShowSourceText { get; set; }
    public ThemePreference Theme { get; set; } = ThemePreference.System;

    public double PopupWidth { get; set; } = 560;
    public double PopupMaxHeight { get; set; } = 600;
    public double FontSize { get; set; } = 15;

    public bool FirstRunDone { get; set; }

    public Dictionary<string, EngineConfig> Engines { get; set; } = new();

    public EngineConfig Engine(string id)
    {
        if (!Engines.TryGetValue(id, out var cfg))
        {
            cfg = new EngineConfig();
            Engines[id] = cfg;
        }
        return cfg;
    }

    public AppSettings Clone()
    {
        var copy = (AppSettings)MemberwiseClone();
        copy.Engines = Engines.ToDictionary(kv => kv.Key, kv => kv.Value.Clone());
        return copy;
    }
}

public static class SettingsStore
{
    public static string Folder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Targem");

    public static string FilePath => Path.Combine(Folder, "settings.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json);
                if (s is not null) return Sanitize(s);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Failed to load settings, using defaults", ex);
            TryBackupBrokenFile();
        }
        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    private static AppSettings Sanitize(AppSettings s)
    {
        s.Engines ??= new();
        s.PopupWidth = Math.Clamp(s.PopupWidth, 360, 1600);
        s.PopupMaxHeight = Math.Clamp(s.PopupMaxHeight, 200, 2000);
        s.FontSize = Math.Clamp(s.FontSize, 10, 32);
        if (string.IsNullOrWhiteSpace(s.TargetLanguage)) s.TargetLanguage = "he";
        if (string.IsNullOrWhiteSpace(s.SourceLanguage)) s.SourceLanguage = Languages.Auto;
        if (string.IsNullOrWhiteSpace(s.ReverseLanguage)) s.ReverseLanguage = "en";
        return s;
    }

    private static void TryBackupBrokenFile()
    {
        try { File.Copy(FilePath, FilePath + ".broken", overwrite: true); } catch { /* best effort */ }
    }
}
