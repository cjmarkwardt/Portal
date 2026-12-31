namespace Markwardt.Portal.Modules;

/// <summary>
/// Where a module keeps its large data: each group a module declares is in a Space that portal admins choose, and a
/// group's items, such as one suite, can be put in a Space of their own.
/// </summary>
public interface IPortalSpaces
{
    /// <summary>Gets the folder of a group, or of one item of it, creating it.</summary>
    /// <param name="group">The identifier of a data group in the module's manifest.</param>
    /// <param name="item">The item, or <see langword="null" /> for what is of the group as a whole.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>The folder, or <see langword="null" /> when the group is optional and no Space is given to it.</returns>
    /// <exception cref="PortalSpaceException">The Space cannot be reached, such as a drive not mounted.</exception>
    Task<string?> Folder(string group, string? item = null, CancellationToken cancellation = default);

    /// <summary>Checks that the Space of a group, or of an item of it, has the free room the portal admins ask for.</summary>
    /// <param name="group">The identifier of a data group.</param>
    /// <param name="item">The item, if any.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>Once checked.</returns>
    /// <exception cref="PortalSpaceException">It has less free room than the minimum, or cannot be reached.</exception>
    Task CheckRoom(string group, string? item = null, CancellationToken cancellation = default);

    /// <summary>Lists the items of a group that are in any Space, such as to find suites again after a restore.</summary>
    /// <param name="group">The identifier of a data group.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>The items.</returns>
    Task<IReadOnlyList<string>> Items(string group, CancellationToken cancellation = default);

    /// <summary>Gets what of a group's or item's Space is wrong, to warn about: a shared drive, little room or an unreachable folder.</summary>
    /// <param name="group">The identifier of a data group.</param>
    /// <param name="other">A second group whose Space should not be on the same drive, such as that of the data a backup is of.</param>
    /// <param name="item">The item, if any.</param>
    /// <param name="cancellation">A token to cancel the operation.</param>
    /// <returns>What is wrong, or <see langword="null" /> when nothing is.</returns>
    Task<string?> Warning(string group, string? other = null, string? item = null, CancellationToken cancellation = default);
}
