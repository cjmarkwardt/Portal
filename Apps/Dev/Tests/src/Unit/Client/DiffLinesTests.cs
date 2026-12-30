namespace Markwardt.Portal.Dev.Tests;

public sealed class DiffLinesTests
{
    [Theory]
    [InlineData("a\nb\nc\n", "a\nB\nc\n", " a|-b|+B| c")]
    [InlineData("a\nc", "a\nb\nc", " a|+b| c")]
    [InlineData("a\nb\nc", "a\nc", " a|-b| c")]
    [InlineData("a\nb", "a\nb", " a| b")]
    [InlineData("x\ny", "p\nq", "-x|-y|+p|+q")]
    [InlineData(null, "a\nb", " a| b")]
    public void AScriptIsShownWholeMarkedByWhatDiffersFromTheApprovedOne(string? approved, string script, string expected)
        => Assert.Equal(expected, string.Join('|', script.Since(approved).Select(line => $"{line.Kind}{line.Text}")));

    [Fact]
    public void LinesKeepTheirNumbersOnBothSides()
        => Assert.Equal([(1, 1), (2, null), (null, 2), (3, 3)], "a\nB\nc".Since("a\nb\nc").Select(line => (line.Old, line.New)));
}
