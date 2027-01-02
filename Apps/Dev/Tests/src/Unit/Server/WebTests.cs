namespace Markwardt.Portal.Dev.Tests;

public sealed class WebTests
{
    [Theory]
    [InlineData(503, false, 400)]
    [InlineData(503, true, 503)]
    [InlineData(404, true, 404)]
    public async Task OnlyARunnerIsToldThatWhatFailedMayPass(int status, bool isRunner, int answered)
    {
        Web web = new(Mock.Of<IAccess>(), Mock.Of<IPortal>(), NullLogger<Web>.Instance);

        IResult result = await web.Answer(new DefaultHttpContext(), () => throw new DevException("The worker is away.", status), isRunner);

        Assert.Equal(answered, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
    }
}
