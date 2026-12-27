namespace Markwardt.Portal;

/// <summary>
/// A group of endpoints of the portal.
/// </summary>
internal interface IEndpointGroup
{
    /// <summary>Adds the endpoints.</summary>
    void Map(IEndpointRouteBuilder endpoints);
}
