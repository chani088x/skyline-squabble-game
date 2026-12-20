"""The news broadcast's props (story 132): the frame of a tower's big screen, and the camera pod under the helicopter.

Two objects in one file, Broadcast.fbx:
- BroadcastFrame: the casing of a 16:9 screen hung on a tower's wall. Four bars round an opening SCREEN_WIDE by
  SCREEN_HIGH, a dark plate behind it, and a red lamp that glows at night. The picture itself is not here: the game
  lays one flat sheet with the helicopter's view inside the opening, FACE_DEPTH out from the wall side
  (NewsBroadcast.ScreenWide, ScreenHigh and FaceDepth in the game are these numbers).
- BroadcastPod: the camera ball under the helicopter's nose, its lens along +z, turned by the game to look at the
  fight. Its pivot is the ball's middle.

The helicopter itself is not made here: it is antonmoek's "Low Poly Helicopter" (CC Attribution), kept unchanged
in Assets/ThirdParty/Antonmoek/LowPolyHelicopter and prepared by the game's build (NewsHelicopterModel.cs).

No two faces of different colours lie in one plane or within 12 mm of each other (the game's search for surfaces
that would flicker, scenario "zfight"): the plate starts 2 cm in front of the bars' backs and ends inside them.

Both are one mesh each with vertex colours, made with the kit of special_props.py: no textures, a colour with
alpha 0 glows at night.

Design numbers are in Unity's axes (x right, y up, z forward, metres). The frame's pivot is the middle of its
opening, on the side that goes to the wall; it reaches out along +z, towards whoever looks at it.

Run in a live Blender through the MCP (run this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/broadcast.py -- --fbx Assets/Game/Art/Props --blend art/props/broadcast.blend
Options after "--":
    --fbx <dir>      writes <dir>/Broadcast.fbx
    --blend <path>   saves the .blend
"""
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from special_props import Kit, U, export  # noqa: E402

SCENE = "Broadcast"

# The opening the picture shows in: 16 to 9.
SCREEN_WIDE = 11.0
SCREEN_HIGH = 6.1875

# The bars round it: how wide each is across, and how far they reach out from the wall side.
BAR = 0.5
DEPTH = 0.7

# The plate behind the picture: from here to here out from the wall side, and this far under the bars each way.
PLATE_BACK = 0.02
PLATE_FRONT = 0.3
PLATE_UNDER = 0.3

# Where the game lays the picture: in front of the plate, well inside the bars.
FACE_DEPTH = 0.34

CASING = "3A3355"
PLATE = "1F1B33"
LAMP = "F25C5C"

POD_RADIUS = 0.7
POD = "F4F1EA"
LENS = "3A3355"
GLASS = "6CC4EE"


def frame(scene, offset):
    """The screen's casing: four bars, the plate behind the picture, a lamp on the top bar."""
    k = Kit()
    wide = SCREEN_WIDE + (2.0 * BAR)
    middle = DEPTH * 0.5
    for side in (-1.0, 1.0):
        k.box((0.0, side * (SCREEN_HIGH + BAR) * 0.5, middle), (wide, BAR, DEPTH), CASING, bevel=0.1)
        k.box((side * (SCREEN_WIDE + BAR) * 0.5, 0.0, middle), (BAR, SCREEN_HIGH, DEPTH), CASING, bevel=0.1)
    k.box((0.0, 0.0, (PLATE_BACK + PLATE_FRONT) * 0.5), (SCREEN_WIDE + (2.0 * PLATE_UNDER), SCREEN_HIGH + (2.0 * PLATE_UNDER), PLATE_FRONT - PLATE_BACK), PLATE)
    k.sphere(((SCREEN_WIDE * -0.5) + 0.35, (SCREEN_HIGH + BAR) * 0.5, DEPTH + 0.05), (0.17, 0.17, 0.17), LAMP, segments=10, rings=6, glow=True)
    return k.finish("BroadcastFrame", scene, offset)


def pod(scene, offset):
    """The camera ball: a ball, a lens barrel along +z with its glass, and a small red lamp."""
    k = Kit()
    k.sphere((0.0, 0.0, 0.0), (POD_RADIUS, POD_RADIUS, POD_RADIUS), POD, segments=16, rings=10)
    k.cylinder((0.0, 0.0, POD_RADIUS * 0.55), (0.0, 0.0, POD_RADIUS * 1.25), POD_RADIUS * 0.46, LENS, segments=14)
    k.cylinder((0.0, 0.0, POD_RADIUS * 1.25), (0.0, 0.0, POD_RADIUS * 1.3), POD_RADIUS * 0.32, GLASS, segments=14)
    k.sphere((POD_RADIUS * 0.5, POD_RADIUS * 0.62, POD_RADIUS * 0.5), (0.1, 0.1, 0.1), LAMP, segments=8, rings=5, glow=True)
    return k.finish("BroadcastPod", scene, offset)


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    return scene, [frame(scene, U(0.0, 0.0, 0.0)), pod(scene, U(9.0, 0.0, 0.0))]


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = {args[i]: args[i + 1] for i in range(0, len(args) - 1, 2)}
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    scene, objects = build()
    folder = options.get("--fbx")
    if folder:
        export(scene, "Broadcast", objects, folder if os.path.isabs(folder) else os.path.join(root, folder))
    blend = options.get("--blend")
    if blend:
        blend = blend if os.path.isabs(blend) else os.path.join(root, blend)
        os.makedirs(os.path.dirname(blend), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend, copy=True)
        print("saved " + blend)


if __name__ == "__main__":
    main(sys.argv)
