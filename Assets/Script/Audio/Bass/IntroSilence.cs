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
        public static bool IsSilent(float[] samples, int count, int channels) =>
            IsSilent(samples, 0, count, channels);

        private static bool IsSilent(float[] samples, int start, int count, int channels)
        {
            int end = start + count;
            bool digitalSilence = true;
            for (int i = start; i < end; i++)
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
                for (int i = start + channel; i < end; i += channels)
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
                    for (int i = start + channel + offset; i < end; i += channels)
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

        // Read contiguous chunks backwards, but classify short windows from their end.
        // A non-silent window is retained in its entirety.
        public static long FindTrailingSilenceFrame(long length, long minimumFrame, int frequency,
            int channels, float[] samples, Func<long, int, bool> read)
        {
            if (length < 0 || minimumFrame < 0 || frequency <= 0 || channels <= 0 ||
                channels > samples.Length)
            {
                return -1;
            }

            long minimum = Math.Min(length, minimumFrame);
            int windowFrames = Math.Max(1, frequency / 20);
            int chunkFrames = Math.Min(frequency, samples.Length / channels);
            if (chunkFrames >= windowFrames)
            {
                chunkFrames -= chunkFrames % windowFrames;
            }
            for (long end = length; end > minimum;)
            {
                int frames = (int) Math.Min(chunkFrames, end - minimum);
                long start = end - frames;
                if (!read(start, frames))
                {
                    return -1;
                }

                for (int stop = frames; stop > 0;)
                {
                    int begin = Math.Max(0, stop - windowFrames);
                    if (!IsSilent(samples, begin * channels, (stop - begin) * channels, channels))
                    {
                        return start + stop;
                    }
                    stop = begin;
                }
                end = start;
            }
            return minimum;
        }

        public static bool CanSkipOutro(bool performanceComplete, bool videoPending, double trailingStart,
            double audioLength, double heardPosition, double timelinePosition, double songSpeed)
        {
            // Require a genuine silent suffix and leave a short guard after its boundary
            // for decoder and playback-clock uncertainty, in source seconds.
            double guard = 0.1 * Math.Max(1, songSpeed);
            return performanceComplete && !videoPending &&
                double.IsFinite(trailingStart) && trailingStart >= 0 &&
                trailingStart + guard < audioLength &&
                Math.Min(heardPosition, timelinePosition) >= trailingStart + guard;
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
