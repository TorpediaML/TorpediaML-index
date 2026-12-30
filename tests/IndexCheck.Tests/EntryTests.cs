namespace IndexCheck.Tests;

public sealed class EntryTests
{
    [Test]
    public async Task Read_accepts_a_valid_entry()
    {
        Entry? entry = Sample.Read(Sample.Json([Sample.Version("0.1.0", more: ", \"yanked\": true"), Sample.Version("0.2.0-preview.1")]), out List<string> errors);

        await Assert.That(errors).IsEmpty();
        await Assert.That(entry!.Versions.Select(listed => (listed.Version, listed.Yanked))).IsEquivalentTo([("0.1.0", true), ("0.2.0-preview.1", false)]);
    }

    [Test]
    [Arguments("\"spec_version\": 1", "\"spec_version\": 2")]
    [Arguments("\"name\": \"Botany\"", "\"name\": \" \"")]
    [Arguments("\"name\": \"Botany\"", "\"name\": \"Bot\\nany\"")]
    [Arguments("\"name\": \"Botany\"", "\"name\": null")]
    [Arguments("\"name\": \"Botany\", ", "")]
    [Arguments("\"name\": \"Botany\"", "\"name\": \"Botany\", \"name\": \"Other\"")]
    [Arguments("\"name\": \"Botany\"", "\"name\": \"Botany\", \"nmae\": \"Botany\"")]
    [Arguments("\"repository_id\": 7, ", "")]
    [Arguments("\"repository\": \"https://github.com/owner/repo\"", "\"repository\": \"https://github.com/owner/repo/\"")]
    [Arguments("\"repository\": \"https://github.com/owner/repo\"", "\"repository\": \"https://example.com/owner/repo\"")]
    [Arguments("\"version\": \"0.2.0\"", "\"version\": \"v0.2.0\"")]
    [Arguments("\"version\": \"0.2.0\"", "\"version\": \"0.02.0\"")]
    [Arguments("\"version\": \"0.2.0\"", "\"version\": \"0.2.0-beta\"")]
    [Arguments("\"version\": \"0.2.0\"", "\"version\": \"0.2.99999999999\"")]
    [Arguments("ba7816bf", "BA7816BF")]
    [Arguments("\"size\": 3", "\"size\": 0")]
    [Arguments("\"size\": 3", "\"size\": 536870913")]
    [Arguments("owner/repo/releases/download/0.2.0/mod.zip", "owner/other/releases/download/0.2.0/mod.zip")]
    [Arguments("owner/repo/releases/download/0.2.0/mod.zip", "owner/repo-evil/releases/download/0.2.0/mod.zip")]
    [Arguments("download/0.2.0/mod.zip", "download/../../../other/mod.zip")]
    [Arguments("download/0.2.0/mod.zip", "download/%2e%2e/mod.zip")]
    [Arguments("download/0.2.0/mod.zip", "download/0.2.0/mod.zip?x=1")]
    [Arguments("download/0.2.0/mod.zip", "download/0.2.0/mod.exe")]
    [Arguments("\"versions\": [", "\"versions\": [null, ")]
    public async Task Read_refuses_a_wrong_value(string valid, string wrong)
    {
        string json = Sample.Json([Sample.Version("0.2.0")]);
        await Assert.That(json).Contains(valid);

        Sample.Read(json.Replace(valid, wrong), out List<string> errors);

        await Assert.That(errors).IsNotEmpty();
    }

    [Test]
    [Arguments("{}", true)]
    [Arguments("{ \"homepage\": \"https://example.com\" }", true)]
    [Arguments("{ \"homepage\": \"https://example.com/echo\", \"forum\": \"https://forum.example.com/t?id=1#post-2\", \"bug_tracker\": \"https://github.com/owner/repo/issues\" }", true)]
    [Arguments("{ \"homepage\": \"http://example.com/\" }", false)]
    [Arguments("{ \"forum\": \"javascript:alert(1)\" }", false)]
    [Arguments("{ \"forum\": \"https://github.com@example.com/\" }", false)]
    [Arguments("{ \"bug_tracker\": \"https://example.com/a b\" }", false)]
    [Arguments("{ \"bug_tracker\": \"\" }", false)]
    [Arguments("{ \"bugtracker\": \"https://example.com/\" }", false)]
    public async Task Read_accepts_only_known_links_to_https_addresses(string links, bool accepted)
    {
        Sample.Read(Sample.Json([Sample.Version("0.2.0")]).Replace("\"versions\"", $"\"links\": {links}, \"versions\""), out List<string> errors);

        await Assert.That(errors.Count == 0).IsEqualTo(accepted);
    }

    [Test]
    [Arguments("[]", true)]
    [Arguments("[\"soil\", \"water >= 0.1.0\", \"air < 1.0.0\", \"sun-light >= 0.1.0 < 0.2.0\"]", true)]
    [Arguments("[\"soil>=0.1.0<0.2.0\"]", false)]
    [Arguments("[\" soil\"]", false)]
    [Arguments("[\"soil \"]", false)]
    [Arguments("[\"soil  >= 0.1.0\"]", false)]
    [Arguments("[\"soil >=\\n0.1.0\"]", false)]
    [Arguments("[\"soil = 0.1.0\"]", false)]
    [Arguments("[\"soil > 0.1.0\"]", false)]
    [Arguments("[\"soil <= 0.1.0\"]", false)]
    [Arguments("[\"soil < 0.2.0 >= 0.1.0\"]", false)]
    [Arguments("[\"soil >= 0.1\"]", false)]
    [Arguments("[\"soil >= 0.1.0-preview.1\"]", false)]
    [Arguments("[\"soil >= 0.01.0\"]", false)]
    [Arguments("[\"soil >= 0.2.0 < 0.2.0\"]", false)]
    [Arguments("[\"Soil\"]", false)]
    [Arguments("[\"\"]", false)]
    [Arguments("[null]", false)]
    [Arguments("[\"core >= 1.0.0\"]", false)]
    [Arguments("[\"botany\"]", false)]
    [Arguments("[\"soil\", \"soil >= 0.1.0\"]", false)]
    public async Task Read_accepts_only_requires_the_game_accepts(string requires, bool accepted)
    {
        Sample.Read(Sample.Json([Sample.Version("0.2.0", more: $", \"requires\": {requires}")]), out List<string> errors);

        await Assert.That(errors.Count == 0).IsEqualTo(accepted);
    }

    [Test]
    public async Task Read_names_the_exact_text_of_a_requires_with_other_spacing()
    {
        Sample.Read(Sample.Json([Sample.Version("0.2.0", more: ", \"requires\": [\"soil>=0.1.0<0.2.0\"]")]), out List<string> errors);

        await Assert.That(errors.Single()).Contains("must be written \"soil >= 0.1.0 < 0.2.0\"");
    }

    [Test]
    public async Task Read_refuses_an_entry_with_no_version_or_one_twice()
    {
        Sample.Read(Sample.Json([]), out List<string> none);
        Sample.Read(Sample.Json([Sample.Version("0.2.0"), Sample.Version("0.2.0")]), out List<string> twice);

        await Assert.That(none).IsEquivalentTo(["versions must list at least one version."]);
        await Assert.That(twice).IsEquivalentTo(["Version 0.2.0 is listed more than once."]);
    }

    [Test]
    [Arguments("botany", "mods/b/botany.json", true)]
    [Arguments("botany", "mods/a/botany.json", false)]
    [Arguments("botany", "mods/b/Botany.json", false)]
    [Arguments("botany", "mods/b/fisheries.json", false)]
    [Arguments("con.mod", "mods/c/con.mod.json", false)]
    [Arguments("console", "mods/c/console.json", true)]
    [Arguments("core", "mods/c/core.json", false)]
    [Arguments("ab", "mods/a/ab.json", false)]
    [Arguments("9lives", "mods/9/9lives.json", false)]
    [Arguments("", "mods/b/botany.json", false)]
    public async Task Read_accepts_only_a_mod_id_in_its_own_file(string id, string path, bool accepted)
    {
        Sample.Read(Sample.Json([Sample.Version("0.2.0")], id), out List<string> errors, path);

        await Assert.That(errors.Count == 0).IsEqualTo(accepted);
    }
}
