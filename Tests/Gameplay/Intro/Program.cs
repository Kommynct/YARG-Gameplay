using System;
using YARG.Audio.BASS;

// Interleaved channels, including a quiet onset in only one channel.
Equal(IntroSilence.FirstNonSilentSample(new[] { 0f, 0f, 0f, -0.00001f }, 4), 3);
Equal(IntroSilence.FirstNonSilentSample(new[] { 0.001f, 0.5f }, 2), 0);
Equal(IntroSilence.FirstNonSilentSample(new[] { 0.00001f, 0.00015f, 0.002f, 0.04f }, 4), 0);
Equal(IntroSilence.FirstNonSilentSample(new[] { 0f, 0f, 0f, 1f }, 3), -1);
Equal(IntroSilence.FirstNonSilentSample(new[] { 0f, float.NaN, 0f }, 3), 1);

// Keep one second before audio and two before the earliest chart event.
Equal(IntroSilence.GetStartPosition(8, 1, 20, 2, 0, 0), 7);
Equal(IntroSilence.GetStartPosition(8, 1, 5, 2, 1, 0), 2);
Equal(IntroSilence.GetStartPosition(8, 1, 5, 2, -1, 0), 4);
Equal(IntroSilence.GetStartPosition(8, 1, 0, 2, 0, 0), 0);
Equal(IntroSilence.GetStartPosition(0, 1, 8, 2, 0, 0), 0);
Equal(IntroSilence.GetStartPosition(8, 1, 20, 2, 0, 0.5), 6.5);
Console.WriteLine("PCM onset and timeline bounds passed.");

static void Equal(double actual, double expected)
{
    if (actual != expected)
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
