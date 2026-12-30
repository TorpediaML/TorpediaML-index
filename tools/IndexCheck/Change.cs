namespace IndexCheck;

/// <summary>
/// What a pull request does to one entry. <see cref="Errors"/> are never allowed. <see cref="Holds"/> are allowed, but
/// need a maintainer. <see cref="ToDownload"/> are the versions whose file has not been checked against what
/// is listed.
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
        if (before is not null && before.RepositoryId != after.RepositoryId)
        {
            holds.Add($"The mod moves from {before.Repository} to another repository, {after.Repository}.");
        }
        foreach (Listed old in before?.Versions ?? [])
        {
            if (after.Versions.FirstOrDefault(listed => listed.Version == old.Version) is not Listed now)
            {
                holds.Add($"Version {old.Version} is removed.");
                continue;
            }
            // The download_url may change with the repository, as the hash still names the same file.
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
            if (before?.Versions.Any(old => (old.Version, old.DownloadUrl, old.Sha256, old.Size) == (listed.Version, listed.DownloadUrl, listed.Sha256, listed.Size)
                && (old.Requires ?? []).SequenceEqual(listed.Requires ?? [])) != true)
            {
                download.Add(listed);
            }
        }
        return new Change(errors, holds, download);
    }
}
