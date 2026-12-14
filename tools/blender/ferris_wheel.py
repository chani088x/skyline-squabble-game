"""The park's Ferris wheel (story 078), as a big cute toy, in two parts:

- FerrisStand: the stand that stays in the park: a plinth, an A-frame each side and the axle between them.
  Its base is at y = 0, its middle on the y axis; the wheel's plane runs along z, its axle along x at
  y = 24 (the game's stand height).
- FerrisWheel: the wheel that a monster with the jump boost rides off the stand and rolls through the city.
  Its middle (the hub) at the origin, its axle along x, its rim's radius 18 m (the rules' WheelRadius):
  two pink rims, cream spokes, a ring of little lights, and twelve coloured cabins round the rim.

Each is one mesh of simple parts with vertex colours (sRGB) that the game's toon shader reads, no textures;
a colour with alpha 0 glows at night. The parts come from special_props.py's Kit.

Design numbers are in Unity's axes (x right, y up, z forward, metres).

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/ferris_wheel.py -- --fbx Assets/Game/Art/Props --blend art/props/ferris_wheel.blend
"""
import importlib.util
import math
import os
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
_spec = importlib.util.spec_from_file_location("special_props", os.path.join(HERE, "special_props.py"))
kit = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(kit)
U = kit.U

SCENE = "FerrisWheel"
AXLE = 24.0
RADIUS = 18.0
RIM_X = 1.3

LILAC = "B58AFF"
LILAC_PALE = "D8C9F5"
PINK = "FF9EC4"
CREAM = "FFF8EC"
LIGHT = "FFE58A"
CABINS = ["FF8A7A", "8AA8FF", "F2C14E", "7FC8A8", "C38AFF", "FF9EC4"]


def ring(k, x, radius, thickness, code, segments, glow=False):
    """A ring in the wheel's plane (y, z) at x, made of straight tubes."""
    for i in range(segments):
        a0 = 2.0 * math.pi * i / segments
        a1 = 2.0 * math.pi * (i + 1) / segments
        p0 = (x, radius * math.sin(a0), radius * math.cos(a0))
        p1 = (x, radius * math.sin(a1), radius * math.cos(a1))
        k.cylinder(p0, p1, thickness, code, segments=8, glow=glow)


def stand(scene, offset):
    k = kit.Kit()
    k.box((0.0, 0.45, 0.0), (9.0, 0.9, 25.0), LILAC_PALE, bevel=0.3)
    k.box((0.0, 1.05, 0.0), (6.0, 0.3, 21.0), "FFFFFF", bevel=0.12)
    for x in (-2.7, 2.7):
        for z in (-10.5, 10.5):
            k.cylinder((x, 0.9, z), (x, AXLE, 0.0), 0.6, LILAC, segments=12)
        k.cylinder((x, 9.0, -6.6), (x, 9.0, 6.6), 0.4, LILAC, segments=10)
        k.cylinder((x, 16.0, -3.6), (x, 16.0, 3.6), 0.35, LILAC, segments=10)
        k.sphere((x, AXLE, 0.0), (1.0, 1.0, 1.0), PINK, segments=14, rings=8)
    k.cylinder((-3.4, AXLE, 0.0), (3.4, AXLE, 0.0), 0.55, CREAM, segments=12)
    # A little ticket booth at the foot of the stand.
    k.box((3.6, 1.9, 9.5), (1.8, 1.9, 1.8), CREAM, bevel=0.2)
    k.box((3.6, 3.0, 9.5), (2.2, 0.35, 2.2), PINK, bevel=0.12)
    k.box((3.6, 2.0, 10.42), (1.1, 0.7, 0.05), "9FD8FF", glow=True)
    return k.finish("FerrisStand", scene, offset)


def wheel(scene, offset):
    k = kit.Kit()
    # The hub and its star of spokes, each side.
    k.cylinder((-RIM_X - 0.5, 0.0, 0.0), (RIM_X + 0.5, 0.0, 0.0), 1.5, PINK, segments=18)
    k.sphere((RIM_X + 0.6, 0.0, 0.0), (0.4, 0.9, 0.9), LIGHT, segments=12, rings=8, glow=True)
    k.sphere((-RIM_X - 0.6, 0.0, 0.0), (0.4, 0.9, 0.9), LIGHT, segments=12, rings=8, glow=True)
    spokes = 16
    for side in (-RIM_X, RIM_X):
        for i in range(spokes):
            a = 2.0 * math.pi * i / spokes
            k.cylinder((side, 1.2 * math.sin(a), 1.2 * math.cos(a)), (side, RADIUS * math.sin(a), RADIUS * math.cos(a)), 0.32, CREAM, segments=6)
        ring(k, side, RADIUS, 0.75, PINK, 40)
        ring(k, side, RADIUS * 0.55, 0.35, CREAM, 24)
        # Little lights round the rim, on the outer side.
        for i in range(24):
            a = 2.0 * math.pi * (i + 0.5) / 24
            k.sphere((side * 1.45, (RADIUS + 0.1) * math.sin(a), (RADIUS + 0.1) * math.cos(a)), (0.45, 0.45, 0.45), LIGHT, segments=8, rings=5, glow=True)
    # Cross ties between the rims.
    for i in range(spokes):
        a = 2.0 * math.pi * i / spokes
        k.cylinder((-RIM_X, RADIUS * math.sin(a), RADIUS * math.cos(a)), (RIM_X, RADIUS * math.sin(a), RADIUS * math.cos(a)), 0.4, PINK, segments=6)
    # Twelve cabins round the rim, between the rims, each with a white window band and a dome roof.
    cabins = 12
    for i in range(cabins):
        a = 2.0 * math.pi * i / cabins
        r = RADIUS + 0.6
        cy, cz = r * math.sin(a), r * math.cos(a)
        code = CABINS[i % len(CABINS)]
        k.box((0.0, cy, cz), (3.0, 2.9, 3.0), code, bevel=0.6)
        k.box((0.0, cy + 0.35, cz), (3.06, 0.8, 3.06), "FFFFFF", bevel=0.18, glow=True)
        k.sphere((0.0, cy + 1.5, cz), (1.2, 0.6, 1.2), code, segments=12, rings=6)
    return k.finish("FerrisWheel", scene, offset)


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    stand_obj = stand(scene, U(0.0, 0.0, 0.0))
    wheel_obj = wheel(scene, U(0.0, AXLE, 0.0))
    return scene, {"FerrisStand": [stand_obj], "FerrisWheel": [wheel_obj]}


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = {args[i]: args[i + 1] for i in range(0, len(args) - 1, 2)}
    scene, props = build()
    repo = os.path.dirname(os.path.dirname(HERE))
    folder = options.get("--fbx")
    if folder:
        folder = folder if os.path.isabs(folder) else os.path.join(repo, folder)
        for name, objects in props.items():
            kit.export(scene, name, objects, folder)
    blend = options.get("--blend")
    if blend:
        blend = blend if os.path.isabs(blend) else os.path.join(repo, blend)
        os.makedirs(os.path.dirname(blend), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend, copy=True)
        print("saved " + blend)


if __name__ == "__main__":
    main(sys.argv)
