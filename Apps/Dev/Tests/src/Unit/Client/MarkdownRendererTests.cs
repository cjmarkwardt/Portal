namespace Markwardt.Portal.Dev.Tests;

public sealed class MarkdownRendererTests
{
    private readonly MarkdownRenderer renderer = new();

    [Fact]
    public void MermaidIsKeptApartToBeDrawn()
    {
        IReadOnlyList<MarkdownPart> parts = renderer.Render("# Flow\n\n```mermaid\ngraph TD; a-->b\n```\n");

        Assert.Equal(2, parts.Count);
        Assert.Contains("<h1>Flow</h1>", parts[0].Html, StringComparison.Ordinal);
        Assert.Equal("graph TD; a-->b", parts[1].Diagram?.Trim());
    }

    [Fact]
    public void OnlyPicturesFromBesideTheTextAreLookedFor()
    {
        IReadOnlyList<string> pictures = renderer.Pictures("![a](img/a.png) ![b](/b.svg) ![c](https://example.com/c.png) ![d](//example.com/d.png) ![e](data:image/png;base64,AA==) [f](f.png) ![a again](img/a.png)");

        Assert.Equal(["img/a.png", "/b.svg"], pictures);
    }

    [Fact]
    public void APictureFoundIsShownAndAnyOtherStaysALink()
    {
        string html = renderer.Render("![a](a.png) ![b](https://example.com/b.png)", new Dictionary<string, string> { ["a.png"] = "data:image/png;base64,AA==" })[0].Html!;

        Assert.Contains("<img src=\"data:image/png;base64,AA==\" alt=\"a\"", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"https://example.com/b.png\">b</a>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("README.md", "logo.png", "logo.png")]
    [InlineData("docs/guide.md", "img/a.png", "docs/img/a.png")]
    [InlineData("docs/guide.md", "./a.png?raw=true", "docs/a.png")]
    [InlineData("docs/guide.md", "../logo%20big.png#top", "logo big.png")]
    [InlineData("docs/guide.md", "/assets/a.png", "assets/a.png")]
    [InlineData("README.md", "../outside.png", null)]
    public void AnAddressInADocumentIsReadFromWhereTheDocumentIs(string file, string address, string? expected)
        => Assert.Equal(expected, renderer.Locate(file, address));
}
