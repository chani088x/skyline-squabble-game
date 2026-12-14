"""Flat shapes and the sign layout the lobby's shops share (story 053), in plain Python so that both
Blender (tools/blender/lobby_street.py, which models the signs and maps them) and the picture painter
(tools/blender/lobby_sign_pictures.py, which draws what is on them) use the same numbers.

A sign is a cream label-shaped board: its icon at the left, its name beside it. The user's call
(2026-11-29): the signs are drawn into a picture mapped onto the board by its UV, not built of shapes
and floating letters, and the picture is drawn here, not taken from the generated sticker kit.

Coordinates are a sign's front view in metres: x to the right, z up, the board's middle at (0, centre_z).
"""
import math

# The signs' picture: one atlas, a row of TILE_HEIGHT pixels for each sign, the sign drawn at its own
# shape from the left of its row, PADDING clear round each so the mipmaps do not bleed.
ATLAS_SIZE = 1024
TILE_HEIGHT = 256
PADDING = 8

# Which row each sign's picture is in, by its icon.
TILE_OF_ICON = {"bag": 0, "crown": 1, "trophy": 2, "star": 3}


def star_outline(cx, cz, outer, inner, points=5):
    pts = []
    for k in range(points * 2):
        r = outer if k % 2 == 0 else inner
        a = math.pi / 2 + math.pi * k / points
        pts.append((cx + r * math.cos(a), cz + r * math.sin(a)))
    return pts


def crown_outline(cx, cz, s):
    raw = [(-1, -0.7), (1, -0.7), (1, 0.55), (0.5, 0.0), (0, 0.75), (-0.5, 0.0), (-1, 0.55)]
    return [(cx + x * s, cz + z * s) for x, z in raw]


def trophy_outline(cx, cz, s):
    raw = [(-0.9, 0.9), (-0.75, 0.25), (-0.35, -0.08), (-0.14, -0.2), (-0.14, -0.55), (-0.5, -0.66), (-0.5, -0.9),
           (0.5, -0.9), (0.5, -0.66), (0.14, -0.55), (0.14, -0.2), (0.35, -0.08), (0.75, 0.25), (0.9, 0.9)]
    return [(cx + x * s, cz + z * s) for x, z in reversed(raw)]


def bag_body(cx, cz, s):
    raw = [(-0.8, -0.9), (0.8, -0.9), (0.68, 0.32), (-0.68, 0.32)]
    return [(cx + x * s, cz + z * s) for x, z in raw]


def bag_handle_ring(cx, cz, s, steps=10):
    """The arch of the bag's handle as quads (each four (x, z) points): a half ring on top of the body."""
    outer, inner = 0.52 * s, 0.34 * s
    base = cz + 0.32 * s
    quads = []
    for k in range(steps):
        a0 = math.pi * k / steps
        a1 = math.pi * (k + 1) / steps
        quads.append([(cx + inner * math.cos(a0), base + inner * math.sin(a0)), (cx + outer * math.cos(a0), base + outer * math.sin(a0)),
                      (cx + outer * math.cos(a1), base + outer * math.sin(a1)), (cx + inner * math.cos(a1), base + inner * math.sin(a1))])
    return quads


def bag_handle_outline(cx, cz, s, steps=16):
    """The same arch as one closed outline, for drawing: a little thicker, so its line leaves the pink showing."""
    outer, inner = 0.58 * s, 0.30 * s
    base = cz + 0.32 * s
    pts = [(cx + outer * math.cos(math.pi * k / steps), base + outer * math.sin(math.pi * k / steps)) for k in range(steps + 1)]
    pts += [(cx + inner * math.cos(math.pi * k / steps), base + inner * math.sin(math.pi * k / steps)) for k in range(steps, -1, -1)]
    return pts


def label_outline(w, h, notch):
    """A sign's shape: a rectangle whose corners are bitten by quarter circles, like a label or ticket."""
    arcs = (((w / 2, -h / 2), 180, 90), ((w / 2, h / 2), 270, 180), ((-w / 2, h / 2), 360, 270), ((-w / 2, -h / 2), 90, 0))
    pts = []
    for (cx, cz), a0, a1 in arcs:
        for k in range(7):
            a = math.radians(a0 + (a1 - a0) * k / 6)
            pts.append((cx + notch * math.cos(a), cz + notch * math.sin(a)))
    return pts


def notch_of(height):
    """How deep a sign's corners are bitten, for its height."""
    return height * 0.17


def sign_layout(width, height):
    """Where a sign's icon and name go, from its middle: icon centre x and size, name centre x, room and largest height."""
    icon_x = -width * 0.5 + height * 0.62
    icon_size = height * 0.32
    room = width - height * 1.35
    text_x = icon_x + height * 0.62 + room * 0.5
    return {"icon_x": icon_x, "icon_size": icon_size, "text_x": text_x, "text_room": room, "text_height": height * 0.46}


def sign_tile(icon, width, height):
    """The sign's place in the atlas, in pixels from its top left: (left, top, wide, high)."""
    row = TILE_OF_ICON[icon]
    high = TILE_HEIGHT - 2 * PADDING
    wide = min(ATLAS_SIZE - 2 * PADDING, int(round(high * width / height)))
    return PADDING, row * TILE_HEIGHT + PADDING, wide, high


def sign_uv(icon, width, height, x, z, centre_z):
    """The UV (origin bottom left) of a point (x, z) on a sign's face: the face's box laid over its tile."""
    left, top, wide, high = sign_tile(icon, width, height)
    px = left + (x + width * 0.5) / width * wide
    py = top + (centre_z + height * 0.5 - z) / height * high
    return px / ATLAS_SIZE, 1.0 - py / ATLAS_SIZE


def icon_shapes(icon, cx, cz, s):
    """The icon's filled shapes, back to front: (outline points, colour name)."""
    if icon == "bag":
        low = cz - 0.3125 * s            # the bag sits a little low, so it and its handle are centred together
        return [(bag_handle_outline(cx, low, s), "handle"), (bag_body(cx, low, s), "pink")]
    if icon == "crown":
        return [(crown_outline(cx, cz, s), "yellow")]
    if icon == "trophy":
        return [(trophy_outline(cx, cz, s), "gold")]
    return [(star_outline(cx, cz, s * 1.1, s * 0.48), "yellow")]
