namespace Markwardt.Portal.Dev.Worker;

/// <summary>
/// The isolated environment a change's AI works in.
/// </summary>
internal sealed record EnvironmentSpec
{
    /// <summary>The suite.</summary>
    public required SuiteSpace Space { get; init; }

    /// <summary>The change's copy, or the copy of a fix before a release.</summary>
    public required ChangeCopy Copy { get; init; }

    /// <summary>What is only read: a folder name and the folder of the machine with its files.</summary>
    public IReadOnlyList<UsedFolder> Uses { get; init; } = [];

    /// <summary>The path of the Setup script in the product.</summary>
    public string? SetupScript { get; init; }
}
