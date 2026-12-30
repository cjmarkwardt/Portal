namespace Markwardt.Portal.Dev.Shared;

/// <summary>The AI work a suite does that is on no change's agent.</summary>
public enum SuiteJobKind
{
    /// <summary>Merging changes.</summary>
    Merge,

    /// <summary>Checking, fixing and summarizing releases.</summary>
    Release,

    /// <summary>Titling and labeling changes.</summary>
    Titles,

    /// <summary>Suggesting labels.</summary>
    LabelSuggestions,

    /// <summary>Answering questions about Dev.</summary>
    Help
}
