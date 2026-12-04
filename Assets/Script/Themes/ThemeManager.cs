using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YARG.Core.Logging;
using YARG.Gameplay.Visuals;
using YARG.Settings.Customization;

namespace YARG.Themes
{
    public class ThemeManager : MonoSingleton<ThemeManager>
    {
        public const string NOTE_PREFAB_NAME = "note";

        public const string FRET_PREFAB_NAME = "fret";
        public const string KICK_FRET_PREFAB_NAME = "kickFret";

        public const string WHITE_KEY_PREFAB_NAME = "whiteKey";
        public const string BLACK_KEY_PREFAB_NAME = "blackKey";

        private readonly Dictionary<ThemePreset, ThemeContainer> _themeContainers = new();
        private ThemeContainer _defaultTheme;
        private readonly GuitarThemeAssets _guitarAssets = new();
        private GuitarThemeVisuals _guitarVisuals;
        private int _guitarRevision = -1;
        private readonly Dictionary<(System.Guid Theme, bool StarPower), Dictionary<ThemeNoteType, GameObject>>
            _guitarModels = new();
        private readonly Dictionary<(System.Guid Theme, System.Guid Component, GameObject Source), GameObject>
            _guitarPrefabs = new();
        private Transform _guitarTemplates;

        private void RefreshGuitarTemplates()
        {
            int revision = CustomContentManager.ThemePresets.Revision;
            if (_guitarRevision == revision) return;

            if (_guitarTemplates != null) Destroy(_guitarTemplates.gameObject);
            _guitarPrefabs.Clear();
            _guitarModels.Clear();
            var root = new GameObject("Guitar theme templates");
            root.SetActive(false);
            _guitarTemplates = root.transform;
            _guitarTemplates.SetParent(transform, false);
            _guitarVisuals = new GuitarThemeVisuals(_guitarTemplates, _guitarAssets);
            _guitarRevision = revision;
        }

        internal Dictionary<ThemeNoteType, GameObject> GetNoteModels(ThemePreset preset, VisualStyle style, bool starPower)
        {
            if (style != VisualStyle.FiveFretGuitar)
            {
                return GetThemeContainer(preset, style).GetThemeComponent().GetNoteModelsForVisualStyle(style, starPower);
            }

            RefreshGuitarTemplates();
            var key = (preset.Id, starPower);
            if (_guitarModels.TryGetValue(key, out var models)) return models;
            var presets = CustomContentManager.ThemePresets;
            var part = presets.GetComponentPreset(preset, starPower ? "starPowerNotes" : "notes");
            var openPart = presets.GetComponentPreset(preset, "openNotes");
            var regular = starPower ? GetNoteModels(preset, style, false) : null;
            bool separateOpenStyle = openPart.Id != part.Id;
            models = BuildGuitarNoteModels(part, style, starPower, regular, separateOpenStyle ? false : null);
            if (separateOpenStyle)
            {
                foreach (var (type, model) in BuildGuitarNoteModels(openPart, style, starPower, regular, true))
                {
                    models.Add(type, model);
                }
            }
            _guitarModels.Add(key, models);
            return models;
        }

        private Dictionary<ThemeNoteType, GameObject> BuildGuitarNoteModels(ThemePreset preset, VisualStyle style,
            bool starPower, Dictionary<ThemeNoteType, GameObject> regular, bool? openOnly)
        {
            var theme = CustomContentManager.ThemePresets.GetGuitarTheme(preset);
            var container = GetThemeContainer(theme.BasePreset, style);
            var models = container.GetThemeComponent().GetNoteModelsForVisualStyle(style, starPower);
            foreach (var (type, model) in _defaultTheme.GetThemeComponent().GetNoteModelsForVisualStyle(style, starPower))
            {
                models.TryAdd(type, model);
            }

            if (openOnly is bool open)
            {
                foreach (var type in models.Keys.ToArray())
                {
                    if (IsOpenNote(type) != open) models.Remove(type);
                }
            }
            if (theme.Chain.Count > 0)
            {
                _guitarVisuals.OverrideNotes(models, starPower, theme, regular, openOnly);
            }
            return models;
        }

        internal static bool IsOpenNote(ThemeNoteType type) => type is ThemeNoteType.Open or ThemeNoteType.OpenHOPO;

        private GameObject CreateGuitarNotePrefab(ThemePreset notes, ThemePreset sustain, GameObject prefab)
        {
            RefreshGuitarTemplates();
            var key = (notes.Id, sustain.Id, prefab);
            if (_guitarPrefabs.TryGetValue(key, out var cached)) return cached;
            cached = Instantiate(prefab, _guitarTemplates);
            cached.GetComponent<IThemeNoteCreator>().SetThemeModels(
                GetNoteModels(notes, VisualStyle.FiveFretGuitar, false),
                GetNoteModels(notes, VisualStyle.FiveFretGuitar, true));
            if (cached.TryGetComponent<FiveFretGuitarNoteElement>(out var element))
            {
                _guitarVisuals.OverrideSustains(element, sustain);
            }
            cached.SetActive(false);
            _guitarPrefabs.Add(key, cached);
            return cached;
        }

        internal SustainLine CreateGuitarPreviewSustain(Transform parent, ThemePreset preset, bool open)
        {
            RefreshGuitarTemplates();
            return _guitarVisuals.CreatePreviewSustain(parent, preset, open);
        }

        private GameObject CreateGuitarFretPrefab(ThemePreset fret, ThemePreset effects)
        {
            RefreshGuitarTemplates();
            var key = (fret.Id, effects.Id, (GameObject) null);
            if (_guitarPrefabs.TryGetValue(key, out var cached)) return cached;
            var presets = CustomContentManager.ThemePresets;
            var fretPart = presets.GetComponentPreset(fret, "strikeline");
            var hitPart = presets.GetComponentPreset(effects, "hitEffect");
            var theme = presets.GetGuitarTheme(fretPart);
            var stockFret = _defaultTheme.GetThemeComponent().GetModelForVisualStyle(VisualStyle.FiveFretGuitar, FRET_PREFAB_NAME);
            var prefab = GetThemeContainer(theme.BasePreset, VisualStyle.FiveFretGuitar)
                .GetThemeComponent().GetModelForVisualStyle(VisualStyle.FiveFretGuitar, FRET_PREFAB_NAME) ?? stockFret;

            cached = Instantiate(prefab, _guitarTemplates);
            var bind = cached.AddComponent<Fret>();
            bind.ThemeBind = cached.GetComponent<ThemeFret>();
            if (fret.Id != effects.Id && (effects.AssetBundleThemePath != null || effects.CustomBundlePath != null))
            {
                var effectPrefab = GetThemeContainer(effects, VisualStyle.FiveFretGuitar)
                    .GetThemeComponent().GetModelForVisualStyle(VisualStyle.FiveFretGuitar, FRET_PREFAB_NAME);
                if (effectPrefab != null && effectPrefab != prefab && effectPrefab.TryGetComponent<ThemeFret>(out var source))
                    bind.ThemeBind.UseEffectsFrom(source);
            }
            if (hitPart.Id != effects.Id && (hitPart.AssetBundleThemePath != null || hitPart.CustomBundlePath != null))
            {
                var hitPrefab = GetThemeContainer(hitPart, VisualStyle.FiveFretGuitar)
                    .GetThemeComponent().GetModelForVisualStyle(VisualStyle.FiveFretGuitar, FRET_PREFAB_NAME);
                if (hitPrefab != null && hitPrefab.TryGetComponent<ThemeFret>(out var source))
                    bind.ThemeBind.UseEffectsFrom(source, hitOnly: true);
            }
            _guitarVisuals.OverrideFrets(bind, fretPart, hitPart, presets.GetComponentPreset(effects, "activationEffect"), stockFret);
            cached.SetActive(false);
            _guitarPrefabs.Add(key, cached);
            return cached;
        }

        private void Start()
        {
            // Populate all of the default themes
            foreach (var defaultPreset in ThemePreset.Defaults)
            {
                _themeContainers.Add(defaultPreset, defaultPreset.CreateThemeContainer());
            }

            // Register custom themes
            var customContainer = CustomContentManager.ThemePresets;
            if (customContainer != null)
            {
                foreach (var preset in customContainer.CustomPresets)
                {
                    if (preset.CustomBundlePath != null && !_themeContainers.ContainsKey(preset))
                    {
                        var container = preset.CreateThemeContainer();
                        if (container != null)
                        {
                            _themeContainers.Add(preset, container);
                        }
                    }
                }
            }

            _defaultTheme = _themeContainers[ThemePreset.Default];
        }

        protected override void SingletonDestroy()
        {
            _guitarAssets.Dispose();
            foreach (var container in _themeContainers.Values) container.Dispose();
        }

        public GameObject CreateNotePrefabFromTheme(ThemePreset preset, VisualStyle style, GameObject noModelPrefab,
            ThemePreset sustain = null)
        {
            if (style == VisualStyle.FiveFretGuitar)
                return CreateGuitarNotePrefab(preset, sustain ?? preset, noModelPrefab);

            // Get the theme container
            var container = GetThemeContainer(preset, style);
            if (container is null)
            {
                return null;
            }

            var prefabKey = (style, NOTE_PREFAB_NAME);

            // Try to get and return a cached version, otherwise we'll have to create it
            var cached = container.PrefabCache.GetValueOrDefault(prefabKey);
            if (cached != null)
            {
                return cached;
            }

            // Duplicate the prefab
            var gameObject = Instantiate(noModelPrefab, transform);
            var prefabCreator = gameObject.GetComponent<IThemeNoteCreator>();

            // Get theme models
            var themeComp = container.GetThemeComponent();
            var regular = themeComp.GetNoteModelsForVisualStyle(style, false);
            var starPower = themeComp.GetNoteModelsForVisualStyle(style, true);

            // Fill in defaults for missing models
            var defaultComp = _defaultTheme.GetThemeComponent();
            foreach (var (type, prefab) in defaultComp.GetNoteModelsForVisualStyle(style, false))
            {
                if (!regular.ContainsKey(type))
                {
                    YargLogger.LogFormatDebug(
                        "Theme `{0}` does not have model for note type `{1}`. Falling back to the default theme.",
                        preset.Name, type
                    );
                    regular.Add(type, prefab);
                }
            }

            foreach (var (type, prefab) in defaultComp.GetNoteModelsForVisualStyle(style, true))
            {
                if (!starPower.ContainsKey(type))
                {
                    YargLogger.LogFormatDebug(
                        "Theme `{0}` does not have SP model for note type `{1}`. Falling back to the default theme.",
                        preset.Name, type
                    );
                    starPower.Add(type, prefab);
                }
            }

            // Set the models
            prefabCreator.SetThemeModels(regular, starPower);

            // Disable and return
            gameObject.SetActive(false);
            container.PrefabCache[prefabKey] = gameObject;
            return gameObject;
        }

        public GameObject CreateFretPrefabFromTheme(ThemePreset preset, VisualStyle style,
            string name = FRET_PREFAB_NAME, ThemePreset effects = null)
        {
            if (style == VisualStyle.FiveFretGuitar && name == FRET_PREFAB_NAME)
                return CreateGuitarFretPrefab(preset, effects ?? preset);

            return CreatePrefabFromTheme<ThemeFret, Fret>(preset, style, name);
        }

        public GameObject CreateKickFretPrefabFromTheme(ThemePreset preset, VisualStyle style)
        {
            return CreatePrefabFromTheme<ThemeKickFret, KickFret>(preset, style, KICK_FRET_PREFAB_NAME);
        }

        public GameObject CreatePrefabFromTheme<TTheme, TBind>(ThemePreset preset, VisualStyle style, string name)
            where TBind : MonoBehaviour, IThemeBindable<TTheme>
        {
            // Get the theme container
            var container = GetThemeContainer(preset, style);
            if (container is null)
            {
                return null;
            }

            var prefabKey = (style, name);

            // Try to get and return a cached version, otherwise we'll have to create it
            var cached = container.PrefabCache.GetValueOrDefault(prefabKey);
            if (cached != null)
            {
                return cached;
            }

            // Duplicate the prefab
            var prefab = container.GetThemeComponent().GetModelForVisualStyle(style, name);
            if (prefab == null)
            {
                YargLogger.LogFormatDebug(
                    "Theme `{0}` does not have model for prefab `{1}`. Falling back to the default theme.",
                    preset.Name, item2: name
                );
                prefab = _defaultTheme.GetThemeComponent().GetModelForVisualStyle(style, name);
            }
            var gameObject = Instantiate(prefab, transform);

            // Set info
            var bindComp = gameObject.AddComponent<TBind>();
            bindComp.ThemeBind = gameObject.GetComponent<TTheme>();

            // Disable and return
            gameObject.SetActive(false);
            container.PrefabCache[prefabKey] = gameObject;
            return gameObject;
        }

        public ThemeContainer GetThemeContainer(ThemePreset preset, VisualStyle style)
        {
            // Check if the theme supports the game mode
            if (!preset.SupportedStyles.Contains(style))
            {
                YargLogger.LogFormatInfo("Theme `{0}` does not support `{1}`. Falling back to the default theme.",
                    preset.Name, style);
                preset = ThemePreset.Default;
            }

            // Get the theme container
            var container = _themeContainers.GetValueOrDefault(preset);
            if (container is null)
            {
                YargLogger.LogFormatWarning("Could not find theme with ID `{0}`!", preset.Id);
                return _defaultTheme;
            }

            return container;
        }
    }

    public enum VisualStyle
    {
        FiveFretGuitar,
        SixFretGuitar,

        FourLaneDrums,
        FiveLaneDrums,

        FiveLaneKeys,
        ProKeys
    }
}