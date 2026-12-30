namespace Markwardt.Portal.Dev.Tests;

public sealed class SlugsTests
{
    [Theory]
    [InlineData("My Suite", "my-suite")]
    [InlineData("  Ada's  Game: Part 2! ", "adas-game-part-2")]
    [InlineData("Café Über", "cafe-uber")]
    [InlineData("a_b.c/d", "a-b-c-d")]
    [InlineData("The quick brown fox jumps over the lazy dog", "the-quick-brown-fox-jumps-over-the-lazy")]
    [InlineData("!!!", "")]
    public void ANameSuggestsItsWordsInLowercaseWithHyphens(string name, string urlId)
        => Assert.Equal(urlId, name.ToUrlId());
}
