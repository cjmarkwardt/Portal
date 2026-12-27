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
internal sealed class LineRules(IAccess access) : ILineRules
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
                throw new DevException($"{Name(suite, line)} would use itself through the lines it uses.");
            }

            string? twice = closure.Append(line).GroupBy(item => item.ProductId).FirstOrDefault(group => group.Count() > 1)?.Key;
            if (twice is not null)
            {
                throw new DevException($"{Name(suite, line)} would get {suite.Products.Find(twice)?.Name} twice, through the lines it uses.");
            }

            foreach (LineData used in line.Uses.Select(suite.Lines.Find).OfType<LineData>())
            {
                CheckSight(suite, suite.Products.Find(line.ProductId)!, suite.Products.Find(used.ProductId)!);
            }
        }
    }

    private void CheckSight(SuiteState suite, ProductData user, ProductData used)
    {
        IEnumerable<string> columns = access.Ladder(suite.Data)
            .Concat(suite.Data.Roles.Where(role => role.IsSide && (role.ProductId is null || role.ProductId == user.Id || role.ProductId == used.Id)).Select(role => role.Id));
        foreach (string column in columns)
        {
            if (access.Granted(suite.Data, user, column, PermissionKeys.SeeFiles) && !access.Granted(suite.Data, used, column, PermissionKeys.SeeFiles))
            {
                throw new DevException($"{user.Name} uses {used.Name}, so everyone who may see the files of {user.Name} must be able to see those of {used.Name}, and {access.RoleName(suite.Data, column)} could not.");
            }
        }
    }

    private string Name(SuiteState suite, LineData line)
    {
        ProductData product = suite.Products.Find(line.ProductId)!;
        return product.Kind == ProductKind.Rolling ? product.Name : $"{product.Name} {line.Major}.{line.Minor}";
    }
}
