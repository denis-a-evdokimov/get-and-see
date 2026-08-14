using System.Text.Json;

namespace GetAndSee.Gui;

public sealed class SettingsStore
{
    public string Language { get; set; } = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en";
    public string LastDestination { get; set; } = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    public int ReadTimeoutSeconds { get; set; } = 30;
    public double WindowWidth { get; set; } = 1120;
    public double WindowHeight { get; set; } = 760;
    public string WindowState { get; set; } = "Normal";

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "get-and-see", "settings.json");

    public static SettingsStore Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<SettingsStore>(File.ReadAllText(FilePath)) ?? new SettingsStore()
                : new SettingsStore();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new SettingsStore();
        }
    }

    public void Save()
    {
        string? directory = Path.GetDirectoryName(FilePath);
        if (directory is not null)
        {
            Directory.CreateDirectory(directory);
        }

        string temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, FilePath, true);
    }
}
