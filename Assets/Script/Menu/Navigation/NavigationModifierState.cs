using System;
using System.Collections.Generic;

namespace YARG.Menu.Navigation
{
    internal sealed class NavigationModifierState<TPlayer>
    {
        // The keyboard can send menu input without an associated player.
        private readonly Dictionary<ValueTuple<TPlayer>, bool> _held = new();

        public bool AnyHeld => _held.Count != 0;

        public bool Press(TPlayer player) => _held.TryAdd(ValueTuple.Create(player), false);

        public bool Use(TPlayer player)
        {
            var key = ValueTuple.Create(player);
            if (!_held.ContainsKey(key))
            {
                return false;
            }

            _held[key] = true;
            return true;
        }

        public bool Release(TPlayer player, out bool wasUsed) =>
            _held.Remove(ValueTuple.Create(player), out wasUsed);

        public void Clear() => _held.Clear();
    }
}
