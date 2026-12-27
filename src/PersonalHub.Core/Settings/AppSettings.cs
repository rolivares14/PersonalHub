using System.Text.Json.Serialization;

namespace PersonalHub.Core.Settings;

public enum AppThemePreference
{
    Dark,
    Light,
    System,
}

public sealed record AppSettings
{
    public AppThemePreference Theme { get; init; } = AppThemePreference.Dark;

    /// <summary>Shows made-up content so empty screens can be previewed.</summary>
    public bool ShowSampleData { get; init; }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class AppSettingsJsonContext : JsonSerializerContext;
