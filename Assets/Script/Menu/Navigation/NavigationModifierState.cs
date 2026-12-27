using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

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

    // Keep transition chatter local to the player who changed the scheme.
    // Unpaired menu input has no player, and disconnected players must not be retained.
    internal sealed class SelectTransitions<TPlayer> where TPlayer : class
    {
        private readonly ConditionalWeakTable<TPlayer, SelectTransitionGuard> _players = new();
        private readonly SelectTransitionGuard _unpaired = new();

        public SelectTransitionGuard For(TPlayer player) =>
            player == null ? _unpaired : _players.GetOrCreateValue(player);
    }

    internal sealed class SelectTransitionGuard
    {
        internal const double QuietSeconds = 0.12;

        private double _until;
        private double _frameUntil;
        private bool _awaitingRelease;
        private bool _active;

        public void Begin(double time, double frameTime = 0)
        {
            _active = true;
            _awaitingRelease = true;
            SetDeadline(time, frameTime);
        }

        // Device timestamps preserve spacing within a batch. Bound suppression
        // by unscaled frame time too, in case the event clock stalls or rewinds.
        private void SetDeadline(double time, double frameTime)
        {
            _until = time + QuietSeconds;
            _frameUntil = frameTime + QuietSeconds;
        }

        public void Reset() => _active = false;

        public bool Consume(bool pressed, double time, double frameTime = 0)
        {
            if (!_active) return false;

            // A late release starts the quiet interval too. A lost release cannot lock Select.
            if ((pressed || !_awaitingRelease) && (time >= _until || frameTime >= _frameUntil))
            {
                Reset();
                return false;
            }

            // Only the original release can start a new quiet interval. A stream
            // of suppressed edges must never extend its own suppression.
            if (_awaitingRelease && !pressed)
            {
                _awaitingRelease = false;
                SetDeadline(time, frameTime);
            }
            return true;
        }
    }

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
