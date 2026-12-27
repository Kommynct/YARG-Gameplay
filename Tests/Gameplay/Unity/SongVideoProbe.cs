// Compile into a disposable Linux player. Invoke once per gameplay scene
// and pass that scene's manager and background player. Use a two-bot song
// with a silent intro, a 20s continuous 30 fps VP8 test pattern, no video
// offset or looping, and notes from 5s through 13s. Run both resume paths at
// 0.8x, 1x and 1.25x with keyframes 128 frames apart. Set State.SongSpeed
// before loading the scene and pass that value as expectedSpeed.
using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using YARG.Gameplay;

internal static class SongVideoProbe
{
    public static async UniTask Run(GameManager game, YargVideoPlayer video, bool rewind, float expectedSpeed = 1f)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 35;
        long lastPicture = video.framesDelivered;
        bool resumed = false;
        int before = 0, after = 0;
        while (game != null && Time.realtimeSinceStartupAsDouble < deadline)
        {
            await UniTask.NextFrame();
            if (game == null || video == null) break;
            if (!game.Started) continue;

            double time = game.SongTime;
            if (!resumed && time >= 6)
            {
                if (before < 5)
                    throw new Exception("Video did not advance before the pause.");
                game.Pause();
                await UniTask.Delay(800, ignoreTimeScale: true);
                if (!game.Paused || Math.Abs(game.SongTime - time) > 0.06)
                    throw new Exception("Song clock advanced during pause.");
                if (rewind) game.Resume();
                else game.Resume(0);
                resumed = true;
            }

            // Exclude the rewind and re-park. A reported decoder clock alone
            // can look correct throughout a frozen picture.
            if (game.Paused || time < 4.5 || (resumed && time < 7.5)) continue;
            if (!Mathf.Approximately(game.SongSpeed, expectedSpeed) ||
                !Mathf.Approximately(video.playbackSpeed, expectedSpeed))
                throw new Exception($"Wrong playback rate at {time:F3}s, expected {expectedSpeed}x.");
            if (!video.usingVlc || !double.IsFinite(video.presentedPictureTime) ||
                Math.Abs(game.GetVideoPlaybackTime() - video.presentedPictureTime) > 0.35)
                throw new Exception($"Song and presented picture diverged at {time:F3}s.");
            if (video.framesDelivered > lastPicture)
            {
                if (resumed) after++;
                else before++;
            }
            lastPicture = video.framesDelivered;
            if (time >= 13 && resumed && after >= 30) return;
        }
        throw new Exception("Video did not deliver enough synchronized pictures before the deadline.");
    }
}
