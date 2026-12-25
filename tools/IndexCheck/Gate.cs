using System.Text.RegularExpressions;

namespace IndexCheck;

/// <summary>
/// Decides whether a pull request that passed the check merges by itself. The check ran the workflow and the code of the
/// pull request, so its result counts only when the pull request changes one entry and nothing else.
/// </summary>
internal static partial class Gate
{
    /// <summary>
    /// Returns why the pull request needs a maintainer, or nothing when it merges by itself.
    /// </summary>
    /// <param name="files">The files the pull request changes.</param>
    /// <param name="read">Reads a file at the pull request's newest commit, or on main now.</param>
    /// <param name="repo">Looks up a repository on GitHub.</param>
    public static async Task<List<string>> Holds(
        PullRequest pull,
        IReadOnlyList<(string Path, string Status)> files,
        Func<string, bool, Task<byte[]?>> read,
        Func<string, Task<RepoInfo?>> repo)
    {
        if (files.Count != 1 || files[0].Status is not ("added" or "modified") || !EntryPattern().IsMatch(files[0].Path))
        {
            return ["It changes something other than one mod's entry."];
        }
        string path = files[0].Path;
        List<string> holds = [];
        if (await read(path, false) is not byte[] headJson || Entry.Read(path, headJson, holds) is not Entry after || holds.Count > 0)
        {
            return ["The entry is not valid.", .. holds];
        }
        // Compared with main as it is now, which may have moved on since the check.
        Entry? before = null;
        if (await read(path, true) is byte[] mainJson && (before = Entry.Read(path, mainJson, holds)) is null)
        {
            return ["The entry on main is not valid.", .. holds];
        }
        Change change = Change.Between(before, after);
        holds.AddRange(change.Errors);
        holds.AddRange(change.Holds);
        RepoInfo? info = await repo(after.Repository);
        holds.AddRange(RepoInfo.Check(after, info));
        if (info?.ControlledBy(pull.UserId, pull.Login) != true)
        {
            holds.Add($"{pull.Login} is not shown to control {after.Repository}. Add the topic {RepoInfo.TopicOf(pull.Login)} to that repository, then close and reopen this pull request.");
        }
        return holds;
    }

    [GeneratedRegex(@"\Amods/[a-z]/[a-z0-9._-]+\.json\z")]
    private static partial Regex EntryPattern();
}
