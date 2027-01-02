namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What Dev asks of a runner and waits for.
/// </summary>
public enum RunnerQueryKind
{
    /// <summary>The models a provider offers there.</summary>
    Models,

    /// <summary>A step of a sign-in.</summary>
    Account,

    /// <summary>Keep or remove an engine's API key.</summary>
    Key,

    /// <summary>How much of a subscription is used.</summary>
    Usage,

    /// <summary>Ask the AI something without files.</summary>
    Ask,

    /// <summary>Make images with an image engine.</summary>
    Image,

    /// <summary>List the models of an image engine.</summary>
    ImageModels,

    /// <summary>List the services linked to the account of a sign-in.</summary>
    Connectors
}
