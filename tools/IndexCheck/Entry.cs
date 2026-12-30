using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace IndexCheck;

/// <summary>
/// One release of a mod, as listed in its entry. <see cref="Requires"/> holds the mods it needs, as in its mod.toml.
/// </summary>
internal sealed record Listed(string Version, string DownloadUrl, string Sha256, long Size, bool Yanked = false, IReadOnlyList<string>? Requires = null);

/// <summary>
/// Pages about a mod, for people to open. Nothing is downloaded from them. A mod without a homepage of its own has its
/// repository as its homepage.
/// </summary>
internal sealed record Links(string? Homepage = null, string? Forum = null, string? BugTracker = null);

/// <summary>
/// A mod's entry, the file mods/&lt;first letter of id&gt;/&lt;id&gt;.json.
/// </summary>
internal sealed partial record Entry(
    int SpecVersion, string Id, string Name, string Description, string Repository, long RepositoryId, IReadOnlyList<Listed> Versions, Links? Links = null)
{
    // The size limit TorpediaML applies to a mod download.
    public const long MaxZipBytes = 512L * 1024 * 1024;

    private const int _specVersion = 1;

    private const int _maxEntryBytes = 1024 * 1024;

    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
    };

    public static string PathOf(string id) => $"mods/{id[0]}/{id}.json";

    /// <summary>
    /// Reads the entry at <paramref name="path"/>, relative to the repository root with forward slashes, and adds what is
    /// wrong with it to <paramref name="errors"/>. Returns null when it cannot be read as an entry at all.
    /// </summary>
    public static Entry? Read(string path, byte[] json, List<string> errors)
    {
        if (json.Length > _maxEntryBytes)
        {
            errors.Add("The file is larger than 1 MB.");
            return null;
        }
        Entry? entry;
        try
        {
            entry = JsonSerializer.Deserialize<Entry>(json, _json);
        }
        catch (JsonException e)
        {
            errors.Add("The file is not a valid entry: " + e.Message);
            return null;
        }
        if (entry is null || entry.Versions.Any(listed => listed is null || listed.Requires?.Any(text => text is null) == true))
        {
            errors.Add("The file is not a valid entry: it holds null.");
            return null;
        }
        entry.Validate(path, errors);
        return entry;
    }

    private void Validate(string path, List<string> errors)
    {
        if (SpecVersion != _specVersion)
        {
            errors.Add($"spec_version must be {_specVersion}.");
        }
        if (!IdPattern().IsMatch(Id) || Id == "core" || DevicePattern().IsMatch(Id))
        {
            errors.Add($"id \"{Id}\" is not allowed: 3 to 64 of a-z, 0-9, dot, dash and underscore, starting with a letter, and not a name reserved by the game or Windows.");
        }
        else if (path != PathOf(Id))
        {
            errors.Add($"The entry of {Id} must be the file {PathOf(Id)}.");
        }
        Text("name", Name, 100);
        Text("description", Description, 500);
        if (!RepositoryPattern().IsMatch(Repository))
        {
            errors.Add("repository must be exactly https://github.com/<owner>/<repo>.");
        }
        Link("homepage", Links?.Homepage);
        Link("forum", Links?.Forum);
        Link("bug_tracker", Links?.BugTracker);
        if (Versions.Count == 0)
        {
            errors.Add("versions must list at least one version.");
        }
        foreach (string twice in Versions.GroupBy(listed => listed.Version).Where(group => group.Count() > 1).Select(group => group.Key))
        {
            errors.Add($"Version {twice} is listed more than once.");
        }
        foreach (Listed listed in Versions)
        {
            if (!VersionPattern().IsMatch(listed.Version))
            {
                errors.Add($"Version \"{listed.Version}\" must be MAJOR.MINOR.PATCH or MAJOR.MINOR.PATCH-preview.N.");
            }
            if (!listed.DownloadUrl.StartsWith(Repository, StringComparison.Ordinal) || !DownloadPattern().IsMatch(listed.DownloadUrl[Repository.Length..]))
            {
                errors.Add($"The download_url of {listed.Version} must be {Repository}/releases/download/<tag>/<file>.zip.");
            }
            if (!HashPattern().IsMatch(listed.Sha256))
            {
                errors.Add($"The sha256 of {listed.Version} must be 64 lowercase hexadecimal digits.");
            }
            if (listed.Size is <= 0 or > MaxZipBytes)
            {
                errors.Add($"The size of {listed.Version} must be the zip's size in bytes, at most {MaxZipBytes}.");
            }
            List<string> wrong = [];
            List<Requirement> required = Requirement.ReadAll(listed.Requires ?? [], Id, wrong);
            // One exact text for each range, so that TorpediaML can pass it to the game's own parser.
            if (wrong.Count == 0)
            {
                wrong.AddRange((listed.Requires ?? []).Zip(required)
                    .Where(pair => pair.First != pair.Second.ToString())
                    .Select(pair => $"\"{pair.First}\" must be written \"{pair.Second}\"."));
            }
            errors.AddRange(wrong.Select(message => $"requires of {listed.Version}: {message}"));
        }

        void Text(string key, string value, int max)
        {
            if (string.IsNullOrWhiteSpace(value) || value.Length > max || value.Any(char.IsControl))
            {
                errors.Add($"{key} must be 1 to {max} characters on one line.");
            }
        }

        void Link(string key, string? value)
        {
            if (value is not null && (value.Length > 500 || !LinkPattern().IsMatch(value)))
            {
                errors.Add($"{key} in links must be an https:// address of at most 500 characters.");
            }
        }
    }

    // The game's own rule for a mod id.
    [GeneratedRegex(@"\A[a-z][a-z0-9._-]{2,63}\z")]
    private static partial Regex IdPattern();

    // Windows reserves these names with any extension, so a file named after one cannot be checked out there.
    [GeneratedRegex(@"\A(?:con|prn|aux|nul|com[0-9]|lpt[0-9])(?:\.|\z)")]
    private static partial Regex DevicePattern();

    [GeneratedRegex(@"\Ahttps://github\.com/[A-Za-z0-9][A-Za-z0-9-]{0,38}/(?!\.{1,2}\z)[A-Za-z0-9._-]{1,100}\z")]
    private static partial Regex RepositoryPattern();

    // The host ends at the first slash, so an address cannot pose as another site with a user name, as in
    // https://github.com@example.com.
    [GeneratedRegex(@"\Ahttps://[A-Za-z0-9-]+(?:\.[A-Za-z0-9-]+)+(?:/[A-Za-z0-9._~:/?#\[\]@!$&'()*+,;=%-]*)?\z")]
    private static partial Regex LinkPattern();

    // Nine digits keep each number within what TorpediaML reads.
    [GeneratedRegex(@"\A(?:0|[1-9][0-9]{0,8})\.(?:0|[1-9][0-9]{0,8})\.(?:0|[1-9][0-9]{0,8})(?:-preview\.(?:0|[1-9][0-9]{0,8}))?\z")]
    private static partial Regex VersionPattern();

    // The same rule as in TorpediaML, which refuses any other address. The tag may hold slashes.
    [GeneratedRegex(@"\A/releases/download/(?:(?!\.{1,2}/)[A-Za-z0-9._+@-]+/)+[A-Za-z0-9._+@-]+\.zip\z")]
    private static partial Regex DownloadPattern();

    [GeneratedRegex(@"\A[0-9a-f]{64}\z")]
    private static partial Regex HashPattern();
}
