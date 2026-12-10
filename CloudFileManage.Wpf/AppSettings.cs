using System.IO;
using System.Text.Json;

namespace CloudFileManage.Wpf;

/// <summary>What the window remembers between runs, kept in %LOCALAPPDATA%\CloudFileManage\settings.json.</summary>
public sealed class AppSettings
{
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CloudFileManage");

    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    public string? CloudFolder { get; set; }
    public string? MirrorFolder { get; set; }
    public bool FreeAfterCopy { get; set; } = true;
    public bool SizeOnly { get; set; }
    public bool Delete { get; set; }
    public int MaxDelete { get; set; } = 50;
    public string Pattern { get; set; } = "";
    public bool CapDownload { get; set; } = true;
    public double MaxDownloadGb { get; set; } = 5;
    public string Limit { get; set; } = "";
    public double MinFreeGb { get; set; } = 1;

    public static AppSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The usual iCloud Photos folder, else iCloud Drive, else nothing.</summary>
    public static string? DefaultCloudFolder()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] candidates =
        [
            Path.Combine(profile, "Pictures", "iCloud Photos", "Photos"),
            Path.Combine(profile, "iCloudDrive"),
        ];
        return candidates.FirstOrDefault(Directory.Exists);
    }
}
