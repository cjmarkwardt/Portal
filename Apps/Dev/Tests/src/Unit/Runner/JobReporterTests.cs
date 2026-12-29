namespace Markwardt.Portal.Dev.Tests;

/// <summary>
/// What a runner tells Dev while a job goes on.
/// </summary>
public sealed class JobReporterTests
{
    [Fact]
    public async Task Sends_the_latest_of_what_is_being_done_with_what_was_printed()
    {
        List<ReportJob> sent = [];
        Mock<IDevClient> client = new();
        client.Setup(item => item.Send(It.IsAny<IRequest<Done>>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<Done> request, CancellationToken _) => sent.Add((ReportJob)request))
            .ReturnsAsync(new Done());

        await using (JobReporter reporter = new(client.Object, "job"))
        {
            reporter.Show("Downloading files", 10);
            reporter.Show("Downloading files", 90);
            reporter.Write("line");
        }

        ReportJob last = sent[^1];
        Assert.Equal(("job", "Downloading files", 90), (last.JobId, last.Activity, last.Progress));
        Assert.Contains("line", string.Concat(sent.Select(report => report.Output)), StringComparison.Ordinal);
    }
}
