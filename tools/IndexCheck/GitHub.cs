using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace IndexCheck;

/// <summary>
/// A repository as GitHub reports it now, after any rename or transfer.
/// </summary>
internal sealed record RepoInfo(string Url, long Id, long OwnerId, bool OwnedByUser, IReadOnlyList<string> Topics)
{
    /// <summary>
    /// The repository topic that lets <paramref name="login"/> list the mods of a repository they do not own. GitHub allows
    /// 50 characters, which leaves room for the longest login.
    /// </summary>
    public static string TopicOf(string login) => "tml-index-" + login.ToLowerInvariant();

    /// <summary>
    /// Returns what <paramref name="entry"/> has wrong about its repository.
    /// </summary>
    public static List<string> Check(Entry entry, RepoInfo? repo)
    {
        if (repo is null)
        {
            return [$"{entry.Repository} is not a public repository."];
        }
        List<string> errors = [];
        if (entry.Repository != repo.Url)
        {
            errors.Add($"repository must be written as GitHub names it now, {repo.Url}, there and in every download_url.");
        }
        if (entry.RepositoryId != repo.Id)
        {
            errors.Add($"repository_id must be {repo.Id}, GitHub's number for {repo.Url}.");
        }
        return errors;
    }

    /// <summary>
    /// True when the user owns the repository or it carries the topic that names them, which only its administrators and
    /// maintainers can set.
    /// </summary>
    public bool ControlledBy(long userId, string login) =>
        (OwnedByUser && OwnerId == userId) || Topics.Contains(TopicOf(login), StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// An open pull request.
/// </summary>
internal sealed record PullRequest(int Number, string HeadSha, long UserId, string Login, bool Draft);

/// <summary>
/// The parts of the GitHub API the checks need, read only.
/// </summary>
internal sealed class GitHub : IDisposable
{
    private readonly HttpClient _http = new() { BaseAddress = new Uri("https://api.github.com/"), Timeout = TimeSpan.FromSeconds(30) };

    public GitHub(string? token)
    {
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorpediaML-index");
        if (!string.IsNullOrEmpty(token))
        {
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
    }

    public void Dispose() => _http.Dispose();

    /// <summary>
    /// Returns the repository at <paramref name="address"/>, an address of the form https://github.com/&lt;owner&gt;/&lt;repo&gt;,
    /// or null when there is no public one.
    /// </summary>
    public async Task<RepoInfo?> Repo(string address)
    {
        if (await Get("repos/" + address["https://github.com/".Length..]) is not byte[] json)
        {
            return null;
        }
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement repo = document.RootElement;
        JsonElement owner = repo.GetProperty("owner");
        return repo.GetProperty("private").GetBoolean() ? null : new RepoInfo(
            repo.GetProperty("html_url").GetString()!,
            repo.GetProperty("id").GetInt64(),
            owner.GetProperty("id").GetInt64(),
            owner.GetProperty("type").GetString() == "User",
            [.. repo.GetProperty("topics").EnumerateArray().Select(topic => topic.GetString()!)]);
    }

    /// <summary>
    /// Returns the open pull request to main from <paramref name="branch"/> of <paramref name="owner"/> whose newest
    /// commit is <paramref name="sha"/>, or null when it has moved on or was closed.
    /// </summary>
    public async Task<PullRequest?> OpenPullRequest(string repository, string owner, string branch, string sha)
    {
        string head = Uri.EscapeDataString($"{owner}:{branch}");
        using JsonDocument document = JsonDocument.Parse((await Get($"repos/{repository}/pulls?state=open&base=main&head={head}"))!);
        foreach (JsonElement pull in document.RootElement.EnumerateArray())
        {
            if (pull.GetProperty("head").GetProperty("sha").GetString() == sha)
            {
                JsonElement user = pull.GetProperty("user");
                return new PullRequest(
                    pull.GetProperty("number").GetInt32(), sha, user.GetProperty("id").GetInt64(), user.GetProperty("login").GetString()!, pull.GetProperty("draft").GetBoolean());
            }
        }
        return null;
    }

    /// <summary>
    /// The path and status of the files a pull request changes, at most the first 30.
    /// </summary>
    public async Task<List<(string Path, string Status)>> ChangedFiles(string repository, int number)
    {
        using JsonDocument document = JsonDocument.Parse((await Get($"repos/{repository}/pulls/{number}/files"))!);
        return [.. document.RootElement.EnumerateArray().Select(file => (file.GetProperty("filename").GetString()!, file.GetProperty("status").GetString()!))];
    }

    /// <summary>
    /// The content of a file at a commit or branch, or null when it is not there.
    /// </summary>
    public Task<byte[]?> File(string repository, string path, string reference) =>
        Get($"repos/{repository}/contents/{string.Join('/', path.Split('/').Select(Uri.EscapeDataString))}?ref={Uri.EscapeDataString(reference)}", raw: true);

    private async Task<byte[]?> Get(string path, bool raw = false)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Accept.ParseAdd(raw ? "application/vnd.github.raw+json" : "application/vnd.github+json");
        using HttpResponseMessage response = await _http.SendAsync(request);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync();
    }
}
