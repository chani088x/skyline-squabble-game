"""Story 129: the game's cursor, a chubby sticker arrow (cream face, navy line, lilac shadow). Art only: nothing here is in the game."""
import sys
from PIL import Image, ImageDraw, ImageFilter

CREAM = (0xFB, 0xF8, 0xF3, 255)
CREAM_LOW = (0xEC, 0xE4, 0xD8, 255)      # the lower part of the face, one step darker
INK = (0x2B, 0x2A, 0x4C, 255)
SHADE = (0x2B, 0x2A, 0x4C, 70)
PINK = (0xFF, 0x7E, 0xB6, 255)

# The arrow in a box of 100: tip at the top left, a short thick tail.
RAW = [(10, 8), (10, 72), (27, 58), (40, 88), (53, 82), (41, 52), (66, 50)]
ROUND = 5.5      # how round the corners are
LINE = 5.5       # the navy line's width
DROP = 4.5       # the shadow's fall
MARGIN = 2.0     # clear of the picture's edge

def fitted(points):
    """The arrow moved and scaled so that its line and its shadow are inside the box of 100, the tip's corner at the top left."""
    grow = ROUND + LINE
    xs = [x for x, _ in points]
    ys = [y for _, y in points]
    wide = (max(xs) - min(xs)) + (grow * 2)
    high = (max(ys) - min(ys)) + (grow * 2) + DROP
    k = (100.0 - (MARGIN * 2)) / max(wide, high)
    return [(MARGIN + ((x - min(xs)) * k) + grow, MARGIN + ((y - min(ys)) * k) + grow) for x, y in points]

ARROW = fitted(RAW)

def shape(size, points, grow, offset=(0.0, 0.0), ss=8):
    """The arrow grown by `grow` (round corners), as a mask of `size` pixels, drawn `ss` times as large and brought down."""
    big = size * ss
    k = big / 100.0
    mask = Image.new("L", (big, big), 0)
    d = ImageDraw.Draw(mask)
    pts = [((x + offset[0]) * k, (y + offset[1]) * k) for x, y in points]
    d.polygon(pts, fill=255)
    r = grow * k
    if r > 0:
        for i, a in enumerate(pts):
            b = pts[(i + 1) % len(pts)]
            d.line([a, b], fill=255, width=int(round(r * 2)))
            d.ellipse([a[0] - r, a[1] - r, a[0] + r, a[1] + r], fill=255)
    return mask.resize((size, size), Image.LANCZOS)

def cursor(size, pressed=False, shadow=True):
    """One cursor picture. Pressed: no shadow, and the arrow sits where the shadow was."""
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    push = (DROP * 0.6) if pressed else 0.0
    if shadow and not pressed:
        img.paste(Image.new("RGBA", (size, size), SHADE), (0, 0), shape(size, ARROW, ROUND + LINE, (0, DROP)))
    outline = shape(size, ARROW, ROUND + LINE, (0, push))
    img.alpha_composite(Image.composite(Image.new("RGBA", (size, size), INK), Image.new("RGBA", (size, size), (0, 0, 0, 0)), outline))
    face = shape(size, ARROW, ROUND, (0, push))
    img.alpha_composite(Image.composite(Image.new("RGBA", (size, size), CREAM), Image.new("RGBA", (size, size), (0, 0, 0, 0)), face))
    # the lower part of the face one step darker, as the sticker plates have: the face cut by the face moved up
    low = Image.composite(Image.new("L", (size, size), 0), face, shape(size, ARROW, ROUND, (-3.0, push - 5.0)))
    img.alpha_composite(Image.composite(Image.new("RGBA", (size, size), CREAM_LOW), Image.new("RGBA", (size, size), (0, 0, 0, 0)), low))
    return img

if __name__ == "__main__":
    out = sys.argv[1]
    for size in (32, 48, 64, 96, 256):
        cursor(size).save("%s/cursor-%d.png" % (out, size))
        cursor(size, pressed=True).save("%s/cursor-pressed-%d.png" % (out, size))
    print("drawn")
