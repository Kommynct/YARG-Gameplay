using System;
using YARG.Audio.BASS;
using YARG.Settings;
using DG.Tweening;
using YARG.Core.Audio;
using YARG.Core.Input;
using YARG.Localization;
using YARG.Menu.Persistent;
using YARG.Player;

namespace YARG.Gameplay
{
    public partial class GameManager
    {
        private const double PERFORMANCE_END_DELAY = 1;

        private readonly OutroConfirmation<YargPlayer> _outroConfirmation = new();
        private bool _skipOutroConfirmed;
        private bool _endingToResults;
        private bool _resolvingPerformance;
        private double _frozenPerformanceTime;

        internal double EngineInputTime => _resolvingPerformance ? _songRunner.InputTime :
            Math.Min(_songRunner.InputTime, PerformanceEndTime);

        public bool PerformanceComplete { get; private set; }
        public double PerformanceEndTime { get; private set; } = double.PositiveInfinity;

        private void UpdatePerformanceEndTime()
        {
            if (PerformanceComplete || IsPractice || IsReplay)
            {
                return;
            }

            double lastOpportunity = double.NegativeInfinity;
            foreach (var player in _players)
            {
                if (player.IsActive)
                {
                    lastOpportunity = Math.Max(lastOpportunity,
                        player.BaseEngine.LastPlayableTime - player.InputCalibration);
                }
            }

            PerformanceEndTime = double.IsNegativeInfinity(lastOpportunity) ? double.PositiveInfinity :
                lastOpportunity + PERFORMANCE_END_DELAY * SongSpeed;
        }

        private void TryCompletePerformance()
        {
            if (!Started || Rewinding || PlayerHasFailed || _songRunner.InputTime < PerformanceEndTime)
            {
                return;
            }

            foreach (var player in _players)
            {
                if (player.IsActive && !player.BaseEngine.HasResolvedChart)
                {
                    // Allow a chart splice or a pending engine event to resolve on
                    // the next ordinary update, with scoring inputs still disabled.
                    _resolvingPerformance = true;
                    return;
                }
            }

            _frozenPerformanceTime = EngineInputTime;
            PerformanceComplete = true;
            _volumeTween?.Kill();
            foreach (var (stem, state) in _stemStates)
            {
                GlobalAudioHandler.SetVolumeSetting(stem, state.Volume);
                GlobalAudioHandler.SetReverbSetting(stem, false);
                if (AudioHelpers.PitchBendAllowedStems.Contains(stem))
                {
                    GlobalAudioHandler.SetWhammyPitchSetting(stem, 0);
                }
            }

            if (_songRunner.SongTime < SongLength && !CanSkipSilentOutro())
            {
                ToastManager.ToastInformation(Localize.Key("Gameplay.Notifications.SkipOutro"));
            }
        }

        private bool CanSkipSilentOutro()
        {
            if (!PerformanceComplete || IsPractice || IsReplay || GlobalVariables.State.PlayingWithReplay ||
                Paused || Rewinding || PlayerHasFailed || !SettingsManager.Settings.SkipIntroSilence.Value ||
                !double.IsFinite(_trailingAudioStart) || BackgroundManager.HasPendingVideoOutro)
            {
                return false;
            }

            return IntroSilence.CanSkipOutro(PerformanceComplete, false, _trailingAudioStart,
                _mixer.Length, _mixer.GetPosition(),
                _songRunner.GetAudioPlaybackTime(_songRunner.SongTime), SongSpeed);
        }

        private void OnOutroMenuInput(YargPlayer player, ref GameInput input)
        {
            if (input.Action != (int) MenuAction.Green)
            {
                return;
            }

            var result = _outroConfirmation.SetButton(player, input.Button,
                PerformanceComplete && !Paused && !_endingToResults && !_skipOutroConfirmed);
            if (result == OutroConfirmationResult.Confirmed)
            {
                _skipOutroConfirmed = true;
            }
            else if (result == OutroConfirmationResult.Requested)
            {
                ToastManager.ToastInformation(Localize.Key("Gameplay.Notifications.ConfirmSkipOutro"));
            }
        }
    }
}
