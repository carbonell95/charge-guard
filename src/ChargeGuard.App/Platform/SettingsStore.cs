using System.Text.Json;
using System.Text.Json.Serialization;
using ChargeGuard.Core;

namespace ChargeGuard.App.Platform;

internal static class SettingsStore
{
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ChargeGuard");
    public static string FilePath => Path.Combine(Folder, "settings.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static ChargeSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<ChargeSettings>(File.ReadAllText(FilePath), Json);
                if (s is not null && s.Validate().Count == 0) return s;
                Log.Write("settings.json invalid, using defaults");
            }
        }
        catch (Exception e) { Log.Write("settings load failed: " + e.Message); }
        return new ChargeSettings();
    }

    public static void Save(ChargeSettings s)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(s, Json));
    }
}

internal static class Log
{
    private static readonly object Gate = new();
    public static string FilePath => Path.Combine(SettingsStore.Folder, "chargeguard.log");

    public static void Write(string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(SettingsStore.Folder);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1_000_000) fi.Delete();
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {line}{Environment.NewLine}");
            }
        }
        catch { /* logging must never crash the app */ }
    }
}
