// In a disposable player, await ProbeSelect(player) in the foreground Local
// library with a seated menu-enabled player and visible overshell. No physical device is needed.
using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine.InputSystem;
using YARG.Core.Input;
using YARG.Input;
using YARG.Player;

namespace YARG.Menu.MusicLibrary
{
    public partial class MusicLibraryMenu
    {
        internal async UniTask ProbeSelect(YargPlayer player)
        {
            const string layout = "SantrollerHIDGuitarHeroGuitar";
            var first = InputSystem.AddDevice(layout);
            var second = InputSystem.AddDevice(layout);
            var devices = player.DeviceInfo;
            int presses = 0;
            void Count(YargPlayer source, ref GameInput input)
            {
                if (source == player && input.Action == (int) MenuAction.Select && input.Button)
                    presses++;
            }

            // Use PlasticBand's internal HID report type, before translation.
            var type = first.GetType().Assembly.GetType("PlasticBand.Devices." + layout + "State", true);
            var queue = typeof(InputSystem).GetMethods()
                .Single(m => m.Name == "QueueStateEvent" && m.IsGenericMethod).MakeGenericMethod(type);
            async UniTask Report(InputDevice device, bool down, double time = -1d)
            {
                object state = Activator.CreateInstance(type);
                type.GetField("reportId").SetValue(state, (byte) 1);
                var dpad = type.GetField("dpad");
                dpad.SetValue(state, Enum.ToObject(dpad.FieldType, 8));
                type.GetProperty("select").SetValue(state, down);
                queue.Invoke(null, new[] { device, state, time });
                await UniTask.NextFrame();
                await UniTask.Delay(30, ignoreTimeScale: true);
            }

            async UniTask CloseAndSettle()
            {
                if (!_popupMenu.IsOpen || _popupMenu.IsSectionPreview)
                    throw new Exception("Expected More Options");
                InputManager.OnMenuAction(MenuAction.Red, true);
                InputManager.OnMenuAction(MenuAction.Red, false);
                await UniTask.Delay(200, ignoreTimeScale: true);
                if (_popupMenu.IsOpen) throw new Exception("Popup did not close");
            }

            InputManager.MenuInput += Count;
            try
            {
                devices.AddSessionController(first);
                devices.AddSessionController(second);
                InputManager.OnMenuAction(MenuAction.Green, true);
                await Report(first, true);
                InputManager.OnMenuAction(MenuAction.Green, false);
                if (!_popupMenu.IsOpen)
                    throw new Exception("Green release confirmed the newly opened popup");
                player.DisableInputs();
                await Report(first, false);
                player.EnableInputs();
                await CloseAndSettle();

                await Report(second, true);
                if (presses != 2) throw new Exception("Stale first controller consumed Select");
                await Report(first, true);
                await Report(second, false);
                await Report(second, true);
                if (presses != 2) throw new Exception("Overlapping holds leaked a press");
                await Report(first, false);
                devices.SuppressDummyControllerMenuInputs(second);
                await Report(second, false);
                devices.UnsuppressDummyControllerMenuInputs();
                await CloseAndSettle();

                await Report(second, true);
                await Report(second, false);
                if (presses != 3) throw new Exception("Suppressed release poisoned Select");
                await CloseAndSettle();

                // Activity feedback must leave the raw HID format intact for Unity's
                // timestamp check. A lost release would also mask the other guitar.
                await Report(first, false);
                await Report(first, true, first.lastUpdateTime - .0001);
                if (presses != 4) throw new Exception("Lost late Select press");
                await Report(first, false, first.lastUpdateTime - .0001);
                await CloseAndSettle();

                await Report(second, true);
                await Report(second, false);
                if (presses != 5) throw new Exception("Late Select release left the action held");
                await CloseAndSettle();
            }
            finally
            {
                InputManager.MenuInput -= Count;
                devices.UnsuppressDummyControllerMenuInputs();
                player.EnableInputs();
                devices.RemoveController(first);
                devices.RemoveController(second);
                InputSystem.RemoveDevice(first);
                InputSystem.RemoveDevice(second);
            }
        }
    }
}
