using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace IndexCheck;

/// <summary>
/// Checks a listed release file the way TorpediaML does before it installs one. The file is only read, never run or
/// written to disk unpacked.
/// </summary>
internal static partial class ModZip
{
    // The limits TorpediaML applies when it unpacks a mod.
    private const long _maxExtractedBytes = 2L * 1024 * 1024 * 1024;

    private const int _maxEntries = 20000;

    private const int _maxTomlBytes = 1024 * 1024;

    /// <summary>
    /// Downloads the file of <paramref name="listed"/>, a release of the mod <paramref name="id"/>, and returns what is
    /// wrong with it.
    /// </summary>
    public static async Task<List<string>> Check(string id, Listed listed)
    {
        string file = Path.GetTempFileName();
        try
        {
            if (await Download(listed, file) is string problem)
            {
                return [problem];
            }
            using FileStream zip = File.OpenRead(file);
            return Inspect(zip, id, listed);
        }
        catch (HttpRequestException e)
        {
            return ["The file could not be downloaded: " + e.Message];
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Returns what is wrong with <paramref name="zip"/> as the file of <paramref name="listed"/>.
    /// </summary>
    internal static List<string> Inspect(Stream zip, string id, Listed listed)
    {
        if (zip.Length != listed.Size)
        {
            return [$"size is {listed.Size}, but the file has {zip.Length} bytes."];
        }
        string hash = Convert.ToHexStringLower(SHA256.HashData(zip));
        if (hash != listed.Sha256)
        {
            return [$"sha256 is {listed.Sha256}, but the hash of the file is {hash}."];
        }
        zip.Position = 0;
        try
        {
            using ZipArchive archive = new(zip, ZipArchiveMode.Read, leaveOpen: true);
            return Toml(archive) is string toml ? CheckToml(toml, id, listed.Version, listed.Requires ?? []) : ["mod.toml is larger than 1 MB."];
        }
        catch (InvalidDataException e)
        {
            return ["TorpediaML cannot install the file: " + e.Message];
        }
    }

    /// <summary>
    /// Returns what is wrong with <paramref name="toml"/> as the mod.toml of <paramref name="id"/> at
    /// <paramref name="version"/>, which is listed with <paramref name="requires"/>. Only what
    /// TorpediaML and the index rely on is checked, read line by line as TorpediaML reads it.
    /// </summary>
    internal static List<string> CheckToml(string toml, string id, string version, IReadOnlyList<string> requires)
    {
        string table = "";
        Dictionary<string, string> values = [];
        foreach (string line in toml.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.TrimStart().StartsWith('['))
            {
                Match header = TablePattern().Match(line);
                table = header.Success ? header.Groups[1].Value : "[";
                continue;
            }
            Match match = KeyPattern().Match(line);
            if (match.Success)
            {
                values.TryAdd($"{table}/{match.Groups[1].Value}", match.Groups[2].Value.Replace('\'', '"'));
            }
        }
        List<string> errors = [];
        string? found = values.GetValueOrDefault("/version")?.Trim('"');
        if (values.TryGetValue("torpediaml/mod_version_preview", out string? preview))
        {
            found += "-preview." + preview;
        }
        if (values.GetValueOrDefault("/id") != $"\"{id}\"")
        {
            errors.Add($"id in mod.toml must be \"{id}\".");
        }
        if (found != version)
        {
            errors.Add($"The version in mod.toml, with mod_version_preview for a preview, is {found ?? "missing"} and must be {version}.");
        }
        if (values.GetValueOrDefault("torpediaml/index") != "true")
        {
            errors.Add("mod.toml must have index = true in its [torpediaml] table.");
        }
        errors.AddRange(CheckRequires(toml, id, requires));
        return errors;
    }

    // Compared by what the game reads, so mod.toml may use any order and spacing.
    private static List<string> CheckRequires(string toml, string id, IReadOnlyList<string> requires)
    {
        // Without the text of multi-line strings, in which a line can look like a key or a table.
        string top = TextPattern().Replace(
            toml.ReplaceLineEndings("\n"), text => text.Value.StartsWith("\"\"\"") || text.Value.StartsWith("'''") ? "\"\"" : text.Value);
        if (AnyTablePattern().Match(top) is { Success: true } table)
        {
            top = top[..table.Index];
        }
        if (EscapedKeyPattern().IsMatch(top))
        {
            return ["A key in mod.toml must not hold a backslash."];
        }
        Match key = RequiresKeyPattern().Match(top);
        Match? array = key.Success ? RequiresPattern().Match(top, key.Index) : null;
        if (array?.Success == false)
        {
            return ["requires in mod.toml must be a list of one-line strings without escapes."];
        }
        List<string> errors = [];
        List<Requirement> wanted = Requirement.ReadAll(array?.Groups[1].Captures.Select(text => text.Value[1..^1]) ?? [], id, errors);
        if (errors.Count > 0)
        {
            return errors.ConvertAll(message => "requires in mod.toml: " + message);
        }
        return wanted.ToHashSet().SetEquals(Requirement.ReadAll(requires, id, []))
            ? []
            : [$"requires must be [{string.Join(", ", wanted.Select(required => $"\"{required}\""))}], as in mod.toml."];
    }

    private static async Task<string?> Download(Listed listed, string file)
    {
        using HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromMinutes(5) };
        HttpResponseMessage response = await http.GetAsync(listed.DownloadUrl, HttpCompletionOption.ResponseHeadersRead);
        try
        {
            // github.com redirects a release file to its download host, once. TorpediaML follows no other redirect.
            if ((int)response.StatusCode is >= 301 and <= 308 && response.Headers.Location is Uri location)
            {
                if (!location.IsAbsoluteUri || location.Scheme != Uri.UriSchemeHttps
                    || !location.Host.EndsWith(".githubusercontent.com", StringComparison.OrdinalIgnoreCase))
                {
                    return "The download is redirected. Has the repository been renamed? The download_url must use its current name.";
                }
                response.Dispose();
                response = await http.GetAsync(location, HttpCompletionOption.ResponseHeadersRead);
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return "There is no such release file.";
            }
            response.EnsureSuccessStatusCode();
            await using Stream source = await response.Content.ReadAsStreamAsync();
            await using FileStream target = File.Create(file);
            byte[] buffer = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                if (target.Length + read > Entry.MaxZipBytes)
                {
                    return "The file is larger than TorpediaML downloads.";
                }
                await target.WriteAsync(buffer.AsMemory(0, read));
            }
            return null;
        }
        finally
        {
            response.Dispose();
        }
    }

    /// <summary>
    /// Reads every file in the zip, as TorpediaML does when it unpacks one, and returns the text of mod.toml, or null when
    /// it is too large.
    /// </summary>
    private static string? Toml(ZipArchive archive)
    {
        if (archive.Entries.Count > _maxEntries)
        {
            throw new InvalidDataException("it holds too many files.");
        }
        // Zips written by Windows PowerShell separate folders with a backslash.
        string[] names = [.. archive.Entries.Select(entry => entry.FullName.Replace('\\', '/'))];
        string folder = ModFolder(names);
        MemoryStream? toml = null;
        long total = 0;
        byte[] buffer = new byte[81920];
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            if (name.EndsWith('/'))
            {
                continue;
            }
            if (name.StartsWith('/') || name.Contains(':') || name.Split('/').Contains(".."))
            {
                throw new InvalidDataException($"{name} points outside the mod folder.");
            }
            bool isToml = name[folder.Length..].Equals("mod.toml", StringComparison.OrdinalIgnoreCase);
            toml = isToml ? new MemoryStream() : toml;
            using Stream source = archive.Entries[i].Open();
            int read;
            // Counted as it is read, as the size a zip declares for an entry is not to be trusted.
            while ((read = source.Read(buffer)) > 0)
            {
                total += read;
                if (total > _maxExtractedBytes)
                {
                    throw new InvalidDataException("it unpacks to more than 2 GB.");
                }
                if (isToml)
                {
                    toml!.Write(buffer, 0, read);
                    if (toml.Length > _maxTomlBytes)
                    {
                        return null;
                    }
                }
            }
        }
        toml!.Position = 0;
        return new StreamReader(toml).ReadToEnd();
    }

    /// <summary>
    /// Returns "" when mod.toml is at the top of the zip, or "&lt;folder&gt;/" when every file is in that one folder with
    /// mod.toml directly in it. TorpediaML installs no other layout.
    /// </summary>
    private static string ModFolder(string[] names)
    {
        if (names.Contains("mod.toml", StringComparer.OrdinalIgnoreCase))
        {
            return "";
        }
        string folder = names.Length > 0 ? names[0].Split('/')[0] + "/" : "";
        if (folder.Length > 1
            && names.Contains(folder + "mod.toml", StringComparer.OrdinalIgnoreCase)
            && names.All(name => name.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
        {
            return folder;
        }
        throw new InvalidDataException("it has no mod.toml at its top level or in a single folder that holds all its files.");
    }

    [GeneratedRegex("""^\s*\[\s*([A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)*)\s*\]\s*(?:#.*)?$""")]
    private static partial Regex TablePattern();

    // A comment or a string of any kind, so that quotes inside one do not start another. A missing end is accepted, which
    // keeps a crafted file from making the match slow.
    [GeneratedRegex(""""#[^\n]*|"""(?:[^\\]|\\[\s\S])*?(?:"""+|\z)|'''[\s\S]*?(?:'''+|\z)|"(?>(?:[^"\\\n]|\\.)*)"?|'[^'\n]*'?"""")]
    private static partial Regex TextPattern();

    [GeneratedRegex(@"^[ \t]*\[", RegexOptions.Multiline)]
    private static partial Regex AnyTablePattern();

    [GeneratedRegex("""^[ \t]*"[^"\\\n]*\\.(?:[^"\\\n]|\\.)*"[ \t]*=""", RegexOptions.Multiline)]
    private static partial Regex EscapedKeyPattern();

    [GeneratedRegex("""^[ \t]*(?:requires|"requires"|'requires')[ \t]*=""", RegexOptions.Multiline)]
    private static partial Regex RequiresKeyPattern();

    // The array may span lines and hold comments. The atomic group keeps a crafted file from making the match slow.
    [GeneratedRegex("""\G[^=]*=\s*\[(?>[\s,]+|#[^\n]*|("[^"\\\n]*"|'[^'\n]*'))*\]""")]
    private static partial Regex RequiresPattern();

    [GeneratedRegex("""^\s*(id|version|mod_version_preview|index)\s*=\s*("[^"\\]*"|'[^']*'|[0-9]+|true|false)\s*(?:#.*)?$""")]
    private static partial Regex KeyPattern();
}
