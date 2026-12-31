namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A suite in a list.
/// </summary>
public sealed record SuiteSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>The name.</summary>
    public required string Name { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>Whether in use.</summary>
    public required LifeState State { get; init; }

    /// <summary>Whether the viewer tracks it.</summary>
    public bool Tracked { get; init; } = false;

    /// <summary>Whether it shows only its one product.</summary>
    public bool IsSingle { get; init; } = false;

    /// <summary>Whether the one product it shows is still being imported.</summary>
    public bool IsImporting { get; init; } = false;

    /// <summary>Whether the import of the one product it shows failed.</summary>
    public bool HasFailedImport { get; init; } = false;

    /// <summary>How many products of it the viewer sees.</summary>
    public int Products { get; init; } = 0;

    /// <summary>How many unfinished changes of it the viewer sees.</summary>
    public int OpenChanges { get; init; } = 0;

    /// <summary>How many of those wait for the viewer.</summary>
    public int Waiting { get; init; } = 0;

    /// <summary>Whether it has no owner who can sign in, which portal admins are shown.</summary>
    public bool IsOwnerless { get; init; }
}
