namespace Markwardt.Portal.Dev;

/// <summary>What a chat with the AI that alters no file is about: a change, or the newest files of a line.</summary>
internal sealed record ChatSubject
{
    /// <summary>The suite.</summary>
    public required SuiteState Suite { get; init; }

    /// <summary>The product.</summary>
    public required ProductData Product { get; init; }

    /// <summary>The line, which for a change is the one it is made on.</summary>
    public required LineData Line { get; init; }

    /// <summary>The change, or null for a line.</summary>
    public ChangeData? Change { get; init; }

    /// <summary>The cycle whose planner it is, or null for a side chat.</summary>
    public CycleData? Cycle { get; init; }

    /// <summary>Gets what its side chats are kept under: the change, or else the line.</summary>
    public string Id => Change?.Id ?? Line.Id;

    /// <summary>Whether a side chat is about it.</summary>
    /// <param name="chat">The chat.</param>
    /// <returns>Whether so.</returns>
    public bool Holds(ChatData chat)
        => chat.CycleId is null && (Change is { } change ? chat.ChangeId == change.Id : chat.LineId == Line.Id);
}
