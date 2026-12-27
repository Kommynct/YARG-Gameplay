# Cold song video regression

Run this in a disposable copy of the Linux player with the two Expert bots and synthetic chart described in SongVideoProbe. Use Skip Intro Silence and Wait For Song Videos When Seeking. The silent intro ends at 4 s. Use a 20 s 30 fps test pattern with no audio and no video offset or looping. Run H.264 and AV1 separately, preferably with a long first group of pictures.

Add ColdStartProbe.cs and SongVideoProbe.cs only to the test build. In BackgroundManager.LoadVideoBackground replace the call to `_videoPlayer.Prepare();` with `StartCoroutine(ColdStartProbe.Open(_videoPlayer.Prepare));`. In GameManager.Update call `ColdStartProbe.MarkIntroReady();` immediately before the video startup check, after any intro visual check. To compare the previous implementation, insert the same call immediately before the first song runner update.

Set `COLD_MS=2400`. Run SongVideoProbe at 0.8×, 1.25× and 1× with immediate resume and with rewind. At 0.8× the old clock passed 4.5 s before the file opened. Verify the first update starts after preparation and, at altered speed, after the initial seek lands. The two players must still hit all 33 notes, each scoring 3,950 including 200 sustain points. Repeat with `COLD_MS=0` for the normal load path.

For a separate timeout check set `COLD_MS=60000` and omit the picture assertions. The song must start within one frame of the five-second limit after the intro settles, subject to the song runner's own lag safeguard. Turn off Wait For Song Videos When Seeking and verify no video wait is incurred. Never ship the probe or its call sites.
