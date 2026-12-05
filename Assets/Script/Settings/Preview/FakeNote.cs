using System;
using System.Collections.Generic;
using UnityEngine;
using YARG.Core;
using YARG.Gameplay;
using YARG.Gameplay.Player;
using YARG.Gameplay.Visuals;
using YARG.Helpers.Extensions;
using YARG.Settings.Customization;
using YARG.Settings.Metadata;
using YARG.Themes;

namespace YARG.Settings.Preview
{
    public class FakeNote : MonoBehaviour, IPoolable
    {
        [Serializable]
        public struct NoteTypePair
        {
            public ThemeNoteType NoteType;
            public NoteGroup Group;
        }

        public Pool ParentPool { get; set; }

        public FakeNoteData NoteRef { get; set; }
        public FakeTrackPlayer FakeTrackPlayer { get; set; }

        private NoteGroup _currentNoteGroup;

        // We can't use a dictionary here (Unity L)
        [SerializeField]
        private List<NoteTypePair> _noteGroups;

        private GuitarPreviewModels _guitarModels;

        private SustainLine _activeSustain;
        private Color _previewColor;
        private bool _triggeredHit;

        public void EnableFromPool()
        {
            // Disable all note groups
            foreach (var noteGroup in _noteGroups)
            {
                noteGroup.Group.SetActive(false);
            }

            _guitarModels ??= GetComponent<GuitarPreviewModels>();
            if (_guitarModels != null)
            {
                foreach (var noteGroup in _guitarModels.StarPowerGroups) noteGroup.Group.SetActive(false);
            }
            _currentNoteGroup = null;
            _triggeredHit = false;

            if (!NoteRef.CenterNote)
            {
                // Set the position. If the game mode provides explicit X positions
                // (e.g. piano-key spacing for pro keys, 3-lane layout for six-fret),
                // use those; otherwise fall back to the uniform lane formula.
                var info = FakeTrackPlayer.CurrentGameModeInfo;
                float x;
                if (info.NoteXPositions is { Length: > 0 } positions
                    && NoteRef.Fret >= 0 && NoteRef.Fret < positions.Length)
                {
                    x = positions[NoteRef.Fret];
                }
                else
                {
                    int fretCount = info.LaneCount;
                    x = TrackPlayer.TRACK_WIDTH / fretCount * NoteRef.Fret
                        - TrackPlayer.TRACK_WIDTH / 2f - 1f / fretCount;
                }
                transform.localPosition = new Vector3(x, 0f, 0f);
            }
            else
            {
                // Set the position
                transform.localPosition = Vector3.zero;
            }

            _activeSustain = NoteRef.SustainLength > 0f && _guitarModels != null
                ? (NoteRef.CenterNote ? _guitarModels.OpenSustain : _guitarModels.NormalSustain) : null;
            gameObject.SetActive(true);
            if (_activeSustain != null)
            {
                _activeSustain.gameObject.SetActive(true);
                _activeSustain.Initialize(NoteRef.SustainLength);
            }

            // Force update position and other properties
            OnSettingChanged();
            Update();
        }

        private NoteGroup FindNoteGroup(ThemeNoteType type, bool starPower)
        {
            if (starPower && _guitarModels != null)
            {
                foreach (var pair in _guitarModels.StarPowerGroups)
                {
                    if (pair.NoteType == type) return pair.Group;
                }
            }

            NoteGroup normal = null;
            NoteGroup cymbal = null;
            foreach (var pair in _noteGroups)
            {
                if (pair.NoteType == type) return pair.Group;
                if (pair.NoteType == ThemeNoteType.Cymbal) cymbal = pair.Group;
                if (pair.NoteType == ThemeNoteType.Normal) normal = pair.Group;
            }
            if ((type is ThemeNoteType.CymbalAccent or ThemeNoteType.CymbalGhost) && cymbal != null) return cymbal;
            return normal;
        }

        public void OnSettingChanged()
        {
            var cameraPreset = PresetsTab.GetLastSelectedPreset(CustomContentManager.CameraSettings);
            var colorProfile = PresetsTab.GetLastSelectedPreset(CustomContentManager.ColorProfiles);
            var highwayPreset = PresetsTab.GetLastSelectedPreset(CustomContentManager.HighwayPresets);

            // Update color
            var info = FakeTrackPlayer.CurrentGameModeInfo;
            var useStarPower = NoteRef.ForceStarPower ?? FakeTrackPlayer.ForceStarPowerNotes;
            var group = FindNoteGroup(NoteRef.NoteType, useStarPower);
            if (_currentNoteGroup != group)
            {
                if (_currentNoteGroup != null) _currentNoteGroup.SetActive(false);
                _currentNoteGroup = group;
                _currentNoteGroup.SetActive(true);
                _currentNoteGroup.Initialize();
                if (NoteRef.NoteType == ThemeNoteType.OpenHOPO)
                    _currentNoteGroup.ResetEmissionAddition();
            }

            // Guitar lefty flip reverses the color order (Green<->Orange, Red<->Blue)
            // without moving notes: look up the mirrored fret's color, but keep the
            // note's own fret (and thus its lane position).
            FakeNoteData colorRef = NoteRef;
            if (FakeTrackPlayer.LeftyFlip
                && FakeTrackPlayer.SelectedGameMode == GameMode.FiveFretGuitar
                && !NoteRef.CenterNote)
            {
                colorRef = new FakeNoteData
                {
                    Time = NoteRef.Time,
                    Fret = 6 - NoteRef.Fret,
                    CenterNote = NoteRef.CenterNote,
                    NoteType = NoteRef.NoteType
                };
            }

            var color = useStarPower && info.NoteStarPowerColorProvider is not null
                ? info.NoteStarPowerColorProvider(colorProfile, colorRef)
                : info.NoteColorProvider(colorProfile, colorRef);

            // Open HOPO notes use a dedicated color (the prefab's
            // EmissionAddition: 1 washes to white by default)
            if (NoteRef.NoteType == ThemeNoteType.OpenHOPO &&
                (FakeTrackPlayer.SelectedGameMode == GameMode.FiveFretGuitar ||
                 FakeTrackPlayer.SelectedGameMode == GameMode.SixFretGuitar))
            {
                color = FakeTrackPlayer.SelectedGameMode switch
                {
                    GameMode.FiveFretGuitar => (useStarPower
                        ? colorProfile.FiveFretGuitar.OpenHopoNoteStarPower
                        : colorProfile.FiveFretGuitar.OpenHopoNote).ToUnityColor(),
                    GameMode.SixFretGuitar => (useStarPower
                        ? colorProfile.SixFretGuitar.OpenHopoNoteStarPower
                        : colorProfile.SixFretGuitar.OpenHopoNote).ToUnityColor(),
                    _ => color
                };
            }

            // Miss is the highest-priority preview override.
            if (NoteRef.ForceMiss)
            {
                color = (FakeTrackPlayer.SelectedGameMode switch
                {
                    GameMode.FiveFretGuitar => colorProfile.FiveFretGuitar.Miss,
                    GameMode.FourLaneDrums  => colorProfile.FourLaneDrums.Miss,
                    GameMode.FiveLaneDrums  => colorProfile.FiveLaneDrums.Miss,
                    GameMode.ProKeys        => FakeTrackPlayer.UseFiveLaneKeys
                        ? colorProfile.FiveFretGuitar.Miss
                        : colorProfile.ProKeys.Miss,
                    _ => colorProfile.FiveFretGuitar.Miss,
                }).ToUnityColor();
            }

            // Override dark-strip emission for tap and ghost notes from the
            // color profile. These note types have a strip material with
            // EmissionMultiplier 0 in the prefab; the user can boost it.
            float stripEmission = NoteRef.NoteType switch
            {
                ThemeNoteType.Tap => colorProfile.FiveFretGuitar.TapStripEmission / 100f,
                ThemeNoteType.Ghost or ThemeNoteType.CymbalGhost =>
                    FakeTrackPlayer.SelectedGameMode == GameMode.FiveLaneDrums
                        ? colorProfile.FiveLaneDrums.GhostStripEmission / 100f
                        : colorProfile.FourLaneDrums.GhostStripEmission / 100f,
                _ => -1f, // No override
            };
            if (stripEmission >= 0f)
            {
                _currentNoteGroup.OverrideZeroEmission(stripEmission);
            }

            var baseColor = useStarPower && !NoteRef.ForceMiss && _currentNoteGroup.UsesFolderModel
                ? info.NoteColorProvider(colorProfile, colorRef) : color;
            if (useStarPower && !NoteRef.ForceMiss && NoteRef.NoteType == ThemeNoteType.OpenHOPO &&
                FakeTrackPlayer.SelectedGameMode == GameMode.FiveFretGuitar)
                baseColor = colorProfile.FiveFretGuitar.OpenHopoNote.ToUnityColor();
            var openAccent = FakeTrackPlayer.SelectedGameMode == GameMode.FiveFretGuitar &&
                ThemeManager.IsOpenNote(NoteRef.NoteType)
                ? (NoteRef.ForceMiss ? color : colorProfile.FiveFretGuitar.OpenNote.ToUnityColor())
                : (Color?) null;
            _currentNoteGroup.SetColorWithEmission(color, baseColor, openAccent);
            _previewColor = _activeSustain != null && _activeSustain.UsesOpenAccent ? openAccent ?? color : color;
            if (_activeSustain != null)
            {
                _activeSustain.SetState(_triggeredHit ? SustainState.Hitting : SustainState.Waiting, _previewColor);
            }

            // Six-fret note models share materials with the barre models, so
            // standard up/down notes need their secondary color set to the same
            // color as the primary. A barre combines the black and white fret of
            // a lane pair: primary black, secondary white. Lefty flip swaps rows.
            if (FakeTrackPlayer.SelectedGameMode == GameMode.SixFretGuitar)
            {
                bool isBarre = NoteRef.NoteType is ThemeNoteType.SixFretBarre
                    or ThemeNoteType.SixFretBarreTap or ThemeNoteType.SixFretBarreHOPO;
                bool isUp = NoteRef.NoteType is ThemeNoteType.SixFretUp
                    or ThemeNoteType.SixFretUpHOPO or ThemeNoteType.SixFretUpTap;
                bool isDown = NoteRef.NoteType is ThemeNoteType.SixFretDown
                    or ThemeNoteType.SixFretDownHOPO or ThemeNoteType.SixFretDownTap;

                if (isUp || isDown || isBarre)
                {
                    if (FakeTrackPlayer.LeftyFlip)
                    {
                        (isUp, isDown) = (isDown, isUp);
                    }

                    bool isBlack = isUp || isBarre;
                    var primary = (useStarPower
                        ? isBlack
                            ? colorProfile.SixFretGuitar.BlackNoteStarPower
                            : colorProfile.SixFretGuitar.WhiteNoteStarPower
                        : isBlack
                            ? colorProfile.SixFretGuitar.BlackNote
                            : colorProfile.SixFretGuitar.WhiteNote).ToUnityColor();
                    var secondary = primary;
                    if (isBarre)
                    {
                        secondary = (useStarPower
                            ? isBlack
                                ? colorProfile.SixFretGuitar.WhiteNoteStarPower
                                : colorProfile.SixFretGuitar.BlackNoteStarPower
                            : isBlack
                                ? colorProfile.SixFretGuitar.WhiteNote
                                : colorProfile.SixFretGuitar.BlackNote).ToUnityColor();
                    }

                    if (NoteRef.ForceMiss)
                    {
                        primary = color;
                    }

                    _currentNoteGroup.SetColorWithEmission(primary, primary);
                    _currentNoteGroup.SetSecondaryColor(secondary, secondary);
                }
            }

            // Set metal color
            var metalColor = (FakeTrackPlayer.SelectedGameMode switch
            {
                GameMode.FiveFretGuitar => colorProfile.FiveFretGuitar.GetMetalColor(useStarPower),
                GameMode.SixFretGuitar => colorProfile.SixFretGuitar.GetMetalColor(useStarPower),
                GameMode.FourLaneDrums  => colorProfile.FourLaneDrums.GetMetalColor(useStarPower),
                GameMode.FiveLaneDrums  => colorProfile.FiveLaneDrums.GetMetalColor(useStarPower),
                GameMode.ProKeys        => FakeTrackPlayer.UseFiveLaneKeys
                    ? colorProfile.FiveFretGuitar.GetMetalColor(useStarPower)
                    : colorProfile.ProKeys.GetMetalColor(useStarPower),
                _ => colorProfile.FiveFretGuitar.GetMetalColor(false),
            }).ToUnityColor();
            _currentNoteGroup.SetMetalColor(metalColor);

            // Update height
            transform.localScale = new Vector3(1f, highwayPreset.NoteHeight, 1f);
        }

        protected void Update()
        {
            float z =
                TrackPlayer.STRIKE_LINE_POS                            // Shift origin to the strike line
                + (float) (NoteRef.Time - FakeTrackPlayer.PreviewTime) // Get time of note relative to now
                * FakeTrackPlayer.NOTE_SPEED;                          // Adjust speed (units/s)

            var cacheTransform = transform;
            cacheTransform.localPosition = cacheTransform.localPosition.WithZ(z);

            if (!_triggeredHit && z <= TrackPlayer.STRIKE_LINE_POS && FakeTrackPlayer.ShowHitEffects && !NoteRef.ForceMiss)
            {
                _triggeredHit = true;
                _currentNoteGroup.SetActive(false);
                FakeTrackPlayer.PlayThemeHit(NoteRef);
                if (_activeSustain != null) _activeSustain.SetState(SustainState.Hitting, _previewColor);
            }

            if (_triggeredHit && _activeSustain != null)
            {
                if (z + NoteRef.SustainLength <= TrackPlayer.STRIKE_LINE_POS)
                    _activeSustain.gameObject.SetActive(false);
                else
                    _activeSustain.UpdateSustainLine();
            }

            if (z < -4f - NoteRef.SustainLength)
            {
                ParentPool.Return(this);
            }
        }

        public void DisableIntoPool()
        {
            if (_activeSustain != null) _activeSustain.gameObject.SetActive(false);
            gameObject.SetActive(false);
        }

        public static GameObject CreateFakeNoteFromTheme(ThemePreset themePreset, VisualStyle style,
            ThemePreset sustains = null)
        {
            // Create GameObject
            var notePrefab = new GameObject("Note Prefab");
            notePrefab.SetActive(false);
            notePrefab.transform.localPosition = Vector3.zero;
            var fakeNote = notePrefab.AddComponent<FakeNote>();

            var manager = ThemeManager.Instance;
            fakeNote._noteGroups = CreateGroups(manager.GetNoteModels(themePreset, style, false));
            if (style == VisualStyle.FiveFretGuitar)
            {
                var guitar = notePrefab.AddComponent<GuitarPreviewModels>();
                guitar.StarPowerGroups = CreateGroups(manager.GetNoteModels(themePreset, style, true));
                if (sustains != null)
                {
                    guitar.NormalSustain = manager.CreateGuitarPreviewSustain(notePrefab.transform, sustains, false);
                    guitar.OpenSustain = manager.CreateGuitarPreviewSustain(notePrefab.transform, sustains, true);
                }
            }

            List<NoteTypePair> CreateGroups(Dictionary<ThemeNoteType, GameObject> models)
            {
                var groups = new List<NoteTypePair>(models.Count);
                foreach (var (type, model) in models)
                {
                    groups.Add(new NoteTypePair
                    {
                        NoteType = type,
                        Group = NoteGroup.CreateNoteGroupFromTheme(notePrefab.transform, model)
                    });
                }
                return groups;
            }

            // Set layer
            fakeNote.transform.SetLayerRecursive(LayerMask.NameToLayer("Settings Preview"));

            return notePrefab;
        }
    }
}
