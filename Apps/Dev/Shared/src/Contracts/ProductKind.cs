namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// How a product is versioned.
/// </summary>
public enum ProductKind
{
    /// <summary>Old versions are maintained, with major and minor lines.</summary>
    Maintained,

    /// <summary>One line, with date versions.</summary>
    Rolling
}
