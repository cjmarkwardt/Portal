namespace Markwardt.Portal.Dev.Client;

/// <summary>The settings of a mission while they are edited.</summary>
/// <param name="saved">What they start from.</param>
public sealed class CycleDraft(CycleInfo saved)
{
    /// <summary>What they start from.</summary>
    public CycleInfo Saved { get; } = saved;

    /// <summary>The line.</summary>
    public string LineId { get; set; } = saved.LineId;

    /// <summary>The name.</summary>
    public string Name { get; set; } = saved.Name;

    /// <summary>How many units are between picks.</summary>
    public int? Every { get; set; } = saved.IntervalMinutes / UnitOf(saved.IntervalMinutes);

    /// <summary>The minutes of a unit.</summary>
    public int Unit { get; set; } = UnitOf(saved.IntervalMinutes);

    /// <summary>How many changes it keeps working.</summary>
    public int? AtOnce { get; set; } = saved.AtOnce;

    /// <summary>How many unmerged changes it has at most.</summary>
    public int? MaxUnmerged { get; set; } = saved.MaxUnmerged;

    /// <summary>How many changes it makes in all.</summary>
    public int? MaxRuns { get; set; } = saved.MaxRuns;

    /// <summary>Whether its changes complete by themselves.</summary>
    public bool AutoComplete { get; set; } = saved.AutoComplete;

    /// <summary>Whether its changes merge by themselves.</summary>
    public bool AutoMerge { get; set; } = saved.AutoMerge;

    /// <summary>About how many minutes lie between the reports of the AI on its changes, 0 for never.</summary>
    public int StatusMinutes { get; set; } = saved.StatusMinutes;

    /// <summary>Whether the AI first says what it understood of a prompt on its changes.</summary>
    public bool ConfirmsPrompts { get; set; } = saved.ConfirmsPrompts;

    /// <summary>Its agents.</summary>
    public List<List<TargetDraft>> Groups { get; } = saved.AgentIds.Drafts();

    /// <summary>Gets a value indicating whether anything differs from what it started from.</summary>
    public bool IsChanged => Differs(Saved);

    /// <summary>Whether anything differs from other settings.</summary>
    /// <param name="other">Those settings.</param>
    /// <returns>Whether so.</returns>
    public bool Differs(CycleInfo other)
    {
        CycleInfo now = Info(other.ProductId);
        return now with { AgentIds = other.AgentIds } != other
            || now.AgentIds.Count != other.AgentIds.Count
            || now.AgentIds.Zip(other.AgentIds).Any(pair => !pair.First.SequenceEqual(pair.Second));
    }

    /// <summary>Gets what is saved of it. A field left empty goes back to what is usual.</summary>
    /// <param name="productId">The product.</param>
    /// <returns>The settings.</returns>
    public CycleInfo Info(string productId)
        => Saved with
        {
            ProductId = productId,
            LineId = LineId,
            Name = Name,
            IntervalMinutes = (int)Math.Min((long)(Every ?? 1) * Unit, int.MaxValue),
            AtOnce = AtOnce ?? 1,
            MaxUnmerged = MaxUnmerged,
            MaxRuns = MaxRuns,
            AutoComplete = AutoComplete,
            AutoMerge = AutoMerge,
            StatusMinutes = StatusMinutes,
            ConfirmsPrompts = ConfirmsPrompts,
            AgentIds = Groups.AgentIds(),
        };

    private static int UnitOf(int minutes)
        => minutes % 1440 == 0 ? 1440 : minutes % 60 == 0 ? 60 : 1;
}
