# TorpediaML mod index (preview)

> **Preview:** the index is being tested. No released TorpediaML reads it yet, and the format, the checks and the listed mods
> may change or be reset. Keep the `[torpediaml.github]` table in your `mod.toml`, so players still get your updates.

The list of mods that [TorpediaML](https://github.com/TorpediaML/TorpediaML) updates from. It holds one small file per mod,
with the address, size and SHA-256 hash of each release. The mods themselves stay on their authors' GitHub releases.

The hash means that players get exactly the file that was listed. It does not mean that a mod is safe; see
[POLICY.md](POLICY.md).

## List your mod

1. In `mod.toml`, add `index = true` to the `[torpediaml]` table:

   ```toml
   id = "botany"
   version = "0.4.0"

   [torpediaml]
   index = true
   ```

2. Release that version on GitHub, in a public repository, with the mod as a `.zip` file. The zip holds `mod.toml` at its
   top or in one folder that holds everything. The tag and the name of the zip are up to you, so one repository can release
   many mods.
3. [Add a file](https://github.com/TorpediaML/TorpediaML-index/new/main) named `mods/<first letter of the id>/<id>.json`,
   here `mods/b/botany.json`. GitHub makes a fork and a pull request for you.

   ```json
   {
     "spec_version": 1,
     "id": "botany",
     "name": "Torpedia Botany",
     "description": "Planters that grow potatoes.",
     "repository": "https://github.com/<owner>/<repo>",
     "repository_id": 123456789,
     "links": {
       "forum": "https://example.com/botany",
       "bug_tracker": "https://github.com/<owner>/<repo>/issues"
     },
     "versions": [
       {
         "version": "0.4.0",
         "download_url": "https://github.com/<owner>/<repo>/releases/download/0.4.0/botany-0.4.0.zip",
         "sha256": "e6f2c7fca75a39f9beef52b0e3e28ca752e37a499bc2313e416d7738e00337a1",
         "size": 54733
       }
     ]
   }
   ```

Change only that one file. The pull request merges itself when the checks pass and you control the repository, and
TorpediaML sees the mod a few minutes later. If this is one of your first pull requests on GitHub, a maintainer has to start
the checks.

### Where the values come from

PowerShell gives the hash, in lowercase, and the size of the zip:

```powershell
(Get-FileHash botany-0.4.0.zip).Hash.ToLower()
(Get-Item botany-0.4.0.zip).Length
```

`repository_id` is GitHub's number for the repository, which stays the same when the repository is renamed. It is the first `id` at
`https://api.github.com/repos/<owner>/<repo>`. If it is wrong, the failed check says what it must be.

### Links

`links` is optional, and so is each link in it: `homepage`, `forum` and `bug_tracker`, each an `https://` address. Add
`homepage` only if the mod has a website of its own, as otherwise the repository is its homepage. TorpediaML does not show
the links yet.

### Mods that yours requires

If `mod.toml` has a `requires` list, add the same list to the version, so that TorpediaML can find the mods yours needs. If
they differ, the failed check says what it must be.

```json
"version": "0.4.0",
"requires": ["electrical-overhaul >= 0.1.0", "fisheries >= 0.2.0 < 0.3.0"],
```

- An entry reads `id`, `id >= X.Y.Z`, `id < X.Y.Z` or `id >= X.Y.Z < X.Y.Z`, with exactly these spaces. If it is written
  differently, the failed check prints it as it must be. In `mod.toml` the spacing is free.
- A preview counts as the version it leads to, so `0.3.0-preview.1` counts as `0.3.0`.
- List the required mods first. Each needs a version here that fits and is not yanked, and a release needs a release, not
  only a preview.
- A required version can still be yanked later. Players then cannot get it for your mod until a version that fits is listed,
  or you release one that does not need it.

### Show that you control the repository

Nothing is needed when the repository is under your own account. For a repository of an organisation or of someone else, add
the topic `tml-index-<your GitHub login>`, in lowercase, to the repository. Only its administrators and maintainers can. It
covers every mod in that repository.

## Release a new version

Release it on GitHub, then edit the mod's file here and add the version to `versions`. Keep the versions that are there. A
preview is listed as `0.5.0-preview.1`, and only players who turned previews on are offered it.

Never replace the zip of a listed version. Its hash no longer matches, and TorpediaML refuses it. Release a new version.

## Other changes

| Change | Merges itself |
|---|---|
| Withdraw a version: add `"yanked": true` to it, and players are offered the highest version that is not yanked | yes |
| Change the name, the description or the links | yes |
| The repository was renamed or transferred: change its address in `repository` and in every `download_url` | yes |
| Move the mod to a different repository | no |
| Remove a version or the mod, or undo a yank | no |

A maintainer merges the others.

## The format

`spec_version` is the version of this file format, now 1. It goes up only when a change would mislead a TorpediaML that reads
the older format, and that TorpediaML then skips the mod. A new optional field does not raise it.

TorpediaML reads the files from `https://torpediaml.github.io/TorpediaML-index/mods/<first letter>/<id>.json`.

`https://torpediaml.github.io/TorpediaML-index/index.json` holds every entry, unchanged, in the list `mods`. It is made when
the index is published, so never add it to a pull request.

## Checking locally

With the .NET 11 SDK, `dotnet test` runs the tests of the checker. To check your change against `main` before you open a pull
request, with your fork checked out:

```
git worktree add ../before origin/main
dotnet run --project tools/IndexCheck -- changes ../before .
```
