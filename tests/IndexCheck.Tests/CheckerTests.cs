namespace IndexCheck.Tests;

public sealed class CheckerTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("index-").FullName;

    private string Before => Path.Combine(_folder, "before");

    private string After => Path.Combine(_folder, "after");

    public CheckerTests()
    {
        Directory.CreateDirectory(Before);
        Directory.CreateDirectory(After);
    }

    public void Dispose() => Directory.Delete(_folder, true);

    [Test]
    public async Task CheckChanges_downloads_only_versions_that_were_not_listed_before()
    {
        Write(Before, Sample.Path, Sample.Json([Sample.Version("0.1.0")]));
        Write(After, Sample.Path, Sample.Json([Sample.Version("0.1.0", more: ", \"yanked\": true"), Sample.Version("0.2.0")]));
        Write(Before, "mods/f/fisheries.json", "not checked, as it is unchanged");
        Write(After, "mods/f/fisheries.json", "not checked, as it is unchanged");

        (List<(string Path, string Message)> errors, List<string> downloaded, List<string> notices) = await Changes("the file is bad");

        await Assert.That(downloaded).IsEquivalentTo(["0.2.0"]);
        await Assert.That(errors).IsEquivalentTo([(Sample.Path, "0.2.0: the file is bad")]);
        await Assert.That(notices).IsEmpty();
    }

    [Test]
    public async Task CheckChanges_refuses_a_listed_version_with_another_file()
    {
        Write(Before, Sample.Path, Sample.Json([Sample.Version("0.1.0")]));
        Write(After, Sample.Path, Sample.Json([Sample.Version("0.1.0", hash: Sample.Hash.Replace('b', 'c'))]));

        (List<(string Path, string Message)> errors, List<string> downloaded, _) = await Changes();

        await Assert.That(errors.Single().Message).StartsWith("Version 0.1.0 is already listed with another file");
        await Assert.That(downloaded).IsEmpty();
    }

    [Test]
    public async Task CheckChanges_reports_a_removed_mod_as_a_notice()
    {
        Write(Before, Sample.Path, Sample.Json([Sample.Version("0.1.0")]));

        (List<(string Path, string Message)> errors, _, List<string> notices) = await Changes();

        await Assert.That(errors).IsEmpty();
        await Assert.That(notices).IsEquivalentTo([Sample.Path]);
    }

    [Test]
    public async Task CheckChanges_names_the_right_repository_id()
    {
        Write(After, Sample.Path, Sample.Json([Sample.Version("0.1.0")], repoId: 1));

        (List<(string Path, string Message)> errors, _, _) = await Changes();

        await Assert.That(errors.Single().Message).StartsWith("repository_id must be 7");
    }

    [Test]
    public async Task CheckAll_refuses_a_file_under_mods_that_is_not_an_entry()
    {
        Write(After, Sample.Path, Sample.Json([Sample.Version("0.1.0")]));
        await Assert.That(Checker.CheckAll(After)).IsEmpty();

        Write(After, "mods/b/.hidden", "text");

        await Assert.That(Checker.CheckAll(After).Select(error => error.Path)).IsEquivalentTo(["mods/b/.hidden"]);
    }

    private async Task<(List<(string Path, string Message)> Errors, List<string> Downloaded, List<string> Notices)> Changes(params string[] fileErrors)
    {
        List<string> downloaded = [];
        List<string> notices = [];
        List<(string, string)> errors = await Checker.CheckChanges(
            Before,
            After,
            _ => Task.FromResult<RepoInfo?>(Sample.Info),
            (_, listed) =>
            {
                downloaded.Add(listed.Version);
                return Task.FromResult(fileErrors.ToList());
            },
            (path, _) => notices.Add(path));
        return (errors, downloaded, notices);
    }

    private static void Write(string root, string path, string text)
    {
        string file = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }
}
