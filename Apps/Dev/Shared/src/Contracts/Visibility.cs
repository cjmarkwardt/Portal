namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Who sees a product at all.
/// </summary>
public enum Visibility
{
    /// <summary>Members only.</summary>
    Private,

    /// <summary>Listed for all, and anyone downloads its releases.</summary>
    Public,

    /// <summary>Public, and any signed-in user acts as a Reporter.</summary>
    Open
}
