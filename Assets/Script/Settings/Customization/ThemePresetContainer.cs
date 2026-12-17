using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using YARG.Core.Game;
using YARG.Core.Logging;
using YARG.Menu.Persistent;
using YARG.Settings.Metadata;
using YARG.Themes;

namespace YARG.Settings.Customization
{
    public class ThemePresetContainer : CustomContent<ThemePreset>
    {
        protected override string ContentDirectory => "themes";

        public override string PresetTypeStringName => "ThemePreset";

        private readonly List<ThemePreset> _defaults = new(ThemePreset.Defaults);
        private readonly Dictionary<Guid, GuitarThemeDefinition> _folders = new();
        private readonly GuitarThemeFiles.FileChanges _changes = new();
        private string[] _snapshot = Array.Empty<string>();
        public int Revision { get; private set; }

        public override IReadOnlyList<ThemePreset> DefaultPresets => _defaults;

        internal GuitarThemeDefinitionForUse GetGuitarTheme(ThemePreset preset)
        {
            var chain = new List<GuitarThemeDefinition>();
            var visited = new HashSet<Guid>();
            var basePreset = preset;
            while (basePreset != null && _folders.TryGetValue(basePreset.Id, out var definition))
            {
                if (chain.Count == 16 || !visited.Add(basePreset.Id))
                {
                    return new GuitarThemeDefinitionForUse(ThemePreset.Default, Array.Empty<GuitarThemeDefinition>());
                }
                chain.Add(definition);
                if (definition.ParentId == Guid.Empty)
                {
                    if (ThemePreset.Defaults.Contains(basePreset))
                    {
                        break;
                    }
                    basePreset = ThemePreset.Default;
                    break;
                }
                basePreset = GetPresetById(definition.ParentId);
            }

            chain.Reverse();
            return new GuitarThemeDefinitionForUse(basePreset ?? ThemePreset.Default, chain);
        }

        internal Guid GetComponentOverride(ThemePreset preset, string component)
        {
            if (_folders.TryGetValue(preset.Id, out var folder) &&
                folder.Manifest["components"] is JObject components &&
                components[component]?.Type == JTokenType.String &&
                Guid.TryParse((string) components[component], out var id))
            {
                return id;
            }
            return Guid.Empty;
        }

        internal ThemePreset GetComponentPreset(ThemePreset preset, string component)
        {
            var visited = new HashSet<Guid>();
            var current = preset;
            while (visited.Count < 16 && visited.Add(current.Id))
            {
                var source = GetComponentSource(current, component);
                if (source == null) return current;
                current = source;
            }
            return preset;
        }

        internal ThemePreset GetDefaultComponentChoice(ThemePreset preset, string component)
        {
            if (!_folders.TryGetValue(preset.Id, out var folder)) return preset;

            var source = GetComponentSource(preset, component, skipOwnChoice: true);
            if (source != null) return source;

            var manifest = folder.Manifest;
            bool hasLocalStyle = component switch
            {
                "notes" or "starPowerNotes" => manifest[component] is JObject notes &&
                    notes.Properties().Any(note => note.Name is not ("open" or "openHopo")),
                "openNotes" => HasOpenStyle(manifest["notes"]) || HasOpenStyle(manifest["starPowerNotes"]),
                "sustains" => manifest["sustain"] != null || manifest["openSustain"] != null,
                _ => manifest[component] != null
            };
            return hasLocalStyle ? preset : GetPresetById(folder.ParentId) ?? ThemePreset.Default;

            static bool HasOpenStyle(JToken notes) =>
                notes is JObject group && (group["open"] != null || group["openHopo"] != null);
        }

        private ThemePreset GetComponentSource(ThemePreset preset, string component, bool skipOwnChoice = false)
        {
            var chain = GetGuitarTheme(preset).Chain;
            _folders.TryGetValue(preset.Id, out var ownFolder);
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                if (skipOwnChoice && chain[i] == ownFolder) continue;
                if (chain[i].Manifest["components"] is not JObject components ||
                    !components.TryGetValue(component, out var value))
                {
                    continue;
                }
                if (value.Type == JTokenType.Null) return null;
                if (value.Type != JTokenType.String || !Guid.TryParse((string) value, out var id)) continue;
                var source = GetPresetById(id);
                if (source != null && SupportsComponent(source, component)) return source;
            }
            return null;
        }

        internal bool SupportsComponent(ThemePreset preset, string component)
        {
            if (!preset.SupportedStyles.Contains(VisualStyle.FiveFretGuitar)) return false;
            if (!preset.EffectsOnly) return true;
            return (component is "hitEffect" or "activationEffect") &&
                _folders.TryGetValue(preset.Id, out var folder) && folder.Manifest[component] is JObject;
        }

        internal bool CanEditComponents(ThemePreset preset) =>
            !preset.DefaultPreset && !preset.EffectsOnly && _folders.ContainsKey(preset.Id);

        internal bool CanSelectComponent(ThemePreset preset, ThemePreset source, string component)
        {
            var visited = new HashSet<Guid> { preset.Id };
            _folders.TryGetValue(preset.Id, out var edited);
            while (source != null && SupportsComponent(source, component))
            {
                if (visited.Count >= 16 || !visited.Add(source.Id) ||
                    (edited != null && GetGuitarTheme(source).Chain.Contains(edited))) return false;
                source = GetComponentSource(source, component);
            }
            return source == null;
        }

        internal void SetComponentOverride(ThemePreset preset, string component, Guid id)
        {
            if (!CanEditComponents(preset)) return;
            if (id != Guid.Empty &&
                (GetPresetById(id) is not { } source || !CanSelectComponent(preset, source, component)))
            {
                return;
            }

            var folder = _folders[preset.Id];
            var manifest = (JObject) folder.Manifest.DeepClone();
            var components = manifest["components"] as JObject ?? new JObject();
            if (id == Guid.Empty) components.Remove(component);
            else components[component] = id.ToString("D");
            if (components.HasValues) manifest["components"] = components;
            else manifest.Remove("components");

            try
            {
                var path = GuitarThemeFiles.LocalFile(folder.Folder, GuitarThemeFiles.Manifest);
                var contents = manifest.ToString();
                PresetsTab.IgnorePathUpdate(path, contents);
                File.WriteAllText(path, contents);
                RefreshFolders();
            }
            catch (Exception error) when (GuitarThemeFiles.IsDataError(error))
            {
                GuitarThemeFiles.LogError(folder.Folder, error);
                DialogManager.Instance.ShowMessage("Could not save guitar theme", error.Message);
            }
        }

        internal sealed class GuitarThemeDefinitionForUse
        {
            internal readonly ThemePreset BasePreset;
            internal readonly IReadOnlyList<GuitarThemeDefinition> Chain;

            internal GuitarThemeDefinitionForUse(ThemePreset basePreset, IReadOnlyList<GuitarThemeDefinition> chain)
            {
                BasePreset = basePreset;
                Chain = chain;
            }
        }

        public override void Initialize()
        {
            // Folder themes have their own manifest. Keep loading old bundles for existing profiles.
            Directory.CreateDirectory(FullContentDirectory);
            RefreshFolders();

            if (!Directory.Exists(FullContentDirectory)) return;

            string[] themeFiles = Directory.GetFiles(FullContentDirectory, "*.yargtheme");
            foreach (string file in themeFiles)
            {
                try
                {
                    LoadThemeFile(file);
                }
                catch (Exception e)
                {
                    YargLogger.LogException(e, $"Failed to load theme '{file}'");
                }
            }
        }

        public bool RefreshFolders()
        {
            var builtIn = Path.Combine(Application.streamingAssetsPath, "GuitarThemes");
            try
            {
                var folders = GetFolders(builtIn, true).Concat(GetFolders(FullContentDirectory, false)).ToArray();
                var snapshot = _changes.Snapshot(folders.SelectMany(item => GuitarThemeFiles.Files(item.Folder)));
                if (snapshot.SequenceEqual(_snapshot, StringComparer.Ordinal))
                {
                    return false;
                }

                _folders.Clear();
                _defaults.Clear();
                _defaults.AddRange(ThemePreset.Defaults);
                Content.RemoveAll(preset => preset.CustomBundlePath == null);
                foreach (var (folder, isBuiltIn) in folders)
                {
                    try
                    {
                        AddFolder(folder, isBuiltIn);
                    }
                    catch (Exception error) when (GuitarThemeFiles.IsDataError(error))
                    {
                        GuitarThemeFiles.LogError(folder, error);
                    }
                }

                _snapshot = snapshot;
                Revision++;
                return true;
            }
            catch (Exception error) when (GuitarThemeFiles.IsDataError(error))
            {
                GuitarThemeFiles.LogError(FullContentDirectory, error);
                return false;
            }
        }

        private static IEnumerable<(string Folder, bool BuiltIn)> GetFolders(string root, bool builtIn)
        {
            if (!Directory.Exists(root) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            {
                yield break;
            }

            foreach (var directory in new DirectoryInfo(root).EnumerateDirectories()
                         .Where(directory => !directory.Name.StartsWith(".") &&
                             (directory.Attributes & FileAttributes.ReparsePoint) == 0 &&
                             File.Exists(Path.Combine(directory.FullName, GuitarThemeFiles.Manifest)))
                         .OrderBy(directory => directory.Name, StringComparer.Ordinal).Take(128))
            {
                yield return (directory.FullName, builtIn);
            }
        }

        private void AddFolder(string folder, bool builtIn)
        {
            var manifest = GuitarThemeFiles.Read(folder);
            var id = Guid.Parse((string) manifest["id"]);
            var existing = GetPresetById(id);
            if (_folders.ContainsKey(id) || (existing != null && (!builtIn || !existing.DefaultPreset)))
            {
                throw new InvalidDataException("Duplicate theme ID.");
            }

            var preset = existing ?? new ThemePreset((string) manifest["name"], builtIn)
            {
                Id = id,
                Type = PresetTypeStringName,
                Path = folder,
                SupportedStyles = { VisualStyle.FiveFretGuitar },
                EffectsOnly = manifest["effectsOnly"]?.Type == JTokenType.Boolean && (bool) manifest["effectsOnly"]
            };

            _folders.Add(id, new GuitarThemeDefinition(folder, manifest));
            if (existing == null)
            {
                (builtIn ? _defaults : Content).Add(preset);
            }
        }

        // Folder manifests and legacy bundles manage their own persistence.
        public override void SaveAll() { }
        public override void ReloadPresetAtPath(string path) => RefreshFolders();

        public override BasePreset ImportPreset(string path)
        {
            try
            {
                RefreshFolders();
                var folder = GuitarThemeFiles.Import(path, FullContentDirectory, HasPresetId);
                RefreshFolders();
                return GetPresetById(Guid.ParseExact(Path.GetFileName(folder), "N"));
            }
            catch (Exception error) when (GuitarThemeFiles.IsDataError(error))
            {
                GuitarThemeFiles.LogError(path, error);
                DialogManager.Instance.ShowMessage("Cannot import guitar theme", error.Message);
                return null;
            }
        }

        public override void ExportPreset(BasePreset preset, string path)
        {
            if (!_folders.TryGetValue(preset.Id, out var definition))
            {
                return;
            }
            try
            {
                GuitarThemeFiles.Export(definition.Folder, path);
            }
            catch (Exception error) when (GuitarThemeFiles.IsDataError(error))
            {
                GuitarThemeFiles.LogError(path, error);
                DialogManager.Instance.ShowMessage("Cannot export guitar theme", error.Message);
            }
        }

        public override BasePreset CopyPreset(BasePreset original, BasePreset copy)
        {
            var folder = Path.Combine(FullContentDirectory, copy.Id.ToString("N"));
            Directory.CreateDirectory(folder);
            var manifest = new JObject
            {
                ["version"] = 1, ["id"] = copy.Id, ["name"] = copy.Name, ["extends"] = original.Id
            };
            File.WriteAllText(Path.Combine(folder, GuitarThemeFiles.Manifest), manifest.ToString());
            RefreshFolders();
            return GetPresetById(copy.Id);
        }

        public override BasePreset AddPreset(BasePreset preset) => CopyPreset(ThemePreset.Default, preset);

        public override void RenamePreset(BasePreset preset, string name)
        {
            if (preset.DefaultPreset || !_folders.TryGetValue(preset.Id, out var definition) ||
                !GuitarThemeFiles.IsDisplayName(name))
            {
                return;
            }
            var manifest = (JObject) definition.Manifest.DeepClone();
            manifest["name"] = name;
            File.WriteAllText(GuitarThemeFiles.LocalFile(definition.Folder, GuitarThemeFiles.Manifest), manifest.ToString());
            RefreshFolders();
        }

        public override void DeletePreset(BasePreset preset)
        {
            if (preset.DefaultPreset || !_folders.TryGetValue(preset.Id, out var definition))
            {
                return;
            }
            // Remove the manifest to uninstall. Leave the author's source assets intact.
            File.Delete(GuitarThemeFiles.LocalFile(definition.Folder, GuitarThemeFiles.Manifest));
            RefreshFolders();
        }

        private void LoadThemeFile(string file)
        {
            // Load bundle to read embedded metadata
            var bundle = AssetBundle.LoadFromFile(file);
            if (bundle == null)
            {
                YargLogger.LogFormatWarning("Failed to load bundle '{0}', skipping.", file);
                return;
            }

            // Read embedded metadata TextAsset
            var metaText = bundle.LoadAsset<TextAsset>(ThemeComponent.THEME_META_NAME);
            if (metaText == null)
            {
                bundle.Unload(false);
                YargLogger.LogFormatWarning("Theme '{0}' missing theme_meta, skipping.", file);
                return;
            }

            var preset = JsonConvert.DeserializeObject<ThemePreset>(metaText.text, JsonSettings);
            preset.CustomBundlePath = file; // .yargtheme IS the bundle
            preset.Path = file;

            // Unload temp bundle — will be re-loaded at gameplay time by CreateThemeContainer
            bundle.Unload(false);

            // Skip duplicates
            if (HasPresetId(preset.Id))
            {
                YargLogger.LogFormatWarning("Duplicate theme '{0}' (ID {1}), skipping.", preset.Name, preset.Id);
                return;
            }

            Content.Add(preset);
        }
    }
}
