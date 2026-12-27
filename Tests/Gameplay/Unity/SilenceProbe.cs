// Compile into a disposable player. Run on the main thread after BASS initialization.
// The streams are decode-only and never attached to an output.
using System;
using System.IO;
using ManagedBass;
using YARG.Audio.BASS;
using YARG.Core.Audio;

internal static class SilenceProbe
{
    public static void Run()
    {
        // Reuse a previously populated buffer for digital silence, then change
        // the order of the stems that determine the earliest and latest edges.
        Check((2, 4), (1, 3));
        Check((0, 0), (0, 0));
        Check((1, 3), (2, 4));
        Check((0, 1), (4, 6));
    }

    private static void Check((int Start, int End) first, (int Start, int End) second)
    {
        using var a = Wave(first.Start, first.End);
        using var b = Wave(second.Start, second.End);
        using var pipeline = BassStemPipeline.Create(44100, 2, BassFlags.Float | BassFlags.Decode,
            withWhammyFx: false, withCompressor: false);
        if (pipeline == null ||
            !pipeline.AddStems(a, new[] { new StemMixer.StemInfo(SongStem.Song) }, out var song) ||
            !pipeline.AddStems(b, new[] { new StemMixer.StemInfo(SongStem.Guitar) }, out var guitar))
            throw new Exception("Cannot prepare silence fixture: " + Bass.LastError);

        int left = song[0].SourceHandle, right = guitar[0].SourceHandle;
        long leftPosition = Bass.ChannelGetPosition(left), rightPosition = Bass.ChannelGetPosition(right);
        var (onset, tail) = pipeline.AnalyzeSilence();
        double end = Math.Max(first.End, second.End);
        if ((end == 0 ? !double.IsNaN(onset) : onset != Math.Min(first.Start, second.Start)) ||
            tail != end || Bass.ChannelGetPosition(left) != leftPosition || Bass.ChannelGetPosition(right) != rightPosition)
            throw new Exception($"Unexpected boundaries ({onset}, {tail}) or decoder position changed.");
    }

    private static MemoryStream Wave(int start, int end)
    {
        const int rate = 44100, bytes = 6 * rate * 4;
        var stream = new MemoryStream(bytes + 44);
        using var wave = new BinaryWriter(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        wave.Write("RIFF".ToCharArray());
        wave.Write(36 + bytes);
        wave.Write("WAVEfmt ".ToCharArray());
        wave.Write(16);
        wave.Write((short)1);
        wave.Write((short)2);
        wave.Write(rate);
        wave.Write(rate * 4);
        wave.Write((short)4);
        wave.Write((short)16);
        wave.Write("data".ToCharArray());
        wave.Write(bytes);
        for (int i = 0; i < 6 * rate; i++)
        {
            short sample = (short)(i >= start * rate && i < end * rate ? 1000 : 0);
            wave.Write(sample);
            wave.Write(sample);
        }
        stream.Position = 0;
        return stream;
    }
}
