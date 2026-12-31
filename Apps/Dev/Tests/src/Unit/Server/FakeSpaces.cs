namespace Markwardt.Portal.Dev.Tests;

/// <summary>The portal's Spaces as plain folders, which a test may take away or fill.</summary>
internal sealed class FakeSpaces(string root) : IPortalSpaces
{
    /// <summary>The groups, or single items as <c>group/item</c>, on drives that are away.</summary>
    public HashSet<string> Away { get; } = [];

    /// <summary>The groups with no room left.</summary>
    public HashSet<string> Full { get; } = [];

    /// <summary>Whether the optional group of suite backups has a Space.</summary>
    public bool HasBackups { get; set; } = true;

    /// <summary>Where a group or an item of one is, whether or not it is there.</summary>
    public string At(string group, string? item = null)
        => item is null ? Path.Combine(root, group) : Path.Combine(root, group, item);

    public Task<string?> Folder(string group, string? item = null, CancellationToken cancellation = default)
    {
        if (group == "backups" && !HasBackups)
        {
            return Task.FromResult<string?>(null);
        }

        Require(group, item);
        string folder = At(group, item);
        Directory.CreateDirectory(folder);
        return Task.FromResult<string?>(folder);
    }

    public Task CheckRoom(string group, string? item = null, CancellationToken cancellation = default)
    {
        Require(group, item);
        return Full.Contains(group) ? throw new PortalSpaceException("There is no room left.") : Task.CompletedTask;
    }

    public Task<IReadOnlyList<string>> Items(string group, CancellationToken cancellation = default)
    {
        Require(group, null);
        IReadOnlyList<string> items = Directory.Exists(At(group)) ? [.. Directory.EnumerateDirectories(At(group)).Select(path => Path.GetFileName(path))] : [];
        return Task.FromResult(items);
    }

    public Task<string?> Warning(string group, string? other = null, string? item = null, CancellationToken cancellation = default)
        => Task.FromResult<string?>(null);

    private void Require(string group, string? item)
    {
        if (Away.Contains(group) || (item is not null && Away.Contains($"{group}/{item}")))
        {
            throw new PortalSpaceException("The drive is away.");
        }
    }
}
