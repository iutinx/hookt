# Hookt — Building Custom Maps (Blender & Godot)

Hookt's map system (`MapQuery` + `GlyphMapRoot`) uses **Godot 3D trimesh physics**, so you can sculpt completely organic islands, curved beaches, hills, cliffs, coves, and props in **Blender** (`.glb`/`.gltf`) or **Godot** (`.tscn`) with zero hardcoded coordinates.

---

## 1. Building a Map in Blender

### World Scale & Water Level
- **1 Blender meter = 1 Godot unit** (player is ~1.8m tall, starter pier is ~4m wide × 12m long).
- **Water plane sits at `Y = -0.5`** (in Blender Z-up, that's **`Z = -0.5`** — Godot converts Z-up to Y-up automatically on `.glb` export).
- Slope any beaches down to `Z = -1.2` below the waterline so Hookt's water shader automatically renders organic shoreline foam!

### Naming Conventions (Auto-Detected by `GlyphMapRoot`)
Name your meshes (or their Blender materials) with these keywords:

| Suffix / Keyword | ASCII Material | Collision / Behavior |
|---|---|---|
| `_sand` / `beach` | `GlyphMat.Sand` (`.,:;i!`) | Walkable trimesh |
| `_grass` / `meadow` | `GlyphMat.Grass` (`.,'";vwW`) | Walkable trimesh + **auto-scatters swaying ASCII grass** |
| `_stone` / `cliff` / `rock` / `path` | `GlyphMat.Stone` (`:-=+*#%@`) | Walkable trimesh (steep slopes > ~54° block walking automatically) |
| `_wood` / `dock` / `pier` / `bridge` | `GlyphMat.Wood` (`:-=+≡#`) | Walkable trimesh |
| `_foliage` / `leaf` / `canopy` | `GlyphMat.Foliage` (`.,'~*io&8%@`) | Visual only (unless `_obstacle`) |
| `_fire` / `ember` | `GlyphMat.Fire` (`.'^*#@`) | Emissive fire glyph |

#### Modifiers
- Add `_obstacle` (or `_solid` / `_wall`) to make a mesh block the player (e.g. `TreeTrunk_wood_obstacle`, `BigRock_stone_obstacle`).
- Add `_decor` (or `_nocollide` / `_seabed`) for visual-only geometry.
- Add `_nograss` to a `_grass` mesh if you don't want FX grass tufts scattered on it.

### Placing Props, Spawn & Fishing Zones (Blender Empties)
Place a Blender **Empty** (Plain Axes) at the desired position/rotation/scale:
- `Spawn` → Player spawn position
- `Scenic` → Main Menu camera focus point
- `Campfire_01` → Spawns a full campfire (stones, logs, firelight, sparks, crackle audio)
- `Lantern_01` → Spawns a lantern post with warm flickering light
- `Merchant_01` → Spawns the merchant stall
- `Oak_01`, `Pine_01`, `Boulder_01` → Spawns modular props
- `Zone_COVE`, `Zone_DEEP`, `Zone_SECRET` → Registers a fishing zone box (Empty scale = box size)

### Exporting & Loading
1. In Blender: **File → Export → glTF 2.0 (.glb)** into `game/godot/hookt/assets/maps/my_island.glb` (keep `+Y Up` checked, `Apply Modifiers` checked).
2. In Godot: open `scenes/island.tscn`, select the `Island` root node, and assign `my_island.glb` to **Custom Map Scene** in the Inspector.
3. Press **F5** — your sculpted island renders in full ASCII with walking, slopes, grass, water foam, and lighting!

---

## 2. Editing Directly in Godot
- Drag any prefab from `game/godot/hookt/scenes/props/` (`campfire.tscn`, `lantern_post.tscn`, `tree_oak.tscn`, `tree_pine.tscn`, `boulder_cluster.tscn`, `merchant_stall.tscn`, `fishing_zone.tscn`) into your scene.
- Attach `GlyphSurface.cs` to any `MeshInstance3D` (or `CSGMesh3D`) to give it an ASCII material, walkability, and optional grass scattering.
