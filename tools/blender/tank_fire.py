"""The cartoon muzzle flash a defence tank shows when it fires (story 095 step 2, "탱크도 포쏘는 애니메이션 있었으면
좋겠어"), modelled in Blender as every 3D asset is since 2026-12-03.

    TankFire_Flash  a burst out of the barrel's end: three spiky stars crossed on the barrel's line (one facing
                    along it, one standing, one lying), a hot pale middle and yellow and orange spikes. It glows
                    (alpha 0), so it is bright at night too. Its pivot is at the muzzle and it reaches forward (+z)
                    one unit; the game scales it (DefenceTank.FlashSize).

Design numbers are in Unity's axes (x right, y up, z forward); U() turns them into Blender's. The parts kit
(Kit, U, export) is special_props.py's.

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/tank_fire.py -- --fbx Assets/Game/Art/Props --blend art/effects/tank_fire.blend
Options after "--":
    --fbx <dir>        writes <dir>/TankFire.fbx
    --blend <path>     saves the .blend
"""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from special_props import Kit, U, export  # noqa: E402

SCENE = "TankFire"
FILE = "TankFire"

ORANGE = "FF8A3D"
YELLOW = "FFD84A"
HOT = "FFF7D6"

POINTS = 8
THICK = 0.06


def star_outline(outer, inner, points, turn=0.0):
    """A spiky star's corners in its own plane (a, b), from the middle out."""
    corners = []
    for k in range(points * 2):
        angle = turn + (math.pi * k / points)
        radius = outer if k % 2 == 0 else inner
        corners.append((radius * math.cos(angle), radius * math.sin(angle)))
    return corners


def star(kit, plane, centre, outer, inner, code, depth=THICK, turn=0.0):
    """A flat spiky star, pushed through `depth`, in the plane 'xy' (facing along z), 'zy' (standing on the line)
    or 'xz' (lying on it), its middle at `centre`."""
    cx, cy, cz = centre
    outline = star_outline(outer, inner, POINTS, turn)

    def at(a, b, d):
        if plane == "xy":
            return U(cx + a, cy + b, cz + d)
        if plane == "zy":
            return U(cx + d, cy + b, cz + a)
        return U(cx + a, cy + d, cz + b)

    bm = kit.bm
    front = [bm.verts.new(at(a, b, depth * 0.5)) for a, b in outline]
    back = [bm.verts.new(at(a, b, -depth * 0.5)) for a, b in outline]
    faces = [bm.faces.new(front), bm.faces.new(list(reversed(back)))]
    n = len(outline)
    for k in range(n):
        j = (k + 1) % n
        faces.append(bm.faces.new((front[k], back[k], back[j], front[j])))
    kit._paint(faces, code, True, False)


def flash(kit):
    # Facing along the barrel: seen from in front or behind.
    star(kit, "xy", (0.0, 0.0, 0.32), 0.42, 0.2, ORANGE)
    star(kit, "xy", (0.0, 0.0, 0.36), 0.3, 0.15, YELLOW, turn=math.pi / POINTS)
    star(kit, "xy", (0.0, 0.0, 0.4), 0.16, 0.1, HOT)
    # Along the barrel, standing and lying: seen from the side and from above, longer forward.
    for plane in ("zy", "xz"):
        star(kit, plane, (0.0, 0.0, 0.5), 0.5, 0.17, ORANGE)
        star(kit, plane, (0.0, 0.0, 0.45), 0.34, 0.13, YELLOW, depth=THICK * 1.6, turn=math.pi / POINTS)
        star(kit, plane, (0.0, 0.0, 0.38), 0.18, 0.09, HOT, depth=THICK * 2.2)


def pieces():
    return [("TankFire_Flash", flash)]


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    objects = []
    for column, (name, maker) in enumerate(pieces()):
        kit = Kit()
        maker(kit)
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
