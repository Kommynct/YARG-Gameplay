using System.Threading;

/// <summary>
/// Presentation timestamps from one libVLC time watch. Callbacks run on
/// VLC threads and must never call back into the player.
/// </summary>
internal sealed class VlcPresentationClock
{
    private long _pictures;
    private long _timestamp = long.MinValue;
    private long _baseline;
    private long _firstAfterSeek = long.MaxValue;
    private volatile bool _accepted;

    public long Pictures => Volatile.Read(ref _pictures);
    public long PicturesSinceSeek => Pictures - Volatile.Read(ref _baseline);
    public bool SeekAccepted => _accepted;

    public double Time
    {
        get
        {
            long ts = Volatile.Read(ref _timestamp);
            return ts == long.MinValue ? double.NaN : ts / 1_000_000.0;
        }
    }

    public void Reset()
    {
        Volatile.Write(ref _timestamp, long.MinValue);
        BeginSeek();
    }

    public void BeginSeek()
    {
        _accepted = false;
        Volatile.Write(ref _baseline, Pictures);
    }

    // on_seek(null) acknowledges the request. No new picture is guaranteed yet.
    public void AcceptSeek()
    {
        Volatile.Write(ref _baseline, Pictures);
        Volatile.Write(ref _firstAfterSeek, long.MaxValue);
        _accepted = true;
    }

    public void Present(long timestamp, long systemDate)
    {
        // A paused-clock notification has no display date.
        if (systemDate == long.MaxValue || timestamp < 0)
            return;

        if (_accepted && Volatile.Read(ref _firstAfterSeek) == long.MaxValue)
            Interlocked.CompareExchange(ref _firstAfterSeek, timestamp, long.MaxValue);

        Volatile.Write(ref _timestamp, timestamp);
        Interlocked.Increment(ref _pictures);
    }

    public bool HasLanded(bool waitForProgress)
    {
        if (!_accepted || PicturesSinceSeek <= 0)
            return false;

        // VLC can force the first picture to the display before its clock has
        // a reference. Applying a new rate then scales the entire preroll
        // from the preceding keyframe. Wait for the stream timestamp to
        // advance, even if the first picture was reported more than once.
        return !waitForProgress || Volatile.Read(ref _timestamp) > Volatile.Read(ref _firstAfterSeek);
    }
}
