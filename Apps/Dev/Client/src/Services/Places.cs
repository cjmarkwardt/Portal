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
internal sealed class Places(IDevApi api) : IPlaces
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
                ["suites", string id] => await Suite(id, tab, session, cancellation),
                ["products", string id] => await Product(id, tab, session, cancellation),
                ["lines", string id] => await Line(id, tab, session, cancellation),
                ["changes", string id] => await Change(id, tab, session, cancellation),
                ["releases", string id] => await Release(id, session, cancellation),
                ["runs", string id] => await Run(id, session, cancellation),
                ["files"] => await Files(query, session, cancellation),
                _ => Module(path.FirstOrDefault(), session),
            };
        }
        catch (DevError)
        {
            // The page says what is wrong; the way back up stays.
            return Module(path.FirstOrDefault(), session);
        }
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
        string url = $"suites/{id}";
        IReadOnlyList<string> can = suite.Can;
        bool member = suite.IsMember;
        List<HeaderLink> menu = [new("Overview", url) { Icon = "overview" }, new("Changes", $"{url}?tab=changes") { Icon = "list" }];
        if (member || can.Contains(PermissionKeys.ManageMembers) || can.Contains(PermissionKeys.AssignRoles))
        {
            menu.Add(new("Members", $"{url}?tab=members") { Icon = "people", Group = "People" });
        }

        if (member)
        {
            menu.Add(new("Permissions", $"{url}?tab=permissions") { Icon = "shield", Group = "People" });
        }

        if (member || can.Contains(PermissionKeys.ManageEngines) || can.Contains(PermissionKeys.UseEngines))
        {
            menu.Add(new("Engines", $"{url}?tab=engines") { Icon = "engine", Group = "AI" });
        }

        if (member)
        {
            menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book", Group = "AI" });
            menu.Add(new("Labels", $"{url}?tab=labels") { Icon = "label", Group = "Manage" });
        }

        if (can.Contains(PermissionKeys.Resources))
        {
            menu.Add(new("Resources", $"{url}?tab=resources") { Icon = "gauge", Group = "Manage" });
        }

        if (can.Contains(PermissionKeys.SuiteSettings) || can.Contains(PermissionKeys.RetireSuite) || can.Contains(PermissionKeys.DeleteSuite))
        {
            menu.Add(new("Settings", $"{url}?tab=settings") { Icon = "settings", Group = "Manage" });
        }

        return new()
        {
            Title = suite.Name,
            Icon = "suite",
            Url = url,
            Trail = Above(session),
            Menu = menu,
            Current = tab is null or "overview" ? url : $"{url}?tab={tab}",
            SuiteId = id,
        };
    }

    private async Task<Place> Product(string id, string? tab, Session session, CancellationToken cancellation = default)
    {
        ProductView product = await api.Send(new GetProduct { ProductId = id }, cancellation);
        string url = $"products/{id}";
        bool changes = product.Can.Contains(PermissionKeys.SeeChanges);
        bool files = product.Can.Contains(PermissionKeys.SeeFiles);
        List<HeaderLink> menu = [new("Overview", url) { Icon = "overview" }];
        if (changes)
        {
            menu.Add(new("Changes", $"{url}?tab=changes") { Icon = "list" });
        }

        // The newest line comes first, and its files stand for the product's.
        if (files && product.Lines.Count > 0)
        {
            menu.Add(new("Files", $"files?product={id}&line={product.Lines[0].Id}") { Icon = "folder" });
        }

        if (product.Actions.Count > 0 || product.Can.Contains(PermissionKeys.ManageActions) || files)
        {
            menu.Add(new("Actions", $"{url}?tab=actions") { Icon = "actions", Group = "Automation" });
        }

        if (changes)
        {
            menu.Add(new("Cycles", $"{url}?tab=cycles") { Icon = "cycle", Group = "Automation" });
        }

        menu.Add(new("Downloads", $"{url}?tab=downloads") { Icon = "download", Group = "Manage" });
        if (session.User is not null)
        {
            menu.Add(new("Permissions", $"{url}?tab=permissions") { Icon = "shield", Group = "Manage" });
            menu.Add(new("Settings", $"{url}?tab=settings") { Icon = "settings", Group = "Manage" });
        }

        return new()
        {
            Title = product.Name,
            Icon = "product",
            Url = url,
            Trail = [.. Above(session), await SuiteLink(product.SuiteId, cancellation)],
            Menu = menu,
            Current = tab is null or "overview" ? url : $"{url}?tab={tab}",
        };
    }

    private async Task<Place> Line(string id, string? tab, Session session, CancellationToken cancellation = default)
    {
        LineView line = await api.Send(new GetLine { LineId = id }, cancellation);
        ProductView product = await api.Send(new GetProduct { ProductId = line.Line.ProductId }, cancellation);
        string url = $"lines/{id}";
        bool changes = line.Can.Contains(PermissionKeys.SeeChanges);
        List<HeaderLink> menu = [];
        if (changes)
        {
            menu.Add(new("Board", url) { Icon = "columns" });
        }

        menu.Add(new("Releases", $"{url}?tab=releases") { Icon = "release" });
        menu.Add(new("Uses", $"{url}?tab=uses") { Icon = "link" });
        try
        {
            InstructionsView instructions = await api.Send(new GetInstructions { SuiteId = product.SuiteId }, cancellation);
            if (instructions.Items.Count > 0 && instructions.Lines.Any(item => item.LineId == id))
            {
                menu.Add(new("Instructions", $"{url}?tab=instructions") { Icon = "book" });
            }
        }
        catch (DevError)
        {
            // Instructions are for members.
        }

        if (line.TableLines.Count > 1 && line.Table.Count > 0)
        {
            menu.Add(new("Across lines", $"{url}?tab=across") { Icon = "line" });
        }

        if (line.Can.Contains(PermissionKeys.SeeFiles))
        {
            menu.Add(new("Files", $"files?product={product.Id}&line={id}") { Icon = "folder", Group = "Code" });
            menu.Add(new("Download zip", $"{DevRoutes.Zip}?product={product.Id}&line={id}") { Icon = "download", Group = "Code", Download = true });
        }

        string section = tab ?? (changes ? "changes" : "releases");
        return new()
        {
            Title = LineName(line.Line.Name, line.ProductName),
            Icon = "line",
            Url = url,
            Trail = [.. Above(session), await SuiteLink(product.SuiteId, cancellation), new(product.Name, $"products/{product.Id}") { Icon = "product" }],
            Menu = menu,
            Current = section == "changes" ? url : $"{url}?tab={section}",
        };
    }

    private async Task<Place> Change(string id, string? tab, Session session, CancellationToken cancellation = default)
    {
        ChangeView view = await api.Send(new GetChange { ChangeId = id }, cancellation);
        ChangeSummary change = view.Summary;
        string url = $"changes/{id}";
        List<HeaderLink> menu =
        [
            new("Discussion", $"{url}?tab=discussion") { Icon = "message", Count = view.Comments.Count },
            new("AI work", $"{url}?tab=work") { Icon = "spark" },
        ];
        if (view.HasFiles)
        {
            menu.Add(new("Changed files", $"{url}?tab=files") { Icon = "diff" });
        }

        if (view.Can.Contains(PermissionKeys.SeeFiles) && change.LineId is not null)
        {
            menu.Add(new("Files", $"files?product={change.ProductId}&change={id}") { Icon = "folder", Group = "Code" });
            menu.Add(new("Download zip", $"{DevRoutes.Zip}?product={change.ProductId}&change={id}") { Icon = "download", Group = "Code", Download = true });
        }

        HeaderLink? up = null;
        List<HeaderLink> trail = [.. Above(session), await SuiteLink(change.SuiteId, cancellation), new(change.ProductName, $"products/{change.ProductId}") { Icon = "product" }];
        if (change.LineId is not null)
        {
            trail.Add(new(LineName(change.LineName ?? "Line", change.ProductName), $"lines/{change.LineId}") { Icon = "line" });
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
        string url = $"releases/{id}";
        List<HeaderLink> menu = [new("Release", url) { Icon = "release" }];
        if (view.Can.Contains(PermissionKeys.SeeFiles))
        {
            menu.Add(new("Files", $"files?product={product.Id}&release={id}") { Icon = "folder", Group = "Code" });
            menu.Add(new("Download zip", $"{DevRoutes.Zip}?product={product.Id}&release={id}") { Icon = "download", Group = "Code", Download = true });
        }

        string name = product.Lines.FirstOrDefault(item => item.Id == release.LineId)?.Name ?? "Line";
        HeaderLink line = new(LineName(name, product.Name), $"lines/{release.LineId}") { Icon = "line" };
        return new()
        {
            Title = release.Version,
            Icon = "release",
            Url = url,
            Trail = [.. Above(session), await SuiteLink(product.SuiteId, cancellation), new(product.Name, $"products/{product.Id}") { Icon = "product" }, line],
            Up = UpToLine(line, product.Name),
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
            Trail = [.. Above(session), await SuiteLink(product.SuiteId, cancellation), new(product.Name, $"products/{product.Id}") { Icon = "product" }],
            Up = new("Actions", $"products/{product.Id}?tab=actions") { Icon = "actions" },
        };
    }

    // Files are those of a line, a release or a change, and are shown as part of it.
    private async Task<Place> Files(Dictionary<string, string> query, Session session, CancellationToken cancellation = default)
    {
        (string kind, Place place) = query.TryGetValue("change", out string? change) ? ("change", await Change(change, null, session, cancellation))
            : query.TryGetValue("release", out string? release) ? ("release", await Release(release, session, cancellation))
            : query.TryGetValue("line", out string? line) ? ("line", await Line(line, null, session, cancellation))
            : (string.Empty, Module("files", session));
        HeaderLink own = new(place.Title, place.Url) { Icon = place.Icon };
        return kind.Length == 0 ? place : place with
        {
            Current = $"files?product={query.GetValueOrDefault("product")}&{kind}={query[kind]}",
            Up = kind == "line" ? UpToLine(own, place.Trail[^1].Text) : own,
        };
    }

    // The levels above a suite.
    private IReadOnlyList<HeaderLink> Above(Session session)
    {
        Place module = Module(null, session);
        return [.. module.Trail, new(module.Title, module.Url) { Icon = module.Icon }];
    }

    private async Task<HeaderLink> SuiteLink(string id, CancellationToken cancellation = default)
    {
        SuiteList suites = await api.Send(new ListSuites(), cancellation);
        return new(suites.Suites.FirstOrDefault(suite => suite.Id == id)?.Name ?? "Suite", $"suites/{id}") { Icon = "suite" };
    }

    // Away from the levels around it, a version alone does not say of which product it is.
    private HeaderLink UpToLine(HeaderLink line, string product)
        => line.Text == "Main line" ? line : line with { Text = $"{product} {line.Text}" };

    // A rolling product's only line is named like the product, which says nothing under it.
    private string LineName(string line, string product) => line == product ? "Main line" : line;
}
