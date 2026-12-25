namespace IndexCheck;

/// <summary>
/// Checks the entries in a checkout of the index.
/// </summary>
internal static class Checker
{
    /// <summary>
    /// Checks every entry under <paramref name="root"/> without the network and returns what is wrong, by path.
    /// </summary>
    public static List<(string Path, string Message)> CheckAll(string root)
    {
        List<(string, string)> errors = [];
        foreach ((string path, string file) in Files(root))
        {
            List<string> found = [];
            Read(path, file, found);
            errors.AddRange(found.Select(message => (path, message)));
        }
        return errors;
    }

    /// <summary>
    /// Checks every entry that differs between the checkouts <paramref name="before"/> and <paramref name="after"/>,
    /// downloading each release file that was not checked before, and returns what is wrong, by path. What needs a
    /// maintainer goes to <paramref name="notice"/>.
    /// </summary>
    public static async Task<List<(string Path, string Message)>> CheckChanges(
        string before,
        string after,
        Func<string, Task<RepoInfo?>> repo,
        Func<string, Listed, Task<List<string>>> checkFile,
        Action<string, string> notice)
    {
        List<(string, string)> errors = [];
        Dictionary<string, string> old = Files(before);
        Dictionary<string, string> now = Files(after);
        foreach (string path in old.Keys.Except(now.Keys))
        {
            notice(path, "The mod is removed from the index.");
        }
        foreach ((string path, string file) in now)
        {
            bool known = old.TryGetValue(path, out string? oldFile);
            if (known && File.ReadAllBytes(oldFile!).AsSpan().SequenceEqual(File.ReadAllBytes(file)))
            {
                continue;
            }
            List<string> found = [];
            Entry? entry = Read(path, file, found);
            if (entry is not null && found.Count == 0)
            {
                Change change = Change.Between(known ? Read(path, oldFile!, []) : null, entry);
                found.AddRange(change.Errors);
                found.AddRange(RepoInfo.Check(entry, await repo(entry.Repository)));
                foreach (string hold in change.Holds)
                {
                    notice(path, hold);
                }
                foreach (Listed listed in found.Count == 0 ? change.ToDownload : [])
                {
                    found.AddRange((await checkFile(entry.Id, listed)).Select(message => $"{listed.Version}: {message}"));
                }
            }
            errors.AddRange(found.Select(message => (path, message)));
        }
        return errors;
    }

    private static Entry? Read(string path, string file, List<string> errors)
    {
        if (new FileInfo(file).LinkTarget is not null)
        {
            errors.Add("The file is a link.");
            return null;
        }
        return Entry.Read(path, File.ReadAllBytes(file), errors);
    }

    // Every file under mods, by its path from the root with forward slashes. Anything there that is not an entry fails.
    private static Dictionary<string, string> Files(string root)
    {
        string mods = Path.Combine(root, "mods");
        return Directory.Exists(mods)
            ? Directory.EnumerateFiles(mods, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
                .ToDictionary(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            : [];
    }
}
