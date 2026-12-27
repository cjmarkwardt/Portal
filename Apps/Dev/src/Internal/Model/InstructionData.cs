namespace Markwardt.Portal.Dev;

/// <summary>A suite instruction.</summary>
internal sealed record InstructionData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The name.</summary>
    public string Name { get; set; } = "";

    /// <summary>The text.</summary>
    public string Text { get; set; } = "";

    /// <summary>Whether new lines get it.</summary>
    public bool DefaultOn { get; set; }

    /// <summary>Rules for future minor lines.</summary>
    public List<MajorRule> MajorRules { get; set; } = [];

    /// <summary>Lines it is off on.</summary>
    public HashSet<string> OffLineIds { get; set; } = [];
}
