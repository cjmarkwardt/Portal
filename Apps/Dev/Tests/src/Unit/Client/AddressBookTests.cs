namespace Markwardt.Portal.Dev.Tests;

public sealed class AddressBookTests
{
    private readonly Mock<IDevApi> api = new();

    [Fact]
    public async Task WhatWasJustAskedOrItsReadableFormIsNotAskedAgain()
    {
        Answer("changes/c", "suites/s/products/p/changes/1");
        AddressBook book = new(api.Object);

        await book.Find("changes/c");
        await book.Find("changes/c");
        ResolvedAddress found = await book.Find("suites/s/products/p/changes/1");

        Assert.Equal("c", found.Id);
        api.Verify(server => server.Send(It.IsAny<IRequest<ResolvedAddress>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task WhatASuitesAddressOpensIsAskedAgain()
    {
        Answer("suites/s", "suites/s/products/s");
        AddressBook book = new(api.Object);

        await book.Find("suites/s");
        await book.Find("suites/s");

        api.Verify(server => server.Send(It.IsAny<IRequest<ResolvedAddress>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task AFailureIsNotRemembered()
    {
        api.SetupSequence(server => server.Send(It.IsAny<IRequest<ResolvedAddress>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new DevError("No."))
            .ReturnsAsync(new ResolvedAddress { Kind = AddressKind.Suite, Id = "s", SuiteId = "s", Path = "suites/s" });
        AddressBook book = new(api.Object);

        await Assert.ThrowsAsync<DevError>(() => book.Find("suites/s"));

        Assert.Equal("s", (await book.Find("suites/s")).Id);
    }

    private void Answer(string asked, string path)
        => api.Setup(server => server.Send(It.Is<IRequest<ResolvedAddress>>(request => ((ResolveAddress)request).Path == asked), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResolvedAddress { Kind = AddressKind.Change, Id = "c", SuiteId = "s", ProductId = "p", Path = path });
}
