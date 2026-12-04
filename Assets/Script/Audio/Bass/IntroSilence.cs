using System;

namespace YARG.Audio.BASS
{
    internal static class IntroSilence
    {
        private const float DIGITAL_SILENCE_PEAK = 0.000001f;
        private const float NOISE_PEAK = 0.0004f;
        private const double NOISE_RMS = 0.00008;
        private const double MAX_NOISE_CORRELATION = 0.5;
        private const int LAST_NOISE_LAG = 32;

        // Lossy encoders and A/D conversion can leave very quiet broadband
        // noise in silence. Require both a low peak and RMS, then look for
        // periodicity so a quiet tone or fade still ends the scan.
        public static bool IsSilent(float[] samples, int count, int channels)
        {
            bool digitalSilence = true;
            for (int i = 0; i < count; i++)
            {
                float peak = Math.Abs(samples[i]);
                if (!(peak <= NOISE_PEAK))
                {
                    return false;
                }

                digitalSilence &= peak <= DIGITAL_SILENCE_PEAK;
            }

            if (digitalSilence)
            {
                return true;
            }

            int frames = count / channels;
            if (frames < 256)
            {
                return false;
            }

            for (int channel = 0; channel < channels; channel++)
            {
                double energy = 0;
                for (int i = channel; i < count; i += channels)
                {
                    energy += samples[i] * samples[i];
                }

                if (energy > NOISE_RMS * NOISE_RMS * frames)
                {
                    return false;
                }

                for (int lag = 1; lag <= LAST_NOISE_LAG; lag *= 2)
                {
                    double correlation = 0;
                    int offset = lag * channels;
                    for (int i = channel + offset; i < count; i += channels)
                    {
                        correlation += samples[i] * samples[i - offset];
                    }

                    if (Math.Abs(correlation) > MAX_NOISE_CORRELATION * energy)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public static double GetLatestChartStart(double firstNoteTime, double noteLeadIn,
            double visualCalibration, double inputCalibration, double earlyHitWindow)
        {
            // Measure to the note itself. Preserve the full early hit window even when
            // it extends earlier than the configured lead-in.
            return firstNoteTime - Math.Max(noteLeadIn + Math.Max(0, visualCalibration),
                inputCalibration + Math.Max(noteLeadIn, earlyHitWindow));
        }

        public static double GetStartPosition(double onset, double audioLeadIn, double latestChartStart,
            double songOffset, double audioCalibration)
        {
            return Math.Max(0, Math.Min(onset - audioLeadIn - Math.Max(0, audioCalibration),
                latestChartStart - songOffset));
        }
    }
}
