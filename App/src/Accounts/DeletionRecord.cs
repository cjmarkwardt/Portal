namespace Markwardt.Portal;

/// <summary>
/// An account that was deleted, kept so that what a backup brings back of it is deleted again. It says nothing of
/// whose it was beyond the identifier.
/// </summary>
internal sealed record DeletionRecord
{
    /// <summary>Gets the identifier of the account.</summary>
    public required string UserId { get; init; }

    /// <summary>Gets a value indicating whether what the account wrote went with it.</summary>
    public required bool WithContent { get; init; }

    /// <summary>Gets when it was deleted.</summary>
    public required DateTimeOffset Deleted { get; init; }
}
