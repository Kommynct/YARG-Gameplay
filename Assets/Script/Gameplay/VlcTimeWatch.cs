#if (UNITY_EDITOR_LINUX || UNITY_STANDALONE_LINUX || UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX || UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN)

using LibVLCSharp;
using UnityEngine;
using YARG.Core.Logging;

/// <summary>
/// libVLC's watch_time timer for one <see cref="VLCMediaPlayer"/>: counts presented pictures,
/// records the last one's timestamp, and decides when a seek has landed.
/// </summary>
/// <remarks>
/// Owned by YARG rather than the vendored player. Three libVLC rules shape it:
/// <list type="bullet">
/// <item>One watcher per player.</item>
/// <item>Callbacks run on libVLC threads. They only record into the presentation clock and never call
/// into the player.</item>
/// <item>libVLC asserts at player deletion that no watcher remains, aborting the process. So
/// <see cref="Stop"/> must run before the player component disposes the player, which
/// <see cref="VlcPlayerTeardownHook"/> guarantees.</item>
/// </list>
/// </remarks>
public sealed class VlcTimeWatch
{
    public enum SeekStatus { None, Pending, Landed, TimedOut }

    private readonly VLCMediaPlayer _owner;
    private MediaPlayer _watchedPlayer;
    private VlcPlayerTeardownHook _teardownHook;

    // Held so the GC keeps them alive while libVLC holds pointers to them.
    private MediaPlayer.WatchTimeOnUpdate _onUpdate;
    private MediaPlayer.WatchTimeOnSeek _onSeek;

    private readonly VlcPresentationClock _clock = new();

    // Main thread only.
    private bool _seekPending;
    private bool _waitForProgress;
    private float _seekDeadline;

    public VlcTimeWatch(VLCMediaPlayer owner)
    {
        _owner = owner;
    }

    public bool Active => _watchedPlayer != null;

    // Unity's null check: the VLCMediaPlayer can already be destroyed.
    private bool OwnerAlive => _owner != null;

    /// <summary>Pictures presented since this watch was created. Never resets.</summary>
    public long PicturesPresented => _clock.Pictures;

    /// <summary>Stream time of the last picture in seconds, or NaN before the first.</summary>
    public double PresentedPictureTime => _clock.Time;

    public double SeekTarget { get; private set; }
    public float SeekTimeout { get; private set; }
    public bool SeekAccepted => _clock.SeekAccepted;
    public long PicturesSinceSeek => _clock.PicturesSinceSeek;

    public unsafe void Start()
    {
        var player = OwnerAlive ? _owner.MediaPlayer : null;
        if (player == null || player == _watchedPlayer)
            return;

        Stop();
        _clock.Reset();

        _onUpdate = (point, _) => _clock.Present(point.Time, point.SystemDate);
        _onSeek = (point, _) =>
        {
            if (!point.HasValue)
                _clock.AcceptSeek();
        };

        // 0 = every update; the paused callback is unused, and the API accepts null for it.
        if (!player.WatchTime(0, _onUpdate, null, _onSeek))
        {
            _onUpdate = null;
            _onSeek = null;
            YargLogger.LogWarning("[VlcTimeWatch] WatchTime registration failed; seeks complete on " +
                "their timeout.");
            return;
        }

        _watchedPlayer = player;

        if (_teardownHook == null)
        {
            var go = _owner.gameObject;
            _teardownHook = go.GetComponent<VlcPlayerTeardownHook>();
            if (_teardownHook == null)
                _teardownHook = go.AddComponent<VlcPlayerTeardownHook>();
            _teardownHook.Disabled = Stop;
        }
    }

    /// <summary>Idempotent; every teardown path calls it.</summary>
    public void Stop()
    {
        // Only unwatch the player it was registered on: a replaced player may already be disposed.
        if (_watchedPlayer != null && OwnerAlive && _owner.MediaPlayer == _watchedPlayer)
            _watchedPlayer.UnwatchTime();

        _watchedPlayer = null;
        _onUpdate = null;
        _onSeek = null;
    }

    /// <summary>Call before issuing the seek: on_seek can arrive before SeekTo returns.</summary>
    public void BeginSeek(double target, float timeoutSeconds, bool waitForProgress = false)
    {
        SeekTarget = target;
        SeekTimeout = timeoutSeconds;
        _clock.BeginSeek();
        _waitForProgress = waitForProgress;
        _seekDeadline = Time.unscaledTime + timeoutSeconds;
        _seekPending = true;
    }

    /// <summary>Once per frame. Reports Landed or TimedOut exactly once per seek.</summary>
    public SeekStatus PollSeek()
    {
        if (!_seekPending)
            return SeekStatus.None;

        if (_clock.HasLanded(_waitForProgress))
        {
            _seekPending = false;
            return SeekStatus.Landed;
        }

        if (Time.unscaledTime >= _seekDeadline)
        {
            _seekPending = false;
            return SeekStatus.TimedOut;
        }

        return SeekStatus.Pending;
    }
}

#endif
