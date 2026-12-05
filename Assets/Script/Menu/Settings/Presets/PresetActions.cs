using System.IO;
using UnityEngine;
using YARG.Helpers;
using YARG.Localization;
using YARG.Menu.Data;
using YARG.Menu.Persistent;
using YARG.Settings.Metadata;
using YARG.Settings.Customization;
using YARG.Themes;

namespace YARG.Menu.Settings
{
    public class PresetActions : MonoBehaviour
    {
        private PresetsTab _tab;

        public void Initialize(PresetsTab tab)
        {
            _tab = tab;

            // Disable the delete button for default (OOTB) presets — they
            // can't be deleted, so the button should look and act disabled.
            var preset = tab.SelectedPreset;
            foreach (var button in GetComponentsInChildren<ColoredButton>())
            {
                for (int i = 0; i < button.OnClick.GetPersistentEventCount(); i++)
                {
                    var action = button.OnClick.GetPersistentMethodName(i);
                    if (action == nameof(DeletePreset) && preset is { DefaultPreset: true })
                        button.DisableButton();
                    if (action == nameof(ImportPreset) && tab.SelectedContent is ThemePresetContainer)
                    {
                        button.Text.text = "Open Folder";
                        button.Text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                        button.Text.fontSizeMax = button.Text.fontSize;
                        button.Text.fontSizeMin = 14;
                        button.Text.enableAutoSizing = true;
                    }
                }
            }
        }

        public void RenamePreset()
        {
            var preset = _tab.SelectedPreset;

            if (preset.DefaultPreset) return;

            DialogManager.Instance.ShowRenameDialog("Rename Preset", value =>
            {
                _tab.SelectedContent.RenamePreset(preset, value);

                SettingsMenu.Instance.Refresh();
            });
        }

        public void CopyPreset()
        {
            var preset = _tab.SelectedPreset;

            var copy = preset.CopyWithNewName($"Copy of {preset.Name}");
            var created = _tab.SelectedContent.CopyPreset(preset, copy);
            if (created != null) _tab.SelectedPreset = created;

            SettingsMenu.Instance.Refresh();
        }

        public void DeletePreset()
        {
            var preset = _tab.SelectedPreset;

            if (preset.DefaultPreset) return;

            // Deleting is irreversible, so confirm first (same compact dialog
            // as "Copy from note"), with the delete button disabled for a moment
            // so it can't be hit by accidental mashing. The cancel button keeps
            // its brighter "safe" color (delete is the destructive action, so it
            // gets the red default).
            PresetSubTab.ShowCompactConfirmation(
                Localize.Key("Settings.PresetSetting.Dialog.DeletePreset.Title"),
                Localize.KeyFormat("Settings.PresetSetting.Dialog.DeletePreset.Message", preset.Name),
                "Menu.Common.Delete", MenuData.Colors.CancelButton, () =>
                {
                    DialogManager.Instance.ClearDialog();

                    _tab.SelectedContent.DeletePreset(preset);
                    _tab.ResetSelectedPreset();

                    SettingsMenu.Instance.Refresh();
                },
                cancelColor: MenuData.Colors.BrightButton,
                armDelaySeconds: 2f);
        }

        public void ImportPreset()
        {
            if (_tab.SelectedContent is ThemePresetContainer themes)
            {
                FileExplorerHelper.OpenFolder(themes.FullContentDirectory);
                return;
            }

            FileExplorerHelper.OpenChooseFile(null, "preset", path =>
            {
                var preset = _tab.SelectedContent.ImportPreset(path);
                if (preset is null) return;

                _tab.SelectedPreset = preset;

                SettingsMenu.Instance.Refresh();
            });
        }

        public void ExportPreset()
        {
            var preset = _tab.SelectedPreset;

            bool guitarTheme = preset is ThemePreset;
            if (preset.DefaultPreset && !guitarTheme) return;

            // Ask the user for an ending location
            FileExplorerHelper.OpenSaveFile(null, preset.Name, guitarTheme ? "zip" : "preset", path => {
                // Delete the file if it already exists
                if (File.Exists(path)) File.Delete(path);

                _tab.SelectedContent.ExportPreset(preset, path);
            });
        }
    }
}