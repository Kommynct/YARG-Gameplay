using System;
using YARG.Menu.Navigation;

Equal(MenuRepeatTiming.GetInterval(0, 500, 35, 0, 15), 0.5);
Equal(MenuRepeatTiming.GetInterval(1, 500, 35, 0, 15), 0.035);
Equal(MenuRepeatTiming.GetInterval(100, 500, 35, 0, 15), 0.035);
Equal(MenuRepeatTiming.GetInterval(0, 80, 60, 10, 20), 0.08);
Equal(MenuRepeatTiming.GetInterval(1, 80, 60, 10, 20), 0.06);
Equal(MenuRepeatTiming.GetInterval(2, 80, 60, 10, 20), 0.054);
Equal(MenuRepeatTiming.GetInterval(80, 80, 60, 10, 20), 0.02);
Equal(MenuRepeatTiming.GetInterval(10, 80, 60, 10, 100), 0.06);
Console.WriteLine("Default repeat timing, optional acceleration, and minimum interval passed.");

static void Equal(double actual, double expected)
{
    if (Math.Abs(actual - expected) > 1e-10)
    {
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
