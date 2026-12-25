using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace IndexCheck.Tests;

/// <summary>
/// A valid entry and zip for the tests to change.
/// </summary>
internal static class Sample
{
    public const string Repo = "https://github.com/owner/repo";

    public const string Path = "mods/b/botany.json";

    public const string Hash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    public const string Toml = "id = \"botany\"\nversion = \"0.2.0\"\n[torpediaml]\nindex = true\n";

    public static RepoInfo Info { get; } = new(Repo, 7, 100, true, []);

    public static string Version(string version, string repo = Repo, string hash = Hash, string more = "") =>
        $$"""{ "version": "{{version}}", "download_url": "{{repo}}/releases/download/{{version}}/mod.zip", "sha256": "{{hash}}", "size": 3{{more}} }""";

    public static string Json(string[] versions, string id = "botany", string repo = Repo, long repoId = 7) =>
        $$"""{ "spec_version": 1, "id": "{{id}}", "name": "Botany", "description": "Plants.", "repository": "{{repo}}", "repository_id": {{repoId}}, "versions": [{{string.Join(", ", versions)}}] }""";

    public static Entry Entry(string[] versions, string repo = Repo, long repoId = 7) =>
        Read(Json(versions, repo: repo, repoId: repoId), out List<string> errors) is Entry entry && errors.Count == 0
            ? entry
            : throw new InvalidOperationException(string.Join(' ', errors));

    public static Entry? Read(string json, out List<string> errors, string path = Path)
    {
        errors = [];
        return IndexCheck.Entry.Read(path, Encoding.UTF8.GetBytes(json), errors);
    }

    /// <summary>
    /// A zip of the given files, and the listing of version 0.2.0 that matches it.
    /// </summary>
    public static (MemoryStream Zip, Listed Listed) Zip(params (string Name, string Text)[] files)
    {
        MemoryStream zip = new();
        using (ZipArchive archive = new(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string text) in files)
            {
                using StreamWriter writer = new(archive.CreateEntry(name).Open());
                writer.Write(text);
            }
        }
        zip.Position = 0;
        Listed listed = new("0.2.0", Repo + "/releases/download/0.2.0/mod.zip", Convert.ToHexStringLower(SHA256.HashData(zip)), zip.Length);
        zip.Position = 0;
        return (zip, listed);
    }
}
