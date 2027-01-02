namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Works out where in Dev an address is: a suite, a product, a line, a change or a mission, each inside the one before, and what the
/// page's own menu offers there.
/// </summary>
internal interface IPlaces
{
    /// <summary>Finds where an address is.</summary>
    /// <param name="address">The address within Dev, with its query.</param>
    /// <param name="session">Who is looking.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The place, or one outside every suite when the viewer may not see what the address names.</returns>
    Task<Place> Find(string address, Session session, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="api">The server.</param>
/// <param name="addresses">What addresses name.</param>
internal sealed class Places(IDevApi api, IAddressBook addresses) : IPlaces
{
    private HeaderLink Suites { get; } = new("Suites", "./") { Icon = "suite" };

    /// <inheritdoc />
    public async Task<Place> Find(string address, Session session, CancellationToken cancellation = default)
    {
        string[] halves = address.Split('#')[0].Split('?', 2);
        string[] path = halves[0].Split('/', StringSplitOptions.RemoveEmptyEntries);

        try
        {
            return path switch
            {
                ["_", "runs", string id] => await Run(id, cancellation),
                _ when string.Join('/', path) is { IsEntity: true } entity => await Entity(entity, session, cancellation),
                _ => Outside(),
            };
        }
        catch (DevError)
        {
            // The page says what is wrong; the account menu still leads elsewhere.
            return Outside();
        }
    }

    // Files are those of a line, a release or a change, and are shown over its page, so the place is that page's.
    private async Task<Place> Entity(string path, Session session, CancellationToken cancellation = default)
    {
        ResolvedAddress found = await addresses.Find(path, cancellation);
        return found.Kind switch
        {
            AddressKind.Suite => await Suite(found.Id, cancellation),
            AddressKind.Product => await Product(found.Id, session, cancellation),
            AddressKind.Line => await Line(found.Id, session, cancellation),
            AddressKind.Change => await Change(found.Id, cancellation),
            AddressKind.Cycle => await Cycle(found.Id, cancellation),
            AddressKind.Git => await Front(found, cancellation),
            _ => await Release(found.Id, cancellation),
        };
    }

    // The pages that are inside no suite have nothing above them: Dev is no level of its own.
    private Place Outside()
        => new() { Title = "Dev", Url = "./" };

    private async Task<Place> Suite(string id, CancellationToken cancellation = default)
    {
        SuiteView suite = await api.Send(new GetSuite { SuiteId = id }, cancellation);
        string url = suite.Address;
        IReadOnlyList<string> can = suite.Can;
        bool member = suite.IsMember;
        List<HeaderLink> menu = [];

        // A single product suite shows itself only while it has no product to show, and then has nothing else.
        if (!suite.IsSingle)
        {
            if (member || can.Contains(PermissionKeys.ManageMembers))
            {
                menu.Add(new("Members", $"{url}?tab=members") { Icon = "people" });
            }

            if (MayUseAgents(can))
            {
                menu.Add(new("Agents", $"{url}?tab=agents") { Icon = "spark" });
            }

            if (member)
            {
                menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book" });
                menu.Add(new("Labels", $"{url}?tab=labels") { Icon = "label" });
            }

            if (can.Contains(PermissionKeys.Develop))
            {
                menu.Add(Journal(url));
            }

            if (can.Contains(PermissionKeys.Resources))
            {
                menu.Add(new("Resources", $"{url}?tab=resources") { Icon = "gauge" });
            }

            if (MaySettle(can))
            {
                menu.Add(new("Settings", $"{url}?tab=settings") { Icon = "settings" });
            }
        }

        return new()
        {
            Title = suite.Name,
            Url = url,
            Trail = [Suites],
            Menu = menu,
            SuiteId = id,
            HelpSuiteId = id,
        };
    }

    // A product's git address, which says of itself what it offers.
    private async Task<Place> Front(ResolvedAddress found, CancellationToken cancellation = default)
    {
        FrontView front = await api.Send(new GetFront { ProductId = found.Id }, cancellation);
        return new()
        {
            Title = front.Name,
            Url = found.Path,
            Trail = [Suites, .. await SuiteLinks(front.SuiteId, cancellation)],
        };
    }

    private async Task<Place> Product(string id, Session session, CancellationToken cancellation = default)
        => await Product(await api.Send(new GetProduct { ProductId = id }, cancellation), session, cancellation);

    private async Task<Place> Product(ProductView product, Session session, CancellationToken cancellation = default)
    {
        string url = product.Address;
        // Whoever only reads the changes, with the source, has no settings or work there.
        bool takesPart = product.Can.Contains(PermissionKeys.Report);
        bool files = product.Can.Contains(PermissionKeys.SeeFiles);

        // The product a single product suite shows has what the suite has too.
        SuiteView? sole = product is { IsSingle: true, State: LifeState.Active } ? await api.Send(new GetSuite { SuiteId = product.SuiteId }, cancellation) : null;

        // A rolling product is its one line, so what a line offers is here.
        LineSummary? line = product is { Kind: ProductKind.Rolling, Lines: [var only] } ? only : null;
        List<HeaderLink> menu = [];
        if (line is not null && !product.IsSingle)
        {
            menu.Add(new("Uses", $"{url}?tab=uses") { Icon = "link" });
        }

        // Files belong to a line, so only a product that is its one line has them.
        if (files && line is not null)
        {
            menu.Add(new("Files", line.FilesAddress) { Icon = "folder" });
            menu.Add(new("Download Zip", $"{DevRoutes.Zip}?product={product.Id}&line={line.Id}") { Icon = "download", Download = true });
        }

        if (line is not null && product.Can.Contains(PermissionKeys.RunAi))
        {
            menu.Add(SideChats(url));
        }

        if (product.Can.Contains(PermissionKeys.Develop))
        {
            menu.Add(Journal(url));
        }

        if (product.Can.Contains(PermissionKeys.Download))
        {
            menu.Add(new("Release API", $"{url}?tab=downloads") { Icon = "link" });
        }

        menu.Add(new("Front Page", $"{url}.git") { Icon = "overview" });

        // Who only reports, without being a member, does not see the members.
        if (sole is null ? (takesPart && product.IsMember) || product.Can.Contains(PermissionKeys.ManageMembers) : sole.IsMember || sole.Can.Contains(PermissionKeys.ManageMembers))
        {
            menu.Add(new("Members", $"{url}?tab=members") { Icon = "people" });
        }

        if (sole is null && (product.Can.Contains(PermissionKeys.RunAi) || product.Can.Contains(PermissionKeys.ProductInstructions)))
        {
            menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book" });
        }

        if (sole is not null)
        {
            if (MayUseAgents(sole.Can))
            {
                menu.Add(new("Agents", $"{url}?tab=agents") { Icon = "spark" });
            }

            if (sole.IsMember)
            {
                menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book" });
                menu.Add(new("Labels", $"{url}?tab=labels") { Icon = "label" });
            }

            if (sole.Can.Contains(PermissionKeys.Resources))
            {
                menu.Add(new("Resources", $"{url}?tab=resources") { Icon = "gauge" });
            }
        }

        if ((session.User is not null && takesPart) || (sole is not null && MaySettle(sole.Can)))
        {
            menu.Add(new("Settings", $"{url}?tab=settings") { Icon = "settings" });
        }

        return new()
        {
            Title = product.Name,
            Url = url,
            Trail = [Suites, .. await SuiteLinks(product.SuiteId, cancellation)],
            Menu = DownloadsLast(menu),
            SuiteId = sole?.Id,
            HelpSuiteId = product.SuiteId,
        };
    }

    private async Task<Place> Line(string id, Session session, CancellationToken cancellation = default)
    {
        LineView line = await api.Send(new GetLine { LineId = id }, cancellation);
        ProductView product = await api.Send(new GetProduct { ProductId = line.Line.ProductId }, cancellation);
        if (product.Kind == ProductKind.Rolling)
        {
            return await Product(product, session, cancellation);
        }

        string url = line.Line.Address;
        List<HeaderLink> menu = [];
        if (!product.IsSingle)
        {
            menu.Add(new("Uses", $"{url}?tab=uses") { Icon = "link" });
        }

        if (line.Can.Contains(PermissionKeys.RunAi))
        {
            menu.Add(SideChats(url));
        }

        if (line.Can.Contains(PermissionKeys.Develop))
        {
            menu.Add(Journal(url));
        }

        if (line.Can.Contains(PermissionKeys.SeeFiles))
        {
            menu.Add(new("Files", line.Line.FilesAddress) { Icon = "folder" });
            menu.Add(new("Download Zip", $"{DevRoutes.Zip}?product={product.Id}&line={id}") { Icon = "download", Download = true });
        }

        return new()
        {
            Title = line.Line.Name,
            Url = url,
            Trail = [Suites, .. await SuiteLinks(product.SuiteId, cancellation), new(product.Name, product.Address) { Icon = "product" }],
            Menu = menu,
            HelpSuiteId = product.SuiteId,
        };
    }

    private async Task<Place> Change(string id, CancellationToken cancellation = default)
    {
        ChangeView view = await api.Send(new GetChange { ChangeId = id }, cancellation);
        ChangeSummary change = view.Summary;
        HeaderLink? up = null;
        List<HeaderLink> trail = [Suites, .. await SuiteLinks(change.SuiteId, cancellation), new(change.ProductName, change.ProductAddress) { Icon = "product" }];

        // A rolling product's line is the product itself, which the trail already has.
        if (change.LineAddress is not null && change.LineAddress != change.ProductAddress)
        {
            trail.Add(new(change.LineName ?? "Line", change.LineAddress) { Icon = "line" });
            up = UpToLine(trail[^1], change.ProductName);
        }

        return new()
        {
            Title = $"#{change.Number} {change.Title}",
            Url = change.Address,
            Trail = trail,
            Up = up,
            HelpSuiteId = change.SuiteId,
        };
    }

    private async Task<Place> Cycle(string id, CancellationToken cancellation = default)
    {
        CycleSummary cycle = (await api.Send(new GetCycle { CycleId = id }, cancellation)).Summary;
        HeaderLink? up = null;
        List<HeaderLink> trail = [Suites, .. await SuiteLinks(cycle.SuiteId, cancellation), new(cycle.ProductName, cycle.ProductAddress) { Icon = "product" }];
        if (cycle.LineAddress != cycle.ProductAddress)
        {
            trail.Add(new(cycle.LineName, cycle.LineAddress) { Icon = "line" });
            up = UpToLine(trail[^1], cycle.ProductName);
        }

        return new()
        {
            Title = cycle.Name,
            Url = cycle.Address,
            Trail = trail,
            Up = up,
            HelpSuiteId = cycle.SuiteId,
        };
    }

    private async Task<Place> Release(string id, CancellationToken cancellation = default)
    {
        ReleaseView view = await api.Send(new GetRelease { ReleaseId = id }, cancellation);
        ReleaseSummary release = view.Summary;
        ProductView product = await api.Send(new GetProduct { ProductId = release.ProductId }, cancellation);
        string url = release.Address;
        List<HeaderLink> menu = [];
        if (view.Can.Contains(PermissionKeys.SeeFiles))
        {
            menu.Add(new("Files", $"{url}/files") { Icon = "folder" });
            menu.Add(new("Download Zip", $"{DevRoutes.Zip}?product={product.Id}&release={id}") { Icon = "download", Download = true });
        }

        List<HeaderLink> trail = [Suites, .. await SuiteLinks(product.SuiteId, cancellation), new(product.Name, product.Address) { Icon = "product" }];
        HeaderLink? up = null;
        if (product.Kind == ProductKind.Maintained)
        {
            LineSummary? own = product.Lines.FirstOrDefault(item => item.Id == release.LineId);
            HeaderLink line = new(own?.Name ?? "Line", own?.Address ?? $"_/lines/{release.LineId}") { Icon = "line" };
            trail.Add(line);
            up = UpToLine(line, product.Name);
        }

        return new()
        {
            Title = release.Version,
            Url = url,
            Trail = trail,
            Up = up,
            Menu = menu,
            HelpSuiteId = product.SuiteId,
        };
    }

    private async Task<Place> Run(string id, CancellationToken cancellation = default)
    {
        RunInfo run = await api.Send(new GetRun { RunId = id }, cancellation);
        ProductView product = await api.Send(new GetProduct { ProductId = run.ProductId }, cancellation);
        return new()
        {
            Title = run.ActionName,
            Url = $"_/runs/{id}",
            Trail = [Suites, .. await SuiteLinks(product.SuiteId, cancellation), new(product.Name, product.Address) { Icon = "product" }],
            Up = new(product.Name, product.Address) { Icon = "product" },
            HelpSuiteId = product.SuiteId,
        };
    }

    private HeaderLink SideChats(string url)
        => new("Side Chats", $"{url}?tab=chats") { Icon = "message" };

    private HeaderLink Journal(string url)
        => new("Journal", $"{url}?tab=journal") { Icon = "note" };

    private IReadOnlyList<HeaderLink> DownloadsLast(IReadOnlyList<HeaderLink> menu)
        => [.. menu.OrderBy(link => link.Download)];

    // A single product suite is not a level of its own: its product is what is under the list of suites.
    private async Task<IReadOnlyList<HeaderLink>> SuiteLinks(string id, CancellationToken cancellation = default)
    {
        SuiteList suites = await api.Send(new ListSuites(), cancellation);
        SuiteSummary? found = suites.Suites.FirstOrDefault(suite => suite.Id == id);
        return found is { IsSingle: true } ? [] : [new(found?.Name ?? "Suite", found?.Address ?? $"_/suites/{id}") { Icon = "suite" }];
    }

    // Whether the suite's agents are for the viewer: to run AI work with, to add to or to manage.
    private bool MayUseAgents(IReadOnlyList<string> can)
        => can.Contains(PermissionKeys.RunAi) || can.Contains(PermissionKeys.Develop) || can.Contains(PermissionKeys.AddAgents) || can.Contains(PermissionKeys.ManageAgents);

    // Whether the suite's settings have anything for the viewer.
    private bool MaySettle(IReadOnlyList<string> can)
        => can.Contains(PermissionKeys.SuiteSettings) || can.Contains(PermissionKeys.RetireSuite) || can.Contains(PermissionKeys.DeleteSuite);

    // Away from the levels around it, a version alone does not say of which product it is.
    private HeaderLink UpToLine(HeaderLink line, string product) => line with { Text = $"{product} {line.Text}" };
}
