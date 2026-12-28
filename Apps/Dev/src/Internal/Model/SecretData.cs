namespace Markwardt.Portal.Dev;

/// <summary>A secret.</summary>
internal sealed record SecretData
{
    /// <summary>The identifier.</summary>
    public required string Id { get; set; }

    /// <summary>The variable.</summary>
    public string Name { get; set; } = "";

    /// <summary>The value.</summary>
    public string Value { get; set; } = "";

    /// <summary>The names of the actions that get it.</summary>
    public HashSet<string> Actions { get; set; } = [];
}
