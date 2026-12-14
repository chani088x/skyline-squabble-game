"""The city's liftable buildings (S11l, story 092), modelled in Blender since the city left code-made meshes
(2026-12-03, "모든 3d 에셋 제작은 blender mcp를 활용하여 제작할 것이다", "기존 도시도 포함").

Three weight classes with three looks each, the same looks the code drew before (BuildingArt), now as soft toy
blocks: bevelled walls and roofs (the small parts stay plain, to keep the triangles down), windows set out from the wall, a door, striped awnings that slope. Each building
has a far-away model without windows, doors and awnings, with plain boxes for the rest.

    Building_<Size>_<Variant>        e.g. Building_Small_0, Building_Large_2
    Building_<Size>_<Variant>_LOD1   the far-away model

The rules collide with GameConfig's boxes (small 6 x 6 m, 6.5 m high; middle 8 x 8, 13; large 10 x 10, 24); the
models stand inside them as the code-made ones did (the roof tank and the mast stick out a little, as before).
The pivot is on the ground at the footprint's centre, the front faces +z.

One mesh each with vertex colours (sRGB) for the toon shader. The walls are near white: the game tints each building
with its own colour. A colour with alpha 0 glows at night (the lit windows).

Design numbers are in Unity's axes (x right, y up, z forward, metres); U() turns them into Blender's. The parts
kit (Kit, U, export) is special_props.py's.

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/city_buildings.py -- --fbx Assets/Game/Art/Props --blend art/city/city_buildings.blend
Options after "--":
    --fbx <dir>        writes <dir>/CityBuildings.fbx holding all eighteen
    --blend <path>     saves the .blend
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from special_props import Kit, U, export  # noqa: E402

SCENE = "CityBuildings"
FILE = "CityBuildings"
SIZES = ("Small", "Medium", "Large")
VARIANTS = 3

WALL = "FFF8EC"
WINDOW = "5D86B8"
WINDOW_LIT = "FFE08A"
DOOR = "A9744F"
DOOR_STEP = "D9D6E0"
ROOF_RED = "FF8A7A"
ROOF_BLUE = "8AA8FF"
ROOF_PURPLE = "B58AFF"
METAL = "8088A8"
CHIMNEY = "C97A62"
SIGN = "FFD66B"
MAST_BALL = "FF6F91"
AWNING_WHITE = "FFFFFF"

# How far a window and a door stand out of the wall, and the softness of the big parts.
PANEL_DEPTH = 0.12
WALL_BEVEL = 0.18
ROOF_BEVEL = 0.12

# Every third window is lit at night, as before.
LIT_EVERY = 3


class Building:
    """One building's parts; simple=True leaves out the windows, doors and awnings and the bevels (far away)."""

    def __init__(self, simple):
        self.kit = Kit()
        self.simple = simple
        self._windows = 0

    def body(self, centre, size, code=WALL, bevel=WALL_BEVEL):
        self.kit.box(centre, size, code, bevel=0.0 if self.simple else bevel)

    def slab(self, centre, size, code):
        self.kit.box(centre, size, code, bevel=0.0 if self.simple else ROOF_BEVEL)

    def detail(self, centre, size, code):
        """A small part kept far away too (a chimney, a sign). Plain: a bevel on something this small costs more
        triangles than it shows."""
        self.kit.box(centre, size, code)

    def cylinder(self, base, radius, height, code, segments=14):
        self.kit.cylinder(base, (base[0], base[1] + height, base[2]), radius, code, segments=8 if self.simple else segments)

    def sphere(self, centre, radius, code):
        self.kit.sphere(centre, (radius, radius, radius), code, segments=8 if self.simple else 12, rings=6 if self.simple else 8)

    def pyramid(self, base_centre, half, height, code):
        """A square hip roof: its base `half` wide each way from the centre, its peak `height` above."""
        bm = self.kit.bm
        x, y, z = base_centre
        corners = [bm.verts.new(U(x + sx * half, y, z + sz * half)) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        peak = bm.verts.new(U(x, y + height, z))
        faces = [bm.faces.new((corners[i], corners[(i + 1) % 4], peak)) for i in range(4)]
        faces.append(bm.faces.new(list(reversed(corners))))
        self.kit._paint(faces, code, False, False)

    def door(self, body):
        """A door in the middle of the front, with a little step. Neither has a face against the wall nor one on
        the ground: the door's and the step's backs would lie in one plane, two colours facing the same way."""
        if self.simple:
            return
        front = body[2] * 0.5
        hidden = ((0.0, 0.0, -1.0), (0.0, -1.0, 0.0))
        self.open_box((0.0, 1.05, front + PANEL_DEPTH * 0.5), (1.3, 2.1, PANEL_DEPTH), hidden, DOOR, False)
        self.open_box((0.0, 0.08, front + 0.3), (1.8, 0.16, 0.6), hidden, DOOR_STEP, False)

    def shop_window(self, centre, width, height):
        """The wide glass front of a shop."""
        if self.simple:
            return
        self.kit.box(centre, (width, height, PANEL_DEPTH), WINDOW)

    def awning(self, width, height, front_z):
        """Red and white stripes sloping out from the wall over the shop front."""
        if self.simple:
            return
        stripes = 6
        depth, slope = 1.1, math.radians(22.0)
        for i in range(stripes):
            x = (-width * 0.5) + ((i + 0.5) * (width / stripes))
            code = ROOF_RED if i % 2 == 0 else AWNING_WHITE
            # A thin slab hinged on the wall, tipped down towards the street.
            centre = (x, height - math.sin(slope) * depth * 0.5, front_z + math.cos(slope) * depth * 0.5)
            # Blender's y is the game's -z: a turn about x by +slope lowers the end out over the street.
            matrix = (Matrix.Translation(U(*centre)) @ Matrix.Rotation(slope, 4, "X")
                      @ Matrix.Diagonal((width / stripes, depth, 0.14, 1.0)))
            verts = bmesh.ops.create_cube(self.kit.bm, size=1.0, matrix=matrix)["verts"]
            self.kit._paint(self.kit._faces_of(verts), code, False, False)

    def windows(self, body, start, rows, columns, width, height, spacing):
        """Rows of windows round all four walls of a body (width, height, depth), from `start` up."""
        if self.simple:
            return
        half_x, half_z = body[0] * 0.5, body[2] * 0.5
        step = body[0] / (columns + 0.4)
        for row in range(rows):
            y = start + row * spacing
            for column in range(columns):
                along = (column - (columns - 1) * 0.5) * step
                lit = self._windows % LIT_EVERY == 1
                self._windows += 1
                code = WINDOW_LIT if lit else WINDOW
                d = PANEL_DEPTH
                self.pane((along, y, half_z + d * 0.5), (width, height, d), (0.0, 0.0, 1.0), code, lit)
                self.pane((along, y, -half_z - d * 0.5), (width, height, d), (0.0, 0.0, -1.0), code, lit)
                self.pane((half_x + d * 0.5, y, along), (d, height, width), (1.0, 0.0, 0.0), code, lit)
                self.pane((-half_x - d * 0.5, y, along), (d, height, width), (-1.0, 0.0, 0.0), code, lit)

    def pane(self, centre, size, outward, code, glow):
        """A window: a shallow box out of the wall, without the face against the wall (nobody sees it)."""
        self.open_box(centre, size, ((-outward[0], -outward[1], -outward[2]),), code, glow)

    def open_box(self, centre, size, hidden, code, glow):
        """A plain box without the faces on the sides given (Unity directions), which nobody sees."""
        sx, sy, sz = size
        matrix = Matrix.Translation(U(*centre)) @ Matrix.Diagonal((sx, sz, sy, 1.0))
        verts = bmesh.ops.create_cube(self.kit.bm, size=1.0, matrix=matrix)["verts"]
        faces = self.kit._faces_of(verts)
        # A face on a hidden side is one whose middle lies that way from the box's middle.
        middle = U(*centre)
        gone = [face for face in faces if any((face.calc_center_median() - middle).dot(U(*side)) > 1e-4 for side in hidden)]
        self.kit._paint([face for face in faces if face not in gone], code, glow, False)
        bmesh.ops.delete(self.kit.bm, geom=gone, context="FACES_ONLY")


def small(b, variant):
    if variant == 0:
        body = (5.4, 3.8, 5.4)
        b.body((0.0, 1.9, 0.0), body)
        b.pyramid((0.0, 3.8, 0.0), 3.3, 2.4, ROOF_RED)
        b.detail((1.6, 5.1, 0.3), (0.6, 1.5, 0.6), CHIMNEY)
        b.door(body)
        b.windows(body, 2.3, 1, 2, 0.95, 0.95, 2.0)
    elif variant == 1:
        body = (5.6, 4.6, 5.6)
        b.body((0.0, 2.3, 0.0), body)
        b.slab((0.0, 4.8, 0.0), (6.0, 0.4, 6.0), ROOF_BLUE)
        b.detail((0.0, 5.6, 1.2), (3.6, 1.1, 0.25), SIGN)
        b.awning(5.6, 2.9, 2.8)
        b.shop_window((0.0, 1.25, 2.8 + PANEL_DEPTH * 0.5), 4.4, 1.9)
    else:
        body = (5.2, 5.2, 5.2)
        b.body((0.0, 2.6, 0.0), body)
        b.pyramid((0.0, 5.2, 0.0), 3.1, 1.3, ROOF_BLUE)
        b.door(body)
        b.windows(body, 1.6, 2, 2, 0.9, 1.0, 2.1)


def medium(b, variant):
    if variant == 0:
        body = (7.4, 12.0, 7.4)
        b.body((0.0, 6.0, 0.0), body)
        b.slab((0.0, 12.2, 0.0), (7.9, 0.5, 7.9), ROOF_BLUE)
        b.cylinder((1.8, 12.45, -1.5), 0.9, 1.5, METAL)
        b.door(body)
        b.windows(body, 3.0, 4, 3, 1.1, 1.4, 2.4)
    elif variant == 1:
        body = (7.6, 11.0, 7.6)
        b.body((0.0, 5.5, 0.0), body)
        b.slab((0.0, 11.2, 0.0), (8.0, 0.5, 8.0), ROOF_RED)
        b.awning(7.6, 3.2, 3.8)
        b.shop_window((0.0, 1.4, 3.8 + PANEL_DEPTH * 0.5), 6.4, 2.2)
        b.detail((0.0, 12.3, 0.8), (4.6, 1.7, 0.25), SIGN)
        b.windows(body, 5.0, 3, 3, 1.2, 1.3, 2.1)
    else:
        body = (7.0, 9.0, 7.0)
        b.body((0.0, 4.5, 0.0), body)
        b.body((0.0, 11.0, 0.0), (5.0, 4.0, 5.0))
        b.slab((0.0, 13.2, 0.0), (5.5, 0.4, 5.5), ROOF_PURPLE)
        b.door(body)
        b.windows(body, 2.8, 3, 3, 1.0, 1.3, 2.2)
        b.windows((5.0, 13.0, 5.0), 10.2, 1, 2, 1.0, 1.3, 2.2)


def large(b, variant):
    if variant == 0:
        body = (9.4, 22.0, 9.4)
        b.body((0.0, 11.0, 0.0), body)
        b.slab((0.0, 22.3, 0.0), (10.0, 0.6, 10.0), ROOF_PURPLE)
        b.body((0.0, 23.2, 0.0), (5.0, 1.4, 5.0))
        b.door(body)
        b.windows(body, 3.4, 8, 4, 1.2, 1.5, 2.3)
    elif variant == 1:
        low = (9.6, 15.0, 9.6)
        b.body((0.0, 7.5, 0.0), low)
        b.body((0.0, 19.5, 0.0), (7.0, 9.0, 7.0))
        b.slab((0.0, 24.2, 0.0), (7.6, 0.5, 7.6), ROOF_BLUE)
        b.door(low)
        b.windows(low, 3.2, 5, 4, 1.2, 1.4, 2.4)
        b.windows((7.0, 24.0, 7.0), 16.2, 3, 3, 1.1, 1.4, 2.5)
    else:
        body = (9.0, 20.0, 9.0)
        b.body((0.0, 10.0, 0.0), body)
        b.slab((0.0, 20.3, 0.0), (9.6, 0.6, 9.6), ROOF_RED)
        b.cylinder((0.0, 20.6, 0.0), 0.16, 3.8, METAL, segments=8)
        b.sphere((0.0, 24.6, 0.0), 0.4, MAST_BALL)
        b.door(body)
        b.windows(body, 3.2, 7, 3, 1.4, 1.5, 2.4)


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    makers = {"Small": small, "Medium": medium, "Large": large}
    objects = []
    for row, size in enumerate(SIZES):
        for variant in range(VARIANTS):
            for simple in (False, True):
                b = Building(simple)
                makers[size](b, variant)
                name = "Building_%s_%d%s" % (size, variant, "_LOD1" if simple else "")
                # Laid out to be looked at: sizes along x, looks along z, the far-away model behind.
                offset = U(row * 16.0, 0.0, variant * 16.0 + (40.0 if simple else 0.0))
                objects.append(b.kit.finish(name, scene, offset))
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
