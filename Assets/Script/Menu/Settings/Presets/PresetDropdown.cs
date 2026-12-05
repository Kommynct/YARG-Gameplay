using System.Collections.Generic;
using TMPro;
using UnityEngine;
using YARG.Core.Game;
using YARG.Settings.Metadata;
using YARG.Settings.Customization;
using YARG.Themes;

namespace YARG.Menu.Settings
{
    public class PresetDropdown : MonoBehaviour
    {
        [SerializeField]
        private TMP_Dropdown _dropdown;

        private List<BasePreset> _presetsByIndex;

        private PresetsTab _tab;
        private int _themeRevision;

        public void Initialize(PresetsTab tab)
        {
            _tab = tab;
            RebuildOptions();
        }

        private void Update()
        {
            if (_tab?.SelectedContent is ThemePresetContainer themes &&
                _themeRevision != themes.Revision && !_dropdown.IsExpanded)
            {
                if (_tab.SelectedPreset == null)
                {
                    _tab.ResetSelectedPreset();
                    SettingsMenu.Instance.Refresh();
                    return;
                }
                RebuildOptions();
            }
        }

        private void RebuildOptions()
        {
            if (_tab.SelectedContent is ThemePresetContainer themes) _themeRevision = themes.Revision;
            _dropdown.options.Clear();

            // Add the defaults
            _presetsByIndex = _tab.SelectedContent.AddOptionsToDropdown(_dropdown, preset => preset is not ThemePreset { EffectsOnly: true });

            // Set index
            _dropdown.SetValueWithoutNotify(_presetsByIndex.IndexOf(_tab.SelectedPreset));
        }

        public void OnDropdownChange()
        {
            var preset = _presetsByIndex[_dropdown.value];

            _tab.SelectedPreset = preset;

            SettingsMenu.Instance.Refresh();
        }
    }
}