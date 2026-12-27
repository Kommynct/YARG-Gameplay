using System;
using System.IO;
using System.Collections.Generic;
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

var transitions = new SelectTransitions<object>();
var guitar = new object();
var otherGuitar = new object();
var selectTransition = transitions.For(guitar);
Check(!selectTransition.Consume(true, 1), "normal Select press is immediate");
selectTransition.Begin(1);
Check(!transitions.For(otherGuitar).Consume(true, 1.01), "second player can act during a transition");
Check(!transitions.For(null).Consume(true, 1.01), "unpaired input is independent of both guitars");
transitions.For(otherGuitar).Begin(1.01);
transitions.For(null).Begin(1.02);
Check(transitions.For(otherGuitar).Consume(false, 1.03) && transitions.For(null).Consume(false, 1.03),
    "overlapping player and unpaired releases are tracked independently");
Check(transitions.For(guitar).Consume(true, 1.04), "another player's transition did not clear the original guard");
Check(selectTransition.Consume(true, 1), "duplicate Select press cannot enter destination scheme");
Check(selectTransition.Consume(false, 1.01), "transition release is consumed");
Check(selectTransition.Consume(true, 1.02), "rapid re-press cannot open More Options after currently playing");
Check(selectTransition.Consume(false, 1.03), "duplicate release is consumed");
Check(!selectTransition.Consume(true, 1.16), "fresh Select opens More Options after input settles");
Check(!selectTransition.Consume(false, 1.17), "normal release is unaffected");
selectTransition.Begin(2);
Check(selectTransition.Consume(false, 4), "release after long hold is consumed");
Check(selectTransition.Consume(true, 4.01), "late-release chatter cannot open More Options");
Check(!selectTransition.Consume(true, 5), "lost release cannot permanently block Select");
selectTransition.Begin(6);
selectTransition.Reset();
Check(!selectTransition.Consume(true, 6.01), "unchanged scheme does not debounce Select");

// Both edges can have the same timestamp, including after a device clock reset.
selectTransition.Begin(100, 10);
Check(selectTransition.Consume(false, 100, 10.01), "original release");
Check(selectTransition.Consume(true, 0, 10.02), "rewind must not leak a duplicate");
Check(!selectTransition.Consume(true, 0, 10.14), "rewind cannot starve the next tap");
selectTransition.Begin(0, 11);
Check(!selectTransition.Consume(true, 0, 11.13), "frozen clock and missing release");
selectTransition.Begin(0, 12);
Check(selectTransition.Consume(false, 0, 14), "late release with frozen time");
Check(selectTransition.Consume(true, 0, 14.01), "late bounce");
Check(!selectTransition.Consume(true, 0, 14.13), "fresh press after late bounce");

// Five physical Select taps, including a brief release bounce and a split press.
int taps = 0;
foreach (var (time, down) in new[] { (0, true), (190, false), (496, true), (653, false),
    (656, true), (658, false), (900, true), (904, false), (920, true), (1070, false),
    (1335, true), (1554, false), (1803, true), (1998, false) })
{
    if (selectTransition.Consume(down, time / 1000.0) || !down) continue;
    taps++;
    selectTransition.Begin(time / 1000.0);
}
Check(taps == 5, "Santroller transition chatter must not add or lose a tap");

// Continuous short Select cycles previously moved the deadline forever.
selectTransition.Begin(10);
int accepted = 0;
for (int i = 0; i < 1000; i++)
{
    double t = 10 + i * .05;
    Check(modifier.Press("guitar") && modifier.Use("guitar"), "Orange strum");
    Check(modifier.Release("guitar", out used) && used, "release after strum");
    selectTransition.Consume(false, t + .01);
    if (selectTransition.Consume(true, t + .05)) continue;
    accepted++;
    selectTransition.Begin(t + .05);
}
Check(accepted >= 300, "sustained navigation must not starve Select");

// The stack operation used by Navigator must preserve overlay order and ownership.
var stack = new Stack<object>();
var mainScheme = new object();
var libraryScheme = new object();
var replacementLibrary = new object();
var popupScheme = new object();
var dialogScheme = new object();
stack.Push(mainScheme);
stack.Push(libraryScheme);
stack.Push(popupScheme);
stack.Push(dialogScheme);
Check(NavigationSchemeStack.TryReplace(stack, libraryScheme, replacementLibrary), "refresh library under overlays");
Check(stack.Count == 4 && ReferenceEquals(stack.Peek(), dialogScheme), "refresh preserves foreground dialog");
Check(NavigationSchemeStack.TryReplace(stack, popupScheme, null), "remove popup below dialog");
Check(stack.Count == 3 && ReferenceEquals(stack.Peek(), dialogScheme), "popup close preserves dialog");
Check(!NavigationSchemeStack.TryReplace(stack, popupScheme, null), "duplicate popup close is harmless");
Check(!NavigationSchemeStack.TryReplace(stack, null, null), "noninteractive preview owns no scheme");
Check(stack.Count == 3, "stale or preview close does not pop library");
Check(NavigationSchemeStack.TryReplace(stack, dialogScheme, null), "close dialog");
Check(stack.Count == 2 && ReferenceEquals(stack.Peek(), replacementLibrary), "library Select exposed again");
var showScheme = new object();
Check(NavigationSchemeStack.TryReplace(stack, replacementLibrary, showScheme), "show replaces library");
Check(stack.Count == 2 && ReferenceEquals(stack.Peek(), showScheme), "no duplicate library schemes");
Check(NavigationSchemeStack.TryReplace(stack, showScheme, null), "exit library");
Check(stack.Count == 1 && ReferenceEquals(stack.Peek(), mainScheme), "main Select restored");

// These are source wiring guards, not Unity runtime tests.
string Read(string file) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, file));
var library = Read("MusicLibraryMenu.cs");
var playlist = Read("MusicLibraryMenu.Playlist.cs");
var popup = Read("MusicLibraryPopupMenu.cs");
var popupBase = Read("PopupMenu.cs");
var navigator = Read("Navigator.cs");
var helpBar = Read("HelpBar.cs");
Check(library.Contains("GoToPreviousSection, hide: hideJumpHint") &&
      library.Contains("GoToNextSection, hide: hideJumpHint") &&
      library.Contains("hideJumpHint = !pages && !_remoteSource && MenuState == MenuState.Library"),
      "hide the duplicate help slot but retain pages and both bindings");
int cleanup = navigator.IndexOf("previousPress.Action == MenuAction.Select && previousPress.Player == player");
Check(cleanup >= 0 && cleanup < navigator.IndexOf("transition.Consume"),
    "a fresh Select press clears stale interception for its player");
Check(popup.Contains("\"RandomSong\", \"YouTubeMusic\", \"BackToTop\""), "YouTube Music follows Random Song");
Check(!library.Contains("MenuAction.Orange, \"Menu.MusicLibrary.MoreOptions\"") &&
      !playlist.Contains("MenuAction.Orange, \"Menu.MusicLibrary.MoreOptions\""), "Orange must never advertise options");
Check(library.Contains("MenuAction.Select, \"Menu.MusicLibrary.MoreOptions\", OpenMoreOptions") &&
      playlist.Contains("MenuAction.Select, \"Menu.MusicLibrary.MoreOptions\", OpenMoreOptions"), "Select routes library, playlist and show options");
Check(library.Contains("scheme.ReleaseModifierTapped = ToggleSectionNavigation") &&
      library.Contains("MenuAction.Orange, \"Menu.MusicLibrary.SectionNavigation\",\n                    ToggleSectionNavigation"), "Orange only toggles sections");
Check(library.Contains("if (_remoteSource)\n                CurrentSelection?.SecondaryTextClick();") &&
      library.Contains("_popupMenu.ShowSectionPreview(false);"), "remote actions and preview transition");
Check(popup.Contains("protected override bool UsesNavigation => !IsSectionPreview"), "preview remains noninteractive");
Check(popupBase.Contains("Navigator.Instance.TryReplaceScheme(scheme, null)") &&
      !popupBase.Contains("Navigator.Instance?.PopScheme()"), "popup removes only its own scheme");
Check(library.Contains("TryReplaceScheme(previous, scheme)") &&
      library.Contains("TryReplaceScheme(scheme, null)") &&
      !library.Contains("Navigator.Instance.PopScheme()") &&
      !playlist.Contains("Navigator.Instance.PopScheme()"), "library refresh and exit preserve ownership");
Check(navigator.Contains("if (isCurrent?.Invoke() == false) return;") &&
      popupBase.Contains("ReferenceEquals(_ownedNavigationScheme, scheme)") &&
      library.Contains("ReferenceEquals(_libraryNavigationScheme, scheme)"), "closed or replaced owners cannot push deferred schemes");
Check(navigator.Contains("ReferenceEquals(current, scheme)") && navigator.Contains("ConsumeCancelled(modifierKey, input.Button)"), "scheme lifetime guard");
Check(navigator.Contains("select ? _selectTransitions.For(player) : null") &&
      navigator.Contains("transition.Begin(input.Time, Time.unscaledTimeAsDouble)") &&
      navigator.Contains("if (ReferenceEquals(previous, current))\n                        transition.Reset();"), "Select transition guard only survives a scheme change");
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
