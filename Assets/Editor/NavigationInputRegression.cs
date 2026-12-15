using System;
using System.Reflection;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using YARG.Core.Input;
using YARG.Input;
using YARG.Menu.Navigation;
using YARG.Menu.Persistent;
using Object = UnityEngine.Object;

namespace Editor
{
    public static class NavigationInputRegression
    {
        [MenuItem("YARG/Tests/Navigation Input Regression")]
        public static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run outside Play Mode.");

            var eventObject = new GameObject("Navigation regression EventSystem");
            var navigatorObject = new GameObject("Navigation regression Navigator");
            var selected = new GameObject("Navigation regression selection");
            var eventSystem = eventObject.AddComponent<EventSystem>();
            navigatorObject.SetActive(false);
            var navigator = navigatorObject.AddComponent<Navigator>();
            var getSelected = typeof(Navigator).GetMethod("GetSelectedGameObject",
                BindingFlags.NonPublic | BindingFlags.Static);
            var getField = typeof(Navigator).GetMethod("GetSelectedTextField",
                BindingFlags.NonPublic | BindingFlags.Static);
            var process = typeof(Navigator).GetMethod("ProcessInput",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var handler = (MenuInputEvent) Delegate.CreateDelegate(typeof(MenuInputEvent), navigator, process);
            int dispatched = 0;
            navigator.NavigationEvent += _ => dispatched++;
            InputManager.MenuInput += handler;

            try
            {
                eventSystem.SetSelectedGameObject(selected);
                Require(ReferenceEquals(getSelected.Invoke(null, new object[] { eventSystem }), selected),
                    "Live selection was lost.");
                selected.SetActive(false);
                Require(getSelected.Invoke(null, new object[] { eventSystem }) == null,
                    "Inactive selection was not ignored.");
                selected.SetActive(true);

                Object.DestroyImmediate(selected);
                Require(!ReferenceEquals(selected, null) && selected == null,
                    "Fixture did not produce a detached Unity object.");
                Require(getSelected.Invoke(null, new object[] { eventSystem }) == null,
                    "Destroyed EventSystem selection was not ignored.");
                Require(getField.Invoke(null, new object[] { selected }) == null,
                    "Destroyed object was used for a component lookup.");

                InputManager.OnMenuAction(MenuAction.Green, true);
                InputManager.OnMenuAction(MenuAction.Green, false);
                Require(dispatched == 1, "Menu input did not reach Navigator dispatch.");

                using (navigator.PushInputBlocker())
                {
                    InputManager.OnMenuAction(MenuAction.Green, true);
                    Require(dispatched == 1, "Explicit input blocker was ignored.");
                }

                InputManager.OnMenuAction(MenuAction.Green, true);
                Require(dispatched == 2, "Input blocker was not released.");

                CheckSelectDispatch(navigator);

                Object.DestroyImmediate(eventObject);
                Require(getSelected.Invoke(null, new object[] { eventSystem }) == null,
                    "Destroyed EventSystem was accessed.");
            }
            finally
            {
                InputManager.MenuInput -= handler;
                if (selected != null) Object.DestroyImmediate(selected);
                if (eventObject != null) Object.DestroyImmediate(eventObject);
                if (navigatorObject != null) Object.DestroyImmediate(navigatorObject);
            }

            Debug.Log("Navigation input regression passed.");
        }

        private static void CheckSelectDispatch(Navigator navigator)
        {
            var stack = (Stack<NavigationScheme>) typeof(Navigator)
                .GetField("_schemeStack", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(navigator);
            int currentlyPlaying = 0, moreOptions = 0;
            var main = new NavigationScheme(new()
            {
                new NavigationScheme.Entry(MenuAction.Select, "Menu.Main.GoToCurrentlyPlaying", () => currentlyPlaying++)
            }, true);
            var library = new NavigationScheme(new()
            {
                new NavigationScheme.Entry(MenuAction.Select, "Menu.MusicLibrary.MoreOptions", () => moreOptions++)
            }, false);

            stack.Push(main);
            InputManager.OnMenuAction(MenuAction.Select, true);
            InputManager.OnMenuAction(MenuAction.Select, false);
            Require(currentlyPlaying == 1 && moreOptions == 0, "Select did not dispatch to the main menu.");

            stack.Push(library);
            InputManager.OnMenuAction(MenuAction.Select, true);
            InputManager.OnMenuAction(MenuAction.Select, false);
            Require(currentlyPlaying == 1 && moreOptions == 1, "Select did not dispatch to the library.");

            using (navigator.PushInputBlocker())
            {
                InputManager.OnMenuAction(MenuAction.Select, true);
                InputManager.OnMenuAction(MenuAction.Select, false);
                Require(moreOptions == 1, "Blocked Select opened options.");
            }

            InputManager.OnMenuAction(MenuAction.Select, true);
            InputManager.OnMenuAction(MenuAction.Select, false);
            Require(moreOptions == 2, "Select did not recover after the input blocker.");
            stack.Clear();

            // The mode setter must not touch scene-dependent UI during input dispatch.
            var helpObject = new GameObject("Navigation regression help bar");
            helpObject.SetActive(false);
            try
            {
                var help = helpObject.AddComponent<HelpBar>();
                help.SetDesktopKeyboardMode(true);
                Require(help.DesktopKeyboardMode, "Keyboard mode was not recorded.");
                help.SetDesktopKeyboardMode(false);
                Require(!help.DesktopKeyboardMode, "Controller mode was not recorded.");
                var pending = typeof(HelpBar).GetField("_desktopHintRefreshPending",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Require((bool) pending.GetValue(help), "Mode changes must queue rendering.");
            }
            finally
            {
                Object.DestroyImmediate(helpObject);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
