using System;

namespace YARG.Menu.Navigation
{
    internal struct DesktopRepeat
    {
        private double _last;
        public int Count { get; private set; }

        public bool Advance(bool repeat, double now, double interval)
        {
            if (repeat && now < _last + interval) return false;
            Count = repeat ? Count + 1 : 0;
            _last = now;
            return true;
        }
    }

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
