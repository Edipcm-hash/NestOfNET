"""Generates the NestOfNET mark: a rounded midnight tile, an aurora hex nest,
three orbit nodes and a bright core. Run with the bundled Python (Pillow).

    python tools/make-logo.py

Outputs: assets/nest-16/32/48/64/128/256/512/1024.png, assets/nest.ico,
assets/nest-256.png (copy used by the build), assets/nest.svg (hand-written
vector source kept in the repo).
"""
import math
import os
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ASSETS = os.path.join(ROOT, "assets")
os.makedirs(ASSETS, exist_ok=True)

S = 1024
SS = 4  # supersampling factor
W = S * SS

MINT = (77, 225, 193)
IRIS = (124, 140, 255)
VIOLET = (197, 107, 255)
WHITE = (244, 249, 255)


def rounded_gradient(size):
    """Vertical midnight gradient clipped to a squircle."""
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    top = (14, 23, 42)
    bottom = (5, 8, 15)
    grad = Image.new("RGB", (1, size))
    for y in range(size):
        t = y / max(1, size - 1)
        # ease the gradient towards the bottom
        t = t ** 0.85
        r = int(top[0] + (bottom[0] - top[0]) * t)
        g = int(top[1] + (bottom[1] - top[1]) * t)
        b = int(top[2] + (bottom[2] - top[2]) * t)
        grad.putpixel((0, y), (r, g, b))
    grad = grad.resize((size, size))
    mask = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(mask)
    radius = int(size * 0.235)
    d.rounded_rectangle([0, 0, size - 1, size - 1], radius=radius, fill=255)
    img.paste(grad, (0, 0), mask)
    return img


def hex_points(cx, cy, radius, rotation=-math.pi / 2):
    return [
        (cx + radius * math.cos(rotation + i * math.pi / 3),
         cy + radius * math.sin(rotation + i * math.pi / 3))
        for i in range(6)
    ]


def polyline(draw, points, color, width, joint="curve"):
    draw.line(points + [points[0]], fill=color, width=width, joint=joint)


def main():
    size = W
    base = rounded_gradient(size)
    cx = cy = size / 2

    # Aurora wash behind the mark.
    wash = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    wd = ImageDraw.Draw(wash)
    wd.ellipse([cx - 380 * SS, cy - 330 * SS, cx + 300 * SS, cy + 330 * SS], fill=MINT + (46,))
    wd.ellipse([cx - 120 * SS, cy - 420 * SS, cx + 420 * SS, cy + 220 * SS], fill=IRIS + (40,))
    wd.ellipse([cx - 420 * SS, cy - 80 * SS, cx + 120 * SS, cy + 400 * SS], fill=VIOLET + (34,))
    wash = wash.filter(ImageFilter.GaussianBlur(60 * SS))
    base.alpha_composite(wash)

    glow = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    r_out = 300 * SS
    polyline(gd, hex_points(cx, cy, r_out, -math.pi / 2), MINT + (110,), 30 * SS)
    polyline(gd, hex_points(cx, cy, r_out - 62 * SS, -math.pi / 2 + 0.10), IRIS + (95,), 18 * SS)
    glow = glow.filter(ImageFilter.GaussianBlur(26 * SS))
    base.alpha_composite(glow)

    art = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(art)

    # Outer nest ring: three arcs, each an aurora colour.
    ring_r = 300 * SS
    ring_w = 18 * SS
    pts = hex_points(cx, cy, ring_r, -math.pi / 2)
    for i in range(3):
        start = i * 2
        segment = [pts[start % 6], pts[(start + 1) % 6], pts[(start + 2) % 6]]
        color = [MINT, IRIS, VIOLET][i]
        polyline(d, segment, color + (255,), ring_w)

    # Inner rotated hex echo.
    inner = hex_points(cx, cy, 196 * SS, -math.pi / 2 + 0.18)
    polyline(d, inner, WHITE + (52,), 5 * SS)
    inner2 = hex_points(cx, cy, 154 * SS, -math.pi / 2 - 0.12)
    polyline(d, inner2, MINT + (70,), 4 * SS)

    # Central "N" built from two bars and a diagonal, slightly rounded.
    bar_w = 46 * SS
    left_x, right_x = cx - 92 * SS, cx + 92 * SS
    top_y, bottom_y = cy - 118 * SS, cy + 118 * SS
    for x in (left_x, right_x):
        d.rounded_rectangle([x - bar_w / 2, top_y, x + bar_w / 2, bottom_y], radius=bar_w / 2,
                            fill=WHITE + (245,))
    d.line([(left_x, top_y + bar_w * 0.15), (right_x, bottom_y - bar_w * 0.15)],
           fill=WHITE + (245,), width=bar_w)

    # Core and orbit nodes.
    for angle, color, radius in ((-0.9, MINT, 20), (0.5, IRIS, 16), (2.4, VIOLET, 14)):
        px = cx + math.cos(angle) * (ring_r - 8 * SS)
        py = cy + math.sin(angle) * (ring_r - 8 * SS)
        d.ellipse([px - radius * SS, py - radius * SS, px + radius * SS, py + radius * SS],
                  fill=color + (255,), outline=WHITE + (180,), width=3 * SS)
    d.ellipse([cx - 13 * SS, cy - 13 * SS, cx + 13 * SS, cy + 13 * SS], fill=WHITE + (255,))

    halo = art.filter(ImageFilter.GaussianBlur(14 * SS))
    base.alpha_composite(halo)
    base.alpha_composite(art)

    # Inner border for the tile.
    border = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    bd = ImageDraw.Draw(border)
    bd.rounded_rectangle([2 * SS, 2 * SS, size - 2 * SS, size - 2 * SS],
                         radius=int(size * 0.235), outline=(255, 255, 255, 34), width=3 * SS)
    base.alpha_composite(border)

    master = base.resize((S, S), Image.LANCZOS)
    master.save(os.path.join(ASSETS, "nest-1024.png"))
    for dimension in (512, 256, 128, 64, 48, 32, 16):
        resized = master.resize((dimension, dimension), Image.LANCZOS)
        resized.save(os.path.join(ASSETS, "nest-%d.png" % dimension))
    master.save(os.path.join(ASSETS, "nest.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    # A copy with the exact name the build embeds.
    master.resize((256, 256), Image.LANCZOS).save(os.path.join(ASSETS, "nest-256.png"))
    print("logo written to", ASSETS)


if __name__ == "__main__":
    main()
