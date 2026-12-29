namespace Markwardt.Portal.Dev.Client;

/// <summary>
/// Works out where in Dev an address is: the module, a suite, a product, a line or a change, each inside the one before.
/// </summary>
internal interface IPlaces
{
    /// <summary>Finds where an address is.</summary>
    /// <param name="address">The address within Dev, with its query.</param>
    /// <param name="session">Who is looking.</param>
    /// <param name="cancellation">Ends the wait.</param>
    /// <returns>The place, or the module itself when the viewer may not see what the address names.</returns>
    Task<Place> Find(string address, Session session, CancellationToken cancellation = default);
}

/// <inheritdoc />
/// <param name="api">The server.</param>
/// <param name="addresses">What addresses name.</param>
internal sealed class Places(IDevApi api, IAddressBook addresses) : IPlaces
{
    /// <inheritdoc />
    public async Task<Place> Find(string address, Session session, CancellationToken cancellation = default)
    {
        string[] halves = address.Split('#')[0].Split('?', 2);
        string[] path = halves[0].Split('/', StringSplitOptions.RemoveEmptyEntries);
        Dictionary<string, string> query = (halves.Length > 1 ? halves[1] : string.Empty).Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .Where(pair => pair.Length == 2)
            .DistinctBy(pair => pair[0])
            .ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
        string? tab = query.GetValueOrDefault("tab");

        try
        {
            return path switch
            {
                ["suites" or "products" or "lines" or "changes" or "releases", _, ..] => await Entity(string.Join('/', path), tab, session, cancellation),
                ["runs", string id] => await Run(id, session, cancellation),
                _ => Module(path.FirstOrDefault(), session),
            };
        }
        catch (DevError)
        {
            // The page says what is wrong; the way back up stays.
            return Module(path.FirstOrDefault(), session);
        }
    }

    private async Task<Place> Entity(string path, string? tab, Session session, CancellationToken cancellation = default)
    {
        ResolvedAddress found = await addresses.Find(path, cancellation);
        string? section = found.IsFiles ? null : tab;
        Place place = found.Kind switch
        {
            AddressKind.Suite => await Suite(found.Id, section, session, cancellation),
            AddressKind.Product => await Product(found.Id, section, session, cancellation),
            AddressKind.Line => await Line(found.Id, section, session, cancellation),
            AddressKind.Change => await Change(found.Id, section, session, cancellation),
            _ => await Release(found.Id, session, cancellation),
        };
        return found.IsFiles ? Files(found, place) : place;
    }

    private Place Module(string? section, Session session)
    {
        List<HeaderLink> menu = [];
        string? current = null;
        if (session.User is not null)
        {
            HeaderLink suites = new("Suites", "./") { Icon = "suite" };
            HeaderLink notices = new("Notices", "notifications") { Icon = "bell", Count = session.Unread };
            HeaderLink computers = new("Computers", "computers") { Icon = "computer" };
            menu = [suites, notices, computers];
            if (session.CanManageDev)
            {
                menu.Add(new("Settings", "settings") { Icon = "settings" });
            }

            current = section switch { null => suites.Url, "computers" => computers.Url, "notifications" => notices.Url, "settings" => "settings", _ => null };
        }

        return new()
        {
            Title = "Dev",
            Icon = "terminal",
            Url = "./",
            Trail = session.PortalUrl.Length > 0 ? [new("Portal", session.PortalUrl) { Icon = "module" }] : [],
            Menu = menu,
            Current = current,
        };
    }

    private async Task<Place> Suite(string id, string? tab, Session session, CancellationToken cancellation = default)
    {
        SuiteView suite = await api.Send(new GetSuite { SuiteId = id }, cancellation);
        string url = suite.Address;
        IReadOnlyList<string> can = suite.Can;
        bool member = suite.IsMember;
        List<HeaderLink> menu = [new("Overview", url) { Icon = "overview" }];

        // A single product suite shows itself only while it has no product to show, and then has nothing else.
        if (!suite.IsSingle)
        {
            menu.Add(new("Changes", $"{url}?tab=changes") { Icon = "list" });
            if (member || can.Contains(PermissionKeys.ManageMembers))
            {
                menu.Add(new("Members", $"{url}?tab=members") { Icon = "people" });
            }

            if (member || can.Contains(PermissionKeys.ManageEngines) || can.Contains(PermissionKeys.UseEngines))
            {
                menu.Add(new("Engines", $"{url}?tab=engines") { Icon = "engine" });
            }

            if (member)
            {
                menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book" });
                menu.Add(new("Labels", $"{url}?tab=labels") { Icon = "label" });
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
            Icon = "suite",
            Url = url,
            Trail = Above(session),
            Menu = menu,
            Corner = Corner(menu, url, "changes"),
            Current = tab is null or "overview" ? url : $"{url}?tab={tab}",
            SuiteId = id,
        };
    }

    private async Task<Place> Product(string id, string? tab, Session session, CancellationToken cancellation = default)
        => await Product(await api.Send(new GetProduct { ProductId = id }, cancellation), tab, session, cancellation);

    private async Task<Place> Product(ProductView product, string? tab, Session session, CancellationToken cancellation = default)
    {
        string url = product.Address;
        bool changes = product.Can.Contains(PermissionKeys.SeeChanges);
        bool files = product.Can.Contains(PermissionKeys.SeeFiles);

        // The product a single product suite shows has what the suite has too.
        SuiteView? sole = product is { IsSingle: true, State: LifeState.Active } ? await api.Send(new GetSuite { SuiteId = product.SuiteId }, cancellation) : null;

        // A rolling product is its one line, so what a line offers is here.
        LineSummary? line = product is { Kind: ProductKind.Rolling, Lines: [var only] } ? only : null;
        List<HeaderLink> menu = [];
        if (line is null)
        {
            menu.Add(new("Overview", url) { Icon = "overview" });
        }
        else if (changes)
        {
            menu.Add(new("Board", url) { Icon = "columns" });
        }

        // A rolling product's page has its changes as a board or a list itself.
        if (changes && line is null)
        {
            menu.Add(new("Changes", $"{url}?tab=changes") { Icon = "list" });
        }

        if (line is not null)
        {
            if (changes || product.Can.Contains(PermissionKeys.Download))
            {
                menu.Add(new("Releases", $"{url}?tab=releases") { Icon = "release" });
            }

            if (!product.IsSingle)
            {
                menu.Add(new("Uses", $"{url}?tab=uses") { Icon = "link" });
            }

            if (sole is null && await IsInstructed(product.SuiteId, line.Id, cancellation))
            {
                menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book" });
            }
        }

        // Files belong to a line, so only a product that is its one line has them.
        if (files && line is not null)
        {
            menu.Add(new("Files", $"{line.Address}/files") { Icon = "folder" });
            menu.Add(new("Download Zip", $"{DevRoutes.Zip}?product={product.Id}&line={line.Id}") { Icon = "download", Download = true });
        }

        if (changes)
        {
            menu.Add(new("Cycles", $"{url}?tab=cycles") { Icon = "cycle" });
        }

        if (product.Can.Contains(PermissionKeys.Download))
        {
            menu.Add(new("Release API", $"{url}?tab=downloads") { Icon = "link" });
        }

        if (sole is null ? changes || product.Can.Contains(PermissionKeys.ManageMembers) : sole.IsMember || sole.Can.Contains(PermissionKeys.ManageMembers))
        {
            menu.Add(new("Members", $"{url}?tab=members") { Icon = "people" });
        }

        if (sole is not null)
        {
            if (sole.IsMember || sole.Can.Contains(PermissionKeys.ManageEngines) || sole.Can.Contains(PermissionKeys.UseEngines))
            {
                menu.Add(new("Engines", $"{url}?tab=engines") { Icon = "engine" });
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

        if ((session.User is not null && changes) || (sole is not null && MaySettle(sole.Can)))
        {
            menu.Add(new("Settings", $"{url}?tab=settings") { Icon = "settings" });
        }

        return new()
        {
            Title = product.Name,
            Icon = "product",
            Url = url,
            Trail = [.. Above(session), .. await SuiteLinks(product.SuiteId, cancellation)],
            Menu = menu,
            // The instructions a single product suite's entry opens are the suite's, which the page does not show.
            Corner = Corner(menu, url, sole is null ? ["changes", "releases", "instructions"] : ["changes", "releases"]),
            SuiteId = sole?.Id,
            // Whoever may not see the changes of a rolling product starts on its releases.
            Current = tab is null or "overview" || (tab == "changes" && line is not null) ? line is null || changes ? url : $"{url}?tab=releases" : $"{url}?tab={tab}",
        };
    }

    private async Task<Place> Line(string id, string? tab, Session session, CancellationToken cancellation = default)
    {
        LineView line = await api.Send(new GetLine { LineId = id }, cancellation);
        ProductView product = await api.Send(new GetProduct { ProductId = line.Line.ProductId }, cancellation);
        if (product.Kind == ProductKind.Rolling)
        {
            return await Product(product, tab, session, cancellation);
        }

        string url = line.Line.Address;
        bool changes = line.Can.Contains(PermissionKeys.SeeChanges);
        List<HeaderLink> menu = [];
        if (changes)
        {
            menu.Add(new("Board", url) { Icon = "columns" });
        }

        if (changes || line.Can.Contains(PermissionKeys.Download))
        {
            menu.Add(new("Releases", $"{url}?tab=releases") { Icon = "release" });
        }

        if (!product.IsSingle)
        {
            menu.Add(new("Uses", $"{url}?tab=uses") { Icon = "link" });
        }

        if (await IsInstructed(product.SuiteId, id, cancellation))
        {
            menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book" });
        }

        if (line.Can.Contains(PermissionKeys.SeeFiles))
        {
            menu.Add(new("Files", $"{url}/files") { Icon = "folder" });
            menu.Add(new("Download Zip", $"{DevRoutes.Zip}?product={product.Id}&line={id}") { Icon = "download", Download = true });
        }

        string section = tab ?? (changes ? "changes" : "releases");
        return new()
        {
            Title = line.Line.Name,
            Icon = "line",
            Url = url,
            Trail = [.. Above(session), .. await SuiteLinks(product.SuiteId, cancellation), new(product.Name, product.Address) { Icon = "product" }],
            Menu = menu,
            Corner = Corner(menu, url, "releases", "instructions"),
            Current = section == "changes" ? url : $"{url}?tab={section}",
        };
    }

    private async Task<Place> Change(string id, string? tab, Session session, CancellationToken cancellation = default)
    {
        ChangeView view = await api.Send(new GetChange { ChangeId = id }, cancellation);
        ChangeSummary change = view.Summary;
        string url = change.Address;
        List<HeaderLink> menu =
        [
            new("Discussion", $"{url}?tab=discussion") { Icon = "message", Count = view.Comments.Count },
            new("Work", $"{url}?tab=work") { Icon = "spark" },
        ];
        if (view.HasFiles)
        {
            menu.Add(new("Changed Files", $"{url}?tab=files") { Icon = "diff" });
        }

        if (view.Can.Contains(PermissionKeys.SeeFiles) && change.LineId is not null)
        {
            menu.Add(new("Files", $"{url}/files") { Icon = "folder" });
        }

        HeaderLink? up = null;
        List<HeaderLink> trail = [.. Above(session), .. await SuiteLinks(change.SuiteId, cancellation), new(change.ProductName, change.ProductAddress) { Icon = "product" }];

        // A rolling product's line is the product itself, which the trail already has.
        if (change.LineAddress is not null && change.LineAddress != change.ProductAddress)
        {
            trail.Add(new(change.LineName ?? "Line", change.LineAddress) { Icon = "line" });
            up = UpToLine(trail[^1], change.ProductName);
        }

        return new()
        {
            Title = $"#{change.Number} {change.Title}",
            Icon = "change",
            Url = url,
            Trail = trail,
            Up = up,
            Menu = menu,
            Current = $"{url}?tab={(tab is "work" or "files" ? tab : "discussion")}",
        };
    }

    private async Task<Place> Release(string id, Session session, CancellationToken cancellation = default)
    {
        ReleaseView view = await api.Send(new GetRelease { ReleaseId = id }, cancellation);
        ReleaseSummary release = view.Summary;
        ProductView product = await api.Send(new GetProduct { ProductId = release.ProductId }, cancellation);
        string url = release.Address;
        List<HeaderLink> menu = [new("Release", url) { Icon = "release" }];
        if (view.Can.Contains(PermissionKeys.SeeFiles))
        {
            menu.Add(new("Files", $"{url}/files") { Icon = "folder" });
            menu.Add(new("Download Zip", $"{DevRoutes.Zip}?product={product.Id}&release={id}") { Icon = "download", Download = true });
        }

        List<HeaderLink> trail = [.. Above(session), .. await SuiteLinks(product.SuiteId, cancellation), new(product.Name, product.Address) { Icon = "product" }];
        HeaderLink? up = null;
        if (product.Kind == ProductKind.Maintained)
        {
            LineSummary? own = product.Lines.FirstOrDefault(item => item.Id == release.LineId);
            HeaderLink line = new(own?.Name ?? "Line", own?.Address ?? $"lines/{release.LineId}") { Icon = "line" };
            trail.Add(line);
            up = UpToLine(line, product.Name);
        }

        return new()
        {
            Title = release.Version,
            Icon = "release",
            Url = url,
            Trail = trail,
            Up = up,
            Menu = menu,
            Current = url,
        };
    }

    private async Task<Place> Run(string id, Session session, CancellationToken cancellation = default)
    {
        RunInfo run = await api.Send(new GetRun { RunId = id }, cancellation);
        ProductView product = await api.Send(new GetProduct { ProductId = run.ProductId }, cancellation);
        return new()
        {
            Title = run.ActionName,
            Icon = "play",
            Url = $"runs/{id}",
            Trail = [.. Above(session), .. await SuiteLinks(product.SuiteId, cancellation), new(product.Name, product.Address) { Icon = "product" }],
            Up = new(product.Name, product.Address) { Icon = "product" },
        };
    }

    // The page of a level shows its own overview and the given tabs; downloads go last.
    private IReadOnlyList<HeaderLink> Corner(IReadOnlyList<HeaderLink> menu, string url, params string[] shown)
    {
        HashSet<string> own = [url, .. shown.Select(tab => $"{url}?tab={tab}")];
        return [.. menu.Where(link => !own.Contains(link.Url)).OrderBy(link => link.Download)];
    }

    // Files are those of a line, a release or a change, and are shown in a panel over its page.
    private Place Files(ResolvedAddress found, Place place) => place with { Current = found.Path };

    // The levels above a suite.
    private IReadOnlyList<HeaderLink> Above(Session session)
    {
        Place module = Module(null, session);
        return [.. module.Trail, new(module.Title, module.Url) { Icon = module.Icon }];
    }

    // A single product suite is not a level of its own: its product is what is under the module.
    private async Task<IReadOnlyList<HeaderLink>> SuiteLinks(string id, CancellationToken cancellation = default)
    {
        SuiteList suites = await api.Send(new ListSuites(), cancellation);
        SuiteSummary? found = suites.Suites.FirstOrDefault(suite => suite.Id == id);
        return found is { IsSingle: true } ? [] : [new(found?.Name ?? "Suite", found?.Address ?? $"suites/{id}") { Icon = "suite" }];
    }

    // Whether the suite's settings have anything for the viewer.
    private bool MaySettle(IReadOnlyList<string> can)
        => can.Contains(PermissionKeys.SuiteSettings) || can.Contains(PermissionKeys.RetireSuite) || can.Contains(PermissionKeys.DeleteSuite);

    private async Task<bool> IsInstructed(string suiteId, string lineId, CancellationToken cancellation = default)
    {
        try
        {
            InstructionsView instructions = await api.Send(new GetInstructions { SuiteId = suiteId }, cancellation);
            return instructions.Items.Count > 0 && instructions.Lines.Any(item => item.LineId == lineId);
        }
        catch (DevError)
        {
            // Instructions are for members.
            return false;
        }
    }

    // Away from the levels around it, a version alone does not say of which product it is.
    private HeaderLink UpToLine(HeaderLink line, string product) => line with { Text = $"{product} {line.Text}" };
}
