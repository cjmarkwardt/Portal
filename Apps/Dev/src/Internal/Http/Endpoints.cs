namespace Markwardt.Portal.Dev;

/// <summary>A group of web endpoints.</summary>
internal interface IEndpoints
{
    /// <summary>Adds them.</summary>
    /// <param name="app">The app.</param>
    void Map(IEndpointRouteBuilder app);
}
