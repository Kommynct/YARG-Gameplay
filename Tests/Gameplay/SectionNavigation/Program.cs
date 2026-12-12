using System;
using System.IO;
using YARG.Menu.Navigation;

var modifier = new NavigationModifierState<string>();
Check(modifier.Press("guitar") && modifier.AnyHeld, "press");
Check(!modifier.Press("guitar"), "duplicate press");
Check(!modifier.Use("bass"), "other controller cannot use modifier");
Check(modifier.Use("guitar"), "strum while held");
Check(modifier.Use("guitar"), "repeated strum");
Check(modifier.Release("guitar", out bool used) && used && !modifier.AnyHeld, "used release");
Check(!modifier.Use("guitar") && !modifier.Release("guitar", out _), "orphan release");

for (int i = 0; i < 16; i++)
{
    Check(modifier.Press("guitar"), "rapid tap press");
    Check(modifier.Release("guitar", out used) && !used, "unused release toggles");
}
Check(modifier.Press(null) && modifier.Press("bass"), "multiple controllers and keyboard");
Check(modifier.Use(null), "keyboard modifier");
Check(modifier.Release("bass", out used) && !used && modifier.AnyHeld, "independent release");
modifier.Clear();
Check(!modifier.AnyHeld && !modifier.Use(null), "scheme replacement cancels modifier");
Check(!modifier.Press(null) && modifier.ConsumeCancelled(null, true), "held repeat cannot re-arm");
Check(modifier.ConsumeCancelled(null, false) && !modifier.Release(null, out _), "cancelled release cannot toggle");
Check(modifier.Press(null) && modifier.Release(null, out used) && !used, "fresh tap after cancellation");
modifier.Suppress("guitar");
Check(!modifier.Press("guitar") && modifier.ConsumeCancelled("guitar", true), "unavailable section gesture");
Check(modifier.ConsumeCancelled("guitar", false) && modifier.Press("guitar"), "fresh gesture after availability returns");
modifier.Clear();
Check(!modifier.Release("guitar", out _), "cancelled physical release");
Check(modifier.Press("guitar") && modifier.Release("guitar", out used) && !used, "release clears suppression");

var routed = new NavigationModifierState<(string, int)>();
Check(routed.Press(("guitar", 4)) && routed.Press(("bass", 4)), "two held modifiers");
routed.Clear();
Check(!routed.ConsumeCancelled(("guitar", 10), true), "Select independent from Orange");
Check(routed.ConsumeCancelled(("guitar", 4), true), "cancelled Orange stays suppressed");
Check(routed.ConsumeCancelled(("guitar", 4), false), "first controller release");
Check(routed.ConsumeCancelled(("bass", 4), true), "second controller still suppressed");
Check(routed.ConsumeCancelled(("bass", 4), false), "second controller release");

// These are source wiring guards, not Unity runtime tests.
string Read(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));
var library = Read("MusicLibraryMenu.cs");
var playlist = Read("MusicLibraryMenu.Playlist.cs");
var popup = Read("MusicLibraryPopupMenu.cs");
var navigator = Read("Navigator.cs");
var helpBar = Read("HelpBar.cs");
Check(!library.Contains("MenuAction.Orange, \"Menu.MusicLibrary.MoreOptions\"") &&
      !playlist.Contains("MenuAction.Orange, \"Menu.MusicLibrary.MoreOptions\""), "Orange must never advertise options");
Check(library.Contains("MenuAction.Select, \"Menu.MusicLibrary.MoreOptions\", OpenMoreOptions") &&
      playlist.Contains("MenuAction.Select, \"Menu.MusicLibrary.MoreOptions\", OpenMoreOptions"), "Select routes library, playlist and show options");
Check(library.Contains("scheme.ReleaseModifierTapped = ToggleSectionNavigation") &&
      library.Contains("MenuAction.Orange, \"Menu.MusicLibrary.SectionNavigation\",\n                    ToggleSectionNavigation"), "Orange only toggles sections");
Check(library.Contains("if (_remoteSource)\n                CurrentSelection?.SecondaryTextClick();") &&
      library.Contains("_popupMenu.ShowSectionPreview(false);"), "remote actions and preview transition");
Check(popup.Contains("protected override bool UsesNavigation => !IsSectionPreview"), "preview remains noninteractive");
Check(navigator.Contains("ReferenceEquals(current, scheme)") && navigator.Contains("ConsumeCancelled(modifierKey, input.Button)"), "scheme lifetime guard");
Check(helpBar.Contains("entry.Action == scheme.ReleaseModifier && !_modifierVisible"), "unavailable modifier hint hidden");
if (library.Contains("ExecuteDesktopShortcut"))
{
    Check(library.Contains("case DesktopShortcutAction.OpenMoreOptions:\n                    OpenMoreOptions();"), "native keyboard options share routing");
    Check(library.Contains("!_popupMenu.IsSectionPreview;"), "noninteractive preview does not block desktop input");
}
Console.WriteLine("Section navigation state and source wiring checks passed.");

static void Check(bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException(description);
}
