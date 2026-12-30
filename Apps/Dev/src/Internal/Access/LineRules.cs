namespace Markwardt.Portal.Dev;

/// <summary>What the lines of other products a line uses must keep to.</summary>
internal interface ILineRules
{
    /// <summary>Everything a line uses, directly or through others.</summary>
    /// <param name="suite">The suite.</param>
    /// <param name="line">The line.</param>
    /// <returns>The lines, each once.</returns>
    IReadOnlyList<LineData> Closure(SuiteState suite, LineData line);

    /// <summary>Checks every line of a suite.</summary>
    /// <param name="suite">The suite.</param>
    /// <exception cref="DevException">Lines use each other in a circle, hold a product twice, or use files fewer may see.</exception>
    void Check(SuiteState suite);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
/// <param name="people">The users.</param>
internal sealed class LineRules(IAccess access, IPeople people) : ILineRules
{
    /// <inheritdoc />
    public IReadOnlyList<LineData> Closure(SuiteState suite, LineData line)
    {
        List<LineData> found = [];
        HashSet<string> seen = [line.Id];
        Queue<LineData> waiting = new([line]);
        while (waiting.TryDequeue(out LineData? next))
        {
            foreach (string id in next.Uses)
            {
                if (seen.Add(id) && suite.Lines.Find(id) is { } used)
                {
                    found.Add(used);
                    waiting.Enqueue(used);
                }
            }
        }

        return found;
    }

    /// <inheritdoc />
    public void Check(SuiteState suite)
    {
        foreach (LineData line in suite.Lines)
        {
            IReadOnlyList<LineData> closure = Closure(suite, line);
            if (closure.Any(used => used.Uses.Contains(line.Id)))
            {
                throw new DevException($"{Name(suite, line)} would use itself through what it uses.");
            }

            string? twice = closure.Append(line).GroupBy(item => item.ProductId).FirstOrDefault(group => group.Count() > 1)?.Key;
            if (twice is not null)
            {
                throw new DevException($"{Name(suite, line)} would get {suite.Products.Find(twice)?.Name} twice, through what it uses.");
            }

            foreach (LineData used in line.Uses.Select(suite.Lines.Find).OfType<LineData>())
            {
                CheckSight(suite, suite.Products.Find(line.ProductId)!, suite.Products.Find(used.ProductId)!);
            }
        }
    }

    private void CheckSight(SuiteState suite, ProductData user, ProductData used)
    {
        Role needed = access.SourceRole(suite.Data, used);
        if (needed > access.SourceRole(suite.Data, user))
        {
            throw Refused(user, used, needed == Role.Owner ? "only owners get it" : $"it takes the {needed.ToString().ToLowerInvariant()} role");
        }

        // Open reporting gives any signed-in user what a reporter gets, the source included.
        if (needed == Role.Reporter && access.SourceRole(suite.Data, user) == Role.Reporter && access.IsOpen(suite.Data, user) && !access.IsOpen(suite.Data, used))
        {
            throw Refused(user, used, "not every signed-in user does");
        }

        // A role set on one of the two products can part them for that member alone.
        string? without = access.Actual(() => suite.Data.Members.Keys.FirstOrDefault(id =>
            access.Has(suite.Data, id, PermissionKeys.SeeFiles, user) && !access.Has(suite.Data, id, PermissionKeys.SeeFiles, used)));
        if (without is not null)
        {
            throw Refused(user, used, $"{people.Person(without).Name} could not");
        }
    }

    private DevException Refused(ProductData user, ProductData used, string why)
        => new($"{user.Name} uses {used.Name}, so everyone who gets the source of {user.Name} must get that of {used.Name}, and {why}.");

    private string Name(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        return product.Kind == ProductKind.Rolling ? product.Name : $"{product.Name} {line.Major}.{line.Minor}";
    }
}
