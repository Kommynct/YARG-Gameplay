using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using YARG.Audio.BASS;
using YARG.Core.Song;
using DG.Tweening;
using DG.Tweening.Core;
using DG.Tweening.Plugins.Options;
using UnityEngine;
using YARG.Core.Audio;
using YARG.Gameplay.Player;
using YARG.Settings;

namespace YARG.Gameplay
{
    public partial class GameManager
    {
        private const double DEFAULT_VOLUME = 1.0;
        public class StemState
        {
            private SongStem _stem;
            public double Volume => GetVolumeSetting();
            public int Total;
            public int Audible;
            public int ReverbCount;
            public float WhammyPitch;

            public StemState(SongStem stem)
            {
                _stem = stem;
            }

            public double SetMute(bool muted, bool keepAudibleUntilAllMiss)
            {
                if (muted)
                {
                    --Audible;
                }
                else if (Audible < Total)
                {
                    ++Audible;
                }

                if (keepAudibleUntilAllMiss)
                {
                    return Audible > 0 ? Volume : 0;
                }

                return Volume * Audible / Total;
            }

            public bool SetReverb(bool reverb)
            {
                if (reverb)
                {
                    ++ReverbCount;
                }
                else if (ReverbCount > 0)
                {
                    --ReverbCount;
                }
                return ReverbCount > 0;
            }

            public float SetWhammyPitch(float percent)
            {
                // TODO: Would be nice to handle multiple inputs
                // but for now last one wins
                WhammyPitch = Mathf.Clamp01(percent);
                return WhammyPitch;
            }

            private double GetVolumeSetting()
            {
                return _stem switch
                {
                    SongStem.Guitar    => SettingsManager.Settings.GuitarVolume.Value,
                    SongStem.Rhythm    => SettingsManager.Settings.RhythmVolume.Value,
                    SongStem.Bass      => SettingsManager.Settings.BassVolume.Value,
                    SongStem.Keys      => SettingsManager.Settings.KeysVolume.Value,
                    SongStem.Drums1    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Drums2    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Drums3    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Drums4    => SettingsManager.Settings.DrumsVolume.Value,
                    SongStem.Vocals    => SettingsManager.Settings.VocalsVolume.Value,
                    SongStem.Song      => SettingsManager.Settings.SongVolume.Value,
                    SongStem.Crowd     => SettingsManager.Settings.CrowdVolume.Value,
                    SongStem.Sfx       => SettingsManager.Settings.SfxVolume.Value,
                    SongStem.DrumSfx   => SettingsManager.Settings.DrumSfxVolume.Value,
                    SongStem.Metronome => SettingsManager.Settings.MetronomeVolume.Value,
                    _                  => DEFAULT_VOLUME
                };
            }
        }

        private sealed class AudioSilenceAnalysis
        {
            private string _stamp;
            private bool _censored;
            private double _onset;
            private double _trailingStart = double.NaN;

            public (double Onset, double TrailingStart) Get(BassSong song, string stamp, bool censored)
            {
                lock (this)
                {
                    if (stamp == null || _stamp != stamp || _censored != censored ||
                        !double.IsFinite(_trailingStart))
                    {
                        _onset = song.FindIntroAudio();
                        _trailingStart = song.FindTrailingSilence();
                        _stamp = stamp;
                        _censored = censored;
                    }
                    return (_onset, _trailingStart);
                }
            }
        }

        private static readonly ConditionalWeakTable<SongEntry, AudioSilenceAnalysis> AudioSilenceCache = new();
        private double _introAudioOnset = double.NaN;
        private double _trailingAudioStart = double.NaN;

        private static string GetAudioSilenceStamp(SongEntry song)
        {
            // The chart hash alone does not identify audio. Cache only when the
            // underlying package or flat song directory can be fingerprinted.
            try
            {
                string location = song.ActualLocation;
                if (File.Exists(location))
                {
                    return GetFileStamp(location);
                }

                if (Directory.Exists(location) && !Directory.EnumerateDirectories(location).Any())
                {
                    return string.Join("\n", Directory.EnumerateFiles(location)
                        .OrderBy(path => path, StringComparer.Ordinal).Select(GetFileStamp));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }

        private static string GetFileStamp(string path)
        {
            var file = new FileInfo(path);
            return $"{file.FullName}\0{file.Length}\0{file.LastWriteTimeUtc.Ticks}";
        }
        private enum IntroVisualState
        {
            PrimeHighways,
            StartEntrance,
            WaitForEntrance,
            Ready
        }

        private IntroVisualState _introVisualState;
        private int _visiblePlayerNameIntros;
        internal bool HasSkippedIntro { get; private set; }

        private readonly Dictionary<SongStem, StemState>        _stemStates = new();
        private          SongStem                               _backgroundStem;
        private          TweenerCore<double, double, NoOptions> _volumeTween;

        private void LoadAudio()
        {
            bool isReplay = GlobalVariables.State.IsReplay || GlobalVariables.State.PlayingWithReplay;
            bool censorAudio = (isReplay && ReplayInfo.CensorshipEnabled) ||
                (!isReplay && SettingsManager.Settings.CensorMatureContent.Value);

            _stemStates.Clear();
            _mixer = Song.LoadAudio(GlobalVariables.State.SongSpeed, DEFAULT_VOLUME, censorAudio);
            if (_mixer == null)
            {
                _loadState = LoadFailureState.Error;
                _loadFailureMessage = "Failed to load audio!";
                return;
            }

            if (!isReplay && !IsPractice && SettingsManager.Settings.SkipIntroSilence.Value && _mixer is BassSong bassSong)
            {
                var analysis = AudioSilenceCache.GetValue(Song, _ => new AudioSilenceAnalysis());
                (_introAudioOnset, _trailingAudioStart) =
                    analysis.Get(bassSong, GetAudioSilenceStamp(Song), censorAudio);
            }

            _backgroundStem = SongStem.Song;
            foreach (var channel in _mixer.Channels)
            {
                _stemStates.TryAdd(channel.Stem, new StemState(channel.Stem));
            }

            _backgroundStem = _stemStates.Count > 1 ? SongStem.Song : _stemStates.First().Key;
        }

        private void SkipSilentIntro()
        {
            if (double.IsNaN(_introAudioOnset) || _players.Count == 0)
            {
                return;
            }

            var settings = SettingsManager.Settings;
            double speed = _songRunner.SongSpeed;
            double audioLeadIn = settings.IntroAudioLeadIn.Value * speed;
            double noteLeadIn = System.Math.Max(1, settings.IntroNoteLeadIn.Value) * speed;
            double visualCalibration = _songRunner.VideoCalibration * speed;
            double latestChartStart = (Chart.GetCodaEvent()?.Time ?? double.PositiveInfinity) -
                noteLeadIn - System.Math.Max(0, visualCalibration);
            foreach (var player in _players)
            {
                if (!player.IsActive)
                {
                    continue;
                }

                var window = player.BaseParameters.HitWindow;
                double playerStart = IntroSilence.GetLatestChartStart(player.FirstPlayableNoteTime,
                    noteLeadIn, visualCalibration, player.InputCalibration, -window.GetFrontEnd(window.MaxWindow));
                latestChartStart = System.Math.Min(latestChartStart, playerStart);
            }

            double startPosition = IntroSilence.GetStartPosition(_introAudioOnset, audioLeadIn,
                latestChartStart, _songRunner.SongOffset, _songRunner.AudioCalibration * speed);
            if (startPosition > 0)
            {
                _songRunner.SetInitialAudioPosition(startPosition);
                HasSkippedIntro = true;
            }
        }

        internal void PlayerNameIntroVisibilityChanged(bool visible)
        {
            _visiblePlayerNameIntros += visible ? 1 : -1;
        }

        private bool ShouldWaitForIntroVisuals()
        {
            if (!HasSkippedIntro || Started)
            {
                return false;
            }

            switch (_introVisualState)
            {
                case IntroVisualState.PrimeHighways:
                    foreach (var player in _players)
                    {
                        player.PrepareVisuals(VisualTime);
                    }

                    _introVisualState = IntroVisualState.StartEntrance;
                    return true;

                case IntroVisualState.StartEntrance:
                    foreach (var player in _players)
                    {
                        if (player is TrackPlayer track)
                        {
                            track.StartIntroEntrance();
                        }
                    }

                    _introVisualState = IntroVisualState.WaitForEntrance;
                    return true;

                case IntroVisualState.WaitForEntrance:
                    if (_visiblePlayerNameIntros > 0)
                    {
                        return true;
                    }

                    foreach (var player in _players)
                    {
                        if (player is TrackPlayer track && !track.IsIntroEntranceComplete)
                        {
                            return true;
                        }
                    }

                    // Let Unity render the settled pose before advancing the clock.
                    _introVisualState = IntroVisualState.Ready;
                    return true;

                default:
                    return false;
            }
        }

        public void ChangeStarPowerStatus(bool active)
        {
            StarPowerActivations += active ? 1 : -1;
            if (StarPowerActivations < 0)
                StarPowerActivations = 0;
        }

        public void ChangeStemMuteState(SongStem stem, bool muted, float duration = 0.0f)
        {
            var setting = SettingsManager.Settings.MuteOnMiss.Value;
            if (setting == AudioFxMode.Off
            || !_stemStates.TryGetValue(stem, out var state)
            || (setting == AudioFxMode.MultitrackOnly && stem == _backgroundStem))
            {
                return;
            }

            // The background stem keeps its own split: it stands in for players whose instrument
            // has no stem of its own, so one of them missing should not silence the whole song.
            bool keepAudibleUntilAllMiss = SettingsManager.Settings.MuteOnlyWhenAllPlayersMiss.Value
                && stem != _backgroundStem;

            double volume = state.SetMute(muted, keepAudibleUntilAllMiss);

            if (duration <= 0.0f)
            {
                GlobalAudioHandler.SetVolumeSetting(stem, volume);
                return;
            }

            if (_volumeTween == null || !_volumeTween.IsPlaying())
            {
                _volumeTween = DOTween.To(() => GlobalAudioHandler.GetVolumeSetting(stem),
                    x => GlobalAudioHandler.SetVolumeSetting(stem, x), volume, duration);
            }
            else
            {
                _volumeTween.ChangeEndValue(volume);
            }
        }

        public void ChangeStemReverbState(SongStem stem, bool reverb)
        {
            var setting = SettingsManager.Settings.UseStarpowerFx.Value;
            if (setting == AudioFxMode.Off)
            {
                return;
            }

            StemState state;
            while (!_stemStates.TryGetValue(stem, out state))
            {
                if (stem == _backgroundStem)
                {
                    return;
                }
                stem = _backgroundStem;
            }

            if (setting == AudioFxMode.MultitrackOnly && stem == _backgroundStem)
            {
                return;
            }

            bool reverbActive = state.SetReverb(reverb);
            GlobalAudioHandler.SetReverbSetting(stem, reverbActive);
        }

        public void ChangeStemWhammyPitch(SongStem stem, float percent)
        {
            // If Whammy FX is turned off, ignore.
            if (!SettingsManager.Settings.UseWhammyFx.Value)
            {
                return;
            }

            // If the specified stem is the same as the background stem,
            // ignore the request. This may be a chart without separate
            // stems for each instrument. In that scenario we don't want
            // to pitch bend because we'd be bending the entire track.
            if (stem == _backgroundStem)
            {
                return;
            }

            // If we can't get the state for the stem, bail.
            if (!_stemStates.TryGetValue(stem, out var state))
            {
                return;
            }

            // Set the pitch
            float percentActive = state.SetWhammyPitch(percent);
            GlobalAudioHandler.SetWhammyPitchSetting(stem, percentActive);
        }
    }
}
