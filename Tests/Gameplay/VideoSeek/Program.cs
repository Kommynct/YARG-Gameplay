using System;
using YARG.Gameplay;

static void Check(bool condition, string reason)
{
    if (!condition) throw new InvalidOperationException(reason);
}

var clock = new VlcPresentationClock();
Check(double.IsNaN(clock.Time), "A new watch has no picture.");
clock.Present(6_100_000, 1);
clock.BeginSeek();
clock.Present(6_133_000, 2);
Check(!clock.HasLanded(false), "An old picture cannot acknowledge a seek.");
clock.AcceptSeek();
Check(clock.SeekAccepted && clock.PicturesSinceSeek == 0, "Acknowledgement must exclude old pictures.");
clock.Present(5_067_000, long.MaxValue);
clock.Present(-1, 3);
Check(!clock.HasLanded(false), "Paused and invalid clock updates are not pictures.");

// A rewind can be acknowledged with a forced still before VLC establishes
// its new clock origin. Changing the rate on that still froze VP8 at 1.25x.
clock.Present(5_067_000, 4);
Check(clock.HasLanded(false), "A seek at unchanged normal speed needs only a picture.");
Check(!clock.HasLanded(true), "The forced first picture alone cannot establish playback.");
clock.Present(5_067_000, 5);
Check(!clock.HasLanded(true), "Duplicate stills cannot establish playback.");
clock.Present(5_033_000, 6);
Check(!clock.HasLanded(true), "An earlier timestamp is not progress.");
clock.Present(5_100_000, 7);
Check(clock.HasLanded(true) && clock.Time == 5.1, "An advancing clock must release the rate change.");

clock.BeginSeek();
Check(!clock.HasLanded(true), "A replacement seek must discard the old clock.");
clock.AcceptSeek();
clock.Present(0, 8);
Check(!clock.HasLanded(true), "The first picture at zero must also wait.");
clock.Present(1, 9);
Check(clock.HasLanded(true), "There is no minimum frame duration.");
long count = clock.Pictures;
clock.Reset();
Check(!clock.SeekAccepted && double.IsNaN(clock.Time) && clock.Pictures == count,
    "Changing player must clear timing while preserving lifetime counters.");
Console.WriteLine("VLC seek acknowledgement, rate changes and replacement passed.");

// The skipped intro in the two-player fixture starts at 3.15 s. Opening a cold
// file can outlast the highway entrance. Do not advance to the first note while
// VLC still has no texture or is seeking at its temporary 1x rate.
var startup = new VlcStartupGate();
Check(startup.ShouldWait(20, 3.15, 0, prepared: false, parking: false), "A due video needs a texture.");
Check(startup.ShouldWait(22.4, 3.15, 0, prepared: true, parking: true), "Preparation starts the seek.");
Check(!startup.ShouldWait(22.6, 3.15, 0, prepared: true, parking: false), "Start on the parked picture.");

var ready = new VlcStartupGate();
Check(!ready.ShouldWait(0, 3.15, 0, true, false), "An already prepared video adds no delay.");
Check(!ready.ShouldWait(0, -2, 0, false, false), "An ordinary count-in can run.");
Check(!ready.ShouldWait(0, 3.15, -4, false, false), "A video scheduled for later must not block.");
Check(ready.ShouldWait(10, 4, -4, false, false), "Start the budget only when the video becomes due.");
Check(ready.ShouldWait(14.99, 4, -4, true, true), "Use the remaining budget for the seek.");
Check(!ready.ShouldWait(15, 4, -4, true, true), "A seek must not restart the budget.");
Check(!ready.ShouldWait(16, 4, -4, false, false), "A lost callback must not re-arm startup.");
Console.WriteLine("Cold preparation, initial seek, count-in, offsets and bounded startup passed.");
