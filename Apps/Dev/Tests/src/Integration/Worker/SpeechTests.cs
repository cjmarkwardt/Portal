namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class SpeechTests
{
    [Fact]
    public async Task WhatIsNoRecordingIsRefusedWithoutFetchingTheModel()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string path = Path.Combine(worker.Root, "note.wav");
        await File.WriteAllTextAsync(path, "not a recording");

        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(new Transcribe { AudioPath = path }));

        Assert.Contains("WAV", error.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateDirectories(worker.Root, "models", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task AModelThatIsThereFromBeforeIsUsedAndNotFetchedAgain()
    {
        await using WorkerFixture worker = await WorkerFixture.Start(false);
        string path = Path.Combine(worker.Root, "note.wav");
        await File.WriteAllBytesAsync(path, Silence());
        string model = Path.Combine(Directory.CreateDirectory(Path.Combine(worker.Data, "models")).FullName, "ggml-base.bin");
        await File.WriteAllTextAsync(model, "no real model");

        // That it cannot be read shows that it was what was opened.
        InvalidOperationException error = await Assert.ThrowsAsync<InvalidOperationException>(() => worker.Send(new Transcribe { AudioPath = path }));

        Assert.Contains("whisper", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("no real model", await File.ReadAllTextAsync(model));
        Assert.Equal([model], Directory.GetFiles(Path.GetDirectoryName(model)!));
    }

    // A second of it, as the browser records.
    private byte[] Silence()
    {
        using MemoryStream content = new();
        using BinaryWriter writer = new(content);
        int size = 32000;
        writer.Write("RIFF"u8);
        writer.Write(36 + size);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(16000);
        writer.Write(32000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(size);
        writer.Write(new byte[size]);
        return content.ToArray();
    }
}
