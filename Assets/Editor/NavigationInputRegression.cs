using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using YARG.Core.Input;
using YARG.Input;
using YARG.Menu.Navigation;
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

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
