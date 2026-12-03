using System;
using YARG.Audio.BASS;

// Interleaved channels, including a quiet onset in only one channel.
Check(!IntroSilence.IsSilent(new[] { 0f, 0f, 0f, -0.00001f }, 4, 2));
Check(!IntroSilence.IsSilent(new[] { 0.001f, 0.5f }, 2, 1));
Check(!IntroSilence.IsSilent(new[] { 0.00001f, 0.00015f, 0.002f, 0.04f }, 4, 1));
Check(IntroSilence.IsSilent(new[] { 0f, 0f, 0f, 1f }, 3, 1));
Check(!IntroSilence.IsSilent(new[] { 0f, float.NaN, 0f }, 3, 1));

var random = new Random(148);
var lowNoise = new float[4096];
var quietTone = new float[4096];
var fade = new float[4096];
for (int i = 0; i < quietTone.Length; i += 2)
{
    lowNoise[i] = (float) (random.NextDouble() - 0.5) * 0.00018f;
    lowNoise[i + 1] = (float) (random.NextDouble() - 0.5) * 0.00018f;
    quietTone[i + 1] = 0.000016f * MathF.Sin(i * 0.04f);
    fade[i + 1] = quietTone[i + 1] * (i / (float) fade.Length);
}
Check(IntroSilence.IsSilent(lowNoise, lowNoise.Length, 2));
Check(!IntroSilence.IsSilent(quietTone, quietTone.Length, 2));
Check(!IntroSilence.IsSilent(fade, fade.Length, 2));

// Keep one second before audio and two before the earliest chart event.
Equal(IntroSilence.GetStartPosition(8, 1, 20, 2, 0, 0), 7);
Equal(IntroSilence.GetStartPosition(8, 1, 5, 2, 1, 0), 2);
Equal(IntroSilence.GetStartPosition(8, 1, 5, 2, -1, 0), 4);
Equal(IntroSilence.GetStartPosition(8, 1, 0, 2, 0, 0), 0);
Equal(IntroSilence.GetStartPosition(0, 1, 8, 2, 0, 0), 0);
Equal(IntroSilence.GetStartPosition(8, 1, 20, 2, 0, 0.5), 6.5);
Console.WriteLine("PCM onset and timeline bounds passed.");

static void Check(bool result)
{
    if (!result)
    {
        throw new InvalidOperationException("Unexpected audio content classification.");
    }
}

static void Equal(double actual, double expected)
{
    if (actual != expected)
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
