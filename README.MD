# Hookt: ASCII Fishing Game

A fishing game in the spirit of Fisch (Roblox), reinterpreted with an original world, original fish, and a fully glyph-based visual style. Everything on screen is built from characters: textured, colored, animated, with varying opacity. It is not a simple ASCII filter.

> Status: planning. Nothing here is final. Open questions are listed at the end.

---

## 1. Vision

**Pillars**

1. **The look is the identity.** Water, grass, fog, rain and light are rendered as living glyphs. Grass sways, waves ripple through characters, fire glows.
2. **Fishing is the core loop.** Cast, wait, hook, reel, collect, sell, upgrade, travel further.
3. **Depth through systems.** Rods, fish and enchants run on a modifier engine (flat, increased, more, conditional), so builds and collection goals have real depth without hardcoded content.
4. **Original content.** Mechanics are fair game to reinterpret. Names, fish, islands, lore and art are our own.

**Reference material**

- Gameplay feel: Fisch (Roblox).
- Visual target: the ASCII night scene with swaying grass, rain and campfire from the early prototype (`ascii-preview.html`).
- Systems depth: Path of Exile-style data-driven modifiers, applied to fishing gear and catches.

---

## 2. Core Gameplay Loop

```
Cast  ->  Wait for bite  ->  Hook  ->  Reel minigame  ->  Catch
  ^                                                         |
  |                                                         v
Travel / unlock  <-  Upgrade gear  <-  Sell / collect  <----+
```

### Planned mechanics

- **Casting:** hold to charge power, release to throw; distance affects which fish can appear.
- **Bite:** randomized wait influenced by bait, rod, time of day, weather, and region.
- **Reel minigame:** keep a moving marker inside a target zone; fish behavior (erratic, fast, heavy) changes the pattern. Rod stats change zone size, control and resilience.
- **Fish:** rarity tiers, size variance, and **mutations** (rolled traits that change value and appearance).
- **Economy:** sell fish, buy rods, bait, boats and cosmetics. Price depends on rarity, size and mutation.
- **Progression:** rod and boat upgrades gate new regions. Regions have unique fish, weather and events.
- **World:** day/night cycle, weather, and timed events that change what you can catch.
- **Collection:** a bestiary tracking species, record sizes and mutations found.
- **Social (later):** other players in the world, trading, shared events.

---

## 3. Art Direction: the ASCII Renderer

Not a screen filter: a layered renderer where each material has its own glyph language.

| Layer | What it does |
|---|---|
| **Scene buffer** | Renders a low-detail version of the world: color, lighting, material ID, depth |
| **Grid glyph pass** | Each character cell picks a glyph from its material's ramp by lit brightness. Stone `#%@`, foliage `&8o`, water `~≈-`, sand `.:`. Tinted by the underlying color, with per-material opacity |
| **Free glyph layer** | Grass, rain, sparks, leaves and fish splashes as instanced glyphs placed freely (not grid-snapped) and animated in the vertex shader |
| **Post-processing** | Bloom, vignette, color grading, subtle flicker |
| **UI layer** | Crisp normal text for names, prices, the reel minigame, and inventory |

**Smoothness rules**

- Grid glyphs are sampled in world space so they don't shimmer when the camera moves.
- Add hysteresis so a cell doesn't flicker between two glyphs on a brightness edge.
- Free glyphs use sub-pixel positions; only structure snaps to the grid.
- One global time and wind field drives all motion so the world moves coherently.
- Readability first: fish, hazards, and interactables get a contrast treatment so they never get lost in dense glyphs.

**Water** is the star of this game and needs special attention: wave-driven glyph ramps, reflections of light as brighter glyphs, a distinct look for the bobber, line tension, and the splash when a fish bites.

---

## 4. Tech Stack

| Area | Choice | Why |
|---|---|---|
| **Engine** | **Godot 4.x** | Free, lightweight, strong shader and render-pass support, which the ASCII style depends on |
| **Languages** | **C#** for systems, **GDScript** for glue and prototyping | C# suits the modifier engine and data code; GDScript is faster for quick iteration |
| **Rendering** | Godot shaders (GLSL-like), `SubViewport` buffers, `MultiMesh` for instanced glyphs | Layered glyph renderer described above |
| **World** | Low-poly / blockout 3D geometry in Godot, material IDs drive glyph choice | No heavy art pipeline needed; the shader provides the style |
| **Data** | JSON or Godot `Resource` files | Fish, rods, enchants, mutations, regions are data, not code |
| **UI** | Godot Control nodes with a crisp monospace font | Clear text for gameplay-critical info |
| **Audio** | Godot audio buses, royalty-free or original assets | Water, rain, ambience matter a lot for mood |
| **Version control** | Git + GitHub | Standard; keep large assets in Git LFS if needed |
| **Testing** | GoDotTest or xUnit for C# logic | The stat/modifier engine must be testable without rendering |
| **Multiplayer (later)** | Godot high-level multiplayer (ENet), authoritative dedicated server | Decide after single-player is solid; see open questions |
| **Persistence** | Local save files first; a backend (e.g. a small API + database) only if online features are added | Avoid backend complexity early |

**Why not Roblox:** it has no custom shaders or full-screen passes, so this art style isn't achievable there. Roblox Studio worlds also can't be exported to another engine.

**Prototype tooling:** the browser preview (HTML canvas) is used only to test the look quickly; its logic carries over to Godot shaders.

---

## 5. Systems Architecture

Keep simulation separate from rendering so systems can be tested and later moved to a server.

```
/game
  /core          Pure C#: stat/modifier engine, loot and catch rolls, economy
  /data          JSON/Resources: fish, rods, bait, enchants, mutations, regions
  /gameplay      Casting, bite logic, reel minigame, inventory, shops
  /world         Regions, weather, day/night, events
  /render        Glyph shaders, MultiMesh grass/rain, post-processing
  /ui            HUD, inventory, bestiary, minigame UI
  /tests         Unit tests for core logic
```

**Modifier engine (build this early and carefully)**

- Stats such as luck, control, resilience, line strength and bite speed come from rod, bait, enchants, boat, buffs and weather.
- Modifier types: flat, increased (additive pool), more (multiplicative), and conditional (time of day, region, weather).
- Catch tables are weighted by rarity, modified by luck and conditions, then rolled for size and mutations.

---

## 6. Roadmap

Each phase ends with something playable or demonstrable.

### Phase 0: Prototype (done)
Browser preview of the glyph renderer: grid ASCII, free-glyph grass, rain, fire light.

### Phase 1: Renderer in Godot
- Scene buffer, grid glyph shader, MultiMesh grass and rain, bloom and vignette.
- A test island with water, shore, a tree, and a dock.
- **Done when:** it matches the reference look at 60 fps with a moving camera.

### Phase 2: Fishing core
- Character movement, cast, bobber physics, bite timing, reel minigame.
- Three placeholder fish with different behaviors.
- Water rendering with glyph waves and splashes.
- **Done when:** the loop is fun with placeholder numbers.

### Phase 3: Data and stat engine
- Modifier engine with tests; fish, rods and bait defined in data files.
- Rarity, size and mutation rolls.
- **Done when:** adding a fish or rod needs only a data entry.

### Phase 4: Economy and progression
- Inventory, selling, shops, rod and boat upgrades, enchants.
- Bestiary and collection tracking.
- **Done when:** a player can progress from the starter rod to the first region unlock.

### Phase 5: World
- Multiple regions with their own fish, glyph palettes and ambience.
- Day/night cycle, weather, and timed events affecting catches.
- Boats and travel, NPCs, quests.

### Phase 6: Polish
- Audio, save/load, settings (glyph size, density, color-blind and readability options), performance passes, tutorial.

### Phase 7: Online (optional)
- Shared world, other players, trading, and server-authoritative catches.
- Only after the single-player game is stable.

---

## 7. Risks and Mitigations

| Risk | Mitigation |
|---|---|
| The ASCII look hurts readability | Contrast system for gameplay-critical elements; UI stays crisp text; accessibility settings |
| Renderer performance | Instanced glyphs, low-res scene buffer, adjustable density and glyph size |
| Scope creep toward a huge game | Each phase must be playable on its own; content grows through data, not code |
| Hardcoded content slows iteration | Data-driven design from Phase 3 onward |
| Multiplayer complexity | Defer; keep logic separate from rendering so it can be moved to a server later |
| Copying Fisch too closely | Original names, fish, art, lore and UI; reinterpret rather than recreate |

---

## 8. Open Questions

1. **Camera:** first-person, third-person, or fixed isometric? This affects how the glyph renderer is tuned.
2. **Multiplayer:** a must-have, or later? Roblox-style social play is a big part of Fisch's appeal.
3. **Tone and setting:** cozy, mysterious, or dark and atmospheric? The reference image suggests moody night scenes.
4. **Platform:** PC only, or mobile and web too?
5. **Monetization:** none, cosmetic only, or paid?
6. **Team:** solo or collaborators? This affects scope for the first release.

---

## 9. Immediate Next Steps

1. Answer the open questions above, especially camera and multiplayer.
2. Create the Godot 4 project with the folder structure from section 5.
3. Port the preview into Godot as the Phase 1 renderer.
4. Draft the data schema for fish, rods, bait and mutations.