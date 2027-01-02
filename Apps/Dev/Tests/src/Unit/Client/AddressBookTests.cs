namespace Markwardt.Portal.Dev.Tests;

public sealed class AddressBookTests
{
    private readonly Mock<IDevApi> api = new();

    [Fact]
    public async Task WhatWasJustAskedOrItsReadableFormIsNotAskedAgain()
    {
        Answer("_/changes/c", "s/p/changes/1");
        AddressBook book = new(api.Object);

        await book.Find("_/changes/c");
        await book.Find("_/changes/c");
        ResolvedAddress found = await book.Find("s/p/changes/1");

        Assert.Equal("c", found.Id);
        api.Verify(server => server.Send(It.IsAny<IRequest<ResolvedAddress>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhatASuitesAddressOpensIsAskedAgain()
    {
        Answer("s", "s");
        AddressBook book = new(api.Object);

        await book.Find("s");
        await book.Find("s");

        api.Verify(server => server.Send(It.IsAny<IRequest<ResolvedAddress>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task AFailureIsNotRemembered()
    {
        api.SetupSequence(server => server.Send(It.IsAny<IRequest<ResolvedAddress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DevError("No."))
            .ReturnsAsync(new ResolvedAddress { Kind = AddressKind.Suite, Id = "s", SuiteId = "s", Path = "s" });
        AddressBook book = new(api.Object);

        await Assert.ThrowsAsync<DevError>(() => book.Find("s"));

        Assert.Equal("s", (await book.Find("s")).Id);
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("_/agents", false, false)]
    [InlineData("_/runners", false, false)]
    [InlineData("_/not-found", false, false)]
    [InlineData("_/runs/r", false, false)]
    [InlineData("css", true, true)]
    [InlineData("agents", true, true)]
    [InlineData("_/suites/s", true, true)]
    [InlineData("runners/app", true, false)]
    [InlineData("s/-/changes/1", true, false)]
    [InlineData("s.git", true, false)]
    [InlineData("s/p.git", true, false)]
    [InlineData("_/changes/c", true, false)]
    public void APathSaysByItsFormWhetherItMayNameASuiteOrWhatIsInOne(string path, bool isEntity, bool isSuiteRoot)
        => Assert.Equal((isEntity, isSuiteRoot), (path.IsEntity, path.IsSuiteRoot));

    private void Answer(string asked, string path)
        => api.Setup(server => server.Send(It.Is<IRequest<ResolvedAddress>>(request => ((ResolveAddress)request).Path == asked), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResolvedAddress { Kind = AddressKind.Change, Id = "c", SuiteId = "s", ProductId = "p", Path = path });
}
