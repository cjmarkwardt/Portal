namespace Markwardt.Portal.Dev;

/// <summary>A group of handlers.</summary>
internal interface IHandlers
{
    /// <summary>Registers the handlers.</summary>
    /// <param name="rpc">Where.</param>
    void Register(IRpc rpc);
}
