namespace Markwardt.Portal;

/// <summary>
/// The state of each module.
/// </summary>
internal interface IModuleStates
{
    /// <summary>Gets the state of a module.</summary>
    /// <param name="id">The module.</param>
    /// <returns>The state.</returns>
    IModuleState Of(string id);
}

/// <inheritdoc />
internal sealed class ModuleStates : IModuleStates
{
    private readonly ConcurrentDictionary<string, ModuleState> states = new();

    /// <inheritdoc />
    public IModuleState Of(string id)
        => states.GetOrAdd(id, _ => new ModuleState());
}
