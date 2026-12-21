"""Generates the 2D glyph atlas used by the ASCII shader.

Rows = materials (from render/glyph_ramps.json), columns = glyphs ordered dark -> bright.
Usage: python3 tools/make_atlas.py [font_path]
"""
import json
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent / "game/godot/hookt/render"
CELL_W, CELL_H = 32, 64  # 1:2 aspect, drawn large and mip-mapped down by the shader
FONT = sys.argv[1] if len(sys.argv) > 1 else "/System/Library/Fonts/Menlo.ttc"

cfg = json.loads((ROOT / "glyph_ramps.json").read_text(encoding="utf-8"))
cols, mats = cfg["columns"], cfg["materials"]
font = ImageFont.truetype(FONT, 54)
img = Image.new("RGBA", (CELL_W * cols, CELL_H * len(mats)), (0, 0, 0, 255))
d = ImageDraw.Draw(img)

for row, m in enumerate(mats):
    ramp = m["ramp"]
    assert m["id"] == row, f"material ids must be 0..n in order ({m['name']})"
    assert len(ramp) <= cols, f"ramp too long for {m['name']}"
    for i, ch in enumerate(ramp):
        if ch == " ":
            continue
        bbox = d.textbbox((0, 0), ch, font=font)
        w, h = bbox[2] - bbox[0], bbox[3] - bbox[1]
        x = i * CELL_W + (CELL_W - w) / 2 - bbox[0]
        y = row * CELL_H + (CELL_H - h) / 2 - bbox[1]
        d.text((x, y), ch, font=font, fill=(255, 255, 255, 255))

out = ROOT / "glyph_atlas.png"
img.save(out)
print(f"wrote {out.name}: {len(mats)} rows x {cols} cols, {img.size}")
