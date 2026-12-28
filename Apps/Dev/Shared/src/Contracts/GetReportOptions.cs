namespace Markwardt.Portal.Dev.Shared;

/// <summary>
/// What the one asking may settle while reporting on a product.
/// </summary>
public sealed record GetReportOptions : IRequest<ReportOptions>
{
    /// <summary>The product.</summary>
    public required string ProductId { get; init; }
}
