namespace Markwardt.Portal.Dev.Tests;

/// <summary>The parts of the file browser that hold no page: its tree, what an address leads to, and code line by line.</summary>
public sealed class FileBrowserTests
{
    private readonly Dictionary<string, List<FileEntry>> files = new()
    {
        [""] = [Folder("docs"), Folder("src"), File("ReadMe.md"), File("notes.txt")],
        ["docs"] = [File("docs/a.md")],
        ["src"] = [Folder("src/deep"), File("src/README"), File("src/README.md")],
        ["src/deep"] = [File("src/deep/x.cs")],
    };

    private readonly List<string> listed = [];

    [Fact]
    public async Task ATreeReadsAFolderWhenItIsOpened()
    {
        IFileTree tree = Tree();

        await tree.Refresh();
        Assert.Equal([""], listed);
        await tree.Toggle("src");

        Assert.Equal(["docs", "src", "src/deep", "src/README", "src/README.md", "ReadMe.md", "notes.txt"], tree.Rows.Select(row => row.Entry.Path));
        Assert.Equal([0, 0, 1, 1, 1, 0, 0], tree.Rows.Select(row => row.Depth));
        await tree.Toggle("src");
        Assert.Equal(4, tree.Rows.Count);
    }

    [Fact]
    public async Task ATreeOpensAtAFile()
    {
        IFileTree tree = Tree();
        await tree.Refresh();

        await tree.Reveal("src/deep/x.cs");

        Assert.Contains(tree.Rows, row => row.Entry.Path == "src/deep/x.cs" && row.Depth == 2);
        Assert.DoesNotContain(tree.Rows, row => row.Entry.Path == "docs/a.md");
    }

    [Fact]
    public async Task ATreeReadAgainKeepsWhatIsOpenAndDropsWhatIsGone()
    {
        IFileTree tree = Tree();
        await tree.Refresh();
        await tree.Reveal("src/deep");
        await tree.Toggle("docs");
        files.Remove("src");
        files[""].RemoveAll(entry => entry.Path == "src");
        listed.Clear();

        await tree.Refresh();

        Assert.Equal(["", "docs"], listed);
        Assert.Equal(["docs", "docs/a.md", "ReadMe.md", "notes.txt"], tree.Rows.Select(row => row.Entry.Path));
    }

    [Theory]
    [InlineData("notes.txt", "notes.txt", null, false)]
    [InlineData("src", "src/README.md", "src", false)]
    [InlineData("docs", null, "docs", false)]
    [InlineData("src/gone.cs", null, null, true)]
    public async Task APathLeadsToAFileAFoldersReadmeOrNothing(string path, string? file, string? folder, bool isMissing)
    {
        FileFound found = await Api().Locate(new() { ProductId = "p", LineId = "l" }, path);

        Assert.Equal((file, folder, isMissing), (found.File, found.Folder, found.IsMissing));
    }

    [Fact]
    public async Task TheReadmeOfTheRootIsFoundInAnyLetterCase()
        => Assert.Equal("ReadMe.md", await Api().Readme(new() { ProductId = "p", LineId = "l" }, string.Empty));

    [Fact]
    public void SpansThatGoOnOverLinesAreClosedAndOpenedAgain()
    {
        IReadOnlyList<string> lines = "<span class=\"hljs-comment\">/* a\nb\n<span class=\"x\">c</span> */</span> d".SplitLines();

        Assert.Equal(
            ["<span class=\"hljs-comment\">/* a</span>", "<span class=\"hljs-comment\">b</span>", "<span class=\"hljs-comment\"><span class=\"x\">c</span> */</span> d"],
            lines);
    }

    [Fact]
    public void OnlySpansOfClassesAreKeptAsMarkup()
        => Assert.Equal("<span class=\"hljs-title class_\">A</span>&lt;img src=x>&lt;span onclick=\"x\">", "<span class=\"hljs-title class_\">A</span><img src=x><span onclick=\"x\">".OnlySpans);

    [Theory]
    [InlineData("src/App.cs", "csharp")]
    [InlineData("Page.razor", "xml")]
    [InlineData("scripts/INSTALL.SH", "bash")]
    [InlineData("build/Dockerfile", "dockerfile")]
    [InlineData("CMakeLists.txt", "cmake")]
    [InlineData("notes.txt", null)]
    [InlineData("LICENSE", null)]
    [InlineData("go", null)]
    public void TheLanguageIsToldByTheName(string path, string? language)
        => Assert.Equal(language, path.Language);

    [Fact]
    public void FilesAreNamedToWhatDownloadsThem()
        => Assert.Equal(
            ("product=p&line=l", "product=p&release=r", "product=p&change=c"),
            (new FileTarget { ProductId = "p", LineId = "l" }.Query, new FileTarget { ProductId = "p", ReleaseId = "r" }.Query, new FileTarget { ProductId = "p", ChangeId = "c" }.Query));

    private static FileEntry File(string path) => new() { Path = path, Name = path[(path.LastIndexOf('/') + 1)..] };

    private static FileEntry Folder(string path) => File(path) with { IsFolder = true };

    private FileTree Tree()
        => new((folder, _) =>
        {
            listed.Add(folder);
            return Task.FromResult<IReadOnlyList<FileEntry>>([.. files.GetValueOrDefault(folder) ?? []]);
        });

    private IDevApi Api()
    {
        Mock<IDevApi> api = new();
        api.Setup(x => x.Send(It.IsAny<ListFiles>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IRequest<FileList> request, CancellationToken _) => new FileList { Files = files.GetValueOrDefault(((ListFiles)request).Path) ?? [] });
        return api.Object;
    }
}
