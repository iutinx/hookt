"""Generates the glyph atlas used by the ASCII shader.

One row of glyphs, ordered dark -> bright. Each cell is CELL_W x CELL_H pixels.
Usage: python3 tools/make_atlas.py [font_path]
"""
import sys
from PIL import Image, ImageDraw, ImageFont

RAMP = " .:-=+*cxzvunoXO0#MW&8%B@$"
CELL_W, CELL_H = 32, 64  # 1:2 aspect, rendered large and downscaled by the shader
FONT = sys.argv[1] if len(sys.argv) > 1 else "/System/Library/Fonts/Menlo.ttc"
OUT = "game/godot/hookt/render/glyph_atlas.png"

font = ImageFont.truetype(FONT, 54)
img = Image.new("RGBA", (CELL_W * len(RAMP), CELL_H), (0, 0, 0, 255))
d = ImageDraw.Draw(img)
for i, ch in enumerate(RAMP):
    if ch == " ":
        continue
    bbox = d.textbbox((0, 0), ch, font=font)
    w, h = bbox[2] - bbox[0], bbox[3] - bbox[1]
    x = i * CELL_W + (CELL_W - w) / 2 - bbox[0]
    y = (CELL_H - h) / 2 - bbox[1]
    d.text((x, y), ch, font=font, fill=(255, 255, 255, 255))
img.save(OUT)
print(f"wrote {OUT}: {len(RAMP)} glyphs, {img.size}")
