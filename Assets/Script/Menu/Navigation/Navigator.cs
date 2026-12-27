using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine.InputSystem;
using YARG.Core;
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

        private readonly struct SearchTarget
        {
            public readonly TMP_InputField Field;
            public readonly Action Clear;
            public readonly Func<bool> HasQuery;
            public readonly YARG.Menu.MusicLibrary.MusicLibraryMenu Library;
            public readonly YARG.Menu.Settings.SettingsMenu Settings;
            public readonly TMP_InputField.OnValidateInput PreviousValidator;
            public readonly TMP_InputField.OnValidateInput FilterValidator;
            public readonly bool PreviousSelectAll;

            public SearchTarget(TMP_InputField field, Action clear, Func<bool> hasQuery)
            {
                Field = field;
                Clear = clear;
                HasQuery = hasQuery;
                Library = field.GetComponentInParent<YARG.Menu.MusicLibrary.MusicLibraryMenu>();
                Settings = field.GetComponentInParent<YARG.Menu.Settings.SettingsMenu>();
                PreviousValidator = field.onValidateInput;
                var previousValidator = PreviousValidator;
                FilterValidator = (text, index, character) =>
                    IsSpuriousMetaText(character) ? '\0' :
                    previousValidator?.Invoke(text, index, character) ?? character;
                PreviousSelectAll = field.onFocusSelectAll;
                field.onFocusSelectAll = false;
                field.onValidateInput = FilterValidator;
            }

            public void Restore()
            {
                if (Field == null) return;
                if (Field.onValidateInput == FilterValidator)
                    Field.onValidateInput = PreviousValidator;
                Field.onFocusSelectAll = PreviousSelectAll;
            }
        }

        private static readonly List<SearchTarget> SearchTargets = new();

        private static bool IsSpuriousMetaText(char character)
        {
            // On Linux, the legacy keycode for Super can leak as a printable character:
            // KeyCode.LeftMeta == 310 == U+0136 ('Ķ').
            bool linux = Application.platform is RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxEditor;
            return linux && (character == (char)KeyCode.LeftMeta ||
                character == (char)KeyCode.RightMeta);
        }

        private Keyboard _textKeyboard;
        private TMP_InputField _pendingSearchFocus;
        private string _pendingSearchText = string.Empty;
        private GameObject _lastSelectedTextOwner;
        private TMP_InputField _otherTextField;
        private TMP_InputField.OnValidateInput _otherPreviousValidator;
        private TMP_InputField.OnValidateInput _otherFilterValidator;
        private bool _selectAllSearchText;
        private int _pendingSearchCaretDelta;
        private Key _heldDesktopDirection = Key.None;
        private DesktopRepeat _desktopRepeat;

        public static void RegisterSearchField(TMP_InputField field, Action clear, Func<bool> hasQuery)
        {
            if (field == null) return;
            field.restoreOriginalTextOnEscape = false;
            UnregisterSearchField(field);
            SearchTargets.Add(new SearchTarget(field, clear, hasQuery));
        }

        public static void UnregisterSearchField(TMP_InputField field)
        {
            for (int i = SearchTargets.Count - 1; i >= 0; i--)
            {
                var target = SearchTargets[i];
                if (target.Field != null && target.Field != field) continue;
                target.Restore();
                SearchTargets.RemoveAt(i);
            }
        }

        private static bool IsRegisteredSearchField(TMP_InputField field)
        {
            if (field == null) return false;
            for (int i = 0; i < SearchTargets.Count; i++)
            {
                if (SearchTargets[i].Field == field)
                    return true;
            }
            return false;
        }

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
                _holdInputs[i].Tracker.Cancel();
                _holdInputs[i].Tracker.ClearEvents();
            }

            _holdInputs.Clear();
        }

        private void Start()
        {
            InputManager.MenuInput += ProcessInput;
            UpdateDesktopKeyboardListener();
            UpdateHelpBar().Forget();
        }

        protected override void SingletonDestroy()
        {
            InputManager.MenuInput -= ProcessInput;
            if (_textKeyboard != null)
                _textKeyboard.onTextInput -= OnDesktopTextInput;
            RestoreOtherTextFieldValidator();
            foreach (var target in SearchTargets)
                target.Restore();
            SearchTargets.Clear();
        }

        private void Update()
        {
            UpdateOtherTextFieldValidator();
            UpdateDesktopKeyboard();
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
            for (int i = 0; i < _repeatInputs.Count; i++)
            {
                var repeat = _repeatInputs[i];
                var interval = RepeatInterval(repeat.RepeatCount);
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


        private void RestoreOtherTextFieldValidator()
        {
            if (_otherTextField != null && _otherTextField.onValidateInput == _otherFilterValidator)
                _otherTextField.onValidateInput = _otherPreviousValidator;
            _otherTextField = null;
            _otherPreviousValidator = null;
            _otherFilterValidator = null;
        }

        private void UpdateOtherTextFieldValidator()
        {
            if (Application.platform is not (RuntimePlatform.LinuxPlayer or RuntimePlatform.LinuxEditor))
                return;

            var selected = GetSelectedGameObject(EventSystem.current);
            if (ReferenceEquals(selected, _lastSelectedTextOwner))
                return;

            _lastSelectedTextOwner = selected;
            RestoreOtherTextFieldValidator();
            var field = GetSelectedTextField(selected);
            if (field == null || IsRegisteredSearchField(field))
                return;

            _otherTextField = field;
            _otherPreviousValidator = field.onValidateInput;
            var previousValidator = _otherPreviousValidator;
            _otherFilterValidator = (text, index, character) =>
                IsSpuriousMetaText(character) ? '\0' :
                previousValidator?.Invoke(text, index, character) ?? character;
            field.onValidateInput = _otherFilterValidator;
        }

        // Unity destroyed objects can retain managed references. Never use ?. for these lookups.
        private static GameObject GetSelectedGameObject(EventSystem eventSystem)
        {
            if (eventSystem == null) return null;
            var selected = eventSystem.currentSelectedGameObject;
            return selected != null && selected.activeInHierarchy ? selected : null;
        }

        private static TMP_InputField GetSelectedTextField(GameObject selected)
        {
            if (selected == null) return null;
            var field = selected.GetComponentInParent<TMP_InputField>();
            return field != null && field.isActiveAndEnabled ? field : null;
        }

        private static bool EditingOtherTextField()
        {
            var field = GetSelectedTextField(GetSelectedGameObject(EventSystem.current));
            return field != null && field.isFocused && !IsRegisteredSearchField(field);
        }

        private bool IsCapturingBindings()
        {
            return InputControlBindingHelper.Instance != null &&
                InputControlBindingHelper.Instance.IsCapturing;
        }

        private SearchTarget? ActiveSearchTarget()
        {
            if (DialogManager.Instance is { IsDialogShowing: true } ||
                YARG.Menu.Filters.FiltersMenu.Instance is { isActiveAndEnabled: true })
                return null;

            bool settingsOpen = YARG.Menu.Settings.SettingsMenu.Instance is { isActiveAndEnabled: true };
            for (int i = SearchTargets.Count - 1; i >= 0; i--)
            {
                var target = SearchTargets[i];
                if (target.Field == null || !target.Field.gameObject.activeInHierarchy)
                    continue;

                if (settingsOpen && target.Settings == null)
                    continue;

                if (target.Library != null && target.Library.HasDesktopSearchOverlay)
                    continue;

                return target;
            }

            return null;
        }

        private void UpdateDesktopKeyboardListener()
        {
            var keyboard = Keyboard.current;
            if (_textKeyboard == keyboard) return;
            if (_textKeyboard != null)
                _textKeyboard.onTextInput -= OnDesktopTextInput;
            _textKeyboard = keyboard;
            if (_textKeyboard != null)
                _textKeyboard.onTextInput += OnDesktopTextInput;
        }

        private bool DesktopKeyboardAllowed(out bool gameplayPause)
        {
            gameplayPause = false;
            if (!Application.isFocused || GlobalVariables.Instance == null ||
                _schemeStack.Count == 0 || IsCapturingBindings())
                return false;

            bool menu = GlobalVariables.Instance.CurrentScene is SceneIndex.Menu or SceneIndex.Content;
            gameplayPause = GlobalVariables.Instance.CurrentScene == SceneIndex.Gameplay &&
                Time.timeScale == 0f;
            return (menu || gameplayPause) && !ShouldBlockInputs();
        }

        private void InvokeDesktopMenuAction(MenuAction action, bool repeat = false)
        {
            if (ShouldBlockInputs() || _schemeStack.Count == 0) return;
            SetDesktopKeyboardMode(true);
            InvokeNavigationEvent(new NavigationContext(action, null, repeat));
        }

        private YARG.Menu.MusicLibrary.MusicLibraryMenu ActiveDesktopLibrary()
        {
            if (DialogManager.Instance is { IsDialogShowing: true } ||
                YARG.Menu.Settings.SettingsMenu.Instance is { isActiveAndEnabled: true } ||
                YARG.Menu.Filters.FiltersMenu.Instance is { isActiveAndEnabled: true })
                return null;

            var library = FindFirstObjectByType<YARG.Menu.MusicLibrary.MusicLibraryMenu>();
            return library != null && library.isActiveAndEnabled && !library.HasDesktopSearchOverlay
                ? library : null;
        }

        private Func<DesktopShortcutAction, bool> _invokeDesktopShortcut;

        private bool InvokeDesktopShortcut(DesktopShortcutAction action)
        {
            if (action == DesktopShortcutAction.FocusSearch)
            {
                var target = ActiveSearchTarget();
                if (target is not { } search) return false;

                _pendingSearchFocus = search.Field;
                _selectAllSearchText = true;
                _pendingSearchText = string.Empty;
                SetDesktopKeyboardMode(true);
                return true;
            }

            var library = ActiveDesktopLibrary();
            if (library == null || !library.ExecuteDesktopShortcut(action))
                return false;

            SetDesktopKeyboardMode(true);
            return true;
        }

        private static double RepeatInterval(int count)
        {
            var settings = SettingsManager.Settings;
            return MenuRepeatTiming.GetInterval(count,
                    settings.MenuRepeatDelay.Value, settings.MenuRepeatInterval.Value,
                    settings.MenuRepeatAccelerationEnabled.Value ? settings.MenuRepeatAcceleration.Value : 0,
                    settings.MenuRepeatMinimumInterval.Value);
        }

        private void UpdateDesktopKeyboard()
        {
            UpdateDesktopKeyboardListener();
            var keyboard = Keyboard.current;
            if (DesktopKeyboardShortcuts.ProcessCapture(keyboard))
            {
                _heldDesktopDirection = Key.None;
                return;
            }

            if (keyboard == null || !DesktopKeyboardAllowed(out bool gameplayPause))
            {
                _heldDesktopDirection = Key.None;
                return;
            }

            var search = ActiveSearchTarget();

            // Only the foreground search field may retain focus.
            for (int i = 0; i < SearchTargets.Count; i++)
            {
                var field = SearchTargets[i].Field;
                if (field != null && field.isFocused &&
                    (search is not { } foreground || foreground.Field != field))
                    field.DeactivateInputField();
            }

            bool ctrl = keyboard.ctrlKey.isPressed;
            bool alt = keyboard.altKey.isPressed;
            bool meta = keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed;

            if (EditingOtherTextField()) return;

            if (!gameplayPause && ctrl && !alt && !meta &&
                keyboard.vKey.wasPressedThisFrame && search is { } pasteSearch &&
                !pasteSearch.Field.isFocused)
            {
                string clipboard = GUIUtility.systemCopyBuffer;
                if (!string.IsNullOrEmpty(clipboard))
                {
                    pasteSearch.Field.text += clipboard.Replace('\r', ' ').Replace('\n', ' ');
                    _pendingSearchFocus = pasteSearch.Field;
                    _selectAllSearchText = false;
                    SetDesktopKeyboardMode(true);
                }
                return;
            }

            if (!gameplayPause && DesktopKeyboardShortcuts.ProcessShortcuts(keyboard,
                search?.HasQuery() ?? false, search?.Field.isFocused ?? false, search != null,
                _invokeDesktopShortcut ??= InvokeDesktopShortcut))
                return;

            if (search is { } editingSearch && editingSearch.HasQuery() &&
                !editingSearch.Field.isFocused && keyboard.backspaceKey.wasPressedThisFrame &&
                !ctrl && !alt && !meta)
            {
                string text = editingSearch.Field.text;
                int[] starts = StringInfo.ParseCombiningCharacters(text);
                editingSearch.Field.text = starts.Length > 0 ? text[..starts[^1]] : string.Empty;
                _pendingSearchFocus = editingSearch.Field;
                _selectAllSearchText = false;
                _pendingSearchCaretDelta = 0;
                SetDesktopKeyboardMode(true);
                return;
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                // GameManager owns gameplay Escape, including pause/resume.
                if (gameplayPause) return;

                var eventSystem = EventSystem.current;
                var selectedField = GetSelectedTextField(GetSelectedGameObject(eventSystem));
                if (search is { } active &&
                    (active.HasQuery() || active.Field.isFocused || selectedField == active.Field))
                {
                    if (active.HasQuery())
                        active.Clear();

                    if (active.Field != null)
                        active.Field.DeactivateInputField();
                    if (eventSystem != null && !eventSystem.alreadySelecting &&
                        active.Field != null &&
                        GetSelectedTextField(GetSelectedGameObject(eventSystem)) == active.Field)
                        eventSystem.SetSelectedGameObject(null);

                    _pendingSearchFocus = null;
                    _pendingSearchText = string.Empty;
                }
                else if (DialogManager.Instance is { IsDialogShowing: true })
                {
                    DialogManager.Instance.BackCurrentDialog();
                }
                else
                {
                    InvokeDesktopMenuAction(MenuAction.Red);
                }
                return;
            }

            if (ctrl || alt || meta)
                return;

            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                // Finish queued type-to-search input before Green reaches the library.
                if (search is { } pending && pending.Field == _pendingSearchFocus)
                    ApplyPendingSearch();

                if (search is { } currentSearch &&
                    currentSearch.Settings is
                    { isActiveAndEnabled: true, DesktopSearchCanActivate: false })
                    return;

                InvokeDesktopMenuAction(MenuAction.Green);
                return;
            }

            if (keyboard.tabKey.wasPressedThisFrame)
            {
                search?.Field.DeactivateInputField();
                InvokeDesktopMenuAction(keyboard.shiftKey.isPressed ? MenuAction.Up : MenuAction.Down);
                return;
            }

            bool paging = keyboard.pageUpKey.wasPressedThisFrame || keyboard.pageDownKey.wasPressedThisFrame;
            bool edge = !(search?.Field.isFocused ?? false) &&
                (keyboard.homeKey.wasPressedThisFrame || keyboard.endKey.wasPressedThisFrame);
            if (paging || edge)
            {
                var library = ActiveDesktopLibrary();
                if (library != null)
                {
                    if (paging)
                        library.DesktopNavigatePage(keyboard.pageDownKey.wasPressedThisFrame ? 10 : -10);
                    else
                        library.DesktopNavigateEdge(keyboard.endKey.wasPressedThisFrame);
                    SetDesktopKeyboardMode(true);
                    return;
                }
            }

            if (keyboard.spaceKey.wasPressedThisFrame &&
                !(search is { } spaceSearch && (spaceSearch.Field.isFocused || spaceSearch.HasQuery())))
            {
                InvokeDesktopMenuAction(MenuAction.Green);
                return;
            }

            if (search is { } target && (target.Field.isFocused || target.HasQuery()) &&
                (keyboard.leftArrowKey.wasPressedThisFrame || keyboard.rightArrowKey.wasPressedThisFrame))
            {
                if (!target.Field.isFocused)
                {
                    _pendingSearchFocus = target.Field;
                    _selectAllSearchText = false;
                    _pendingSearchCaretDelta = keyboard.leftArrowKey.wasPressedThisFrame ? -1 : 1;
                }
                return;
            }

            // A tap can start and finish between frames, or follow a release
            // without an intervening frame in which the key was up.
            var direction = keyboard.upArrowKey.wasPressedThisFrame ? Key.UpArrow :
                keyboard.downArrowKey.wasPressedThisFrame ? Key.DownArrow :
                keyboard.leftArrowKey.wasPressedThisFrame ? Key.LeftArrow :
                keyboard.rightArrowKey.wasPressedThisFrame ? Key.RightArrow :
                keyboard.upArrowKey.isPressed ? Key.UpArrow :
                keyboard.downArrowKey.isPressed ? Key.DownArrow :
                keyboard.leftArrowKey.isPressed ? Key.LeftArrow :
                keyboard.rightArrowKey.isPressed ? Key.RightArrow : Key.None;

            if (direction == Key.None ||
                (direction is Key.LeftArrow or Key.RightArrow &&
                 search is { } caret && (caret.Field.isFocused || caret.HasQuery())))
            {
                _heldDesktopDirection = Key.None;
                return;
            }

            bool repeat = direction == _heldDesktopDirection && !keyboard[direction].wasPressedThisFrame;
            if (!_desktopRepeat.Advance(repeat, Time.realtimeSinceStartupAsDouble,
                    RepeatInterval(repeat ? _desktopRepeat.Count : 0))) return;

            _heldDesktopDirection = direction;
            var action = direction switch
            {
                Key.UpArrow => MenuAction.Up,
                Key.DownArrow => MenuAction.Down,
                Key.LeftArrow => MenuAction.Left,
                _ => MenuAction.Right
            };
            InvokeDesktopMenuAction(action, repeat);
        }

        private void OnDesktopTextInput(char character)
        {
            if (char.IsControl(character) || IsSpuriousMetaText(character) ||
                DesktopKeyboardShortcuts.IsCapturing ||
                !DesktopKeyboardAllowed(out bool gameplayPause) || gameplayPause ||
                EditingOtherTextField())
                return;

            var keyboard = Keyboard.current;
            bool altGr = keyboard != null && keyboard.rightAltKey.isPressed &&
                !keyboard.leftAltKey.isPressed;
            if (keyboard == null ||
                (!altGr && (keyboard.ctrlKey.isPressed || keyboard.altKey.isPressed)) ||
                keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed)
                return;

            var search = ActiveSearchTarget();
            if (search is not { } target || target.Field.isFocused ||
                (character == ' ' && !target.HasQuery()))
                return;

            // Queue text until focus is established. TMP must not select the first
            // inserted character or consume the same input event a second time.
            if (_pendingSearchFocus != target.Field || _selectAllSearchText)
                _pendingSearchText = string.Empty;
            _pendingSearchFocus = target.Field;
            _pendingSearchText += character;
            _selectAllSearchText = false;
            _pendingSearchCaretDelta = 0;
            SetDesktopKeyboardMode(true);
        }

        private void LateUpdate() => ApplyPendingSearch();

        private void ApplyPendingSearch()
        {
            var field = _pendingSearchFocus;
            if (ReferenceEquals(field, null)) return;

            bool selectAll = _selectAllSearchText;
            string pendingText = _pendingSearchText;
            _pendingSearchFocus = null;
            _pendingSearchText = string.Empty;
            _selectAllSearchText = false;
            int delta = _pendingSearchCaretDelta;
            _pendingSearchCaretDelta = 0;
            if (field == null) return;

            // The queued keyboard focus request belongs only to the still-active foreground search.
            if (ActiveSearchTarget() is not { } target || target.Field != field ||
                !DesktopKeyboardAllowed(out bool gameplayPause) || gameplayPause || EditingOtherTextField())
                return;

            field.Select();
            field.ActivateInputField();
            if (selectAll)
            {
                field.selectionStringAnchorPosition = 0;
                field.selectionStringFocusPosition = field.text.Length;
            }
            else
            {
                field.MoveTextEnd(false);
                if (pendingText.Length > 0)
                    field.text += pendingText;
                field.MoveTextEnd(false);
                if (delta != 0)
                    field.caretPosition = Mathf.Clamp(field.caretPosition + delta, 0, field.text.Length);
            }
        }

        private static void SetDesktopKeyboardMode(bool enabled)
        {
            var helpBar = HelpBar.Instance;
            if (helpBar != null)
                helpBar.SetDesktopKeyboardMode(enabled);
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

            if (input.Button)
                SetDesktopKeyboardMode(false);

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

            // Keyboard capture owns the foreground until cancelled. Do not
            // navigate away and bind the next key to an offscreen row.
            if (DesktopKeyboardShortcuts.IsCapturing)
            {
                if (ctx.Action == MenuAction.Red)
                    DesktopKeyboardShortcuts.CancelCapture();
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

        // Kept for text-editing callers; controller dispatch no longer depends on text focus.
        public void PushTextInputScheme(NavigationScheme scheme) => PushSchemeImmediate(scheme);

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
            // Text editing is a keyboard concern, not ownership of controller input.
            return DisableMenuInputs || _inputBlockState.IsBlocked ||
                (LoadingScreen.Instance != null && LoadingScreen.IsActive);
        }
    }
}
