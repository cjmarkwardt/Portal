namespace Markwardt.Portal.Dev;

/// <summary>
/// The daily limits on reports and comments by people with no role; only within <see cref="IStore.Run{T}" />.
/// </summary>
internal interface IPostLimits
{
    /// <summary>
    /// Counts a report or comment of someone with no role there, refusing it where their account or their address
    /// has reached the day's limit.
    /// </summary>
    /// <param name="suite">The suite.</param>
    /// <param name="product">The product.</param>
    /// <param name="caller">Who sends it.</param>
    /// <param name="isReport">Whether it is a report rather than a comment.</param>
    void Take(SuiteState suite, ProductData product, Caller caller, bool isReport);

    /// <summary>Forgets what is older than the limits count.</summary>
    /// <param name="suite">The suite.</param>
    void Expire(SuiteState suite);
}

/// <inheritdoc />
/// <param name="access">The permissions.</param>
/// <param name="time">The clock.</param>
internal sealed class PostLimits(IAccess access, TimeProvider time) : IPostLimits
{
    private readonly TimeSpan day = TimeSpan.FromDays(1);

    /// <inheritdoc />
    public void Take(SuiteState suite, ProductData product, Caller caller, bool isReport)
    {
        string userId = caller.Require().Id;
        if (access.HasOwnRole(suite.Data, userId, product))
        {
            return;
        }

        Expire(suite);
        bool isApart = HasOwnLimits(product);
        List<PostData> counted = [.. suite.Data.Posts.Where(post => post.IsReport == isReport
            && (isApart ? post.ProductId == product.Id : !(suite.Products.Find(post.ProductId) is { } other && HasOwnLimits(other))))];
        int limit = isReport ? product.ReportLimit ?? suite.Data.ReportLimit : product.CommentLimit ?? suite.Data.CommentLimit;
        if (limit >= 0 && (counted.Count(post => post.UserId == userId) >= limit
            || (caller.Address is { } address && counted.Count(post => post.Address == address) >= limit)))
        {
            throw new DevException($"The limit of {limit} {(isReport ? "reports" : "comments")} a day is reached. Try again later.");
        }

        suite.Data.Posts.Add(new() { UserId = userId, Address = caller.Address, IsReport = isReport, ProductId = product.Id, Time = time.GetUtcNow() });
    }

    /// <inheritdoc />
    public void Expire(SuiteState suite)
    {
        DateTimeOffset before = time.GetUtcNow() - day;
        suite.Data.Posts.RemoveAll(post => post.Time <= before);
    }

    private bool HasOwnLimits(ProductData product)
        => product.ReportLimit is not null || product.CommentLimit is not null;
}
