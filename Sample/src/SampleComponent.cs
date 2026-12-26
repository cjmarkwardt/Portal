namespace Markwardt.Portal.Sample;

/// <summary>
/// A page as a Razor component, with the portal's header.
/// </summary>
internal sealed class SampleComponent : ComponentBase
{
    /// <inheritdoc />
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.AddMarkupContent(0, "<!doctype html><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><link rel=\"stylesheet\" href=\"/sample.css\"><title>Component</title>");
        builder.OpenComponent<PortalHeader>(1);
        builder.CloseComponent();
        builder.AddMarkupContent(2, "<main><h1>Component</h1></main>");
    }
}
