using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using YARG.Core.Input;
using YARG.Core.Logging;
using YARG.Input;
using YARG.Menu.Persistent;
using YARG.Player;
using YARG.Settings;

namespace YARG.Menu.Navigation
{
    public readonly struct NavigationContext
    {
        /// <summary>
        /// The type of navigation.
        /// </summary>
        public readonly MenuAction Action;

        /// <summary>
        /// The <see cref="YargPlayer"/> that this event was invoked from.
        /// </summary>
        public readonly YargPlayer Player;

        /// <summary>
        /// Whether or not this action is a repeat.
        /// </summary>
        public readonly bool IsRepeat;

        public bool IsFromRestrictedPlayer => Player != null && !Player.Profile.CanControlMenus;

        public NavigationContext(MenuAction action, YargPlayer player, bool repeat = false)
        {
            Action = action;
            Player = player;
            IsRepeat = repeat;
        }

        public bool IsSameAs(NavigationContext other)
        {
            return other.Action == Action && other.Player == Player;
        }

        public NavigationContext AsRepeat()
        {
            return new NavigationContext(Action, Player, true);
        }
    }

    [DefaultExecutionOrder(-10)]
    public class Navigator : MonoSingleton<Navigator>
    {
        private static readonly HashSet<MenuAction> RepeatActions = new()
        {
            MenuAction.Up,
            MenuAction.Down,
            MenuAction.Left,
            MenuAction.Right,
        };

        /// <summary>
        /// Tracks a held directional input so we can repeat it.
        /// </summary>
        private class RepeatContext
        {
            public readonly NavigationContext Context;
            public readonly bool IsIntercepted;
            public double LastActionTime;
            public int RepeatCount;

            public RepeatContext(NavigationContext context, bool isIntercepted = false)
            {
                Context = context;
                IsIntercepted = isIntercepted;
                LastActionTime = Time.realtimeSinceStartupAsDouble;
            }
        }

        /// <summary>
        /// Tracks a held action
        /// </summary>
        private class NavigationHold
        {
            public readonly NavigationContext Context;
            public readonly HoldTracker Tracker;
            public bool LostOwner;

            public NavigationHold(NavigationContext context, HoldTracker tracker)
            {
                Context = context;
                Tracker = tracker;
            }
        }

        public bool MusicPlayerActive => HelpBar.Instance.MusicPlayer.isActiveAndEnabled;

        private bool _disableMenuInputs;
        private NavigationInputBlockState _inputBlockState;
        private int _textInputSchemeCount;

        public bool DisableMenuInputs
        {
            get => _disableMenuInputs;
            set => SetDisableMenuInputs(value);
        }

        public event Action<NavigationContext> NavigationEvent;

        private readonly List<Func<NavigationContext, bool>> _inputInterceptors = new();

        private readonly List<RepeatContext> _repeatInputs = new();
        private readonly List<NavigationHold> _holdInputs = new();
        private readonly List<NavigationContext> _interceptedPresses = new();
        private readonly NavigationModifierState<(YargPlayer, MenuAction)> _modifier = new();
        private readonly SelectTransitions<YargPlayer> _selectTransitions = new();

        private void ClearModifiers()
        {
            if (_modifier.AnyHeld)
            {
                StopVerticalRepeats();
                _modifier.Clear();
                if (_schemeStack.TryPeek(out var scheme))
                {
                    scheme.ReleaseModifierHeldChanged?.Invoke(false);
                }
            }
        }

        public bool UseModifier(YargPlayer player, MenuAction action)
        {
            return _schemeStack.TryPeek(out var scheme) && scheme.ReleaseModifier == action &&
                scheme.IsReleaseModifierAvailable && _modifier.Use((player, action));
        }

        public void StopVerticalRepeats() => StopVerticalRepeats(player: null, matchPlayer: false);

        private void StopVerticalRepeats(YargPlayer player, bool matchPlayer = true)
        {
            for (int i = _repeatInputs.Count - 1; i >= 0; i--)
            {
                var context = _repeatInputs[i].Context;
                if ((!matchPlayer || context.Player == player) &&
                    context.Action is MenuAction.Up or MenuAction.Down)
                {
                    _repeatInputs.RemoveAt(i);
                }
            }
        }

        private void ProcessModifier(NavigationScheme scheme, NavigationContext context, bool pressed)
        {
            var key = (context.Player, context.Action);
            if (pressed)
            {
                if (!scheme.IsReleaseModifierAvailable)
                {
                    _modifier.Suppress(key);
                    return;
                }

                bool wasHeld = _modifier.AnyHeld;
                if (_modifier.Press(key))
                {
                    StopVerticalRepeats(context.Player);
                    if (!wasHeld)
                    {
                        scheme.ReleaseModifierHeldChanged?.Invoke(true);
                    }
                }
                return;
            }

            if (_modifier.Release(key, out bool used))
            {
                StopVerticalRepeats(context.Player);
                if (!_modifier.AnyHeld)
                {
                    scheme.ReleaseModifierHeldChanged?.Invoke(false);
                }

                if (!used && _schemeStack.TryPeek(out var current) && ReferenceEquals(current, scheme) &&
                    scheme.IsReleaseModifierAvailable)
                {
                    if (scheme.ReleaseModifierTapped != null)
                        scheme.ReleaseModifierTapped();
                    else
                        scheme.InvokeHoldOffFuncs(context);
                }
            }
        }
        private readonly Stack<NavigationScheme> _schemeStack = new();

        private void SetDisableMenuInputs(bool value)
        {
            if (_disableMenuInputs == value) return;

            _disableMenuInputs = value;

            if (_disableMenuInputs)
            {
                ClearTrackedInputs();
            }
        }

        public IDisposable PushInputBlocker()
        {
            _inputBlockState = _inputBlockState.AddBlocker();
            ClearTrackedInputs();

            return new InputBlocker(() =>
            {
                _inputBlockState = _inputBlockState.RemoveBlocker();
            });
        }

        private sealed class InputBlocker : IDisposable
        {
            private Action _release;

            public InputBlocker(Action release)
            {
                _release = release;
            }

            public void Dispose()
            {
                _release?.Invoke();
                _release = null;
            }
        }

        private void ClearTrackedInputs()
        {
            _repeatInputs.Clear();
            _interceptedPresses.Clear();
            ClearModifiers();

            for (int i = _holdInputs.Count - 1; i >= 0; i--)
            {
                _holdInputs[i].Tracker.StopHolding();
                _holdInputs[i].Tracker.ClearEvents();
            }

            _holdInputs.Clear();
        }

        private void Start()
        {
            InputManager.MenuInput += ProcessInput;
            UpdateHelpBar().Forget();
        }

        private void Update()
        {
            if (_modifier.AnyHeld && _schemeStack.TryPeek(out var modifierScheme) &&
                !modifierScheme.IsReleaseModifierAvailable)
                ClearModifiers();

            if (ShouldBlockInputs())
            {
                ClearTrackedInputs();
                return;
            }

            for (int i = 0; i < _holdInputs.Count; i++)
            {
                _holdInputs[i].Tracker.Tick();
            }

            var time = Time.realtimeSinceStartupAsDouble;
            var settings = SettingsManager.Settings;
            for (int i = 0; i < _repeatInputs.Count; i++)
            {
                var repeat = _repeatInputs[i];
                var interval = MenuRepeatTiming.GetInterval(repeat.RepeatCount,
                    settings.MenuRepeatDelay.Value, settings.MenuRepeatInterval.Value,
                    settings.MenuRepeatAccelerationEnabled.Value ? settings.MenuRepeatAcceleration.Value : 0,
                    settings.MenuRepeatMinimumInterval.Value);
                if (time >= repeat.LastActionTime + interval)
                {
                    repeat.LastActionTime = time;
                    repeat.RepeatCount++;
                    var repeatContext = repeat.Context.AsRepeat();
                    if (repeat.IsIntercepted)
                    {
                        TryIntercept(repeatContext);
                    }
                    else
                    {
                        InvokeNavigationEvent(repeatContext);
                    }
                }
            }
        }

        private void ProcessInput(YargPlayer player, ref GameInput input)
        {
            bool select = input.Action == (int) MenuAction.Select;
            // Select has no repeat. A transition or loading screen can consume its
            // release before EndNavigationHold, leaving the next real press blocked.
            if (select && input.Button)
            {
                for (int i = _interceptedPresses.Count - 1; i >= 0; i--)
                {
                    var previousPress = _interceptedPresses[i];
                    if (previousPress.Action == MenuAction.Select && previousPress.Player == player)
                        _interceptedPresses.RemoveAt(i);
                }
            }

            var transition = select ? _selectTransitions.For(player) : null;
            if (transition != null && transition.Consume(input.Button, input.Time, Time.unscaledTimeAsDouble))
                return;

            var modifierKey = (player, (MenuAction)input.Action);
            if (ShouldBlockInputs())
            {
                ClearModifiers();
                _modifier.ConsumeCancelled(modifierKey, input.Button);
                return;
            }

            if (_modifier.ConsumeCancelled(modifierKey, input.Button))
                return;

            bool isTyping = input.Button && IsTextInputBlocking() && !IsPressedOnController(player, input.Action);
            if (isTyping) return;

            var action = (MenuAction) input.Action;

            // Swap up and down for lefty flip
            if (player?.Profile.LeftyFlip == true)
            {
                action = action switch
                {
                    MenuAction.Up    => MenuAction.Down,
                    MenuAction.Down  => MenuAction.Up,
                    MenuAction.Left  => MenuAction.Right,
                    MenuAction.Right => MenuAction.Left,
                    _                => action
                };
            }

            var context = new NavigationContext(action, player);

            if (_schemeStack.TryPeek(out var scheme) && scheme.ReleaseModifier == action)
            {
                if (!scheme.IsReleaseModifierAvailable && _modifier.AnyHeld)
                {
                    ClearModifiers();
                    if (_modifier.ConsumeCancelled(modifierKey, input.Button))
                        return;
                }

                ProcessModifier(scheme, context, input.Button);
                return;
            }

            if (input.Button)
            {
                if (select)
                {
                    _schemeStack.TryPeek(out var previous);
                    transition.Begin(input.Time, Time.unscaledTimeAsDouble);
                    StartNavigationHold(context);

                    // Only a Select that changes the foreground scheme consumes the input burst.
                    _schemeStack.TryPeek(out var current);
                    if (ReferenceEquals(previous, current))
                        transition.Reset();
                }
                else
                {
                    StartNavigationHold(context);
                }
            }
            else
            {
                EndNavigationHold(context);
            }
        }

        private void StartNavigationHold(NavigationContext context)
        {
            // Skip if the input is already being tracked as a hold
            if (_holdInputs.Any(i => i.Context.IsSameAs(context)))
            {
                return;
            }

            // Skip if the input is already being tracked as a repeat
            if (_repeatInputs.Any(i => i.Context.IsSameAs(context)))
            {
                return;
            }

            // Skip if the press is already being handled by the interceptor
            if (_interceptedPresses.Any(i => i.IsSameAs(context)))
            {
                return;
            }

            // The interceptor decides once per press, so the release and any repeats or hold clicks stay with
            // whoever received the press, even if the interceptor's state changes while the button is held.
            if (TryIntercept(context))
            {
                _interceptedPresses.Add(context);
                if (RepeatActions.Contains(context.Action))
                {
                    _repeatInputs.Add(new RepeatContext(context, isIntercepted: true));
                }

                return;
            }

            if (IsBlockedFromMenus(context))
            {
                return;
            }

            if (_schemeStack.Count > 0 &&
                _schemeStack.Peek().TryGetHoldSeconds(context.Action, out var holdSeconds))
            {
                var tracker = new HoldTracker(holdSeconds);
                var navHold = new NavigationHold(context, tracker);

                var ctx = context;
                tracker.OnClick += () => InvokeNavigationEvent(ctx);
                tracker.OnHoldComplete += () => InvokeHoldEvent(ctx);

                tracker.StartHolding();
                _holdInputs.Add(navHold);
                return;
            }

            // Register before dispatch so a transition inside the handler
            // can cancel this repeat along with the other held directions.
            if (RepeatActions.Contains(context.Action))
            {
                _repeatInputs.Add(new RepeatContext(context));
            }
            InvokeNavigationEvent(context);
        }

        private void EndNavigationHold(NavigationContext context)
        {
            int holdIndex = _holdInputs.FindIndex(i => i.Context.IsSameAs(context));
            if (holdIndex >= 0)
            {
                var releasedHold = _holdInputs[holdIndex];
                _holdInputs.RemoveAt(holdIndex);
                releasedHold.Tracker.StopHolding();
                releasedHold.Tracker.ClearEvents();
                if (releasedHold.LostOwner) return;
            }

            // Remove matching repeat inputs
            for (int i = _repeatInputs.Count - 1; i >= 0; i--)
            {
                if (_repeatInputs[i].Context.IsSameAs(context))
                {
                    _repeatInputs.RemoveAt(i);
                }
            }

            int removedCount = _interceptedPresses.RemoveAll(i => i.IsSameAs(context));
            bool wasIntercepted = removedCount > 0;
            if (wasIntercepted)
            {
                return;
            }

            InvokeHoldOffEvent(context);
        }

        public float GetHoldProgress(MenuAction action)
        {
            float progress = -1f;
            foreach (var hold in _holdInputs)
            {
                if (hold.Context.Action == action && hold.Tracker.IsPressed)
                {
                    progress = Mathf.Max(progress, hold.Tracker.HoldProgress);
                }
            }
            return progress;
        }

        public bool IsActionHeld(YargPlayer player, MenuAction action)
        {
            return _holdInputs.Any(i => i.Context.Player == player && i.Context.Action == action);
        }

        public bool IsActionHeld(MenuAction action)
        {
            return (_schemeStack.TryPeek(out var scheme) && scheme.ReleaseModifier == action &&
                    _modifier.AnyHeld) ||
                _holdInputs.Any(i => i.Context.Action == action);
        }

        public void CancelHold(YargPlayer player, MenuAction action)
        {
            foreach (var hold in _holdInputs.Where(i =>
                         i.Context.Player == player && i.Context.Action == action))
            {
                hold.Tracker.Cancel();
            }
        }

        /// <summary>
        /// Adds an interceptor that gets first refusal on each new menu press. The most recently added one is active,
        /// so a newer overlay takes over input until it removes itself.
        /// </summary>
        public void AddInputInterceptor(Func<NavigationContext, bool> interceptor)
        {
            _inputInterceptors.Remove(interceptor);
            _inputInterceptors.Add(interceptor);
        }

        /// <summary>
        /// Removes an interceptor added with <see cref="AddInputInterceptor"/>. Does nothing if it isn't registered.
        /// </summary>
        public void RemoveInputInterceptor(Func<NavigationContext, bool> interceptor)
        {
            _inputInterceptors.Remove(interceptor);
        }

        private bool TryIntercept(NavigationContext context)
        {
            if (_inputInterceptors.Count == 0)
            {
                return false;
            }

            var activeInterceptor = _inputInterceptors[_inputInterceptors.Count - 1];
            return activeInterceptor(context);
        }

        /// <summary>
        /// True when the context's player has menu control turned off and the current menu doesn't accept this action
        /// from them. During a song this only applies while a menu is open, so restricted players can still play and
        /// pause.
        /// </summary>
        private bool IsBlockedFromMenus(NavigationContext ctx)
        {
            if (!ctx.IsFromRestrictedPlayer)
            {
                return false;
            }

            bool isMenuOpen = _schemeStack.Count > 0;
            if (isMenuOpen && _schemeStack.Peek().AcceptsRestrictedPlayers(ctx.Action))
            {
                return false;
            }

            return GlobalVariables.Instance.CurrentScene switch
            {
                SceneIndex.Menu or SceneIndex.Score => true,
                SceneIndex.Gameplay                 => isMenuOpen,
                _                                   => false,
            };
        }

        private void InvokeNavigationEvent(NavigationContext ctx)
        {
            if (ShouldBlockInputs())
            {
                return;
            }

            if (IsBlockedFromMenus(ctx))
            {
                return;
            }

            // Capture the scheme this event belongs to before notifying subscribers
            var target = _schemeStack.Count > 0 ? _schemeStack.Peek() : null;

            NavigationEvent?.Invoke(ctx);

            // Avoid double notifications if the event handler changed the scheme
            if (target != null && _schemeStack.Count > 0 && ReferenceEquals(_schemeStack.Peek(), target))
            {
                target.InvokeFuncs(ctx);
            }
        }

        private void InvokeHoldOffEvent(NavigationContext ctx)
        {
            if (ShouldBlockInputs() || IsBlockedFromMenus(ctx))
            {
                return;
            }

            if (_schemeStack.Count > 0)
            {
                _schemeStack.Peek().InvokeHoldOffFuncs(ctx);
            }
        }

        private void InvokeHoldEvent(NavigationContext ctx)
        {
            if (ShouldBlockInputs())
            {
                return;
            }

            if (IsBlockedFromMenus(ctx))
            {
                return;
            }

            if (_schemeStack.Count > 0)
            {
                _schemeStack.Peek().InvokeHoldFuncs(ctx);
            }
        }

        private void LeaveForegroundScheme()
        {
            // A pending tap (e.g. Green when Select opens More Options) must
            // never confirm the next menu. Keep its release paired, even if
            // the old scheme returns before then. Tick may be iterating here.
            foreach (var hold in _holdInputs)
            {
                hold.LostOwner = true;
                hold.Tracker.Cancel();
            }
            ClearModifiers();
        }

        public async UniTaskVoid PushScheme(NavigationScheme scheme, Func<bool> isCurrent = null)
        {
            // If there is a dialog open, wait for it to close before pushing the new scheme
            if (DialogManager.Instance.IsDialogShowing)
            {
                await DialogManager.Instance.WaitUntilCurrentClosed();
            }

            // An owner may have closed or replaced its scheme while the dialog was open.
            if (isCurrent?.Invoke() == false) return;
            LeaveForegroundScheme();
            if (isCurrent?.Invoke() == false) return;
            StopVerticalRepeats();
            _schemeStack.Push(scheme);
            UpdateHelpBar().Forget();
        }

        // Replace or remove exactly the owner's scheme, preserving any overlays above it.
        public bool TryReplaceScheme(NavigationScheme previous, NavigationScheme replacement)
        {
            if (previous == null || !_schemeStack.Contains(previous)) return false;
            if (ReferenceEquals(previous, replacement)) return true;

            if (_schemeStack.TryPeek(out var top) && ReferenceEquals(top, previous))
            {
                StopVerticalRepeats();
                LeaveForegroundScheme();
            }

            if (!NavigationSchemeStack.TryReplace(_schemeStack, previous, replacement))
                return false;

            previous.PopCallback?.Invoke();
            UpdateHelpBar().Forget();
            return true;
        }

        /// <summary>
        /// Pushes a scheme immediately, without waiting for any open dialog to
        /// close. Use this for schemes that must be active *while* a dialog is
        /// open (e.g. the color picker's slider-edit scheme). The async
        /// <see cref="PushScheme"/> would otherwise delay the push until the
        /// dialog closes — by which point the dialog's objects are destroyed.
        /// </summary>
        public void PushSchemeImmediate(NavigationScheme scheme)
        {
            LeaveForegroundScheme();
            StopVerticalRepeats();
            _schemeStack.Push(scheme);
            UpdateHelpBar().Forget();
        }

        /// <summary>
        /// Pushes a scheme that is allowed to receive input while a TMP input field is
        /// focused. This is reserved for text-editing actions such as leaving Music
        /// Library search; ordinary menu navigation remains blocked.
        /// </summary>
        public void PushTextInputScheme(NavigationScheme scheme)
        {
            _textInputSchemeCount++;
            scheme.PopCallback += () => _textInputSchemeCount = Mathf.Max(0, _textInputSchemeCount - 1);
            PushSchemeImmediate(scheme);
        }

        public void RemoveScheme(NavigationScheme scheme) => TryReplaceScheme(scheme, null);

        public void ReplaceScheme(NavigationScheme current, NavigationScheme replacement)
        {
            if (!TryReplaceScheme(current, replacement))
                PushScheme(replacement).Forget();
        }

        public void PopScheme()
        {
            StopVerticalRepeats();
            LeaveForegroundScheme();
            if (_schemeStack.Count == 0)
            {
                YargLogger.LogFormatWarning("Tried to pop a NavigationScheme when none were present. Stack Trace: {0}", Environment.StackTrace);
            }
            else
            {
                var scheme = _schemeStack.Pop();
                scheme.PopCallback?.Invoke();
            }

            UpdateHelpBar().Forget();
        }

        public void PopAllSchemes()
        {
            LeaveForegroundScheme();
            // Pop all one by one so we can call each callback (instead of clearing)
            while (_schemeStack.Count >= 1)
            {
                var scheme = _schemeStack.Pop();
                scheme.PopCallback?.Invoke();
            }

            UpdateHelpBar().Forget();
        }

        private async UniTask UpdateHelpBar()
        {
            // Wait until just before this frame's canvases are drawn, in case another one gets pushed.
            // This prevents the music player from resetting across schemes.
            await UniTask.Yield(PlayerLoopTiming.PostLateUpdate, this.GetCancellationTokenOnDestroy());

            if (_schemeStack.Count <= 0)
            {
                HelpBar.Instance.Reset();
            }
            else
            {
                HelpBar.Instance.SetInfoFromScheme(_schemeStack.Peek());
            }
        }

        private bool ShouldBlockInputs()
        {
            bool blockedByTextInput = IsTextInputBlocking() && !DialogManager.Instance.IsDialogShowing;
            return DisableMenuInputs || _inputBlockState.IsBlocked || LoadingScreen.IsActive || blockedByTextInput;
        }

        private bool IsTextInputBlocking() => IsTextInputFocused() && _textInputSchemeCount <= 0;

        private static bool IsPressedOnController(YargPlayer player, int action) =>
            player != null && player.DeviceInfo.IsMenuActionPressedOnController(action);

        private static bool IsTextInputFocused()
        {
            var selectedGameObject = EventSystem.current?.currentSelectedGameObject;
            return selectedGameObject != null &&
                selectedGameObject.GetComponentInParent<TMP_InputField>()?.isFocused == true;
        }
    }
}
