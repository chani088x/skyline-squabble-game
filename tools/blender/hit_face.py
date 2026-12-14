"""The marks a monster's eyes turn into for a moment when it is hit (story 095), modelled in Blender as every
3D asset is since 2026-12-03 ("모든 3d 에셋 제작은 blender mcp를 활용하여 제작할 것이다").

    HitFace_Cross   an X of two round strokes, for a light blow (a slap, a water shot, a shell).
    HitFace_Swirl   a flat spiral of one round stroke, for a heavy blow (a hammer, a building, the Ferris wheel)
                    and for a knockout; the game spins it.

Both are one unit across (x and y from -0.5 to 0.5), flat in x and y, their middle on the pivot, the strokes in
the pupils' dark colour (monsters.py DARK). The game hides an eye and puts its mark where it was, scaled to the
eye's width (MonsterView.ShowHitFace). The monsters' own model and clips are not touched.

Design numbers are in Unity's axes (x right, y up, z forward); U() turns them into Blender's. The parts kit
(Kit, U, export) is special_props.py's.

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/hit_face.py -- --fbx Assets/Game/Art/Props --blend art/effects/hit_face.blend
Options after "--":
    --fbx <dir>        writes <dir>/HitFace.fbx holding both
    --blend <path>     saves the .blend
"""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from special_props import Kit, U, export  # noqa: E402

SCENE = "HitFace"
FILE = "HitFace"

# The pupils' colour (monsters.py DARK).
DARK = "3A2A44"

# The X: two strokes corner to corner, their round ends reaching the unit square's corners' circle.
CROSS_STROKE = 0.1
CROSS_REACH = 0.5 - CROSS_STROKE

# The swirl: from near the middle out to the edge in two and a quarter turns.
SWIRL_STROKE = 0.07
SWIRL_TURNS = 2.25
SWIRL_INNER = 0.05
# Few enough corners that a mark costs about what the eye it stands in for does (MonsterModelTests' budget).
SWIRL_POINTS = 30
SWIRL_SIDES = 5

ROUND = 6
ROUND_RINGS = 4


def stroke_end(kit, centre, radius):
    kit.sphere(centre, (radius, radius, radius), DARK, segments=ROUND, rings=ROUND_RINGS)


def cross(kit):
    reach = CROSS_REACH / math.sqrt(2.0)
    for sign in (1.0, -1.0):
        start = (-reach, -sign * reach, 0.0)
        end = (reach, sign * reach, 0.0)
        kit.cylinder(start, end, CROSS_STROKE, DARK, segments=ROUND)
        stroke_end(kit, start, CROSS_STROKE)
        stroke_end(kit, end, CROSS_STROKE)


def swirl_point(t):
    """Where the swirl's middle line is, t from 0 (inside) to 1 (outside), in Unity x and y."""
    angle = t * SWIRL_TURNS * 2.0 * math.pi
    radius = SWIRL_INNER + ((0.5 - SWIRL_STROKE - SWIRL_INNER) * t)
    return (radius * math.cos(angle), radius * math.sin(angle), 0.0)


def swirl(kit):
    """A round tube along the spiral: rings of SWIRL_SIDES corners, each square to the line, joined side to side."""
    bm = kit.bm
    rings = []
    for k in range(SWIRL_POINTS):
        t = k / (SWIRL_POINTS - 1)
        x, y, _ = swirl_point(t)
        before = swirl_point(max(0.0, t - 0.01))
        after = swirl_point(min(1.0, t + 0.01))
        along = (after[0] - before[0], after[1] - before[1])
        length = math.hypot(*along)
        # Across the line in the swirl's plane, and out of the plane (z).
        side = (-along[1] / length, along[0] / length)
        ring = []
        for s in range(SWIRL_SIDES):
            a = 2.0 * math.pi * s / SWIRL_SIDES
            out = math.cos(a) * SWIRL_STROKE
            up = math.sin(a) * SWIRL_STROKE
            ring.append(bm.verts.new(U(x + (side[0] * out), y + (side[1] * out), up)))
        rings.append(ring)
    faces = []
    for k in range(len(rings) - 1):
        for s in range(SWIRL_SIDES):
            j = (s + 1) % SWIRL_SIDES
            faces.append(bm.faces.new((rings[k][s], rings[k][j], rings[k + 1][j], rings[k + 1][s])))
    kit._paint(faces, DARK, False, True)
    stroke_end(kit, swirl_point(0.0), SWIRL_STROKE)
    stroke_end(kit, swirl_point(1.0), SWIRL_STROKE)


def pieces():
    return [("HitFace_Cross", cross), ("HitFace_Swirl", swirl)]


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    objects = []
    for column, (name, maker) in enumerate(pieces()):
        kit = Kit()
        maker(kit)
        # Laid out to be looked at, side by side along x.
        objects.append(kit.finish(name, scene, U(column * 1.5, 0.0, 0.0)))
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
