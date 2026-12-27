namespace PersonalHub.App;

/// <summary>Where the records are kept.</summary>
public sealed record DataFolder(string Path, bool IsUsual)
{
    /// <summary>Tests pass another folder with --data, or with PERSONALHUB_DATA_DIR, so they never touch the user's records.</summary>
    public static DataFolder From(string[] args)
    {
        var at = Array.IndexOf(args, "--data");
        var other = at >= 0 && at + 1 < args.Length ? args[at + 1] : Environment.GetEnvironmentVariable("PERSONALHUB_DATA_DIR");
        return string.IsNullOrWhiteSpace(other)
            ? new(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PersonalHub"), true)
            : new(System.IO.Path.GetFullPath(other), false);
    }
}
