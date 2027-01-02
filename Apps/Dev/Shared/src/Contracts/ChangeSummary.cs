namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// A change in a list.
/// </summary>
public sealed record ChangeSummary
{
    /// <summary>The identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Its number in the product.</summary>
    public required int Number { get; init; }

    /// <summary>Its address within Dev.</summary>
    public required string Address { get; init; }

    /// <summary>The suite.</summary>
    public required string SuiteId { get; init; }

    /// <summary>The product.</summary>
    public required string ProductId { get; init; }

    /// <summary>The product's name.</summary>
    public required string ProductName { get; init; }

    /// <summary>The product's address.</summary>
    public required string ProductAddress { get; init; }

    /// <summary>The line.</summary>
    public string? LineId { get; init; }

    /// <summary>The line's name.</summary>
    public string? LineName { get; init; }

    /// <summary>The line's address.</summary>
    public string? LineAddress { get; init; }

    /// <summary>The title.</summary>
    public required string Title { get; init; }

    /// <summary>The state.</summary>
    public required ChangeState State { get; init; }

    /// <summary>Whether it is being planned or done.</summary>
    public ChangeMode Mode { get; init; } = ChangeMode.Act;

    /// <summary>Whether a soft pause is waiting.</summary>
    public bool IsPausing { get; init; } = false;

    /// <summary>Whether a paused change will resume by itself.</summary>
    public bool AutoResumes { get; init; } = false;

    /// <summary>How many changes were merged into its line that it does not have.</summary>
    public int Behind { get; init; } = 0;

    /// <summary>Whether it is being brought up to date with its line.</summary>
    public bool IsUpdating { get; init; } = false;

    /// <summary>What it still waits for, as its number, with the product where that differs.</summary>
    public IReadOnlyList<string> WaitsOn { get; init; } = [];

    /// <summary>Whether no work is done on it until what it waits for is merged and in its files.</summary>
    public bool IsHeld { get; init; } = false;

    /// <summary>Its labels.</summary>
    public IReadOnlyList<string> LabelIds { get; init; } = [];

    /// <summary>Who reported it, which for a mission's change has the mission's name and no identifier.</summary>
    public required Person Reporter { get; init; }

    /// <summary>The mission it is of, or null for none or one that was removed.</summary>
    public CycleMark? Mission { get; init; }

    /// <summary>When it last changed.</summary>
    public required DateTimeOffset Updated { get; init; }

    /// <summary>Whether it changed since the viewer saw it.</summary>
    public bool Unread { get; init; } = false;

    /// <summary>Whether a side chat holds an answer the viewer waits for and has not seen.</summary>
    public bool HasUnreadAnswer { get; init; } = false;

    /// <summary>Whether the viewer follows it.</summary>
    public bool Followed { get; init; } = false;

    /// <summary>Number of comments.</summary>
    public int Comments { get; init; } = 0;
}
