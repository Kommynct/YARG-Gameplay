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
Equal(IntroSilence.GetStartPosition(8, 1, 18, 0, 0), 7);
Equal(IntroSilence.GetStartPosition(8, 1, 3, 1, 0), 2);
Equal(IntroSilence.GetStartPosition(8, 1, 3, -1, 0), 4);
Equal(IntroSilence.GetStartPosition(8, 1, -2, 0, 0), 0);
Equal(IntroSilence.GetStartPosition(0, 1, 6, 0, 0), 0);
Equal(IntroSilence.GetStartPosition(8, 1, 18, 0, 0.5), 6.5);
Equal(IntroSilence.GetLatestChartStart(7.730, 3, 0, 0, 0.07), 4.730);
Equal(IntroSilence.GetLatestChartStart(7.730, 3, 0.1, 0.2, 0.07), 4.530);
Equal(IntroSilence.GetLatestChartStart(7.730, 0.1, 0, 0, 0.2), 7.530);
// Scan a synthetic stereo source backwards. Retain the complete final audible
// window, including a quiet fade in only one channel.
const int rate = 8000;
var pcm = new float[rate * 5 * 2];
var scratch = new float[rate * 2];
for (int i = 0; i < rate * 2; i++)
{
    pcm[i * 2 + 1] = 0.000016f * MathF.Sin(i * 0.04f) * (1 - i / (float)(rate * 2));
}
int reads = 0;
bool Read(long start, int frames)
{
    reads++;
    Array.Copy(pcm, start * 2, scratch, 0, frames * 2);
    return true;
}
long boundary = IntroSilence.FindTrailingSilenceFrame(rate * 5, 0, rate, 2, scratch, Read);
Check(boundary <= rate * 2 && boundary >= rate * 1.8 && reads < 5);
Array.Clear(pcm, 0, pcm.Length);
Check(IntroSilence.FindTrailingSilenceFrame(rate * 5, rate, rate, 2, scratch, Read) == rate);
pcm[^1] = 0.5f;
Check(IntroSilence.FindTrailingSilenceFrame(rate * 5, 0, rate, 2, scratch, Read) == rate * 5);
Check(IntroSilence.FindTrailingSilenceFrame(rate * 5, 0, rate, 2, scratch, (_, _) => false) == -1);
Check(IntroSilence.FindTrailingSilenceFrame(rate * 100L, 0, rate, 2, scratch,
    (_, frames) => { Array.Clear(scratch, 0, frames * 2); return true; }) == rate * 40L);
Console.WriteLine("PCM onset, trailing suffix, exact note lead-in, and timeline bounds passed.");

static void Check(bool result)
{
    if (!result)
    {
        throw new InvalidOperationException("Unexpected audio content classification.");
    }
}

static void Equal(double actual, double expected)
{
    if (Math.Abs(actual - expected) > 1e-9)
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
