// Include in Assembly-CSharp only in a disposable test player. Call from the
// foreground local library with an empty song folder. No real chart required.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using UnityEngine;
using YARG.Core;
using YARG.Core.Input;
using YARG.Core.Song;
using YARG.Menu.ListMenu;
using YARG.Menu.Navigation;
using YARG.Player;
using YARG.Settings;

namespace YARG.Menu.MusicLibrary
{
    public partial class MusicLibraryMenu
    {
        private delegate void Send(YargPlayer player, ref GameInput input);

        internal async UniTask ProbeSections()
        {
            if (!isActiveAndEnabled || _remoteSource || IsNavigationSchemeBlocked() || ViewList.Count != 0)
                throw new Exception("Expected an empty foreground library");
            HasSortHeaders = true;
            Shortcuts.Clear();
            _sectionHeaderIndices.Clear();
            for (int i = 0; i < 6; i++)
            {
                Shortcuts.Add(("Section " + i, i));
                _sectionHeaderIndices.Add(i);
                ((List<ViewType>)ViewList).Add(new SortHeaderViewType("Section " + i, 0, null, Array.Empty<SongEntry>()));
            }

            var send = (Send) typeof(Navigator).GetMethod("ProcessInput", BindingFlags.NonPublic |
                BindingFlags.Instance).CreateDelegate(typeof(Send), Navigator.Instance);
            double time = Time.realtimeSinceStartupAsDouble;
            void Edge(MenuAction action, bool pressed)
            {
                var input = new GameInput(time += .003, (int) action, pressed);
                send(null, ref input);
            }
            void Tap(MenuAction action)
            {
                Edge(action, true);
                Edge(action, false);
            }

            var entries = _libraryNavigationScheme.Entries;
            if (SettingsManager.Settings.NavigationJumpDistance.Value != NavigationJumpDistance.Pages &&
                entries.Any(e => (e.Action == MenuAction.Left || e.Action == MenuAction.Right) && !e.Hide))
                throw new Exception("Redundant jump hint");

            for (int round = 0; round < 40; round++)
            {
                Edge(MenuAction.Orange, true);
                for (int i = 0; i < 32; i++)
                {
                    Tap(i % 8 < 4 ? MenuAction.Down : MenuAction.Up);
                    if (i == 3 && round % 5 == 0)
                    {
                        await UniTask.NextFrame();
                        if (!_popupMenu.IsSectionPreview) throw new Exception("Preview lost during strum");
                    }
                    if (SelectedIndex != (i % 8 < 4 ? i % 8 + 1 : 7 - i % 8))
                        throw new Exception("Lost section input");
                }
                if (round % 2 == 0) Edge(MenuAction.Orange, false);
                Tap(MenuAction.Select);
                if (!_popupMenu.IsOpen || _popupMenu.IsSectionPreview)
                    throw new Exception("Lost More Options at round " + round);
                if (round % 2 != 0) Edge(MenuAction.Orange, false);
                Tap(MenuAction.Red);
                if (_popupMenu.IsOpen) throw new Exception("Back did not close More Options");
                await UniTask.Yield();
            }
        }
    }
}
