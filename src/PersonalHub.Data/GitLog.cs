using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using PersonalHub.Core.Projects;

namespace PersonalHub.Data;

/// <summary>Lists recent commits in a local repository. It only ever reads.</summary>
public static class GitLog
{
    private const int Limit = 50;
    private const char Separator = '\u001f';

    /// <summary>Returns the newest commits first, or a message that says why they could not be read.</summary>
    public static async Task<(IReadOnlyList<GitCommit> Commits, string? Problem)> ReadAsync(Project project)
    {
        if (project.RepositoryFolder.Length == 0) return ([], null);
        if (!Directory.Exists(project.RepositoryFolder)) return ([], $"The folder {project.RepositoryFolder} does not exist.");

        var start = new ProcessStartInfo("git")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var argument in (string[])["--no-pager", "-C", project.RepositoryFolder, "log", $"--max-count={Limit}",
            "--date=short", "--encoding=UTF-8", $"--pretty=format:%h{Separator}%ad{Separator}%s"])
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var git = Process.Start(start)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                var output = git.StandardOutput.ReadToEndAsync(timeout.Token);
                var error = git.StandardError.ReadToEndAsync(timeout.Token);
                await git.WaitForExitAsync(timeout.Token);
                var message = (await error).Trim();
                return git.ExitCode == 0 ? (Parse(await output, project.Id), null)
                    : message.Contains("does not have any commits") ? ([], null)
                    : ([], $"Git could not read {project.RepositoryFolder}. {message}");
            }
            catch (OperationCanceledException)
            {
                git.Kill(entireProcessTree: true);
                return ([], $"Git took too long to read {project.RepositoryFolder}.");
            }
        }
        catch (Win32Exception)
        {
            return ([], "Git is not installed, or Windows cannot find it.");
        }
    }

    private static List<GitCommit> Parse(string log, Guid projectId) =>
        log.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split(Separator, 3))
            .Where(parts => parts.Length == 3)
            .Select(parts => new GitCommit(
                DateOnly.ParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture), projectId, parts[2], parts[0]))
            .ToList();
}
