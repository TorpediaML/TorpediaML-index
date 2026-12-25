namespace IndexCheck.Tests;

public sealed class ModZipTests
{
    [Test]
    [Arguments("mod.toml", "Code/Botany.dll")]
    [Arguments("Botany/mod.toml", "Botany\\Code\\Botany.dll")]
    public async Task Inspect_accepts_a_mod_at_the_top_or_in_one_folder(string toml, string other)
    {
        (MemoryStream zip, Listed listed) = Sample.Zip((toml, Sample.Toml), (other, "code"));

        await Assert.That(ModZip.Inspect(zip, "botany", listed)).IsEmpty();
    }

    [Test]
    [Arguments("Botany/mod.toml", "readme.txt")]
    [Arguments("Botany/Data/mod.toml", "Botany/readme.txt")]
    [Arguments("mod.toml", "../escaped.txt")]
    [Arguments("mod.toml", "Data\\..\\..\\escaped.txt")]
    [Arguments("mod.toml", "/escaped.txt")]
    [Arguments("mod.toml", "C:/escaped.txt")]
    public async Task Inspect_refuses_a_layout_TorpediaML_does_not_install(string toml, string other)
    {
        (MemoryStream zip, Listed listed) = Sample.Zip((toml, Sample.Toml), (other, "text"));

        await Assert.That(ModZip.Inspect(zip, "botany", listed)).HasSingleItem();
    }

    [Test]
    public async Task Inspect_refuses_a_file_with_another_size_or_hash_and_names_the_right_one()
    {
        (MemoryStream zip, Listed listed) = Sample.Zip(("mod.toml", Sample.Toml));

        List<string> size = ModZip.Inspect(zip, "botany", listed with { Size = listed.Size + 1 });
        List<string> hash = ModZip.Inspect(zip, "botany", listed with { Sha256 = Sample.Hash });

        await Assert.That(size.Single()).Contains($"the file has {listed.Size} bytes");
        await Assert.That(hash.Single()).Contains($"the hash of the file is {listed.Sha256}");
    }

    [Test]
    public async Task Inspect_refuses_a_file_that_is_not_a_zip()
    {
        Listed listed = new("0.2.0", "", Sample.Hash, 3);

        await Assert.That(ModZip.Inspect(new MemoryStream("abc"u8.ToArray()), "botany", listed)).HasSingleItem();
    }

    [Test]
    [Arguments(Sample.Toml, "0.2.0", true)]
    [Arguments("id = 'botany' # ours\r\nversion = '0.2.0'\r\n[torpediaml] # ours\r\nindex = true # listed\r\n", "0.2.0", true)]
    [Arguments("id = \"botany\"\nversion = \"0.2.0\"\n[torpediaml]\nmod_version_preview = 3\nindex = true\n", "0.2.0-preview.3", true)]
    [Arguments("id = \"botany\"\nversion = \"0.2.0\"\n[torpediaml]\nmod_version_preview = 3\nindex = true\n", "0.2.0", false)]
    [Arguments(Sample.Toml, "0.2.0-preview.1", false)]
    [Arguments(Sample.Toml, "0.3.0", false)]
    [Arguments("id = \"fisheries\"\nversion = \"0.2.0\"\n[torpediaml]\nindex = true\n", "0.2.0", false)]
    [Arguments("id = \"botany\"\nversion = \"0.2.0\"\n", "0.2.0", false)]
    [Arguments("id = \"botany\"\nversion = \"0.2.0\"\nindex = true\n", "0.2.0", false)]
    [Arguments("id = \"botany\"\nversion = \"0.2.0\"\n[torpediaml]\nindex = \"true\"\n", "0.2.0", false)]
    [Arguments("[torpediaml]\nid = \"botany\"\nversion = \"0.2.0\"\nindex = true\n", "0.2.0", false)]
    public async Task CheckToml_wants_the_listed_id_and_version_and_the_opt_in(string toml, string version, bool accepted)
    {
        await Assert.That(ModZip.CheckToml(toml, "botany", version).Count == 0).IsEqualTo(accepted);
    }
}
