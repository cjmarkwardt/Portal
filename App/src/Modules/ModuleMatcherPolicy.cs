namespace Markwardt.Portal;

/// <summary>
/// Lets a module's endpoints answer only requests the portal handed to that module, which are those on its address.
/// </summary>
internal sealed class ModuleMatcherPolicy : MatcherPolicy, IEndpointSelectorPolicy
{
    /// <summary>Gets what a request is marked with when it is a module's to answer, with the module's identifier as the value.</summary>
    public static object Served { get; } = new();

    /// <inheritdoc />
    public override int Order => 0;

    /// <inheritdoc />
    public bool AppliesToEndpoints(IReadOnlyList<Endpoint> endpoints)
        => endpoints.Any(endpoint => endpoint.Metadata.GetMetadata<ModuleEndpoint>() is not null);

    /// <inheritdoc />
    public Task ApplyAsync(HttpContext httpContext, CandidateSet candidates)
    {
        string? served = httpContext.Items[Served] as string;
        for (int index = 0; index < candidates.Count; index++)
        {
            if (candidates.IsValidCandidate(index) && candidates[index].Endpoint.Metadata.GetMetadata<ModuleEndpoint>() is { } module && module.Id != served)
            {
                candidates.SetValidity(index, false);
            }
        }

        return Task.CompletedTask;
    }
}
