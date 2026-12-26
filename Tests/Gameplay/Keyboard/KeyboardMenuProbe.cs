// Await in a focused test player on a disposable settings profile.
using System;
using Cysharp.Threading.Tasks;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using YARG.Core.Input;
using YARG.Input;
using YARG.Menu.Navigation;
using YARG.Menu.Settings;
using YARG.Settings;

internal static class KeyboardMenuProbe
{
    public static Keyboard CreateKeyboard() => (Keyboard) InputSystem.AddDevice(
        new UnityEngine.InputSystem.Layouts.InputDeviceDescription
        {
            deviceClass = "Keyboard", interfaceName = "Test", product = "Menu probe keyboard"
        });

    public static async UniTask Press(Keyboard keyboard, Key key)
    {
        InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        await UniTask.NextFrame(PlayerLoopTiming.LastUpdate);
    }

    private static void Tap(MenuAction action)
    {
        InputManager.OnMenuAction(action, true);
        InputManager.OnMenuAction(action, false);
    }

    public static async UniTask Run()
    {
        var menu = SettingsMenu.Instance;
        menu.gameObject.SetActive(true);
        menu.SelectTabByName("KeyboardShortcuts");
        menu.EnterSettings();
        await UniTask.NextFrame();
        var group = NavigationGroup.CurrentNavigationGroup;
        var keyboard = CreateKeyboard();
        try
        {
            for (int i = 0; i < group.Count - 1; i++)
            {
                Tap(MenuAction.Green);
                if (!DesktopKeyboardShortcuts.IsCapturing) throw new Exception("Capture did not open");
                Tap(MenuAction.Red);
                if (DesktopKeyboardShortcuts.IsCapturing || group.SelectedIndex != i)
                    throw new Exception("Red must cancel without leaving the shortcut");
                await Press(keyboard, Key.DownArrow);
                if (group.SelectedIndex != i + 1) throw new Exception("Lost or duplicated quick tap " + i);
            }
            Tap(MenuAction.Green);
            menu.SelectSetting("General", "Setting.MenuRepeatDelay.Name");
            var delay = SettingsManager.Settings.MenuRepeatDelay;
            var initial = delay.Value;
            Tap(MenuAction.Green);
            Tap(MenuAction.Up);
            if (delay.Value <= initial) throw new Exception("Repeat delay slider did not increase");
            Tap(MenuAction.Red);
            delay.Value = initial;
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            menu.gameObject.SetActive(false);
        }
    }
}
