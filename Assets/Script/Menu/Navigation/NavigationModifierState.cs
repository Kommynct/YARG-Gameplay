using System;
using System.Collections.Generic;

namespace YARG.Menu.Navigation
{
    internal sealed class NavigationModifierState<TPlayer>
    {
        // The keyboard can send menu input without an associated player.
        private readonly Dictionary<ValueTuple<TPlayer>, bool> _held = new();
        private readonly HashSet<ValueTuple<TPlayer>> _cancelled = new();

        public bool AnyHeld => _held.Count != 0;

        public bool Press(TPlayer player)
        {
            var key = ValueTuple.Create(player);
            return !_cancelled.Contains(key) && _held.TryAdd(key, false);
        }

        public bool Use(TPlayer player)
        {
            var key = ValueTuple.Create(player);
            if (!_held.ContainsKey(key))
                return false;

            _held[key] = true;
            return true;
        }

        public bool Release(TPlayer player, out bool wasUsed)
        {
            var key = ValueTuple.Create(player);
            _cancelled.Remove(key);
            return _held.Remove(key, out wasUsed);
        }

        public void Suppress(TPlayer player) => _cancelled.Add(ValueTuple.Create(player));

        public bool ConsumeCancelled(TPlayer player, bool pressed)
        {
            var key = ValueTuple.Create(player);
            return pressed ? _cancelled.Contains(key) : _cancelled.Remove(key);
        }

        // A scheme change cancels the gesture, not the physical press.
        public void Clear()
        {
            foreach (var key in _held.Keys)
                _cancelled.Add(key);
            _held.Clear();
        }
    }
}
