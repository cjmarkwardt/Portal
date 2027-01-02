namespace Markwardt.Portal.Dev;

/// <summary>Requests about making a suite a single product suite and back.</summary>
/// <param name="guard">Finds things.</param>
/// <param name="people">The users.</param>
/// <param name="addresses">The readable addresses.</param>
internal sealed class SingleHandlers(IGuard guard, IPeople people, IAddresses addresses) : IHandlers
{
    /// <inheritdoc />
    public void Register(IRpc rpc)
    {
        rpc.Run<PreviewSingleProduct, SingleProductPreview>(Preview);
        rpc.Run<SetSingleProduct, TextResult>(Set);
    }

    private SuiteState Permitted(string suiteId, Caller caller)
    {
        SuiteState suite = guard.Suite(suiteId, caller);
        guard.Require(suite, caller, PermissionKeys.SuiteSettings);
        return suite;
    }

    private SingleProductPreview Preview(PreviewSingleProduct request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller);
        ProductData product = Candidate(suite);
        return new()
        {
            ProductName = product.Name,
            Name = suite.Data.Name,
            // A product that already has the suite's URL ID is still found at its old address.
            Address = product.UrlId == suite.Data.UrlId ? addresses.Suite(suite) : addresses.Product(suite, product),
            NewAddress = addresses.Suite(suite),
            Roles = [.. suite.Data.Members
                .Where(pair => pair.Value.ProductRoles.TryGetValue(product.Id, out Role own) && own != pair.Value.Role)
                .Select(pair => new RoleChange { User = people.Person(pair.Key, suite.Data, product), From = pair.Value.Role, To = pair.Value.ProductRoles[product.Id] })
                .OrderBy(change => change.User.Name)],
        };
    }

    private TextResult Set(SetSingleProduct request, Caller caller)
    {
        SuiteState suite = Permitted(request.SuiteId, caller);
        if (!request.IsSingle)
        {
            suite.Data.IsSingle = false;
            return new() { Text = addresses.Suite(suite) };
        }

        if (suite.Data.IsSingle)
        {
            return new() { Text = suite.Sole is { } sole ? addresses.Product(suite, sole) : addresses.Suite(suite) };
        }

        ProductData product = Candidate(suite);
        Join(suite, product);
        return new() { Text = addresses.Product(suite, product) };
    }

    // The product that would be shown, refusing where the suite cannot be a single product suite.
    private ProductData Candidate(SuiteState suite)
    {
        List<ProductData> active = [.. suite.Products.Where(product => product.State == LifeState.Active)];
        if (active.Count != 1 || suite.Imports.Any())
        {
            throw new DevException("A single product suite has exactly one product that is not retired, and no import under way or failed.");
        }

        ProductData product = active[0];
        SuiteData data = suite.Data;
        if (suite.Products.Any(other => other != product && (other.Name.Equals(data.Name, StringComparison.OrdinalIgnoreCase) || other.UrlId == data.UrlId)))
        {
            throw new DevException("A retired product has the suite's name or URL ID. Change it or delete the product first.");
        }

        if (data.Members.Values.All(member => member.ProductRoles.GetValueOrDefault(product.Id, member.Role) != Role.Owner))
        {
            throw new DevException("The suite would be left without an owner, as each has a lower role on the product.");
        }

        return product;
    }

    // What the two levels both have becomes one, on the suite, holding what held on the product.
    private void Join(SuiteState suite, ProductData product)
    {
        SuiteData data = suite.Data;
        List<ProductData> retired = [.. suite.Products.Where(other => other != product)];
        foreach (MemberData member in data.Members.Values)
        {
            if (member.ProductRoles.Remove(product.Id, out Role own) && own != member.Role)
            {
                // Retired products keep the role that held on them.
                foreach (ProductData other in retired)
                {
                    member.ProductRoles.TryAdd(other.Id, member.Role);
                }

                member.Role = own;
            }
        }

        if (product.Visibility is { } visibility && visibility != data.Visibility)
        {
            retired.ForEach(other => other.Visibility ??= data.Visibility);
            data.Visibility = visibility;
        }

        if (product.Source is { } source && source != data.Source)
        {
            retired.ForEach(other => other.Source ??= data.Source);
            data.Source = source;
        }

        if (product.ReportLimit is { } reports && reports != data.ReportLimit)
        {
            retired.ForEach(other => other.ReportLimit ??= data.ReportLimit);
            data.ReportLimit = reports;
        }

        if (product.CommentLimit is { } comments && comments != data.CommentLimit)
        {
            retired.ForEach(other => other.CommentLimit ??= data.CommentLimit);
            data.CommentLimit = comments;
        }

        if (product.CompactDays is { } days && days != data.CompactDays)
        {
            retired.ForEach(other => other.CompactDays ??= data.CompactDays);
            data.CompactDays = days;
        }

        product.Visibility = null;
        product.Source = null;
        product.ReportLimit = null;
        product.CommentLimit = null;
        product.CompactDays = null;
        foreach ((DefaultUse use, List<List<string>> groups) in product.Defaults)
        {
            data.Defaults[use] = groups;
        }

        product.Defaults = new();
        foreach (LabelData label in data.Labels.Where(label => label.ProductId == product.Id))
        {
            label.ProductId = null;
        }

        foreach ((InstructionKind kind, string text) in product.Guides)
        {
            data.Guides[kind] = data.Guides.TryGetValue(kind, out string? own) ? $"{own}\n\n{text}" : text;
        }

        product.Guides.Clear();

        product.Folder = product.FolderName;
        product.Name = data.Name;
        product.UrlId = data.UrlId;
        data.IsSingle = true;
    }
}
