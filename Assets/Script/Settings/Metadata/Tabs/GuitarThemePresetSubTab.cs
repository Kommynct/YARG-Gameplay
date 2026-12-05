using System;
using System.Linq;
using UnityEngine;
using YARG.Menu.Navigation;
using YARG.Settings.Customization;
using YARG.Settings.Types;
using YARG.Themes;

namespace YARG.Settings.Metadata
{
    internal sealed class GuitarThemePresetSubTab : PresetSubTab<ThemePreset>
    {
        private static readonly (string Key, string Label)[] Components =
        {
            ("notes", "Note style"),
            ("openNotes", "Open note style"),
            ("starPowerNotes", "Star power note style"),
            ("sustains", "Sustain style"),
            ("strikeline", "Fret style"),
            ("hitEffect", "Hit effect"),
            ("activationEffect", "Star power activation effect")
        };

        public GuitarThemePresetSubTab() : base(CustomContentManager.ThemePresets,
            new TrackPreviewBuilder { UseSelectedGuitarTheme = true }, false)
        {
        }

        public override void BuildSettingTab(Transform container, NavigationGroup navGroup)
        {
            base.BuildSettingTab(container, navGroup);
            var themes = CustomContentManager.ThemePresets;
            if (!themes.CanEditComponents(_presetRef)) return;

            _fieldIndex = 0;
            foreach (var (key, label) in Components)
            {
                var dropdown = new ComponentSetting(themes, _presetRef, key, themes.GetDefaultComponentChoice(_presetRef, key));
                CreateField(container, navGroup, nameof(ThemePreset), key, dropdown, false, displayName: label);
            }
        }

        private sealed class ComponentSetting : DropdownSetting<Guid>
        {
            private readonly ThemePresetContainer _themes;

            public ComponentSetting(ThemePresetContainer themes, ThemePreset preset, string component,
                ThemePreset defaultChoice)
                : base(defaultChoice.Id,
                    id => themes.SetComponentOverride(preset, component, id == defaultChoice.Id ? Guid.Empty : id),
                    localizable: false)
            {
                _themes = themes;
                Add(defaultChoice.Id);
                foreach (var source in themes.DefaultPresets.Concat(themes.CustomPresets))
                {
                    if (source.Id != defaultChoice.Id && themes.CanSelectComponent(preset, source, component))
                        Add(source.Id);
                }

                var current = themes.GetComponentOverride(preset, component);
                if (PossibleValues.Contains(current)) SetValueWithoutNotify(current);
            }

            public override string ValueToString(Guid value) => _themes.GetPresetById(value)?.Name ?? "Unavailable theme";
        }
    }
}
