namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// Who gets a product's source. Developers and higher always do.
/// </summary>
public enum Source
{
    /// <summary>Developers and higher.</summary>
    Developers,

    /// <summary>Reporters too.</summary>
    Members,

    /// <summary>Anyone, signed in or not, which takes Public or Open.</summary>
    Everyone
}
