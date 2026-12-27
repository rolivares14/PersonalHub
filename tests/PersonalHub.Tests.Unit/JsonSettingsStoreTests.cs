using PersonalHub.Core.Settings;

namespace PersonalHub.Tests.Unit;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "PersonalHubTests", Guid.NewGuid().ToString("N"));

    private JsonSettingsStore Store => new(Path.Combine(_folder, "settings.json"));

    [Fact]
    public void Missing_file_gives_defaults() => Assert.Equal(AppThemePreference.Dark, Store.Load().Theme);

    [Fact]
    public void Saved_settings_survive_reopening()
    {
        Store.Save(new AppSettings { Theme = AppThemePreference.Light });
        Store.Save(new AppSettings { Theme = AppThemePreference.System });

        Assert.Equal(AppThemePreference.System, Store.Load().Theme);
        Assert.False(File.Exists(Store.FilePath + ".tmp"));
    }

    [Theory]
    [InlineData("{ broken")]
    [InlineData("{ \"Theme\": \"Purple\" }")]
    public void Unreadable_file_gives_defaults_and_is_kept(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Store.FilePath, content);

        Assert.Equal(new AppSettings(), Store.Load());
        Assert.Equal(content, File.ReadAllText(Store.FilePath + ".invalid"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }
}
