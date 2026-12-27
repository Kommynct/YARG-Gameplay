namespace YARG.Gameplay
{
    // One gate per song video. Called only before the first SongRunner update.
    internal struct VlcStartupGate
    {
        private const double MaxWaitSeconds = 5;
        private double? _deadline;

        public bool ShouldWait(double now, double songTime, double videoOffset, bool prepared, bool parking)
        {
            // Ordinary count-ins and videos scheduled for later can prepare in parallel.
            // A skipped intro can put the clock inside the video on the very first frame.
            if (songTime < 0 || songTime + videoOffset < 0 || (prepared && !parking))
                return false;

            // Preparation and parking share a single real-time budget. A missing
            // callback or broken background must never prevent playing the chart.
            _deadline ??= now + MaxWaitSeconds;
            return now < _deadline.Value;
        }
    }
}
