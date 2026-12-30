using System.Text.RegularExpressions;

namespace IndexCheck;

/// <summary>
/// A mod that a version needs, from <see cref="Lower"/> on and below <see cref="Upper"/>, each null when the range is open
/// there. It is written and judged by the game's own rules for requires in mod.toml.
/// </summary>
internal sealed partial record Requirement(string Id, Version? Lower, Version? Upper)
{
    /// <summary>
    /// Reads the requires list of the mod <paramref name="modId"/> and adds what the game refuses in it to
    /// <paramref name="errors"/>.
    /// </summary>
    public static List<Requirement> ReadAll(IEnumerable<string> texts, string modId, List<string> errors)
    {
        List<Requirement> all = [];
        foreach (string text in texts)
        {
            Match match = Pattern().Match(text);
            if (!match.Success)
            {
                errors.Add($"\"{text}\" must read \"id\", \"id >= X.Y.Z\", \"id < X.Y.Z\" or \"id >= X.Y.Z < X.Y.Z\".");
                continue;
            }
            Requirement required = new(match.Groups[1].Value, Bound(match.Groups[2]), Bound(match.Groups[3]));
            if (required.Lower >= required.Upper && required.Upper is not null)
            {
                errors.Add($"No version fits \"{text}\".");
            }
            else if (required.Id == "core")
            {
                errors.Add("core is the game itself. Use required_game_version in mod.toml.");
            }
            else if (required.Id == modId)
            {
                errors.Add("The mod requires itself.");
            }
            else if (all.Any(other => other.Id == required.Id))
            {
                errors.Add($"{required.Id} is listed more than once.");
            }
            else
            {
                all.Add(required);
            }
        }
        return all;

        static Version? Bound(Group group) => group.Success ? Version.Parse(group.Value) : null;
    }

    /// <summary>
    /// True when the listed <paramref name="version"/> is in the range. A preview counts as the version it leads to, as the
    /// game knows only that version of it.
    /// </summary>
    public bool Accepts(string version)
    {
        Version number = Version.Parse(version.Split('-')[0]);
        return (Lower is null || number >= Lower) && (Upper is null || number < Upper);
    }

    public override string ToString() => Id + (Lower is null ? "" : $" >= {Lower}") + (Upper is null ? "" : $" < {Upper}");

    private const string _version = @"((?:0|[1-9][0-9]{0,8})(?:\.(?:0|[1-9][0-9]{0,8})){2})";

    [GeneratedRegex(@"\A\s*([a-z][a-z0-9._-]{2,63})(?:\s*>=\s*" + _version + @")?(?:\s*<\s*" + _version + @")?\s*\z")]
    private static partial Regex Pattern();
}
