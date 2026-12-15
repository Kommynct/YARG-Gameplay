using System;
using System.Collections.Generic;

namespace YARG.Menu.Navigation
{
    internal static class NavigationSchemeStack
    {
        internal static bool TryReplace<T>(Stack<T> stack, T previous, T replacement) where T : class
        {
            if (previous == null) return false;

            if (stack.TryPeek(out var top) && ReferenceEquals(top, previous))
            {
                stack.Pop();
                if (replacement != null) stack.Push(replacement);
                return true;
            }

            var entries = stack.ToArray();
            int index = Array.FindIndex(entries, entry => ReferenceEquals(entry, previous));
            if (index < 0) return false;

            stack.Clear();
            for (int i = entries.Length - 1; i >= 0; i--)
            {
                var entry = i == index ? replacement : entries[i];
                if (entry != null) stack.Push(entry);
            }
            return true;
        }
    }
}
