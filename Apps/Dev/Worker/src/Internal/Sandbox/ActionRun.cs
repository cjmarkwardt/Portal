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

    /// <summary>The product's folder name.</summary>
    public required string Name { get; init; }

    /// <summary>A folder of the machine, thrown away afterwards, holding the product and what it uses.</summary>
    public required string Folder { get; init; }

    /// <summary>What it uses, and the folders with their files.</summary>
    public IReadOnlyList<UsedFolder> Uses { get; init; } = [];

    /// <summary>The path of the script in the product.</summary>
    public required string Script { get; init; }

    /// <summary>The version.</summary>
    public string Version { get; init; } = "";

    /// <summary>
    /// Whether this is a Deploy: the folder of its script is beside the one it runs in, and it gets the standard tools,
    /// no Setup and a package cache of its own.
    /// </summary>
    public bool IsDeploy { get; init; } = false;

    /// <summary>Secret variables.</summary>
    public IReadOnlyDictionary<string, string> Secrets { get; init; } = new Dictionary<string, string>();

    /// <summary>A folder of the machine for files to hand back.</summary>
    public required string Output { get; init; }

    /// <summary>Is given what the script writes.</summary>
    public Action<string>? Written { get; init; }

    /// <summary>The change whose unmerged files are run, or null when they are merged ones.</summary>
    public string? ChangeId { get; init; }

    /// <summary>The line of the files.</summary>
    public string? LineId { get; init; }

    /// <summary>Is told each step as it starts.</summary>
    public Action<string>? Step { get; init; }
}
