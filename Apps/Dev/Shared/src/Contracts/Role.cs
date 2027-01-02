namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What someone is in a suite or a product. A role may do everything the ones before it may.
/// </summary>
public enum Role
{
    /// <summary>No role, which everyone has, signed in or not.</summary>
    None,

    /// <summary>Sees and reports changes, and gets releases.</summary>
    Reporter,

    /// <summary>Works on changes, with the AI too.</summary>
    Developer,

    /// <summary>Also adds their own agents to the suite, makes suite agents and sets default agents.</summary>
    Host,

    /// <summary>Manages releases, lines, members and the like.</summary>
    Manager,

    /// <summary>Does everything.</summary>
    Owner,
}
