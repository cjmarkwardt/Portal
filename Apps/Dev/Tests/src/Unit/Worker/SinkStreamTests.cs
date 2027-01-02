namespace Markwardt.Portal.Dev.Worker.Tests;

/// <summary>What git writes arrives in pieces cut anywhere.</summary>
public sealed class SinkStreamTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(1000)]
    public async Task PartsAreCutAtTheirSeparatorsInTurn(int size)
    {
        List<string> parts = [];
        await using PartStream stream = new("\0\n", 5, part =>
        {
            parts.Add(part);
            return parts.Count < 4;
        });

        await Write(stream, "é\0one\ntwo\n\0longest\nmore\0", size);

        Assert.Equal(["é", "one", "two\n", "longe"], parts);
        Assert.True(stream.IsOver);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(1000)]
    public async Task BlobsAreReadBySizeWhateverTheyHold(int size)
    {
        List<string> seen = [];
        StringBuilder content = new();
        await using BlobStream stream = new(
            (blob, length, _) =>
            {
                seen.Add($"{blob}:{length}");
                return ValueTask.CompletedTask;
            },
            (bytes, _) =>
            {
                content.Append(Encoding.UTF8.GetString(bytes.Span));
                return ValueTask.CompletedTask;
            },
            _ =>
            {
                seen.Add(content.ToString());
                content.Clear();
                return ValueTask.CompletedTask;
            });

        await Write(stream, "aa blob 5\na\nb 1\nbb blob 0\n\ncc missing\ndd blob 2\n\n\n\n", size);

        Assert.Equal(["aa:5", "a\nb 1", "bb:0", "", "cc:", "dd:2", "\n\n"], seen);
    }

    [Fact]
    public async Task WhatFailsToBeTakenEndsTheProgramAndIsThrown()
    {
        await using PartStream stream = new("\n", 5, _ => throw new InvalidOperationException("No."));

        InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => stream.Run(async stop =>
        {
            await stream.WriteAsync("a\n"u8.ToArray());
            await Task.Delay(Timeout.Infinite, stop);
            return new() { ExitCode = 0 };
        }));

        Assert.Equal("No.", thrown.Message);
    }

    private static async Task Write(Stream stream, string text, int size)
    {
        foreach (byte[] piece in Encoding.UTF8.GetBytes(text).Chunk(size))
        {
            await stream.WriteAsync(piece);
        }
    }
}
