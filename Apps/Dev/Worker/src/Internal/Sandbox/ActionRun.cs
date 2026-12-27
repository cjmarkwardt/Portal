namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// One run of a script in a fresh isolated environment.
/// </summary>
internal sealed record ActionRun
{
    /// <summary>The suite.</summary>
    public required SuiteSpace Space { get; init; }

    /// <summary>The run, which names its environment.</summary>
    public required string JobId { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The product's name, which is its folder.</summary>
    public required string Name { get; init; }

    /// <summary>A folder of the machine, thrown away afterwards, holding the product and what it uses.</summary>
    public required string Folder { get; init; }

    /// <summary>The names of what it uses.</summary>
    public IReadOnlyList<string> Uses { get; init; } = [];

    /// <summary>The path of the script in the product.</summary>
    public required string Script { get; init; }

    /// <summary>The path of the Setup script in the product.</summary>
    public string? SetupScript { get; init; }

    /// <summary>The line's name.</summary>
    public string LineName { get; init; } = "";

    /// <summary>The version.</summary>
    public string Version { get; init; } = "";

    /// <summary>Whether a retired release is being rebuilt.</summary>
    public bool IsRebuild { get; init; } = false;

    /// <summary>Secret variables.</summary>
    public IReadOnlyDictionary<string, string> Secrets { get; init; } = new Dictionary<string, string>();

    /// <summary>A folder of the machine for files to hand back.</summary>
    public required string Output { get; init; }

    /// <summary>Is given what the script writes.</summary>
    public Action<string>? Written { get; init; }
}
