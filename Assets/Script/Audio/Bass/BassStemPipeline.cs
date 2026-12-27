#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ManagedBass;
using YARG.Audio.BASS.Effects;
using YARG.Core.Audio;
using YARG.Core.Logging;
using YARG.Core.Song;
using YARG.Helpers;
using YARG.Settings;

namespace YARG.Audio.BASS
{
    internal readonly struct StemAudioHandles
    {
        public readonly SongStem     Stem;
        public readonly int          SourceHandle;
        public readonly StreamHandle StreamHandles;
        public readonly StreamHandle ReverbHandles;

        public StemAudioHandles(SongStem stem, int sourceHandle, StreamHandle streamHandles,
            StreamHandle reverbHandles)
        {
            Stem = stem;
            SourceHandle = sourceHandle;
            StreamHandles = streamHandles;
            ReverbHandles = reverbHandles;
        }
    }

    /// <summary>
    ///     Builds and manages the audio processing chain for a song's stems: decoding audio files,
    ///     mixing stems, applying optional compression and loudness normalization, and hosting the tempo stream.
    /// </summary>
    internal sealed class BassStemPipeline : IDisposable
    {
        private readonly BassGainDsp?    _gainDsp;
        private readonly BassMixer       _mixer;
        private readonly BassNormalizer? _normalizer;
        private readonly List<StemData>  _stemDatas = new();
        private readonly BassTempoStream _tempoStream;
        private readonly bool            _whammyFxEnabled;
        private          bool            _disposed;
        private          bool            _normalizationEnabled;

        private BassStemPipeline(BassMixer mixer, BassTempoStream tempoStream,
            BassNormalizer? normalizer, BassGainDsp? gainDsp, bool whammyFxEnabled)
        {
            _mixer = mixer;
            _tempoStream = tempoStream;
            _normalizer = normalizer;
            _gainDsp = gainDsp;
            _normalizationEnabled = normalizer != null;
            _whammyFxEnabled = whammyFxEnabled;
        }

        public int OutputHandle => _tempoStream.Handle;
        public double AlignmentDelay { get; private set; }
        internal double CommandDelay => _tempoStream.CommandDelay;

        public static BassStemPipeline? Create(int sampleRate, int channelCount, BassFlags flags,
            bool withWhammyFx, bool withCompressor = true, bool withNormalization = false, int processingThreads = 0)
        {
            var mixer = BassMixer.Create(sampleRate, channelCount, flags, processingThreads);
            if (mixer == null)
            {
                return null;
            }

            if (withCompressor && BassHelpers.AddCompressorToChannel(mixer.Handle) == 0)
            {
                YargLogger.LogError("Failed to set up compressor for mixer stream!");
                mixer.Dispose();
                return null;
            }

            BassTempoStream? tempoStream;
            try
            {
                tempoStream = BassTempoStream.Create(mixer.Handle, SettingsManager.Settings.CurrentTempoEngine);
                if (tempoStream == null)
                {
                    mixer.Dispose();
                    return null;
                }

                tempoStream.Prime();
            }
            catch (BassX.BassOperationException exception)
            {
                YargLogger.LogError(exception.Message);
                mixer.Dispose();
                return null;
            }

            BassGainDsp? gainDsp = null;
            BassNormalizer? normalizer = null;
            if (withNormalization)
            {
                gainDsp = BassGainDsp.Attach(mixer.Handle, BassNormalizer.INITIAL_GAIN);
                if (gainDsp != null)
                {
                    normalizer = new BassNormalizer(gain => gainDsp.SetGain(gain));
                }
            }

            return new BassStemPipeline(mixer, tempoStream, normalizer, gainDsp, withWhammyFx);
        }

        public bool AddStems(Stream stream, IEnumerable<StemMixer.StemInfo> stemInfos,
            out List<StemAudioHandles> createdStems)
        {
            createdStems = new List<StemAudioHandles>();

            if (_disposed)
            {
                return false;
            }

            var stemInfoList = stemInfos as IReadOnlyCollection<StemMixer.StemInfo> ?? stemInfos.ToArray();
            if (_normalizationEnabled && !_normalizer!.AddStream(stream, stemInfoList.ToArray()))
            {
                YargLogger.LogError("Failed to add stream to normalizer. Disabling normalization.");
                StopNormalization();
            }

            var source = _mixer.CreateSource(stream);
            if (source == null)
            {
                return false;
            }

            if (!BuildStemData(source, stemInfoList, out var newStems))
            {
                source.Dispose();
                return false;
            }

            _stemDatas.AddRange(newStems);
            UpdateAlignmentDelay();

            if (!RealignChannels(0))
            {
                _stemDatas.RemoveAll(data => data.Source == source);
                source.Dispose();
                UpdateAlignmentDelay();
                RealignChannels(0);
                return false;
            }

            foreach (var data in newStems)
            {
                createdStems.Add(new StemAudioHandles(data.Stem, source.Handle, data.StreamHandles,
                    data.ReverbHandles));
            }

            UpdateThreading();
            return true;
        }

        public bool RealignChannels(double playbackDelay)
        {
            _mixer.RemoveAllChannels();

            var channels = new List<BassMixerChannel>(_stemDatas.Count * 2);

            foreach (var data in _stemDatas)
            {
                double delay = playbackDelay + AlignmentDelay - data.WhammyLatencySeconds;
                channels.Add(new BassMixerChannel(data.StreamHandles.Stream, data.VolumeMatrix, delay));
                channels.Add(new BassMixerChannel(data.ReverbHandles.Stream, data.VolumeMatrix, delay));
            }

            bool added = _mixer.AddChannels(channels);
            _tempoStream.ResetPosition();
            return added;
        }

        public bool RemoveStem(SongStem stemToRemove)
        {
            bool removed = false;
            for (int i = _stemDatas.Count - 1; i >= 0; i--)
            {
                var data = _stemDatas[i];
                if (data.Stem == stemToRemove)
                {
                    _mixer.RemoveChannel(data.StreamHandles.Stream);
                    _mixer.RemoveChannel(data.ReverbHandles.Stream);
                    data.Source.Release(data.StreamHandles);
                    data.Source.Release(data.ReverbHandles);
                    _stemDatas.RemoveAt(i);
                    removed = true;
                }
            }

            if (removed)
            {
                UpdateAlignmentDelay();
                UpdateThreading();
            }

            return removed;
        }

        private const int IntroSamples = 8192;

        // One source may represent several stems in a multichannel file. Analyze the
        // unprocessed source once, before the playback mixer starts pulling samples.
        internal (double Onset, double TrailingStart) AnalyzeSilence()
        {
            const double introLimit = 20;
            var sources = new HashSet<int>();
            double earliest = introLimit;
            double latest = 0;
            // Keep the frequent forward reads small. Passing a suffix-sized
            // array to every native onset read costs more on Unity Mono.
            var intro = ArrayPool<float>.Shared.Rent(IntroSamples);
            var outro = ArrayPool<float>.Shared.Rent(65536);
            try
            {
                foreach (var stem in _stemDatas)
                {
                    int handle = stem.Source.Handle;
                    if (!sources.Add(handle)) continue;

                    // Each scan restores its decoder position. An unreadable boundary
                    // disables only that skip, not the other end of the song.
                    if (earliest > 0)
                    {
                        earliest = TryFindSourceOnset(handle, intro, earliest, out double onset)
                            ? Math.Min(earliest, onset) : double.NaN;
                    }
                    if (!double.IsNaN(latest))
                    {
                        latest = TryFindSourceTrailingSilence(handle, outro, latest, out double start)
                            ? Math.Max(latest, start) : double.NaN;
                    }
                }
                return (earliest < introLimit ? earliest : double.NaN, sources.Count > 0 ? latest : double.NaN);
            }
            finally
            {
                ArrayPool<float>.Shared.Return(outro);
                ArrayPool<float>.Shared.Return(intro);
            }
        }

        private static bool TryFindSourceOnset(int handle, float[] samples, double limit, out double onset)
        {
            onset = double.PositiveInfinity;
            var info = Bass.ChannelGetInfo(handle);
            // Preserve the original analysis window for high-rate multichannel stems.
            if (info.Channels <= 0 || info.Frequency <= 0 || info.Channels > IntroSamples)
            {
                return false;
            }

            int stride = info.Channels;
            int framesPerBlock = Math.Min(IntroSamples / stride, Math.Max(1, info.Frequency / 20));
            int blockSize = framesPerBlock * stride;
            long sampleLimit = (long) Math.Ceiling(limit * info.Frequency) * stride;
            long originalPosition = Bass.ChannelGetPosition(handle);
            if (originalPosition < 0 || (originalPosition != 0 && !Bass.ChannelSetPosition(handle, 0)))
            {
                return false;
            }

            bool restoreSucceeded;
            bool readSucceeded = true;
            try
            {
                for (long position = 0; position < sampleLimit;)
                {
                    int requested = (int) Math.Min(blockSize, sampleLimit - position);
                    int bytes = Bass.ChannelGetData(handle, samples, requested * sizeof(float) | (int) DataFlags.Float);
                    if (bytes <= 0)
                    {
                        readSucceeded = bytes < 0 && Bass.LastError == Errors.Ended;
                        break;
                    }

                    int count = bytes / sizeof(float);
                    if (count % stride != 0 || count == 0)
                    {
                        readSucceeded = false;
                        break;
                    }

                    if (!IntroSilence.IsSilent(samples, count, stride))
                    {
                        onset = (position / stride) / (double) info.Frequency;
                        break;
                    }

                    position += count;
                }
            }
            finally
            {
                restoreSucceeded = Bass.ChannelSetPosition(handle, originalPosition);
            }

            return readSucceeded && restoreSucceeded;
        }

        private static bool TryFindSourceTrailingSilence(int handle, float[] samples,
            double minimum, out double start)
        {
            start = double.NaN;
            var info = Bass.ChannelGetInfo(handle);
            if (info.Frequency <= 0 || info.Channels <= 0 || info.Channels > samples.Length)
            {
                return false;
            }

            // BASS positions use the source sample format, even when reading floats.
            long secondBytes = Bass.ChannelSeconds2Bytes(handle, 1);
            long lengthBytes = Bass.ChannelGetLength(handle);
            long frameBytes = secondBytes / info.Frequency;
            long originalPosition = Bass.ChannelGetPosition(handle);
            if (frameBytes <= 0 || secondBytes % info.Frequency != 0 || lengthBytes < 0 ||
                lengthBytes % frameBytes != 0 || originalPosition < 0)
            {
                return false;
            }

            long length = lengthBytes / frameBytes;
            bool restored;
            long boundary = -1;
            try
            {
                bool Read(long frame, int frames)
                {
                    long position = frame * frameBytes;
                    if (!Bass.ChannelSetPosition(handle, position) ||
                        Bass.ChannelGetPosition(handle) != position)
                    {
                        return false;
                    }

                    int bytes = frames * info.Channels * sizeof(float);
                    if (Bass.ChannelGetData(handle, samples, bytes | (int) DataFlags.Float) != bytes ||
                        Bass.ChannelGetPosition(handle) != (frame + frames) * frameBytes)
                    {
                        return false;
                    }

                    // An underestimated decoder length cannot certify the suffix.
                    if (frame + frames == length)
                    {
                        int extra = Bass.ChannelGetData(handle, samples,
                            info.Channels * sizeof(float) | (int) DataFlags.Float);
                        if (extra >= 0 || Bass.LastError != Errors.Ended)
                        {
                            return false;
                        }
                        // The EOF probe must not overwrite the decoded window.
                        if (!Bass.ChannelSetPosition(handle, position) ||
                            Bass.ChannelGetData(handle, samples, bytes | (int) DataFlags.Float) != bytes)
                        {
                            return false;
                        }
                    }
                    return true;
                }

                // Even a shorter stem must validate its reported end before it can
                // be excluded using another stem's already-proven boundary.
                if (length == 0)
                {
                    if (Bass.ChannelSetPosition(handle, 0) &&
                        Bass.ChannelGetData(handle, samples,
                            info.Channels * sizeof(float) | (int) DataFlags.Float) < 0 &&
                        Bass.LastError == Errors.Ended)
                    {
                        boundary = 0;
                    }
                }
                else
                {
                    long lower = Math.Min(length - 1, (long) Math.Ceiling(minimum * info.Frequency));
                    boundary = IntroSilence.FindTrailingSilenceFrame(length, lower,
                        info.Frequency, info.Channels, samples, Read);
                }
            }
            finally
            {
                restored = Bass.ChannelSetPosition(handle, originalPosition);
            }

            if (!restored || boundary < 0)
            {
                return false;
            }

            start = boundary / (double) info.Frequency;
            return true;
        }

        public void SetSpeed(float speed, float pitch) => _tempoStream.SetSpeed(speed, pitch);

        public void SetAttributeWriter(Func<int, ChannelAttribute, float, bool>? writer) =>
            _tempoStream.SetAttributeWriter(writer);

        public bool TryGetPositionSeconds(long positionBytes, out double seconds) =>
            _tempoStream.TryGetPositionSeconds(positionBytes, out seconds);

        public void SetDevice(int deviceId)
        {
            StopNormalization();
            _mixer.SetDevice(deviceId);
            _tempoStream.SetDevice(deviceId);
        }

        public void StopNormalization()
        {
            _normalizationEnabled = false;
            _normalizer?.Dispose();
        }

        public void ApplyNormalizationGain()
        {
            if (_normalizer != null && _gainDsp != null)
            {
                _gainDsp.SetGain(_normalizer.Gain);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stemDatas.Clear();
            AlignmentDelay = 0;
            _normalizer?.Dispose();
            _gainDsp?.Dispose();
            _tempoStream.Dispose();
            _mixer.Dispose();
        }

        private bool BuildStemData(BassMixerSource source, IEnumerable<StemMixer.StemInfo> stemInfos,
            out List<StemData> stemDatas)
        {
            stemDatas = new List<StemData>();

            foreach (var group in stemInfos.GroupBy(info => info.Stem))
            {
                var stem = group.Key;
                int[] indices = group.Where(info => info.Indices != null).SelectMany(info => info.Indices!).ToArray();

                var handles = source.CreateSplitPair(indices);
                if (handles == null)
                {
                    YargLogger.LogFormatError("Failed to load stem {0}: {1}!", stem, Bass.LastError);
                    continue;
                }

                var (streamHandle, reverbHandle) = handles.Value;
                double whammyLatencySeconds = _whammyFxEnabled && AudioHelpers.PitchBendAllowedStems.Contains(stem)
                    ? AttachPitchShift(streamHandle, reverbHandle)
                    : 0;

                float[,]? volumeMatrix = BassHelpers.BuildVolumeMatrix(group, indices.Length);
                stemDatas.Add(new StemData(stem, source, volumeMatrix, streamHandle, reverbHandle, whammyLatencySeconds));
            }

            if (stemDatas.Count > 0)
            {
                return true;
            }

            YargLogger.LogError("Failed to load any stems!");
            return false;
        }

        private static double AttachPitchShift(StreamHandle streamHandle, StreamHandle reverbHandle)
        {
            var streamShift = BassPitchShiftDsp.Attach(streamHandle.Stream);
            var reverbShift = streamShift != null ? BassPitchShiftDsp.Attach(reverbHandle.Stream) : null;
            if (streamShift == null || reverbShift == null)
            {
                YargLogger.LogError("Failed to set up whammy pitch shift. Whammy will not bend this stem.");
                streamShift?.Dispose();
                reverbShift?.Dispose();
                return 0;
            }

            streamHandle.PitchShift = streamShift;
            reverbHandle.PitchShift = reverbShift;
            return streamShift.LatencySeconds;
        }

        private void UpdateAlignmentDelay()
        {
            double maxDelay = 0;
            foreach (var data in _stemDatas)
            {
                if (data.WhammyLatencySeconds > maxDelay)
                {
                    maxDelay = data.WhammyLatencySeconds;
                }
            }

            AlignmentDelay = maxDelay;
        }

        private void UpdateThreading()
        {
            if (_stemDatas.Count == 0 || _stemDatas.Count > GlobalAudioHandler.MAX_THREADS)
            {
                return;
            }

            _mixer.SetProcessingThreads(_stemDatas.Count);
        }

        private readonly struct StemData
        {
            public readonly SongStem        Stem;
            public readonly BassMixerSource Source;
            public readonly float[,]?       VolumeMatrix;
            public readonly StreamHandle    StreamHandles;
            public readonly StreamHandle    ReverbHandles;
            public readonly double          WhammyLatencySeconds;

            public StemData(SongStem stem, BassMixerSource source, float[,]? volumeMatrix,
                StreamHandle streamHandles, StreamHandle reverbHandles, double whammyLatencySeconds)
            {
                Stem = stem;
                Source = source;
                VolumeMatrix = volumeMatrix;
                StreamHandles = streamHandles;
                ReverbHandles = reverbHandles;
                WhammyLatencySeconds = whammyLatencySeconds;
            }
        }
    }
}
