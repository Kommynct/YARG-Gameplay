using System.Linq;
using UnityEngine;
using YARG.Themes;

namespace YARG.Gameplay.Visuals
{
    public class NoteGroup : MonoBehaviour
    {
        private struct MaterialInfo
        {
            public Material MaterialCache;

            public float EmissionMultiplier;
            public float EmissionAddition;

            // Original values captured at From() time — used for proportional
            // scaling in OverrideZeroEmission so repeated calls don't compound.
            public float OriginalEmissionMultiplier;
            public float OriginalEmissionAddition;

            public bool OriginalEmissionEnabled;
            public bool OriginalEmissionDisabled;

            public static MaterialInfo From(MeshEmissionMaterialIndex a)
            {
                try
                {
                    var material = a.Mesh.materials[a.MaterialIndex];
                    return new MaterialInfo
                    {
                        MaterialCache = material,
                        EmissionMultiplier = a.EmissionMultiplier,
                        EmissionAddition = a.EmissionAddition,
                        OriginalEmissionMultiplier = a.EmissionMultiplier,
                        OriginalEmissionAddition = a.EmissionAddition,
                        OriginalEmissionEnabled = material.IsKeywordEnabled(EMISSION_ENABLED_KEYWORD),
                        OriginalEmissionDisabled = material.IsKeywordEnabled(EMISSION_DISABLED_KEYWORD),
                    };
                }
                catch (System.Exception x)
                {
                    throw x;
                }
            }
        }

        private static readonly int _emissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int _secondaryColor = Shader.PropertyToID("_SecondaryColor");
        private static readonly int _secondaryEmissionColor = Shader.PropertyToID("_SecondaryEmissionColor");

        private const string EMISSION_ENABLED_KEYWORD = "_EMISSION_ENABLED";
        private const string EMISSION_DISABLED_KEYWORD = "_EMISSION_DISABLED";

        private static readonly int _randomFloat = Shader.PropertyToID("_RandomFloat");
        private static readonly int _randomVector = Shader.PropertyToID("_RandomVector");

        // If we want info to be copied over when we copy the prefab,
        // we must make them SerializeFields.
        [SerializeField]
        private ThemeNote _themeNote;

        private MaterialInfo[] _coloredMaterialCache;
        private MaterialInfo[] _coloredMaterialNoStarPowerCache;
        private MaterialInfo[] _allColoredCache;
        private MaterialInfo[] _coloredMetalMaterialCache;

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColor = Shader.PropertyToID("_Color");
        private GuitarNoteStyle _folderStyle;
        private MaterialPropertyBlock _folderProperties;
        private Color _folderColor;
        private Color _folderBaseColor;
        private Color _folderAccentColor;
        private Color _folderMetal;
        private bool _folderColorSet;
        private bool _folderMetalSet;
        private float _folderTapStripEmission;

        public void Initialize()
        {
            if (_themeNote == null)
            {
                if (_folderStyle == null) _folderStyle = GetComponentInChildren<GuitarNoteStyle>(true);
                _folderProperties ??= new MaterialPropertyBlock();
                _folderColorSet = false;
                _folderMetalSet = false;
                _folderTapStripEmission = 0f;
                return;
            }

            _coloredMaterialCache = _themeNote.ColoredMaterials.Select(MaterialInfo.From).ToArray();
            _coloredMaterialNoStarPowerCache = _themeNote.ColoredMaterialsNoStarPower.Select(MaterialInfo.From).ToArray();
            _allColoredCache = _coloredMaterialCache.Concat(_coloredMaterialNoStarPowerCache).ToArray();
            _coloredMetalMaterialCache = _themeNote.ColoredMetalMaterials.Select(MaterialInfo.From).ToArray();
            _coloredSecondaryMaterialCache = _themeNote.ColoredSecondaryMaterials?.Select(MaterialInfo.From).ToArray() ?? System.Array.Empty<MaterialInfo>();

            // Set random values
            var randomFloat = Random.Range(-1f, 1f);
            var randomVector = new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f));
            foreach (var info in _allColoredCache)
            {
                var material = info.MaterialCache;

                if (material.HasFloat(_randomFloat))
                {
                    material.SetFloat(_randomFloat, randomFloat);
                }

                if (material.HasVector(_randomVector))
                {
                    material.SetVector(_randomVector, randomVector);
                }
            }
        }

        public void SetColorWithEmission(Color color, Color colorNoStarPower, Color? openAccent = null)
        {
            if (_folderStyle != null)
            {
                var accent = openAccent ?? color;
                if (_folderColorSet && _folderColor.Equals(color) && _folderBaseColor.Equals(colorNoStarPower)
                    && _folderAccentColor.Equals(accent))
                    return;

                _folderColor = color;
                _folderBaseColor = colorNoStarPower;
                _folderAccentColor = accent;
                _folderColorSet = true;
                var slots = _folderStyle.Slots;
                for (int i = 0; i < slots.Length; i++)
                {
                    switch (slots[i])
                    {
                        case "fret":
                            ApplyFolderColor(i, colorNoStarPower, _folderStyle.Emission);
                            break;
                        case "power":
                            ApplyFolderColor(i, color, Mathf.Max(0.55f, _folderStyle.Emission));
                            break;
                        case "color":
                        case "inner":
                            ApplyFolderColor(i, color, _folderStyle.Emission);
                            break;
                        case "openAccent":
                            ApplyFolderColor(i, accent, _folderStyle.Emission);
                            break;
                        case "shadow":
                            ApplyFolderColor(i, color * 0.38f, 0f);
                            break;
                        case "tapStrip":
                            var stripColor = Color.Lerp(color * 0.07f, color, _folderTapStripEmission);
                            ApplyFolderColor(i, stripColor, _folderTapStripEmission);
                            break;
                    }
                }
                return;
            }

            // Deal with color (with star power)

            foreach (var info in _coloredMaterialCache)
            {
                float a = info.EmissionAddition;
                var realColor = color + new Color(a, a, a);

                info.MaterialCache.color = realColor;
                info.MaterialCache.SetColor(_emissionColor, realColor * info.EmissionMultiplier);
            }

            // Deal with color (no star power)
            if (_coloredMaterialNoStarPowerCache.Length == 0) return;

            foreach (var info in _coloredMaterialNoStarPowerCache)
            {
                float a = info.EmissionAddition;
                var realColor = colorNoStarPower + new Color(a, a, a);

                info.MaterialCache.color = realColor;
                info.MaterialCache.SetColor(_emissionColor, realColor * info.EmissionMultiplier);
            }
        }

        public void SetMetalColor(Color metalColor)
        {
            if (_folderStyle != null)
            {
                if (_folderMetalSet && _folderMetal.Equals(metalColor)) return;

                _folderMetal = metalColor;
                _folderMetalSet = true;
                var slots = _folderStyle.Slots;
                for (int i = 0; i < slots.Length; i++)
                {
                    if (slots[i] == "metal") ApplyFolderColor(i, metalColor, 0f);
                }
                return;
            }

            if (_coloredMetalMaterialCache.Length == 0) return;

            foreach (var info in _coloredMetalMaterialCache)
            {
                info.MaterialCache.color = metalColor;
                info.MaterialCache.SetColor(_emissionColor, metalColor);
            }
        }

        private MaterialInfo[] _coloredSecondaryMaterialCache;

        public void SetSecondaryColor(Color secondary, Color secondaryNoStarPower)
        {
            if (_coloredSecondaryMaterialCache is not { Length: > 0 }) return;

            // Apply secondary color (with star power)
            foreach (var info in _coloredSecondaryMaterialCache)
            {
                float a = info.EmissionAddition;
                var realColor = secondary + new Color(a, a, a);

                info.MaterialCache.SetColor(_secondaryColor, realColor);
                info.MaterialCache.SetColor(_secondaryEmissionColor, realColor * info.EmissionMultiplier);
            }

            // Note: No separate no-star-power cache for secondary, as barre notes use same SP state as primary
        }

        /// <summary>
        /// Overrides emission for colored materials that originally had zero
        /// emission (the "dark strip" materials on tap and ghost notes).
        /// Uses the ORIGINAL prefab values (captured at Initialize time) so the
        /// method is idempotent across repeated calls.
        ///
        /// At multiplier 0: original appearance preserved (no change).
        /// At multiplier 1: full emission, original darkening (EmissionAddition)
        /// scaled to zero. Values in between interpolate proportionally:
        /// newAddition = originalAddition × (1 − multiplier).
        /// </summary>
        public void OverrideZeroEmission(float multiplier)
        {
            if (_folderStyle != null)
            {
                float emission = Mathf.Clamp01(multiplier);
                if (_folderTapStripEmission != emission)
                {
                    _folderTapStripEmission = emission;
                    _folderColorSet = false;
                }
                return;
            }
            ApplyZeroEmissionOverride(_coloredMaterialCache, multiplier);
            ApplyZeroEmissionOverride(_coloredMaterialNoStarPowerCache, multiplier);
        }

        private static void ApplyZeroEmissionOverride(MaterialInfo[] cache, float multiplier)
        {
            multiplier = Mathf.Clamp01(multiplier);

            for (int i = 0; i < cache.Length; i++)
            {
                ref var info = ref cache[i];

                if (info.OriginalEmissionMultiplier != 0f)
                    continue;

                if (multiplier == 0f)
                {
                    info.EmissionMultiplier = info.OriginalEmissionMultiplier;
                    info.EmissionAddition = info.OriginalEmissionAddition;

                    var originalKeywords = info.MaterialCache;
                    if (info.OriginalEmissionDisabled)
                    {
                        originalKeywords.EnableKeyword(EMISSION_DISABLED_KEYWORD);
                    }
                    else
                    {
                        originalKeywords.DisableKeyword(EMISSION_DISABLED_KEYWORD);
                    }

                    if (info.OriginalEmissionEnabled)
                    {
                        originalKeywords.EnableKeyword(EMISSION_ENABLED_KEYWORD);
                    }
                    else
                    {
                        originalKeywords.DisableKeyword(EMISSION_ENABLED_KEYWORD);
                    }

                    continue;
                }

                info.EmissionMultiplier = multiplier;
                info.EmissionAddition = info.OriginalEmissionAddition * (1f - multiplier);

                var mat = info.MaterialCache;
                mat.DisableKeyword(EMISSION_DISABLED_KEYWORD);
                mat.EnableKeyword(EMISSION_ENABLED_KEYWORD);
            }
        }

        /// <summary>
        /// Resets EmissionAddition to 0 for all colored materials that
        /// originally had a non-zero addition. Used for open HOPO notes where
        /// the prefab's EmissionAddition of 1 washes the note color to white.
        /// </summary>
        public void ResetEmissionAddition()
        {
            if (_folderStyle != null) return;
            ResetEmissionAddition(_coloredMaterialCache);
            ResetEmissionAddition(_coloredMaterialNoStarPowerCache);
        }

        private static void ResetEmissionAddition(MaterialInfo[] cache)
        {
            for (int i = 0; i < cache.Length; i++)
            {
                if (cache[i].OriginalEmissionAddition != 0f)
                {
                    cache[i].EmissionAddition = 0f;
                }
            }
        }

        private void ApplyFolderColor(int index, Color color, float emission)
        {
            _folderProperties.SetColor(BaseColor, color);
            _folderProperties.SetColor(LegacyColor, color);
            _folderProperties.SetColor(_emissionColor, color * emission);
            _folderStyle.Renderer.SetPropertyBlock(_folderProperties, index);
        }

        public bool UsesFolderModel => _folderStyle != null;

        public void SetActive(bool a) => gameObject.SetActive(a);

        /// <summary>
        /// This method is only called <b>once</b> when the note prefab is being created
        /// for this theme.
        /// </summary>
        public static NoteGroup CreateNoteGroupFromTheme(Transform parent, GameObject themeModel)
        {
            var noteObj = new GameObject("Note Group");
            var noteTransform = noteObj.transform;

            noteTransform.parent = parent;
            noteTransform.localPosition = Vector3.zero;

            var noteGroup = noteObj.AddComponent<NoteGroup>();
            noteGroup.SetModelFromTheme(themeModel);

            return noteGroup;
        }

        private void SetModelFromTheme(GameObject model)
        {
            // Copy the model
            var copy = Instantiate(model, transform);
            copy.transform.localPosition = Vector3.zero;

            // Set new information
            var themeNote = copy.GetComponent<ThemeNote>();
            _themeNote = themeNote;
        }
    }
}
