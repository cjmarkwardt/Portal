namespace Markwardt.Portal.Dev;

/// <summary>
/// Carries a suite whose roles and permissions could be edited over to the fixed roles, never giving more than it did.
/// </summary>
internal interface IAccessUpgrade
{
    /// <summary>Carries a suite over, once.</summary>
    /// <param name="suite">The suite.</param>
    void Apply(SuiteState suite);
}

/// <inheritdoc />
internal sealed class AccessUpgrade : IAccessUpgrade
{
    private readonly Dictionary<string, Role> named = new(StringComparer.OrdinalIgnoreCase) { ["Reporter"] = Role.Reporter, ["Developer"] = Role.Developer, ["Manager"] = Role.Manager };

    /// <inheritdoc />
    public void Apply(SuiteState suite)
    {
        SuiteData data = suite.Data;
        Carry(suite);
        if (data.AccessVersion >= 2)
        {
            return;
        }

        if (data.AccessVersion == 0 && (data.Roles.Count > 0 || data.Ticks.Count > 0))
        {
            Roles(suite);
        }

        Settings(suite);
        data.AccessVersion = 2;
    }

    // Source access, public releases and open reporting became who sees a product and who gets its source.
    private void Settings(SuiteState suite)
    {
        SuiteData data = suite.Data;
        Visibility Seen(bool isOpen, bool isPublic)
            => isOpen ? Visibility.Open : isPublic ? Visibility.Public : Visibility.Private;
        Source Got(Role role, Visibility visibility)
            => role >= Role.Developer ? Source.Developers : role == Role.None && visibility != Visibility.Private ? Source.Everyone : Source.Members;

        data.Visibility = Seen(data.IsOpen, data.IsPublic);
        data.Source = Got(data.SourceRole, data.Visibility);
        foreach (ProductData product in suite.Products)
        {
            Visibility seen = Seen(product.IsOpen ?? data.IsOpen, product.IsPublic ?? data.IsPublic);
            product.Visibility = seen == data.Visibility ? null : seen;
            Source got = Got(product.SourceRole ?? data.SourceRole, seen);
            product.Source = got == data.Source ? null : got;
            product.SourceRole = null;
            product.IsPublic = null;
            product.IsOpen = null;
        }

        data.SourceRole = Role.Developer;
        data.IsPublic = false;
        data.IsOpen = false;

        // Addresses kept as they were must go, since only hashes of them are kept now.
        data.UsedAddresses = new();
        data.AddressBans = new();

        // Members had their suites listed, so they track them to begin with.
        data.TrackerIds.UnionWith(data.Members.Keys);
    }

    private void Roles(SuiteState suite)
    {
        SuiteData data = suite.Data;

        List<RoleData> roles = [.. data.Roles.Where(role => !role.IsSide)];

        // A role of another name becomes the nearest of the known ones below it.
        Role Carried(string roleId)
            => roleId == "owner" ? Role.Owner
                : roles.Take(roles.FindIndex(role => role.Id == roleId) + 1).Reverse().Select(role => named.GetValueOrDefault(role.Name)).FirstOrDefault(role => role != Role.None);

        foreach (MemberData member in data.Members.Values.Where(member => member.RoleId.Length > 0))
        {
            member.Role = Carried(member.RoleId);
        }

        foreach (InviteData invite in data.Invites.Where(invite => invite.RoleId.Length > 0))
        {
            invite.Role = Carried(invite.RoleId);
        }

        // Local engines are now their person's, who adds them to a suite.
        data.Engines.RemoveAll(engine => engine.ComputerId is not null);

        string[] ladder = ["anyone", "signed-in", .. roles.Select(role => role.Id)];
        bool Granted(ProductData? product, int rank, string key)
        {
            bool Set(IEnumerable<string> columns, string cell, string state)
                => columns.Any(column => product!.Cells.GetValueOrDefault($"{column}|{cell}") == state);
            bool ticked = ladder.Take(rank + 1).Any(column => data.Ticks.Contains($"{column}|{key}"));
            if (product is null)
            {
                return ticked;
            }

            bool closed = Set(ladder.Skip(rank), key, "Disabled") || (key == PermissionKeys.SeeFiles && Set(ladder.Skip(rank), PermissionKeys.SeeChanges, "Disabled"));
            return !closed && (ticked || Set(ladder.Take(rank + 1), key, "Enabled"));
        }

        Role SourceRoleOf(ProductData? product)
        {
            if (Granted(product, 0, PermissionKeys.SeeFiles))
            {
                return Role.None;
            }

            Role least = roles.Select((role, index) => (Role: named.GetValueOrDefault(role.Name), Rank: index + 2))
                .FirstOrDefault(item => item.Role != Role.None && Granted(product, item.Rank, PermissionKeys.SeeFiles)).Role;
            return least == Role.None ? Role.Owner : least;
        }

        data.SourceRole = SourceRoleOf(null);
        data.IsPublic = Granted(null, 0, PermissionKeys.Download);
        foreach (ProductData product in suite.Products)
        {
            Role source = SourceRoleOf(product);
            bool isPublic = Granted(product, 0, PermissionKeys.Download);
            product.SourceRole = source == data.SourceRole ? null : source;
            product.IsPublic = isPublic == data.IsPublic ? null : isPublic;
        }
    }

    // Instructions used to be named items switched per line; what was on anywhere is now in those for work.
    private void Carry(SuiteState suite)
    {
        SuiteData data = suite.Data;
        if (data.IsCarried || data.Instructions.Count == 0)
        {
            return;
        }

        string[] on = [.. data.Instructions
            .Where(item => item.DefaultOn || suite.Lines.Any(line => !item.OffLineIds.Contains(line.Id)))
            .Select(item => $"## {item.Name}\n{item.Text.Trim()}")];
        if (on.Length > 0)
        {
            data.Guides[InstructionKind.Work] = string.Join("\n\n", on.Prepend(data.Guides.GetValueOrDefault(InstructionKind.Work)).Where(text => !string.IsNullOrEmpty(text)));
        }

        data.IsCarried = true;
    }
}
