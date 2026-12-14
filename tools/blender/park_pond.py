"""A park's pond (story 128): round, with a bank of stones, lily pads and reeds, and water that the game moves.

Two objects in one file, ParkPond.fbx:
- ParkPond: the bank, its stones, the lily pads with two flowers, the reeds. It does not move; the game merges it
  into the city's dressing like the trees.
- ParkPondWater: the water inside the bank, a deeper blue in its middle. The game draws it with its own shader
  (Assets/Game/Shaders/PondWater.shader), which sends slow rings across it.

No two faces of different colours lie in one plane or within 12 mm of each other (the game's search for surfaces
that would flicker, scenario "zfight"): the water's two blues are one flat top cut in two, the lily pads float
3 cm over it, and the reeds start inside the water, not on its bottom.

Both are one mesh each with vertex colours, made with the kit of special_props.py: no textures, a colour with
alpha 0 glows at night.

Design numbers are in Unity's axes (x right, y up, z forward, metres). The pivot is where the game puts a pond:
the middle of its park, 4 cm above the park's ground (CityDressingPlan.PondHeight). OUTER is the game's
CityDressingShapes.PondOuterRadius: trees stand outside it.

Run in a live Blender through the MCP (run this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/park_pond.py -- --fbx Assets/Game/Art/Props --blend art/props/park_pond.blend
Options after "--":
    --fbx <dir>      writes <dir>/ParkPond.fbx
    --blend <path>   saves the .blend
"""
import math
import os
import random
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from snacks import SnackKit  # noqa: E402
from special_props import U, export  # noqa: E402

SCENE = "ParkPond"

# The park's ground under the pivot, the stones' outer edge, the water's edge and the water's height.
GROUND = -0.04
OUTER = 4.8
SHORE = 4.05
WATER = 0.13

# How far out the water's sheet reaches: under the bank everywhere, however its edge wanders, and never out of it.
WATER_REACH = 4.35

# The deeper blue: this share of the water's width, its edge wandering this much. The lily pads float this far up.
DEEP_SHARE = 0.62
DEEP_WANDER = 0.14
PAD_FLOAT = 0.03

# The reeds start this far up: inside the water, clear of its bottom.
REED_FOOT = 0.05

BANK = "D8D0C4"
STONES = ["CFC8C0", "BDB5AC", "E4DED5", "B3ABA3"]
WATER_EDGE = "9BDDF6"
WATER_DEEP = "6CC4EE"
PAD = "6CCB6B"
PAD_LIGHT = "8EDB6B"
FLOWER = "FF8FC4"
FLOWER_HEART = "FFD34D"
REED = "5DB85C"
REED_HEAD = "8A5A44"


class PondKit(SnackKit):
    """The toy kit, with a lily pad."""

    def pad(self, centre, radius, code, notch_at, thick=0.04, segments=12, notch=44.0):
        """A lily pad lying flat: a round leaf with a wedge cut out of it, towards `notch_at` degrees."""
        cx, cy, cz = centre
        top, bottom = [], []
        # The wedge's point is the leaf's middle; the rim runs round from one side of the wedge to the other.
        points = [(0.0, 0.0)]
        for s in range(segments + 1):
            angle = math.radians(notch_at + notch * 0.5 + (360.0 - notch) * s / segments)
            points.append((math.cos(angle) * radius, math.sin(angle) * radius))
        for x, z in points:
            top.append(self.bm.verts.new(U(cx + x, cy + thick, cz + z)))
            bottom.append(self.bm.verts.new(U(cx + x, cy, cz + z)))
        faces = [self.bm.faces.new(top), self.bm.faces.new(list(reversed(bottom)))]
        count = len(points)
        for k in range(count):
            j = (k + 1) % count
            faces.append(self.bm.faces.new((top[k], bottom[k], bottom[j], top[j])))
        self._paint(faces, code, False, False)

    def pool(self, radius, inner, height, code, inner_code, segments=40):
        """A low round body of water: its flat top is one colour round the edge and another in the middle, cut
        along a line that wanders. One closed shape, so its faces can be turned outwards."""
        def ring(r, y, wander=0.0):
            points = []
            for s in range(segments):
                angle = 2.0 * math.pi * s / segments
                reach = r + wander * math.sin(angle * 3.0 + 1.0)
                points.append(self.bm.verts.new(U(math.cos(angle) * reach, y, math.sin(angle) * reach)))
            return points

        bottom, top, middle = ring(radius, 0.0), ring(radius, height), ring(inner, height, DEEP_WANDER)
        edge = [self.bm.faces.new(list(reversed(bottom)))]
        for s in range(segments):
            t = (s + 1) % segments
            edge.append(self.bm.faces.new((bottom[s], bottom[t], top[t], top[s])))
            edge.append(self.bm.faces.new((top[s], top[t], middle[t], middle[s])))
        self._paint(edge, code, False, False)
        self._paint([self.bm.faces.new(middle)], inner_code, False, False)


def bank(scene, offset):
    """What does not move: the bank and its stones, the lily pads, the reeds."""
    k = PondKit()
    rng = random.Random(128)

    # The bank: up from the ground outside, over, and down under the water inside. Its edge wanders a little.
    wander = lambda angle, index: (0.07 * math.sin(angle * 5.0 + 0.6) + 0.05 * math.sin(angle * 9.0), 0.0)
    profile = [(OUTER - 0.12, GROUND), (OUTER - 0.2, 0.14), (OUTER - 0.42, 0.24), (SHORE + 0.12, 0.23), (SHORE - 0.08, 0.0)]
    k.lathe((0.0, 0.0, 0.0), profile, BANK, segments=40, wobble=wander, caps=False)

    # Stones along the top of the bank, no two alike, none past the outer edge.
    count = 21
    for n in range(count):
        angle = 2.0 * math.pi * (n + rng.uniform(-0.18, 0.18)) / count
        wide = rng.uniform(0.44, 0.62)
        tall = rng.uniform(0.26, 0.4)
        ring = min(SHORE + 0.34 + rng.uniform(-0.06, 0.1), OUTER - wide - 0.02)
        k.sphere((math.cos(angle) * ring, 0.2 + tall * 0.35, math.sin(angle) * ring), (wide, tall, wide * rng.uniform(0.82, 1.0)),
                 STONES[(n * 3 + rng.randrange(2)) % len(STONES)], segments=8, rings=5)

    # Lily pads on the water, their cut edges turned every way; two carry a flower.
    pads = [(-1.7, 1.5, 0.78, 200.0, True), (0.6, 2.4, 0.56, 80.0, False), (2.1, 0.7, 0.7, 320.0, False), (1.5, -1.9, 0.82, 20.0, True),
            (-0.5, -2.5, 0.52, 140.0, False), (-2.5, -0.7, 0.6, 260.0, False), (0.2, 0.2, 0.46, 350.0, False)]
    for n, (x, z, radius, notch_at, flower) in enumerate(pads):
        k.pad((x, WATER + PAD_FLOAT, z), radius, PAD if n % 2 == 0 else PAD_LIGHT, notch_at)
        if flower:
            for petal in range(6):
                turn = 2.0 * math.pi * petal / 6.0
                k.sphere((x + math.cos(turn) * 0.16, WATER + PAD_FLOAT + 0.11, z + math.sin(turn) * 0.16), (0.15, 0.09, 0.15), FLOWER, segments=8, rings=5)
            k.sphere((x, WATER + PAD_FLOAT + 0.18, z), (0.1, 0.1, 0.1), FLOWER_HEART, segments=8, rings=5, glow=True)

    # Two clumps of reeds inside the bank.
    for cx, cz in ((-2.9, 2.3), (3.0, -1.6)):
        for n in range(4):
            x = cx + rng.uniform(-0.3, 0.3)
            z = cz + rng.uniform(-0.3, 0.3)
            height = rng.uniform(1.0, 1.7)
            lean = rng.uniform(-0.12, 0.12)
            k.cylinder((x, REED_FOOT, z), (x + lean, height, z + lean * 0.5), 0.045, REED, segments=6)
            if n % 2 == 0:
                k.cylinder((x + lean * 0.86, height * 0.84, z + lean * 0.43), (x + lean * 1.04, height * 1.06, z + lean * 0.52), 0.1, REED_HEAD, segments=8)
    return k.finish("ParkPond", scene, offset)


def water(scene, offset):
    """The water: a round sheet reaching under the bank, a deeper blue in its middle."""
    k = PondKit()
    k.pool(WATER_REACH, SHORE * DEEP_SHARE, WATER, WATER_EDGE, WATER_DEEP)
    return k.finish("ParkPondWater", scene, offset)


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    return scene, [bank(scene, U(0.0, 0.0, 0.0)), water(scene, U(0.0, 0.0, 0.0))]


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = {args[i]: args[i + 1] for i in range(0, len(args) - 1, 2)}
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    scene, objects = build()
    folder = options.get("--fbx")
    if folder:
        export(scene, "ParkPond", objects, folder if os.path.isabs(folder) else os.path.join(root, folder))
    blend = options.get("--blend")
    if blend:
        blend = blend if os.path.isabs(blend) else os.path.join(root, blend)
        os.makedirs(os.path.dirname(blend), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend, copy=True)
        print("saved " + blend)


if __name__ == "__main__":
    main(sys.argv)
