namespace IndexCheck;

/// <summary>
/// What a pull request does to one entry. <see cref="Errors"/> are never allowed. <see cref="Holds"/> are allowed, but
/// need a maintainer. <see cref="ToDownload"/> are the versions whose file has not been checked before.
/// </summary>
internal sealed record Change(IReadOnlyList<string> Errors, IReadOnlyList<string> Holds, IReadOnlyList<Listed> ToDownload)
{
    /// <summary>
    /// Compares the entry before, null for a new mod, with the entry after.
    /// </summary>
    public static Change Between(Entry? before, Entry after)
    {
        List<string> errors = [];
        List<string> holds = [];
        List<Listed> download = [];
        if (before is not null && before.RepoId != after.RepoId)
        {
            holds.Add($"The mod moves from {before.Repo} to another repository, {after.Repo}.");
        }
        foreach (Listed old in before?.Versions ?? [])
        {
            if (after.Versions.FirstOrDefault(listed => listed.Version == old.Version) is not Listed now)
            {
                holds.Add($"Version {old.Version} is removed.");
                continue;
            }
            // The url may change with the repository, as the hash still names the same file.
            if (now.Sha256 != old.Sha256 || now.Size != old.Size)
            {
                errors.Add($"Version {old.Version} is already listed with another file. Release a new version instead.");
            }
            if (old.Yanked && !now.Yanked)
            {
                holds.Add($"Version {old.Version} is no longer yanked.");
            }
        }
        foreach (Listed listed in after.Versions)
        {
            if (before?.Versions.Any(old => (old.Version, old.Url, old.Sha256, old.Size) == (listed.Version, listed.Url, listed.Sha256, listed.Size)) != true)
            {
                download.Add(listed);
            }
        }
        return new Change(errors, holds, download);
    }
}
