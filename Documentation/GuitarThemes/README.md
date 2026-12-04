# Five-fret guitar themes

Open **Settings → Presets → Guitar Themes** to preview a theme, open the theme directory, or import and export a ZIP. The preview uses the existing color and camera preset selections. Select the **Clone** camera preset to see the Classic Five-Fret theme from a low viewing angle.

Open **Profiles → Theme** to choose a theme for the current five-fret instrument. The **Five-fret theme components…** entry lets you select a guitar, bass, rhythm, or co-op instrument and override its notes, sustains, strikeline, and effects independently. **Use instrument theme** resets an individual component. **Use profile theme** resets the instrument's main choice to the profile's original theme selection.

Copy a theme under **Settings → Presets → Guitar Themes** to edit it. The copy has separate pickers for note style, open note style, star power note style, sustain style, fret style, hit effect, and star power activation effect. **Inherit from base theme** resets only the selected component. Pick **Ring Flames** in **Hit effect** to use it with those styles. **Classic Five-Fret High Contrast** uses distinct gem silhouettes, a brighter HOPO crown, wider sustain trails, and subdued effects. Pair it with a color profile that uses a palette you can distinguish. YARG's **Reduce Flashing Lights** setting suppresses bursts from folder themes. The lane, star power, miss, metal, and particle colors come from your color profile. Set the **Ring Flames** color under **Settings → Presets → Color Profiles → Guitar (5-Fret) → General**. It defaults to warm orange and applies to hits in every lane.

## Create a theme

Create one folder inside the directory opened by **Guitar Themes**. Put a `theme.json` file and any OBJ meshes or PNG textures directly inside that folder. For portable sharing, ZIP the contents with `theme.json` at the root. An inherited custom theme is a separate dependency. Install that theme as well to get its overrides. The game checks the preview for file edits about once a second. Gameplay loads changed assets on the next song load.

The smallest useful example inherits Classic Five-Fret and changes only the width of the normal sustain:

```json
{
  "version": 1,
  "id": "695f0f6a-aad6-4a42-a284-778ab03accd7",
  "name": "Wider Classic Sustains",
  "extends": "3a43f698-b785-4d1b-a2ec-3b305d63decc",
  "sustain": { "width": 0.12 }
}
```

Choose a new GUID for each theme and keep it stable after sharing. A duplicate GUID is rejected. `extends` refers to a theme by GUID, with a maximum of 16 levels. A missing parent falls back to Rectangular. A cycle or a chain that exceeds the limit uses Rectangular. When you omit a property, the nearest inherited value applies. Set a property to JSON `null` to clear an inherited value and use the renderer's fallback. A file name always resolves inside the folder that supplied the property.

A `components` object records the style picks made in the menu. Its keys are `notes`, `openNotes`, `starPowerNotes`, `sustains`, `strikeline`, `hitEffect`, and `activationEffect`. Each value is the GUID of an installed theme supplying that component. A missing key inherits the base theme's choice, if any. A theme with `"effectsOnly": true` appears in effect pickers for the effects it defines.

## Available components

| Object in `theme.json` | What it controls |
| --- | --- |
| `notes` | Normal, HOPO, tap, open strum, open HOPO, and wildcard note models |
| `starPowerNotes` | Independent variants for notes in a star power phrase |
| `sustain`, `openSustain` | Fret sustain and full-width open sustain |
| `strikeline` | A single fret receptor, reused in each lane and laid out by the existing highway |
| `hitEffect` | A burst on a hit, using the fret or open particle color |
| `activationEffect` | A burst on each active fret when star power starts |

Use `normal`, `hopo`, `tap`, `open`, `openHopo`, and `wildcard` as keys under `notes` or `starPowerNotes`. Each key has its own properties object. Missing star power geometry follows the theme's ordinary model where the base theme has no separate star power model. The `components.openNotes` selector picks the source theme for the full-width `open` and `openHopo` models in both note states. If omitted, those models inherit from the base theme. A dedicated open lane uses the single-lane note style with the open note color from your profile.

### Models and materials

| Property | Supported value | Default |
| --- | --- | --- |
| `model` | Local `.obj` file | Inherited YARG geometry |
| `texture` | Local `.png` albedo map up to 1024 × 1024 | White on imported geometry |
| `scale` | Three X/Y/Z multipliers, each 0.02–5 | `[1, 1, 1]` |
| `offset` | Three X/Y/Z offsets from the game anchor, each −2 to 2 | `[0, 0, 0]` |
| `rotation` | Three local Euler angles in degrees, each −360 to 360 | `[0, 0, 0]` |
| `metallic` | 0–1 | 0.12 |
| `smoothness` | 0–1 | 0.48 |
| `emission` | 0–1 for note models | 0.12 |
| `pressedModel` | Optional local OBJ for `strikeline` | The rest model moves down |
| `pressDepth` | 0–0.1, used when the pressed mesh is omitted | 0.01 |

The five-fret track is 2 units wide and each lane is usually 0.4 units wide. Put the mesh origin on the highway beneath the centre of the gem, with positive Y up. YARG converts OBJ's right-handed coordinates by reflecting Z. Export triangulated or convex polygonal faces with optional UVs and normals. Keep meshes below 8,192 positions and 12,000 triangles. YARG reads standard OBJ vertex, UV, normal, face and material assignment records. An OBJ can use these material names to identify surfaces:

- `color` uses the current note state color, including star power when applicable. Any unrecognized material name uses this slot.
- `fret` uses the ordinary note color and `power` uses the current star power color with a brighter emission.
- `metal` uses the profile's appropriate normal or star power metal color on gems.
- `inner` uses the profile's inner fret color on receivers. On gems it uses the current note color.
- `shadow` uses a darker version of the assigned color. `outline`, `highlight`, and `glow` give dark trim, pale trim, and an emissive crown.
- `tapStrip` uses the profile's Tap Strip Emission property.
- `hot` is the brighter band of a hit or activation effect. Its tint is derived from the effect color.

Use a neutral grayscale texture to retain the full range of user-selected colors. The loader reads neither MTL libraries nor their texture references. Assign the texture in JSON.

### Sustains

Use the normal sustain or open sustain object with the following properties. The existing highway still clips a held sustain at the strikeline.

| Property | Supported value |
| --- | --- |
| `width` | Ribbon width, 0.015–2 units |
| `height` | Height above the track, 0–0.1 units |
| `crown` | Extra height at the center of the ribbon cross section, 0–0.04 units |
| `texture` | PNG ribbon map. U follows length and V spans width |
| `endCap` | OBJ for the far end of the sustain |
| `endCapScale` | Cap size multiplier, 0.02–5 |
| `flat` | `true` to disable whammy deformation of the trail |

### Effects

A burst accepts `model`, `texture`, the transforms and material properties listed above, and these animation controls. With no burst model, the existing effect applies unless `disabled` is true.

| Property | Range | Default |
| --- | --- | --- |
| `duration` | 0.04–1 second | 0.2 |
| `expand` | 1–4 times starting scale | 1.6 |
| `rise` | 0–0.25 units | 0.025 |
| `emission` | 0–2 | 0.8 |
| `particles` | 0–32 sparks | 0 |
| `disabled` | Boolean | false |
| `ringFlame` | Boolean for `hitEffect`. Uses additive blending and the color profile’s Ring Flames color | false |

## Examples and compatibility

- [Classic Five-Fret](../../Assets/StreamingAssets/GuitarThemes/classic-five-fret/theme.json) has original closed 3D gems, open bars, star power variants, two receiver states and sustain settings. [Ring Flames](../../Assets/StreamingAssets/GuitarThemes/ring-flames/theme.json) defines the selectable ring burst.
- [High Contrast](../../Assets/StreamingAssets/GuitarThemes/classic-accessible/theme.json) demonstrates partial overrides and reduced effects. Copy a built-in theme in the preset screen to create an editable child.
- Rectangular, Circular and YARG on Fire have folder identities with their existing preset IDs. Their existing authored Unity mesh, material, and animation assets provide the compatibility base. Legacy `.yargtheme` bundles continue to use YARG's original bundle support. Use the folder format to author and distribute new themes.
- Folder ZIPs accept ordinary files at the archive root, up to 64 files, 4 MiB per file, and 32 MiB decompressed in total. Only JSON manifests, OBJ meshes and PNG maps are read by this loader. Missing or invalid files fall back to available base assets. Linked files, traversal paths, duplicate archive entries and script or shader files are rejected.

Classic Five-Fret uses original geometry and texture maps. The beveled colored shoulder, dark tap inset, and brighter HOPO crown distinguish the three gem types at highway scale. Star power adds a chamfered five-point rail that uses the current profile’s star power color. The open strum and open HOPO have independent bar profiles, and the open sustain uses its own softly edged ribbon. The Classic proportions were checked against live five-fret gameplay on the same test chart in [Clone Hero v1.1](https://github.com/clonehero-game/releases/releases/tag/v1.1.0.6161-final) and the [official guitar note guide](https://wiki.clonehero.net/books/clone-hero-manual/page/how-to-play#bkmrk-guitar-and-bass-note). The [Ring Flames demonstration](https://www.youtube.com/watch?v=UHYw9CkRoAc) is a separate reference. The Unity player uses [runtime Mesh APIs](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Mesh.SetVertices.html), [PNG loading](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/ImageConversion.LoadImage.html), [per-renderer material properties](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Renderer.SetPropertyBlock.html), and [StreamingAssets](https://docs.unity3d.com/6000.3/Documentation/Manual/StreamingAssets.html).
