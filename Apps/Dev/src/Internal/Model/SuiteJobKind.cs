namespace Markwardt.Portal.Dev;

/// <summary>The jobs suites assigned before they had a default agent for each use, only read to carry them over.</summary>
internal enum SuiteJobKind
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
