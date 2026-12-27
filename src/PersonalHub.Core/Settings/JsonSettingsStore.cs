using System.Text.Json;

namespace PersonalHub.Core.Settings;

/// <summary>Keeps app preferences in one JSON file. Workspace data does not belong here.</summary>
public sealed class JsonSettingsStore(string filePath)
{
    public string FilePath { get; } = filePath;

    /// <summary>Returns defaults when the file is missing. An unreadable file is kept as *.invalid.</summary>
    public AppSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            return new AppSettings();
        }

        try
        {
            var settings = JsonSerializer.Deserialize(File.ReadAllText(FilePath), AppSettingsJsonContext.Default.AppSettings);
            return settings is not null && Enum.IsDefined(settings.Theme) ? settings : new AppSettings();
        }
        catch (JsonException)
        {
            File.Copy(FilePath, FilePath + ".invalid", overwrite: true);
            return new AppSettings();
        }
    }

    /// <summary>Writes to a temporary file first so an interrupted save cannot damage the current one.</summary>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath))!);
        var temporary = FilePath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(settings, AppSettingsJsonContext.Default.AppSettings));
        File.Move(temporary, FilePath, overwrite: true);
    }
}
