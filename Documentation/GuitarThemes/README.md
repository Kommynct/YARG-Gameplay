# Five-fret guitar themes

Open **Settings → Presets → Guitar Themes** to preview, copy, edit, or export a theme. Choose **Open Folder** to install a theme. Extract downloaded theme ZIPs into their own folders there, with `theme.json` and the theme’s assets directly inside each folder.

Open **Profiles → Theme** and select a finished theme for the profile. Choosing a theme replaces any old per-instrument theme and component overrides stored by earlier builds.

Copy a theme under **Settings → Presets → Guitar Themes** to edit it. The copy has separate pickers for note style, open note style, star power note style, sustain style, fret style, hit effect, and star power activation effect. Each picker starts with the theme that supplies that part. Select that theme again to restore the original part. Pick **Ring Flames** in **Hit effect** to use it with those styles. Set its color under **Settings → Presets → Color Profiles → Guitar (5-Fret) → General**. It defaults to warm orange. **Classic Five-Fret High Contrast** has wider sustain trails, more distinct note sizes, and reduced effects.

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
- `openAccent` uses the profile’s open-strum color as an accent on full-width open notes. `openGlow` provides a luminous rim.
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
| `headInset` | Clearance behind an incoming head, 0–0.25 units. The held ribbon starts at the strikeline. Defaults to 0 |
| `tailWidthRatio` | Width at the far end as a fraction of the starting width, 0.1–1. Defaults to 1 |
| `normalizeTexture` | Map U from 0 at the tail to 1 at the original head, regardless of sustain length. Defaults to false |
| `useRibbonMaterial` | Use the full-width sustain shader for a textured lane ribbon. This shader does not animate whammy. Defaults to false |
| `endCap` | OBJ for the far end of the sustain |
| `endCapScale` | Cap size multiplier, 0.02–5 |
| `heldEmission` | Brightness multiplier while held, 0–3. Defaults to 3 |
| `useOpenAccent` | On open sustains, use the profile’s open-strum color for the ribbon |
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
| `fitReceptor` | Boolean. Fit a burst authored around a 0.30-unit footprint to the resting fret model | false |
| `openOpacity` | 0–1 opacity multiplier for each receptor in a full-width open hit | 1 |
| `ringFlame` | Boolean for `hitEffect`. Uses additive blending and the color profile’s Ring Flames color | false |

## Examples and compatibility

- [Classic Five-Fret](../../Assets/StreamingAssets/GuitarThemes/classic-five-fret/theme.json) uses Circular’s fret and fretted-note geometry. Its open bars have original strum and HOPO models, separate star-power rims, and a translucent open-sustain ribbon. [Ring Flames](../../Assets/StreamingAssets/GuitarThemes/ring-flames/theme.json) defines a separately selectable hit effect.
- [High Contrast](../../Assets/StreamingAssets/GuitarThemes/classic-accessible/theme.json) demonstrates partial overrides and reduced effects. Copy a built-in theme in the preset screen to create an editable child.
- Rectangular, Circular and YARG on Fire have folder identities with their existing preset IDs. Their existing authored Unity mesh, material, and animation assets provide the compatibility base. Legacy `.yargtheme` bundles continue to use YARG's original bundle support. Use the folder format to author and distribute new themes.
- Folder ZIPs accept ordinary files at the archive root, up to 64 files, 4 MiB per file, and 32 MiB decompressed in total. Only JSON manifests, OBJ meshes and PNG maps are read by this loader. Missing or invalid files fall back to available base assets. Linked files, traversal paths, duplicate archive entries and script or shader files are rejected.

The Unity player uses [runtime Mesh APIs](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Mesh.SetVertices.html), [PNG loading](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/ImageConversion.LoadImage.html), [per-renderer material properties](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Renderer.SetPropertyBlock.html), and [StreamingAssets](https://docs.unity3d.com/6000.3/Documentation/Manual/StreamingAssets.html).
