namespace Markwardt.Portal;

/// <summary>
/// A group of pages of the portal.
/// </summary>
internal interface IPages
{
    /// <summary>Adds the pages.</summary>
    void Map(IEndpointRouteBuilder endpoints);
}
