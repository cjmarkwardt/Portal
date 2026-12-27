namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// How a command ended.
/// </summary>
internal sealed record CommandResult
{
    /// <summary>The exit code.</summary>
    public required int ExitCode { get; init; }

    /// <summary>What it wrote to standard output, unless it went to a stream.</summary>
    public string Output { get; init; } = "";

    /// <summary>What it wrote to standard error.</summary>
    public string Error { get; init; } = "";

    /// <summary>Whether it ended well.</summary>
    public bool IsSuccess => ExitCode == 0;

    /// <summary>Everything it wrote, shortened to its end.</summary>
    public string Tail
    {
        get
        {
            string text = $"{Output}\n{Error}".Trim();
            return text.Length > 4000 ? text[^4000..] : text;
        }
    }
}
