using System.Text;

namespace IndexCheck.Tests;

public sealed class GateTests
{
    private static readonly PullRequest _owner = new(1, "abc", 100, "Owner", false);

    private static readonly PullRequest _stranger = new(1, "abc", 200, "Stranger", false);

    private static readonly string _one = Sample.Json([Sample.Version("0.1.0")]);

    private static readonly string _two = Sample.Json([Sample.Version("0.1.0"), Sample.Version("0.2.0")]);

    [Test]
    public async Task A_new_mod_and_a_new_version_from_the_owner_merge()
    {
        await Assert.That(await Holds(_owner, null, _one)).IsEmpty();
        await Assert.That(await Holds(_owner, _one, _two)).IsEmpty();
    }

    [Test]
    public async Task Yanking_a_version_merges_and_undoing_it_is_held()
    {
        string yanked = Sample.Json([Sample.Version("0.1.0", more: ", \"yanked\": true")]);

        await Assert.That(await Holds(_owner, _one, yanked)).IsEmpty();
        await Assert.That(await Holds(_owner, yanked, _one)).HasSingleItem();
    }

    [Test]
    public async Task A_stranger_is_held_and_told_the_topic_that_lets_them_merge()
    {
        List<string> holds = await Holds(_stranger, _one, _two);

        await Assert.That(holds.Single()).Contains("tml-index-stranger");
        await Assert.That(await Holds(_stranger, _one, _two, Sample.Info with { Topics = ["tml-index-stranger"] })).IsEmpty();
        await Assert.That(await Holds(_stranger, _one, _two, Sample.Info with { Topics = ["tml-index-strange"] })).HasSingleItem();
    }

    [Test]
    public async Task An_organisation_with_the_id_of_the_author_does_not_count_as_the_author()
    {
        await Assert.That(await Holds(_owner, null, _one, Sample.Info with { OwnedByUser = false })).HasSingleItem();
    }

    [Test]
    public async Task A_repository_recreated_under_the_same_name_is_held()
    {
        await Assert.That(await Holds(_owner, _one, _two, Sample.Info with { Id = 8 })).IsNotEmpty();
    }

    [Test]
    public async Task A_renamed_repository_merges_with_its_new_name_in_every_url()
    {
        const string renamed = "https://github.com/owner/renamed";
        RepoInfo info = Sample.Info with { Url = renamed };

        await Assert.That(await Holds(_owner, _one, Sample.Json([Sample.Version("0.1.0", renamed)], repo: renamed), info)).IsEmpty();
        await Assert.That(await Holds(_owner, _one, _two, info)).IsNotEmpty();
    }

    [Test]
    public async Task A_move_to_another_repository_of_the_author_is_held()
    {
        const string other = "https://github.com/owner/other";
        string moved = Sample.Json([Sample.Version("0.1.0", other)], repo: other, repoId: 9);

        await Assert.That(await Holds(_owner, _one, moved, Sample.Info with { Url = other, Id = 9 })).HasSingleItem();
    }

    [Test]
    public async Task A_removed_or_replaced_version_is_held()
    {
        string replaced = Sample.Json([Sample.Version("0.1.0", hash: Sample.Hash.Replace('b', 'c'))]);

        await Assert.That(await Holds(_owner, _two, _one)).HasSingleItem();
        await Assert.That(await Holds(_owner, _one, replaced)).HasSingleItem();
    }

    [Test]
    [Arguments(".github/workflows/check.yml", "modified")]
    [Arguments("mods/b/botany.json", "removed")]
    [Arguments("mods/b/botany.json", "renamed")]
    [Arguments("mods/b/../../README.json", "modified")]
    public async Task Any_other_change_is_held(string path, string status)
    {
        await Assert.That(await Holds(_owner, null, _one, files: [(path, status)])).HasSingleItem();
    }

    [Test]
    public async Task A_second_file_is_held()
    {
        await Assert.That(await Holds(_owner, null, _one, files: [(Sample.Path, "added"), ("tools/IndexCheck/Gate.cs", "modified")])).HasSingleItem();
    }

    [Test]
    public async Task An_invalid_entry_is_held()
    {
        await Assert.That(await Holds(_owner, null, _one.Replace("botany", "fisheries"))).IsNotEmpty();
    }

    private static Task<List<string>> Holds(PullRequest pull, string? main, string head, RepoInfo? repo = null, List<(string, string)>? files = null) =>
        Gate.Holds(
            pull,
            files ?? [(Sample.Path, main is null ? "added" : "modified")],
            (_, onMain) => Task.FromResult((onMain ? main : head) is string json ? Encoding.UTF8.GetBytes(json) : null),
            _ => Task.FromResult<RepoInfo?>(repo ?? Sample.Info));
}
