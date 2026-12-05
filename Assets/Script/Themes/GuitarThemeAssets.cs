using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace YARG.Themes
{
    internal sealed class GuitarThemeAssets : IDisposable
    {
        internal const string RingFlameShader = "YargParticlesUnlit";
        private readonly Dictionary<(string Path, long Stamp, long Length), GuitarThemeMesh> _meshes = new();
        private readonly Dictionary<(string Path, long Stamp, long Length), Texture2D> _textures = new();
        private readonly Dictionary<(Shader Shader, Texture2D Texture, string Slot, float Metallic, float Smoothness), Material>
            _materials = new();

        internal GuitarThemeMesh Mesh(string folder, string name)
        {
            var key = AssetKey(folder, name);
            if (!_meshes.TryGetValue(key, out var mesh))
            {
                mesh = GuitarThemeMesh.ReadObj(key.Path);
                _meshes.Add(key, mesh);
            }
            return mesh;
        }

        internal Texture2D Texture(string folder, string name)
        {
            var key = AssetKey(folder, name);
            if (_textures.TryGetValue(key, out var texture))
            {
                return texture;
            }

            byte[] bytes = File.ReadAllBytes(key.Path);
            // Check the header before handing compressed image data to Unity.
            if (bytes.Length < 33 || bytes[0] != 137 || bytes[1] != 80 || bytes[2] != 78 || bytes[3] != 71 ||
                bytes[4] != 13 || bytes[5] != 10 || bytes[6] != 26 || bytes[7] != 10 ||
                bytes[8] != 0 || bytes[9] != 0 || bytes[10] != 0 || bytes[11] != 13 ||
                bytes[12] != 73 || bytes[13] != 72 || bytes[14] != 68 || bytes[15] != 82 ||
                Dimension(bytes, 16) is < 1 or > 1024 || Dimension(bytes, 20) is < 1 or > 1024)
            {
                throw new InvalidDataException("Expected a PNG texture up to 1024 by 1024 pixels.");
            }

            texture = new Texture2D(2, 2, TextureFormat.RGBA32, true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp
            };
            if (!ImageConversion.LoadImage(texture, bytes, true))
            {
                Object.Destroy(texture);
                throw new InvalidDataException("Could not decode PNG texture.");
            }
            _textures.Add(key, texture);
            return texture;
        }

        private static uint Dimension(byte[] bytes, int index) =>
            ((uint) bytes[index] << 24) | ((uint) bytes[index + 1] << 16) |
            ((uint) bytes[index + 2] << 8) | bytes[index + 3];

        private static (string Path, long Stamp, long Length) AssetKey(string folder, string name)
        {
            var path = GuitarThemeFiles.LocalFile(folder, name);
            var file = new FileInfo(path);
            return (path, file.LastWriteTimeUtc.Ticks, file.Length);
        }

        internal Material Material(Shader shader, Texture2D texture, string slot, float metallic, float smoothness)
        {
            var key = (shader, texture, slot, metallic, smoothness);
            if (_materials.TryGetValue(key, out var material))
            {
                return material;
            }

            material = new Material(shader) { name = "Guitar theme " + slot };
            material.color = slot switch
            {
                "outline" => new Color(0.025f, 0.025f, 0.032f),
                "highlight" or "glow" => new Color(0.95f, 0.97f, 1f),
                "openGlow" => new Color(1f, 0.98f, 0.86f),
                _ => Color.white
            };
            if (texture != null)
            {
                material.mainTexture = texture;
            }

            if (shader.name == RingFlameShader)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_SrcBlend", (float) BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float) BlendMode.One);
                material.SetFloat("_SrcBlendAlpha", (float) BlendMode.Zero);
                material.SetFloat("_DstBlendAlpha", (float) BlendMode.One);
                material.SetFloat("_ZWrite", 0f);
                if (texture != null) material.SetFloat("_Cull", (float) CullMode.Off);
                material.SetOverrideTag("RenderType", "Transparent");
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int) RenderQueue.Transparent + 25;
            }

            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION_ENABLED");
                if (slot == "glow") material.SetColor("_EmissionColor", new Color(0.84f, 0.79f, 0.54f));
                if (slot == "openGlow") material.SetColor("_EmissionColor", new Color(1.35f, 1.20f, 0.85f));
            }

            _materials.Add(key, material);
            return material;
        }

        internal MeshRenderer AddModel(Transform parent, string name, GuitarThemeMesh asset,
            Shader shader, Texture2D texture, float metallic, float smoothness,
            Vector3 scale, Vector3 offset, Vector3 rotation)
        {
            var model = new GameObject(name);
            model.transform.SetParent(parent, false);
            model.transform.localScale = scale;
            model.transform.localPosition = offset;
            model.transform.localRotation = Quaternion.Euler(rotation);

            bool isRingFlame = shader.name == RingFlameShader;
            if (isRingFlame) asset.EnsureVertexColors();

            model.AddComponent<MeshFilter>().sharedMesh = asset.Mesh;
            var renderer = model.AddComponent<MeshRenderer>();
            var materials = new Material[asset.Slots.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                string slot = asset.Slots[i];
                materials[i] = isRingFlame
                    ? Material(shader, texture, "ring flame", 0f, 0f)
                    : Material(shader, slot is "color" or "fret" or "openAccent" ? texture : null, slot, metallic, smoothness);
            }
            renderer.sharedMaterials = materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private Mesh _sparkMesh;

        internal Mesh SparkMesh
        {
            get
            {
                if (_sparkMesh != null) return _sparkMesh;
                _sparkMesh = new Mesh
                {
                    name = "Guitar theme spark",
                    vertices = new[] { Vector3.up, Vector3.right * 0.5f, Vector3.forward * 0.5f,
                        Vector3.left * 0.5f, Vector3.back * 0.5f, Vector3.down },
                    triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4,
                        5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 }
                };
                _sparkMesh.RecalculateNormals();
                return _sparkMesh;
            }
        }

        public void Dispose()
        {
            Object.Destroy(_sparkMesh);
            foreach (var material in _materials.Values) Object.Destroy(material);
            foreach (var mesh in _meshes.Values) Object.Destroy(mesh.Mesh);
            foreach (var texture in _textures.Values) Object.Destroy(texture);
        }
    }

    internal sealed class GuitarThemeProperties
    {
        private readonly Dictionary<string, (JToken Value, string Folder)> _values;

        public GuitarThemeProperties(IEnumerable<GuitarThemeDefinition> chain, string name) =>
            _values = GuitarThemeDefinition.Resolve(chain, name);

        public bool IsEmpty => _values.Count == 0;

        public string String(string key, string fallback = null) =>
            _values.TryGetValue(key, out var entry) && entry.Value.Type == JTokenType.String
                ? (string) entry.Value : fallback;

        public bool Bool(string key) =>
            _values.TryGetValue(key, out var entry) && entry.Value.Type == JTokenType.Boolean && (bool) entry.Value;

        public float Number(string key, float fallback, float min, float max) =>
            _values.TryGetValue(key, out var entry) ? Number(entry.Value, fallback, min, max) : fallback;

        public Vector3 Vector(string key, Vector3 fallback, float min, float max)
        {
            if (!_values.TryGetValue(key, out var entry) || entry.Value is not JArray { Count: 3 } components)
            {
                return fallback;
            }
            return new Vector3(Number(components[0], fallback.x, min, max),
                Number(components[1], fallback.y, min, max), Number(components[2], fallback.z, min, max));
        }

        private static float Number(JToken value, float fallback, float min, float max)
        {
            if (value.Type is not (JTokenType.Float or JTokenType.Integer)) return fallback;
            float number = (float) value;
            return number >= min && number <= max ? number : fallback;
        }

        public GuitarThemeMesh Mesh(GuitarThemeAssets assets, string key = "model") =>
            Load(key, assets.Mesh);

        public Texture2D Texture(GuitarThemeAssets assets, string key = "texture") =>
            Load(key, assets.Texture);

        private T Load<T>(string key, Func<string, string, T> load) where T : class
        {
            string name = String(key);
            if (name == null)
            {
                return null;
            }
            string folder = _values[key].Folder;
            try
            {
                return load(folder, name);
            }
            catch (Exception error) when (GuitarThemeFiles.IsDataError(error))
            {
                GuitarThemeFiles.LogError(folder + "/" + name, error);
                return null;
            }
        }
    }
}
