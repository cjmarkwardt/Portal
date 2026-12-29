namespace Markwardt.Portal.Dev;

/// <summary>A change another depends on.</summary>
internal sealed record DependencyData
{
    /// <summary>The change depended on.</summary>
    public required string ChangeId { get; set; }

    /// <summary>Whether no work is done until it is merged and in the files, rather than only completing and merging.</summary>
    public bool Strict { get; set; }
}
