// Disposable Linux test player only. See ColdStart.md for the two insertion points.
using System;
using System.Collections;
using UnityEngine;

internal static class ColdStartProbe
{
    public static double ReadyAt { get; private set; } = double.NaN;

    public static void MarkIntroReady()
    {
        if (double.IsNaN(ReadyAt))
            ReadyAt = Time.realtimeSinceStartupAsDouble;
    }

    // Delay opening the real decoder without blocking the main thread. Do not
    // wait on SongRunner.Started, since that would deadlock a correct startup.
    public static IEnumerator Open(Action prepare)
    {
        ReadyAt = double.NaN;
        int delay = int.Parse(Environment.GetEnvironmentVariable("COLD_MS") ?? "0");
        if (delay > 0)
        {
            while (double.IsNaN(ReadyAt) || Time.realtimeSinceStartupAsDouble < ReadyAt + delay / 1000.0)
                yield return null;
        }
        prepare();
    }
}
