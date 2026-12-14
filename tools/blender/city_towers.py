"""The downtown towers (story 092 step 2), modelled in Blender since the city left code-made meshes
(2026-12-03, "모든 3d 에셋 제작은 blender mcp를 활용하여 제작할 것이다", "기존 도시도 포함").

Every tower is as tall as the city's random makes it (40 to 85 m, one to three tiers), so it is not one model: the
game stacks it from the pieces here (Assets/Game/Presentation/TowerStack.cs), as a toy tower of blocks:

    Tower_Lobby                  the ground floor of the bottom tier: a glass front with a door and a canopy on
                                 each side (the tower stands at no particular turn), 4.2 m high
    Tower_<tier>_Storey_<look>   one storey of a tier, 2.8 m high, windows set out of the wall on all four sides;
                                 the three looks light different windows at night
    Tower_<tier>_Band            a plain band of wall 1 m high, stretched to fill the top of a tier
    Tower_<tier>_Cap             the ledge on top of a tier, 0.6 m, on which the next tier stands
    Tower_Roof                   on the top ledge: a machine room, a mast and its light
    <piece>_LOD1                 each piece's far-away model: square corners and flat windows (still lit at night,
                                 the towers are seen from across the city)

The tiers are made at the widths of a tower as wide as the huge building class (GameConfig.HugeSpec, 7 m each way
from the middle), each next tier 0.72 as wide, as the code-made towers shrank; the game scales a narrower tower
across, never up. The walls are pure white: the game paints them the tower's own colour. The pivot is on the ground
(a piece's bottom) at the footprint's middle.

One mesh each with vertex colours (sRGB) for the toon shader. A colour with alpha 0 glows at night (the lit
windows, the mast's light).

Design numbers are in Unity's axes (x right, y up, z forward, metres); U() turns them into Blender's. The parts
kit (Kit, U, export) is special_props.py's, the window pane city_buildings.py's.

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/city_towers.py -- --fbx Assets/Game/Art/Props --blend art/city/city_towers.blend
Options after "--":
    --fbx <dir>        writes <dir>/CityTowers.fbx holding all the pieces
    --blend <path>     saves the .blend
"""
import math
import os
import random
import sys

import bmesh
import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from special_props import U, export  # noqa: E402
from city_buildings import Building, PANEL_DEPTH  # noqa: E402

SCENE = "CityTowers"
FILE = "CityTowers"

# Must match TowerStack.cs.
MODEL_HALF = 7.0
TIER_SHRINK = 0.72
TIERS = 3
LOOKS = 3
STOREY = 2.8
LOBBY = 4.2
CAP = 0.6

# The wall, painted by the game in the tower's colour; the rest keeps its own.
WALL = "FFFFFF"
GLASS = "5D86B8"
GLASS_LIT = "FFE08A"
LOBBY_GLASS = "8FC8EE"
DOOR = "6E7894"
CANOPY = "FF8FB1"
LEDGE = "C9CCD8"
MACHINE = "B9BCCB"
METAL = "7A8099"
MAST_LIGHT = "FF6F91"

# Softness of the walls' upright corners, and of the ledges'.
CORNER = 0.6
CORNER_SEGMENTS = 3
LEDGE_OUT = 0.4

# The lobby's canopy over each door, clear of the street lamps.
CANOPY_WIDTH = 2.2

# Windows of one storey: columns on each side per tier, their width per tier, their height and middle.
COLUMNS = (5, 4, 3)
WINDOW_WIDTH = (1.5, 1.4, 1.3)
WINDOW_HEIGHT = 1.7
WINDOW_MIDDLE = 1.5

# About a third of the windows are lit at night, as on the code-made towers (0.34).
LIT_SHARE = 0.34

# How far a far-away window sits out of the wall (flat, two triangles).
FLAT_OUT = 0.04

# Outward directions of the four sides (Unity x, z), in the order their windows are numbered.
SIDES = ((0.0, 1.0), (1.0, 0.0), (0.0, -1.0), (-1.0, 0.0))


def tier_half(tier):
    return MODEL_HALF * (TIER_SHRINK ** tier)


def outline(half, radius, segments):
    """A square of `half` each way from the middle, its corners rounded by `radius` (Unity x, z), anticlockwise
    seen from above. With radius 0, the plain square."""
    if radius <= 0.0:
        return [(half, half), (-half, half), (-half, -half), (half, -half)]
    points = []
    inner = half - radius
    for corner, (cx, cz) in enumerate(((inner, inner), (-inner, inner), (-inner, -inner), (inner, -inner))):
        start = corner * 90.0
        for step in range(segments + 1):
            angle = math.radians(start + 90.0 * step / segments)
            points.append((cx + radius * math.cos(angle), cz + radius * math.sin(angle)))
    return points


def walls(kit, points, bottom, top, code, smooth, floor=False, roof=False):
    """Upright walls round an outline from `bottom` to `top`, with a floor and a roof when asked."""
    bm = kit.bm
    low = [bm.verts.new(U(x, bottom, z)) for x, z in points]
    high = [bm.verts.new(U(x, top, z)) for x, z in points]
    count = len(points)
    flat, round_ = [], []
    for i in range(count):
        j = (i + 1) % count
        face = bm.faces.new((low[i], low[j], high[j], high[i]))
        # A side between two points of the same corner is part of its round; the long sides are flat.
        a, b = points[i], points[j]
        long_side = abs(a[0] - b[0]) > CORNER * 1.5 or abs(a[1] - b[1]) > CORNER * 1.5
        (flat if long_side or not smooth else round_).append(face)
    if floor:
        flat.append(bm.faces.new(list(reversed(low))))
    if roof:
        flat.append(bm.faces.new(high))
    kit._paint(flat, code, False, False)
    if round_:
        kit._paint(round_, code, False, True)


def flat_window(kit, centre, width, height, outward, code, glow):
    """A window drawn as one flat quad just out of the wall (far away)."""
    ox, oz = outward
    # Along the wall: the side's right-hand direction seen from outside.
    ax, az = -oz, ox
    x, y, z = centre
    corners = []
    for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
        corners.append(kit.bm.verts.new(U(x + ax * sx * width * 0.5, y + sy * height * 0.5, z + az * sx * width * 0.5)))
    kit._paint([kit.bm.faces.new(corners)], code, glow, False)


def window_spots(tier):
    """The windows of one storey of a tier: (middle, outward) in their numbered order."""
    half = tier_half(tier)
    columns = COLUMNS[tier]
    step = (half * 2.0) / (columns + 0.4)
    spots = []
    for ox, oz in SIDES:
        for column in range(columns):
            along = (column - (columns - 1) * 0.5) * step
            # Along the side: x for the front and back, z for the left and right.
            if oz != 0.0:
                spots.append(((along, WINDOW_MIDDLE, oz * half), (ox, oz)))
            else:
                spots.append(((ox * half, WINDOW_MIDDLE, -along), (ox, oz)))
    return spots


def lit_windows(tier, look):
    """Which windows of a look are lit: a fixed draw per look, so the near and far models agree."""
    chance = random.Random(1000 + tier * 10 + look)
    return [chance.random() < LIT_SHARE for _ in window_spots(tier)]


def storey(b, tier, look, far):
    half = tier_half(tier)
    walls(b.kit, outline(half, 0.0 if far else CORNER, CORNER_SEGMENTS), 0.0, STOREY, WALL, not far)
    width = WINDOW_WIDTH[tier]
    for (centre, outward), lit in zip(window_spots(tier), lit_windows(tier, look)):
        code = GLASS_LIT if lit else GLASS
        ox, oz = outward
        if far:
            flat_window(b.kit, (centre[0] + ox * FLAT_OUT, centre[1], centre[2] + oz * FLAT_OUT), width, WINDOW_HEIGHT, outward, code, lit)
            continue
        d = PANEL_DEPTH
        middle = (centre[0] + ox * d * 0.5, centre[1], centre[2] + oz * d * 0.5)
        size = (width, WINDOW_HEIGHT, d) if oz != 0.0 else (d, WINDOW_HEIGHT, width)
        b.pane(middle, size, (ox, 0.0, oz), code, lit)


def band(b, tier, far):
    walls(b.kit, outline(tier_half(tier), 0.0 if far else CORNER, CORNER_SEGMENTS), 0.0, 1.0, WALL, not far)


def cap(b, tier, far):
    half = tier_half(tier) + LEDGE_OUT
    walls(b.kit, outline(half, 0.0 if far else CORNER + LEDGE_OUT, CORNER_SEGMENTS), 0.0, CAP, LEDGE, not far, floor=True, roof=True)


def lobby(b, far):
    half = tier_half(0)
    walls(b.kit, outline(half, 0.0 if far else CORNER, CORNER_SEGMENTS), 0.0, LOBBY, WALL, not far, floor=True)
    for ox, oz in SIDES:
        out = half + (FLAT_OUT if far else PANEL_DEPTH * 0.5)
        if far:
            flat_window(b.kit, (ox * out, 1.7, oz * out), 6.4, 3.0, (ox, oz), LOBBY_GLASS, False)
            continue
        across = lambda w, h, d: (w, h, d) if oz != 0.0 else (d, h, w)  # noqa: E731
        b.pane((ox * out, 1.7, oz * out), across(6.4, 3.0, PANEL_DEPTH), (ox, 0.0, oz), LOBBY_GLASS, False)
        door_out = half + PANEL_DEPTH * 1.5
        b.pane((ox * door_out, 1.3, oz * door_out), across(1.9, 2.4, PANEL_DEPTH), (ox, 0.0, oz), DOOR, False)
        # The canopy over the door, out over the street. Only as wide as the door and a little more: the city's
        # street lamps stand 0.7 m out from a tower's wall, 1.5 m aside from the middle of a side (CityDressingPlan).
        reach = 1.4
        b.kit.box((ox * (half + reach * 0.5), 3.5, oz * (half + reach * 0.5)), across(CANOPY_WIDTH, 0.28, reach), CANOPY, bevel=0.08)


def roof(b, far):
    if far:
        b.kit.box((0.0, 0.7, 0.0), (3.2, 1.4, 3.2), MACHINE)
    else:
        b.kit.box((0.0, 0.7, 0.0), (3.2, 1.4, 3.2), MACHINE, bevel=0.12)
    b.kit.cylinder((0.0, 1.4, 0.0), (0.0, 7.0, 0.0), 0.22, METAL, segments=6 if far else 10)
    b.kit.sphere((0.0, 7.5, 0.0), (0.55, 0.55, 0.55), MAST_LIGHT, segments=6 if far else 12, rings=4 if far else 8, glow=True)


def pieces():
    """Every piece: (name, maker taking (building, far))."""
    made = [("Tower_Lobby", lobby), ("Tower_Roof", roof)]
    for tier in range(TIERS):
        for look in range(LOOKS):
            made.append(("Tower_%d_Storey_%d" % (tier, look), lambda b, far, t=tier, k=look: storey(b, t, k, far)))
        made.append(("Tower_%d_Band" % tier, lambda b, far, t=tier: band(b, t, far)))
        made.append(("Tower_%d_Cap" % tier, lambda b, far, t=tier: cap(b, t, far)))
    return made


def face_outwards(obj):
    """Turns every upright face of a far-away piece away from the tower's middle: a flat window is a face on its
    own, which Blender cannot tell the outside of. (A far-away piece has only walls and flat windows upright.)"""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    turned = 0
    for face in bm.faces:
        normal = face.normal
        centre = face.calc_center_median()
        if abs(normal.z) < 0.1 and (normal.x * centre.x + normal.y * centre.y) < 0.0:
            face.normal_flip()
            turned += 1
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    return turned


def preview(scene, objects):
    """A sample three-tier tower stacked from the pieces, to look at; not exported."""
    by_name = {obj.name: obj for obj in objects}
    old = [obj for obj in scene.objects if obj.name.startswith("Preview_")]
    for obj in old:
        bpy.data.objects.remove(obj, do_unlink=True)
    x0 = -40.0
    bottom = 0.0
    stack = [("Tower_Lobby", 1.0)]
    stack += [("Tower_0_Storey_%d" % (i % LOOKS), 1.0) for i in range(8)] + [("Tower_0_Band", 1.4), ("Tower_0_Cap", 1.0)]
    stack += [("Tower_1_Storey_%d" % (i % LOOKS), 1.0) for i in range(4)] + [("Tower_1_Band", 0.8), ("Tower_1_Cap", 1.0)]
    stack += [("Tower_2_Storey_%d" % (i % LOOKS), 1.0) for i in range(2)] + [("Tower_2_Band", 1.1), ("Tower_2_Cap", 1.0), ("Tower_Roof", 1.0)]
    heights = {"Tower_Lobby": LOBBY, "Tower_Roof": 0.0}
    for i, (name, stretch) in enumerate(stack):
        for far in (False, True):
            source = by_name[name + ("_LOD1" if far else "")]
            copy = bpy.data.objects.new("Preview_%s%03d_%s" % ("far_" if far else "", i, name), source.data)
            copy.location = U(x0 - (30.0 if far else 0.0), bottom, 0.0)
            copy.scale = (1.0, 1.0, stretch)
            scene.collection.objects.link(copy)
        if "Band" in name:
            bottom += stretch
        elif "Cap" in name:
            pass
        else:
            bottom += heights.get(name, STOREY)


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    objects = []
    for row, (name, maker) in enumerate(pieces()):
        for far in (False, True):
            b = Building(far)
            maker(b, far)
            # Laid out to be looked at: pieces along x, the far-away model behind.
            offset = U(row * 18.0, 0.0, 40.0 if far else 0.0)
            obj = b.kit.finish(name + ("_LOD1" if far else ""), scene, offset)
            if far:
                face_outwards(obj)
            objects.append(obj)
    preview(scene, objects)
    return scene, objects


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = {args[i]: args[i + 1] for i in range(0, len(args) - 1, 2)}
    scene, objects = build()
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    folder = options.get("--fbx")
    if folder:
        if not os.path.isabs(folder):
            folder = os.path.join(root, folder)
        export(scene, FILE, objects, folder)
    blend = options.get("--blend")
    if blend:
        if not os.path.isabs(blend):
            blend = os.path.join(root, blend)
        os.makedirs(os.path.dirname(blend), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend, copy=True)
        print("saved " + blend)


if __name__ == "__main__":
    main(sys.argv)
