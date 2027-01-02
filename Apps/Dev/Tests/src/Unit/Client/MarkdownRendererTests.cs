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

    [Fact]
    public void AFilesLinesAreJoinedAndItsHeadingsAreNamedAsOnGitHub()
    {
        string html = string.Concat(renderer.Render("## How To Install!\none\ntwo", file: Document()).Select(part => part.Html));

        Assert.Contains("<h2 id=\"v-md-how-to-install\">", html, StringComparison.Ordinal);
        Assert.Contains("one\ntwo", html, StringComparison.Ordinal);
        Assert.Contains("<br />", string.Concat(renderer.Render("one\ntwo").Select(part => part.Html)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[a](other.md)", "/docs/other.md")]
    [InlineData("[a](../src/)", "/src")]
    [InlineData("[a](/LICENSE)", "/LICENSE")]
    [InlineData("[a](#install)", "/docs/read.md#install")]
    [InlineData("[a](other.md#use)", "/docs/other.md#use")]
    [InlineData("[a](../../outside)", "/docs/read.md")]
    [InlineData("![a](shot.png)", "/docs/shot.png")]
    [InlineData("[a](javascript:alert)", "#")]
    [InlineData("[a](https://elsewhere.test/x)", "https://elsewhere.test/x")]
    public void AFilesLinksLeadToTheFilesTheyName(string text, string address)
    {
        string html = string.Concat(renderer.Render(text, file: Document()).Select(part => part.Html));

        Assert.Contains($"href=\"{(address.StartsWith('/') ? "https://files.test" + address : address)}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void CodeThatNamesItsLanguageIsWrittenAsItWasColored()
    {
        string text = "- item\n\n  ```cs\n  int a;\n  ```\n\n```\nplain <b>\n```";
        (string Language, string Code) block = Assert.Single(renderer.Codes(text));

        string html = string.Concat(renderer.Render(text, file: Document() with { Highlighted = new Dictionary<(string Language, string Code), string> { [block] = "<span class=\"k\">int</span> a;" } }).Select(part => part.Html));

        Assert.Equal(("cs", "int a;"), block);
        Assert.Contains("<span class=\"k\">int</span> a;", html, StringComparison.Ordinal);
        Assert.Contains("plain &lt;b&gt;", html, StringComparison.Ordinal);
    }

    private FileDocument Document()
        => new() { Path = "docs/read.md", Prefix = "v-", Link = (path, heading) => $"https://files.test/{path}{(heading is null ? null : $"#{heading}")}" };
}

