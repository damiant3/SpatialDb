using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
////////////////
namespace Spark.Services;

/// <summary>
/// Manages runtime theme switching and persistence.
/// Themes are self-contained ResourceDictionaries swapped at the Application level.
/// </summary>
static class ThemeManager
{
    public static readonly string[] AvailableThemes = ["Dark", "Light"];

    static ResourceDictionary? s_current;
    static string s_currentName = "Dark";

    public static string CurrentTheme => s_currentName;

    /// <summary>
    /// Apply the saved theme (or default). Call once at startup before the window loads.
    /// </summary>
    public static void Initialize()
    {
        string saved = AppSettings.Load().Theme;
        Apply(saved);
    }

    /// <summary>
    /// Switch to a named theme. Persists the choice.
    /// </summary>
    public static void Apply(string themeName)
    {
        if (!AvailableThemes.Contains(themeName))
            themeName = "Dark";

        Uri uri = new($"/{themeName}Theme.xaml", UriKind.Relative);
        ResourceDictionary dict;
        try { dict = (ResourceDictionary)Application.LoadComponent(uri); }
        catch { return; }

        var merged = Application.Current.Resources.MergedDictionaries;
        if (s_current is not null)
            merged.Remove(s_current);

        merged.Insert(0, dict);
        s_current = dict;
        s_currentName = themeName;

        AppSettings settings = AppSettings.Load();
        settings.Theme = themeName;
        settings.Save();
    }
}

/// <summary>
/// Minimal user-level settings persisted at %AppData%/Spark/spark_settings.json.
/// </summary>
sealed class AppSettings
{
    static readonly string s_dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Spark");
    static readonly string s_path = Path.Combine(s_dir, "spark_settings.json");

    static readonly JsonSerializerOptions s_opts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "Dark";

    public static AppSettings Load()
    {
        if (!File.Exists(s_path)) return new AppSettings();
        try
        {
            string json = File.ReadAllText(s_path);
            return JsonSerializer.Deserialize<AppSettings>(json, s_opts) ?? new AppSettings();
        }
        catch { return new AppSettings(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(s_dir);
            File.WriteAllText(s_path, JsonSerializer.Serialize(this, s_opts));
        }
        catch { /* non-fatal */ }
    }
}
