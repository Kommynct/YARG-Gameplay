using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using YARG.Gameplay.Visuals;
using YARG.Settings.Customization;

namespace YARG.Themes
{
    internal sealed class GuitarThemeVisuals
    {
        private readonly Transform _parent;
        private readonly GuitarThemeAssets _assets;
        private readonly Shader _lit;
        private readonly Shader _ribbonShader;
        private Shader _ringFlame;

        internal GuitarThemeVisuals(Transform parent, GuitarThemeAssets assets)
        {
            _parent = parent;
            _assets = assets;
            _lit = Shader.Find("Shader Graphs/YargLit");
            _ribbonShader = Shader.Find("Shader Graphs/SustainLine_Full");
        }

        internal void OverrideNotes(Dictionary<ThemeNoteType, GameObject> models, bool starPower,
            ThemePresetContainer.GuitarThemeDefinitionForUse theme, Dictionary<ThemeNoteType, GameObject> regular,
            bool? openOnly)
        {
            if (_lit == null) return;

            string group = starPower ? "starPowerNotes" : "notes";
            var types = regular == null ? models.Keys.ToArray() : regular.Keys.Union(models.Keys).ToArray();
            foreach (var noteType in types)
            {
                if (openOnly is bool open && ThemeManager.IsOpenNote(noteType) != open) continue;

                string type = noteType == ThemeNoteType.HOPO ? "hopo" :
                    noteType == ThemeNoteType.OpenHOPO ? "openHopo" : noteType.ToString().ToLowerInvariant();
                var properties = new GuitarThemeProperties(theme.Chain, group + "." + type);
                if (properties.IsEmpty) continue;

                var asset = properties.Mesh(_assets);
                var scale = properties.Vector("scale", Vector3.one, 0.02f, 5f);
                var offset = properties.Vector("offset", Vector3.zero, -2f, 2f);
                var rotation = properties.Vector("rotation", Vector3.zero, -360f, 360f);

                var root = new GameObject("Folder " + group + " " + type);
                root.transform.SetParent(_parent, false);
                if (asset == null)
                {
                    // Geometry is optional. An inherited model still accepts transforms.
                    if (properties.String("model") != null)
                    {
                        UnityEngine.Object.Destroy(root);
                        continue;
                    }
                    var fallback = models.GetValueOrDefault(noteType) ?? regular?.GetValueOrDefault(noteType);
                    if (fallback == null)
                    {
                        UnityEngine.Object.Destroy(root);
                        continue;
                    }

                    var model = UnityEngine.Object.Instantiate(fallback, root.transform);
                    model.transform.localScale = Vector3.Scale(model.transform.localScale, scale);
                    // NoteGroup normally clears the model's authoring position.
                    // With a wrapper, clear it on the nested model here.
                    model.transform.localPosition = offset;
                    model.transform.localRotation *= Quaternion.Euler(rotation);
                    // Keep the serialized ThemeNote on the root used by NoteGroup.
                    var fallbackStyle = model.GetComponent<GuitarNoteStyle>();
                    if (fallbackStyle != null)
                    {
                        var style = root.AddComponent<GuitarNoteStyle>();
                        style.Renderer = fallbackStyle.Renderer;
                        style.Slots = fallbackStyle.Slots;
                        style.Emission = properties.Number("emission", fallbackStyle.Emission, 0f, 1f);
                    }
                    else
                    {
                        model.GetComponent<ThemeNote>().CopyBindingsTo(root.AddComponent<ThemeNote>());
                    }
                }
                else
                {
                    var renderer = AddModel(root.transform, type, asset, properties, scale, offset, rotation);
                    var style = root.AddComponent<GuitarNoteStyle>();
                    style.Renderer = renderer;
                    style.Slots = asset.Slots;
                    style.Emission = properties.Number("emission", 0.12f, 0f, 1f);
                }
                models[noteType] = root;
            }
        }

        internal void OverrideFrets(Fret fret, ThemePreset appearance, ThemePreset hit, ThemePreset activation, GameObject stockFret)
        {
            if (_lit == null) return;
            var presets = CustomContentManager.ThemePresets;
            var strikeline = new GuitarThemeProperties(presets.GetGuitarTheme(appearance).Chain, "strikeline");
            var mesh = strikeline.Mesh(_assets);
            if (mesh != null)
            {
                var pressed = strikeline.Mesh(_assets, "pressedModel");
                fret.ThemeBind.HideFretGeometry();
                fret.FolderFret = AddModel(fret.transform, "Theme fret", mesh, strikeline);
                fret.FolderFretSlots = mesh.Slots;
                if (pressed != null)
                {
                    fret.FolderPressedFret = AddModel(fret.transform, "Theme pressed fret", pressed, strikeline);
                    fret.FolderPressedFret.gameObject.SetActive(false);
                    fret.FolderPressedSlots = pressed.Slots;
                }
                fret.FolderPressDepth = strikeline.Number("pressDepth", 0.01f, 0f, 0.1f);
            }
            else if (!strikeline.IsEmpty)
            {
                fret.ThemeBind.TransformFretGeometry(
                    strikeline.Vector("scale", Vector3.one, 0.02f, 5f),
                    strikeline.Vector("offset", Vector3.zero, -2f, 2f),
                    strikeline.Vector("rotation", Vector3.zero, -360f, 360f));
            }

            ConfigureEffect(fret, new GuitarThemeProperties(presets.GetGuitarTheme(hit).Chain, "hitEffect"),
                false, stockFret);
            ConfigureEffect(fret, new GuitarThemeProperties(presets.GetGuitarTheme(activation).Chain, "activationEffect"), true);
        }

        private void ConfigureEffect(Fret fret, GuitarThemeProperties properties, bool activation, GameObject stockFret = null)
        {
            var asset = properties.Mesh(_assets);
            if (asset == null && !properties.Bool("disabled")) return;
            bool isRingFlame = !activation && properties.Bool("ringFlame");
            MeshRenderer renderer = null;
            if (asset != null)
            {
                renderer = AddModel(fret.transform, activation ? "Theme activation" : "Theme hit", asset,
                    properties, isRingFlame ? GetRingFlameShader(stockFret) : null);
                if (properties.Bool("fitReceptor")) FitEffectToReceptor(fret, renderer);
                renderer.gameObject.SetActive(false);
            }

            var effect = new GuitarFretEffect
            {
                Renderer = renderer,
                Override = true,
                Disabled = properties.Bool("disabled"),
                IsRingFlame = isRingFlame,
                Duration = properties.Number("duration", 0.2f, 0.04f, 1f),
                Expand = properties.Number("expand", 1.6f, 1f, 4f),
                Rise = properties.Number("rise", 0.025f, 0f, 0.25f),
                Emission = properties.Number("emission", 0.8f, 0f, 2f),
                OpenOpacity = properties.Number("openOpacity", 1f, 0f, 1f),
                Slots = asset?.Slots
            };
            int particleCount = (int) properties.Number("particles", 0f, 0f, 32f);
            if (renderer != null && particleCount > 0 && !effect.Disabled)
            {
                var sparks = new GameObject("Theme sparks");
                sparks.transform.SetParent(fret.transform, false);
                sparks.SetActive(false);
                var particles = sparks.AddComponent<ParticleSystem>();
                var main = particles.main;
                main.playOnAwake = false;
                main.loop = false;
                main.duration = effect.Duration;
                main.startLifetime = effect.Duration * 0.8f;
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.018f);
                main.maxParticles = particleCount;
                var emission = particles.emission;
                emission.rateOverTime = 0f;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short) particleCount) });
                var shape = particles.shape;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 0.12f;
                shape.rotation = new Vector3(-90f, 0f, 0f);
                var particleRenderer = sparks.GetComponent<ParticleSystemRenderer>();
                particleRenderer.renderMode = ParticleSystemRenderMode.Mesh;
                particleRenderer.mesh = _assets.SparkMesh;
                particleRenderer.sharedMaterial = _assets.Material(_lit, null, "color", 0f, 0.5f);
                effect.Particles = particles;
                sparks.SetActive(true);
            }
            if (activation) fret.FolderActivationEffect = effect;
            else fret.FolderHitEffect = effect;
        }

        private static void FitEffectToReceptor(Fret fret, MeshRenderer effect)
        {
            // Read the visible, resting receptor in fret-local space. It can come from
            // a stock prefab or a separately selected folder theme.
            Bounds bounds = default;
            bool hasBounds = false;
            foreach (var model in fret.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!model.enabled || model == effect || model == fret.FolderPressedFret ||
                    !model.gameObject.activeSelf || model.GetComponentInParent<YARG.Helpers.Authoring.EffectGroup>() != null)
                {
                    continue;
                }

                var toFret = fret.transform.worldToLocalMatrix * model.transform.localToWorldMatrix;
                var local = model.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? local.min.x : local.max.x,
                        (i & 2) == 0 ? local.min.y : local.max.y,
                        (i & 4) == 0 ? local.min.z : local.max.z);
                    var point = toFret.MultiplyPoint3x4(corner);
                    if (hasBounds)
                    {
                        bounds.Encapsulate(point);
                    }
                    else
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        hasBounds = true;
                    }
                }
            }

            if (!hasBounds || bounds.size.x <= 0f || bounds.size.z <= 0f) return;

            const float authoredReceptorDiameter = 0.30f;
            var fit = new Vector3(bounds.size.x / authoredReceptorDiameter, 1f,
                bounds.size.z / authoredReceptorDiameter);
            var contact = new Vector3(bounds.center.x, bounds.max.y, bounds.center.z);
            effect.transform.localScale = Vector3.Scale(effect.transform.localScale, fit);
            effect.transform.localPosition += contact;
        }

        private Shader GetRingFlameShader(GameObject stockFret)
        {
            if (_ringFlame != null) return _ringFlame;
            // The stock fret references the shader even when Shader.Find cannot see it.
            foreach (var particles in stockFret.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                var shader = particles.sharedMaterial?.shader;
                if (shader != null && shader.name == GuitarThemeAssets.RingFlameShader)
                    return _ringFlame = shader;
            }
            return _ringFlame = Shader.Find(GuitarThemeAssets.RingFlameShader) ?? Shader.Find("Sprites/Default");
        }

        internal void OverrideSustains(FiveFretGuitarNoteElement element, ThemePreset selected)
        {
            if (_lit == null) return;
            var presets = CustomContentManager.ThemePresets;
            var chain = presets.GetGuitarTheme(presets.GetComponentPreset(selected, "sustains")).Chain;
            ConfigureSustain(element.NormalSustain, new GuitarThemeProperties(chain, "sustain"),
                element.OpenSustain.SustainMaterial);
            ConfigureSustain(element.OpenSustain, new GuitarThemeProperties(chain, "openSustain"));
        }

        internal SustainLine CreatePreviewSustain(Transform parent, ThemePreset selected, bool open)
        {
            if (_lit == null) return null;
            var presets = CustomContentManager.ThemePresets;
            var chain = presets.GetGuitarTheme(presets.GetComponentPreset(selected, "sustains")).Chain;
            var properties = new GuitarThemeProperties(chain, open ? "openSustain" : "sustain");
            if (properties.IsEmpty) return null;
            var container = new GameObject(open ? "Open sustain preview" : "Sustain preview");
            container.SetActive(false);
            container.transform.SetParent(parent, false);
            var line = container.AddComponent<SustainLine>();
            var previewShader = properties.Bool("useRibbonMaterial") ? _ribbonShader ?? _lit : _lit;
            line.SetPreviewMaterial(_assets.Material(previewShader, null, "color", 0, 0.42f));
            ConfigureSustain(line, properties);
            return line;
        }

        private void ConfigureSustain(SustainLine line, GuitarThemeProperties properties, Material ribbonMaterial = null)
        {
            if (properties.IsEmpty) return;
            var texture = properties.Texture(_assets);
            var cap = properties.Mesh(_assets, "endCap");
            float width = properties.Number("width", 0f, 0.015f, 2f);
            float height = properties.Number("height", 0f, 0f, 0.1f);
            var capRenderer = cap == null ? null : AddModel(line.transform, "Theme sustain cap", cap,
                properties, Vector3.one * properties.Number("endCapScale", 1f, 0.02f, 5f),
                Vector3.zero, Vector3.zero);
            var style = line.gameObject.AddComponent<GuitarSustainStyle>();
            style.Width = width;
            style.Height = height;
            style.Crown = properties.Number("crown", 0f, 0f, 0.04f);
            style.Texture = texture;
            if (properties.Bool("useRibbonMaterial")) style.RibbonMaterial = ribbonMaterial;
            style.EndCap = capRenderer;
            style.Flat = properties.Bool("flat");
            style.UseOpenAccent = properties.Bool("useOpenAccent");
            style.HeldEmission = properties.Number("heldEmission", 3f, 0f, 3f);
            style.HeadInset = properties.Number("headInset", 0f, 0f, 0.25f);
            style.TailWidthRatio = properties.Number("tailWidthRatio", 1f, 0.1f, 1f);
            style.NormalizeTexture = properties.Bool("normalizeTexture");
        }

        private MeshRenderer AddModel(Transform parent, string name, GuitarThemeMesh asset,
            GuitarThemeProperties properties, Shader shader = null) =>
            AddModel(parent, name, asset, properties, properties.Vector("scale", Vector3.one, 0.02f, 5f),
                properties.Vector("offset", Vector3.zero, -2f, 2f), properties.Vector("rotation", Vector3.zero, -360f, 360f),
                shader);

        private MeshRenderer AddModel(Transform parent, string name, GuitarThemeMesh asset, GuitarThemeProperties properties,
            Vector3 scale, Vector3 offset, Vector3 rotation, Shader shader = null) =>
            _assets.AddModel(parent, name, asset, shader ?? _lit, properties.Texture(_assets),
                properties.Number("metallic", 0.12f, 0f, 1f), properties.Number("smoothness", 0.48f, 0f, 1f),
                scale, offset, rotation);
    }
}
