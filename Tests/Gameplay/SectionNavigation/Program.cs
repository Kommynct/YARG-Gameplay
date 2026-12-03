using System;
using YARG.Menu.Navigation;

var modifier = new NavigationModifierState<string>();
Check(modifier.Press("guitar") && modifier.AnyHeld);
Check(!modifier.Press("guitar"));
Check(!modifier.Use("bass"));
Check(modifier.Use("guitar"));
Check(modifier.Release("guitar", out bool used) && used && !modifier.AnyHeld);
Check(!modifier.Use("guitar") && !modifier.Release("guitar", out _));
Check(modifier.Press("guitar") && modifier.Release("guitar", out used) && !used);
Check(modifier.Press(null) && modifier.Press("bass"));
Check(modifier.Use(null));
Check(modifier.Release("bass", out used) && !used && modifier.AnyHeld);
modifier.Clear();
Check(!modifier.AnyHeld && !modifier.Release(null, out _));
Console.WriteLine("Immediate and unused modifier transitions passed.");

static void Check(bool condition)
{
    if (!condition)
    {
        throw new InvalidOperationException("Unexpected navigation modifier state.");
    }
}
