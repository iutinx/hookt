# Hookt — Adding a Realistic Rigged Character (.glb)

`PlayerController.cs` automatically loads any rigged humanoid `.glb` placed at:

```
game/godot/hookt/assets/characters/player.glb
```

No code changes are required—when `player.glb` is present, Hookt automatically:
1. Preserves all original clothing/skin textures and applies **`character_ascii.gdshader`** (fine ASCII overlay + campfire/sun lighting + world-depth occlusion behind trees, rocks, and cliffs).
2. Casts a real animated ground shadow onto piers and beaches.
3. Finds your `AnimationPlayer` and crossfades clips automatically by keyword.
4. Attaches the flexing fishing rod directly to your rig's **Right Hand** bone via `BoneAttachment3D`.

---

## Quick Setup (Mixamo / Quaternius / Blender)

### 1. Get or Sculpt a Rigged Character
- **Mixamo** (free realistic humanoids): pick any character, download **Idle** + **Walking** (and optionally **Fishing Cast** / **Pulling**).
- **Quaternius / KayKit** (free stylized low-poly `.glb` characters with animations already included).
- **Blender**: rig your character with Mixamo or Rigify and push animations to **NLA Tracks** before exporting.

### 2. Naming Animations (auto-detected, case-insensitive)
| Action | Matched keywords |
|---|---|
| Idle | `idle`, `stand`, `breath` |
| Walk | `walk`, `run`, `jog`, `move` |
| Cast (optional) | `cast`, `throw`, `swing` |
| Reel (optional) | `reel`, `pull`, `fish`, `fight` |

### 3. Export as `.glb`
1. In Blender: **File → Export → glTF 2.0 (.glb)** to `game/godot/hookt/assets/characters/player.glb`.
2. Ensure **Include → Animations** and **Transform → +Y Up** are checked.
3. Press **F5** in Godot!

### 4. Fine-Tuning (Optional)
If your character faces backward or needs slight scale/grip adjustment, adjust these exports on `PlayerController`:
- `ModelScale` (default `1.0` — target height is ~1.75 units)
- `ModelYawOffsetDeg` (set to `180` if your rig faces `-Z`)
- `RodBoneOffset` / `RodBoneRotationDeg` to fine-tune the rod position in the right hand.
