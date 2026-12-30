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
        await Assert.That(ModZip.CheckToml(toml, "botany", version, []).Count == 0).IsEqualTo(accepted);
    }

    [Test]
    [Arguments("requires = [\"soil >= 0.1.0\", \"water\"]", true)]
    [Arguments("requires = ['water', 'soil>=0.1.0',] # ours", true)]
    [Arguments("requires = [\r\n  # needs [soil], \"not this\"\r\n  \"soil >= 0.1.0\", # yes\r\n  \"water\"\r\n]", true)]
    [Arguments("\"requires\" = [\"soil >= 0.1.0\", \"water\"]", true)]
    [Arguments("version_message = \"\"\"\n[not a table]\nrequires = []\n\"\"\"\nrequires = [\"soil >= 0.1.0\", \"water\"]", true)]
    [Arguments("version_message = '''\n[not a table]\n'''\nrequires = [\"soil >= 0.1.0\", \"water\"]", true)]
    [Arguments("author = \"a \\\" b\" # not a string: \"\"\"\nrequires = [\"soil >= 0.1.0\", \"water\"]", true)]
    [Arguments("version_message = \"\"\"\nrequires = [\"soil >= 0.1.0\", \"water\"]\n\"\"\"", false)]
    [Arguments("", false)]
    [Arguments("requires = []", false)]
    [Arguments("requires = [\"soil >= 0.1.0\"]", false)]
    [Arguments("requires = [\"soil >= 0.2.0\", \"water\"]", false)]
    [Arguments("requires = [\"soil >= 0.1.0\", \"water\", \"air\"]", false)]
    [Arguments("requires = [\"soil >= 0.1.0\", \"water\"", false)]
    [Arguments("[other]\nrequires = [\"soil >= 0.1.0\", \"water\"]", false)]
    public async Task CheckToml_wants_the_listed_requires(string line, bool accepted)
    {
        string toml = "id = \"botany\"\nversion = \"0.2.0\"\n" + line + "\n[torpediaml]\nindex = true\n";

        await Assert.That(ModZip.CheckToml(toml, "botany", "0.2.0", ["soil >= 0.1.0", "water"]).Count == 0).IsEqualTo(accepted);
    }

    [Test]
    public async Task CheckToml_names_the_right_requires_when_none_is_listed()
    {
        string toml = "requires = [\"soil>=0.1.0<0.2.0\", \"water\"]\n" + Sample.Toml;

        await Assert.That(ModZip.CheckToml(toml, "botany", "0.2.0", []).Single()).Contains("[\"soil >= 0.1.0 < 0.2.0\", \"water\"]");
    }

    [Test]
    [Arguments("requires = [\"soil = 0.1.0\"]")]
    [Arguments("requires = \"soil\"")]
    [Arguments("requires = [\"\\u0073oil\"]")]
    [Arguments("\"requ\\u0069res\" = [\"soil\"]")]
    public async Task CheckToml_refuses_a_requires_it_cannot_read(string line)
    {
        await Assert.That(ModZip.CheckToml(line + "\n" + Sample.Toml, "botany", "0.2.0", [])).HasSingleItem();
    }
}
