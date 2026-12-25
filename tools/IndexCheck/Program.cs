using System.Text;
using IndexCheck;

using GitHub github = new(Environment.GetEnvironmentVariable("GITHUB_TOKEN"));
switch (args)
{
    case ["all", string root]:
        return Report(Checker.CheckAll(root));

    case ["changes", string before, string after]:
        return Report(await Checker.CheckChanges(
            before, after, github.Repo, ModZip.Check, (path, message) => Annotate("notice", path, message + " A maintainer has to merge this.")));

    // Writes pull and merge to the job's outputs and, when a maintainer is needed, the comment to post to the given file.
    case ["gate", string commentFile]:
        string repository = Variable("GITHUB_REPOSITORY");
        string sha = Variable("HEAD_SHA");
        List<string> outputs = [];
        if (await github.OpenPullRequest(repository, Variable("HEAD_OWNER"), Variable("HEAD_BRANCH"), sha) is not PullRequest pull)
        {
            Console.WriteLine("The pull request has newer commits or is closed.");
        }
        else if (pull.Draft)
        {
            Console.WriteLine("The pull request is a draft.");
        }
        else
        {
            List<string> holds = await Gate.Holds(
                pull,
                await github.ChangedFiles(repository, pull.Number),
                (path, main) => github.File(repository, path, main ? "main" : sha),
                github.Repo);
            outputs.Add($"pull={pull.Number}");
            outputs.Add($"merge={(holds.Count == 0 ? "true" : "false")}");
            StringBuilder comment = new("The checks passed, but this does not merge by itself. A maintainer will look at it, because:\n\n");
            foreach (string hold in holds)
            {
                comment.Append("- ").Append(hold).Append('\n');
            }
            File.WriteAllText(commentFile, comment.ToString());
            Console.WriteLine($"#{pull.Number}: {(holds.Count == 0 ? "merges" : "needs a maintainer")}");
        }
        File.AppendAllLines(Variable("GITHUB_OUTPUT"), outputs);
        return 0;

    default:
        Console.Error.WriteLine("usage: IndexCheck all <root> | changes <before> <after> | gate <comment file>");
        return 2;
}

static int Report(List<(string Path, string Message)> errors)
{
    foreach ((string path, string message) in errors)
    {
        Annotate("error", path, message);
    }
    Console.WriteLine(errors.Count == 0 ? "The index is valid." : $"{errors.Count} problem(s).");
    return errors.Count == 0 ? 0 : 1;
}

// A workflow command that shows the message on the file in the pull request. The text comes from the pull request, so it is
// escaped as GitHub requires, or a line break in it would start a command of its own.
static void Annotate(string level, string path, string message)
{
    string file = Escape(path).Replace(":", "%3A").Replace(",", "%2C");
    Console.WriteLine($"::{level} file={file}::{Escape($"{path}: {message}")}");
}

static string Escape(string text) => text.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A");

static string Variable(string name) =>
    Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is not set.");
