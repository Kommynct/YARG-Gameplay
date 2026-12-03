using System;

namespace YARG.Audio.BASS
{
    internal static class IntroSilence
    {
        // Allow only decoder round-off. A nonzero sample in any channel ends silence,
        // including a single soft attack, bleed, room tone, or a fade.
        private const float SILENCE_PEAK = 0.000001f;

        public static int FirstNonSilentSample(float[] samples, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!(Math.Abs(samples[i]) <= SILENCE_PEAK))
                {
                    return i;
                }
            }
            return -1;
        }

        public static double GetStartPosition(double onset, double audioLeadIn, double firstPlayableTime,
            double playableLeadIn, double songOffset, double audioCalibration)
        {
            return Math.Max(0, Math.Min(onset - audioLeadIn - Math.Max(0, audioCalibration),
                firstPlayableTime - songOffset - playableLeadIn));
        }
    }
}
