namespace Markwardt.Portal.Dev.Worker.Tests;

public sealed class SpeechTests
{
    [Fact]
    public async Task ARecordingBecomesOneChannelAtSixteenKilohertz()
    {
        string path = Path.GetTempFileName();

        try
        {
            using (BinaryWriter writer = new(File.Create(path)))
            {
                short[] samples = [.. Enumerable.Range(0, 3200).Select(index => (short)(index % 2 == 0 ? 16384 : 0))];
                writer.Write("RIFF"u8);
                writer.Write(36 + (samples.Length * 2));
                writer.Write("WAVEfmt "u8);
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)2);
                writer.Write(32000);
                writer.Write(128000);
                writer.Write((short)4);
                writer.Write((short)16);
                writer.Write("data"u8);
                writer.Write(samples.Length * 2);

                foreach (short sample in samples)
                {
                    writer.Write(sample);
                }
            }

            float[] result = await new WaveReader().Read(path);

            Assert.Equal(800, result.Length);
            Assert.Equal(0.25f, result[10], 3);
            await File.WriteAllTextAsync(path, "not a recording");
            await Assert.ThrowsAsync<WorkerException>(() => new WaveReader().Read(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
