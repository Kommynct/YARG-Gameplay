using System;
using System.Collections.Generic;
using YARG.Core;
using YARG.Core.Game;
using YARG.Settings;
using YARG.Settings.Customization;
using YARG.Themes;
using YARG.Venue.Characters;

namespace YARG.Player
{
    /// <summary>
    /// Unity-side helpers for the venue customization stored on <see cref="YargProfile"/>.
    /// Selections are kept as opaque slugs so that YARG.Core never has to know about custom
    /// characters.
    /// </summary>
    public static class ProfileCustomization
    {
        private const string FILE_SLUG = "file";
        private const string ADDRESSABLE_SLUG = "addressable";

        public enum GuitarComponent
        {
            Theme,
            Notes,
            Sustains,
            Strikeline,
            Effects
        }

        public static bool HasGuitarThemes(Instrument instrument) =>
            instrument is Instrument.FiveFretGuitar or Instrument.FiveFretBass or
                Instrument.FiveFretRhythm or Instrument.FiveFretCoopGuitar;

        public static Guid GetGuitarThemeId(YargProfile profile, Instrument instrument, GuitarComponent component)
        {
            if (profile.GuitarThemeSelections != null &&
                profile.GuitarThemeSelections.TryGetValue($"{instrument}/{component}", out Guid selected))
            {
                return selected;
            }
            return Guid.Empty;
        }

        public static ThemePreset GetGuitarTheme(YargProfile profile, Instrument instrument, GuitarComponent component)
        {
            var themes = CustomContentManager.ThemePresets;
            var selection = themes.GetPresetById(GetGuitarThemeId(profile, instrument, component));
            if (Applies(selection)) return selection;

            var instrumentTheme = themes.GetPresetById(GetGuitarThemeId(profile, instrument, GuitarComponent.Theme));
            if (Applies(instrumentTheme)) return instrumentTheme;

            var profileTheme = themes.GetPresetById(profile.ThemePreset);
            return Applies(profileTheme) ? profileTheme : ThemePreset.Default;

            // An older profile may have selected an effect-only preset as its whole theme.
            bool Applies(ThemePreset preset) =>
                preset != null && (!preset.EffectsOnly || component == GuitarComponent.Effects);
        }

        public static void SetGuitarTheme(YargProfile profile, Instrument instrument, GuitarComponent component, Guid id)
        {
            string key = $"{instrument}/{component}";
            if (id == Guid.Empty)
            {
                profile.GuitarThemeSelections?.Remove(key);
                if (profile.GuitarThemeSelections is { Count: 0 }) profile.GuitarThemeSelections = null;
            }
            else
            {
                profile.GuitarThemeSelections ??= new Dictionary<string, Guid>();
                profile.GuitarThemeSelections[key] = id;
            }
        }

        /// <summary>
        /// Whether the assign popups offer per-player targets in addition to the global one.
        /// </summary>
        public static bool EnablePerProfileContent => false;

        /// <summary>
        /// The custom character this profile prefers.
        /// </summary>
        public static CustomCharacterInfo? GetCharacter(YargProfile profile)
        {
            return profile is null ? null : DecodeCharacter(profile.CustomCharacter);
        }

        public static void SetCharacter(YargProfile profile, CustomCharacterInfo? character)
        {
            if (profile is null)
            {
                return;
            }

            profile.CustomCharacter = EncodeCharacter(character);
        }

        /// <summary>
        /// The character this player actually used for the current song, as recorded into replays.
        /// </summary>
        public static CustomCharacterInfo? GetUsedCharacter(YargProfile profile)
        {
            return profile is null ? null : DecodeCharacter(profile.VenueCharacter);
        }

        public static void SetUsedCharacter(YargProfile profile, CustomCharacterInfo? character)
        {
            if (profile is null)
            {
                return;
            }

            profile.VenueCharacter = EncodeCharacter(character);
        }

        /// <summary>
        /// Encodes a character as <c>&lt;source&gt;:&lt;identifier&gt;</c>, or an empty string for none.
        /// </summary>
        public static string EncodeCharacter(CustomCharacterInfo? character)
        {
            if (character is not { } info || info.Source == CustomCharacterSource.None)
            {
                return string.Empty;
            }

            string source = info.Source switch
            {
                CustomCharacterSource.Addressable => ADDRESSABLE_SLUG,
                _                                 => FILE_SLUG,
            };

            return EncodeSlug(source, info.Identifier);
        }

        public static CustomCharacterInfo? DecodeCharacter(string character)
        {
            if (!TryDecodeSlug(character, out string sourceSlug, out string identifier))
            {
                return null;
            }

            var source = sourceSlug switch
            {
                FILE_SLUG        => CustomCharacterSource.File,
                ADDRESSABLE_SLUG => CustomCharacterSource.Addressable,
                _                => CustomCharacterSource.None,
            };

            if (source == CustomCharacterSource.None)
            {
                return null;
            }

            return new CustomCharacterInfo
            {
                Source = source,
                Identifier = identifier,
            };
        }

        /// <summary>
        /// Builds <c>&lt;source&gt;:&lt;identifier&gt;</c>; everything after the first separator is the identifier,
        /// verbatim.
        /// </summary>
        private static string EncodeSlug(string sourceSlug, string identifier)
        {
            return string.IsNullOrEmpty(identifier) ? string.Empty : sourceSlug + ':' + identifier;
        }

        private static bool TryDecodeSlug(string slug, out string sourceSlug, out string identifier)
        {
            sourceSlug = null;
            identifier = null;

            if (string.IsNullOrEmpty(slug))
            {
                return false;
            }

            int separator = slug.IndexOf(':');
            if (separator <= 0)
            {
                return false;
            }

            identifier = slug[(separator + 1)..];
            if (string.IsNullOrEmpty(identifier))
            {
                return false;
            }

            sourceSlug = slug[..separator];
            return true;
        }

        /// <summary>
        /// The players whose customization applies right now.
        /// </summary>
        public static List<YargPlayer> GetAssignablePlayers()
        {
            return GetAssignablePlayers(PlayerContainer.Players);
        }

        public static List<YargPlayer> GetAssignablePlayers(IReadOnlyList<YargPlayer> players)
        {
            var assignable = new List<YargPlayer>();

            foreach (var player in players)
            {
                if (!player.SittingOut)
                {
                    assignable.Add(player);
                }
            }

            return assignable;
        }

        public static VenueCharacter.CharacterType? GetSlotForInstrument(Instrument instrument)
        {
            switch (instrument)
            {
                case Instrument.FiveFretGuitar:
                case Instrument.SixFretGuitar:
                case Instrument.FiveFretRhythm:
                case Instrument.SixFretRhythm:
                case Instrument.FiveFretCoopGuitar:
                case Instrument.SixFretCoopGuitar:
                case Instrument.ProGuitar_17Fret:
                case Instrument.ProGuitar_22Fret:
                    return VenueCharacter.CharacterType.Guitar;
                case Instrument.FiveFretBass:
                case Instrument.SixFretBass:
                case Instrument.ProBass_17Fret:
                case Instrument.ProBass_22Fret:
                    return VenueCharacter.CharacterType.Bass;
                case Instrument.FourLaneDrums:
                case Instrument.ProDrums:
                case Instrument.FiveLaneDrums:
                case Instrument.EliteDrums:
                    return VenueCharacter.CharacterType.Drums;
                case Instrument.Keys:
                case Instrument.ProKeys:
                    return VenueCharacter.CharacterType.Keys;
                case Instrument.Vocals:
                case Instrument.Harmony:
                case Instrument.PartyVocals:
                    return VenueCharacter.CharacterType.Vocals;
                default:
                    return null;
            }
        }

        public static YargPlayer GetPlayerForSlot(VenueCharacter.CharacterType slot)
        {
            return GetPlayerForSlot(PlayerContainer.Players, slot);
        }

        public static YargPlayer GetPlayerForSlot(IReadOnlyList<YargPlayer> players, VenueCharacter.CharacterType slot)
        {
            foreach (var player in players)
            {
                if (!player.SittingOut && GetSlotForInstrument(player.Profile.CurrentInstrument) == slot)
                {
                    return player;
                }
            }

            return null;
        }

        public static CustomCharacterInfo? GetCharacterForSlot(VenueCharacter.CharacterType slot)
        {
            return GetCharacterForSlot(PlayerContainer.Players, slot);
        }

        public static CustomCharacterInfo? GetCharacterForSlot(IReadOnlyList<YargPlayer> players,
            VenueCharacter.CharacterType slot)
        {
            var player = GetPlayerForSlot(players, slot);
            return player is null ? null : GetCharacter(player.Profile);
        }
    }
}
