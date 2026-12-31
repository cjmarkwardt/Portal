namespace Markwardt.Portal.Dev.Tests;

/// <summary>A runner moves with Dev's address, on the word of Dev alone.</summary>
public sealed class DevAddressTests
{
    private readonly Dictionary<string, string> answers = [];

    private readonly Mock<IConfigStore> configs = new();

    private RunnerConfig saved = new() { Url = "https://dev.example/", MachineId = "machine" };

    public DevAddressTests()
        => configs.Setup(item => item.Change(It.IsAny<Func<RunnerConfig?, RunnerConfig>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Func<RunnerConfig?, RunnerConfig> change, CancellationToken _) => saved = change(saved));

    [Fact]
    public async Task ARunnerMovesToTheAddressDevAnswersAtSayingSo()
    {
        answers["https://dev.example"] = "https://new.example/";
        answers["https://new.example"] = "https://new.example/";
        DevAddress address = Address();

        await address.Ask();

        Assert.Equal(("https://new.example/", "https://new.example/"), (address.Url, saved.Url));
    }

    [Theory]
    [InlineData("https://gone.example/", null)]
    [InlineData("https://other.example/", "https://elsewhere.example/")]
    [InlineData("http://new.example/", "http://new.example/")]
    public async Task AnAddressThatDoesNotAnswerAsDevOrIsOpenIsNotTaken(string said, string? there)
    {
        if (there is not null)
        {
            answers[said.TrimEnd('/')] = there;
        }

        DevAddress address = Address();

        await address.Follow(said);

        Assert.Equal(("https://dev.example/", "https://dev.example/"), (address.Url, saved.Url));
    }

    private DevAddress Address()
        => new(
            "https://dev.example/",
            at =>
            {
                Mock<IDevClient> client = new();
                client.Setup(item => item.Send(It.IsAny<GetAddress>(), It.IsAny<CancellationToken>()))
                    .Returns(() => answers.TryGetValue(at.TrimEnd('/'), out string? url)
                        ? Task.FromResult(new CurrentAddress { Url = url })
                        : Task.FromException<CurrentAddress>(new HttpRequestException("Nothing answers there.")));
                return client.Object;
            },
            configs.Object,
            TimeProvider.System,
            TextWriter.Null);
}
