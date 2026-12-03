using System;

namespace YARG.Menu.Navigation
{
    internal static class MenuRepeatTiming
    {
        public static double GetInterval(int repeatCount, float delay, float interval, float acceleration, float minimum)
        {
            if (repeatCount == 0)
            {
                return delay / 1000.0;
            }

            if (acceleration == 0 || repeatCount == 1 || minimum >= interval)
            {
                return interval / 1000.0;
            }

            return Math.Max(minimum, interval * Math.Pow(1 - acceleration / 100.0, repeatCount - 1)) / 1000.0;
        }
    }
}
