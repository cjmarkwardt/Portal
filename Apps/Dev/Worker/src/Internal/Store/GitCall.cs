namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One call of git.
/// </summary>
internal sealed record GitCall
{
    /// <summary>The repository.</summary>
    public required string Directory { get; init; }

    /// <summary>The files worked on.</summary>
    public string? WorkTree { get; init; }

    /// <summary>The command and its arguments.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }

    /// <summary>More variables.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();

    /// <summary>What to write to standard input.</summary>
    public string? Input { get; init; }

    /// <summary>What to write to standard input as it is made, in place of <see cref="Input" />.</summary>
    public Stream? InputStream { get; init; }

    /// <summary>Where standard output goes.</summary>
    public Stream? Output { get; init; }
}

/// <summary>
/// Commits credited to the people who had a part in them.
/// </summary>
internal static class GitCallExtensions
{
    extension(GitCall call)
    {
        /// <summary>This call of <c>commit-tree</c> with its message and author, reading the message from input.</summary>
        /// <param name="title">The message.</param>
        /// <param name="credits">Who is credited, the first as the author.</param>
        /// <returns>The call.</returns>
        public GitCall Signed(string title, IReadOnlyList<Contributor> credits)
        {
            static string Clean(string text)
                => string.Concat(text.Where(item => item is not ('<' or '>') && !char.IsControl(item))).Trim();

            List<(string Name, string Email)> people = [.. credits.Select(person => (Name: Clean(person.Name), Email: Clean(person.Email))).Where(person => person.Name.Length > 0).Distinct()];
            string message = title.Trim().Length > 0 ? title.Trim() : "Change";

            if (people.Count > 1)
            {
                message += "\n\n" + string.Join("\n", people.Skip(1).Select(person => $"Co-authored-by: {person.Name} <{person.Email}>"));
            }

            Dictionary<string, string> environment = new(call.Environment);

            if (people.Count > 0)
            {
                environment["GIT_AUTHOR_NAME"] = people[0].Name;
                environment["GIT_AUTHOR_EMAIL"] = people[0].Email;
            }

            return call with { Input = message + "\n", Environment = environment };
        }
    }
}
