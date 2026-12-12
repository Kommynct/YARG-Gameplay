using System.Collections.Generic;

namespace YARG.Gameplay
{
    internal enum OutroConfirmationResult
    {
        None,
        Requested,
        Confirmed
    }

    internal sealed class OutroConfirmation<TPlayer>
    {
        private readonly HashSet<TPlayer> _heldButtons = new();
        private TPlayer _requestPlayer;
        private bool _requested;

        public OutroConfirmationResult SetButton(TPlayer player, bool pressed, bool canSkip)
        {
            if (!pressed)
            {
                _heldButtons.Remove(player);
                return OutroConfirmationResult.None;
            }

            if (!_heldButtons.Add(player) || !canSkip)
            {
                return OutroConfirmationResult.None;
            }

            if (_requested && EqualityComparer<TPlayer>.Default.Equals(player, _requestPlayer))
            {
                return OutroConfirmationResult.Confirmed;
            }

            _requestPlayer = player;
            _requested = true;
            return OutroConfirmationResult.Requested;
        }
    }
}
