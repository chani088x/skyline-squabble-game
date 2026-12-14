"""The city's street pieces (story 092 step 3), modelled in Blender since the city left code-made meshes
(2026-12-03, "모든 3d 에셋 제작은 blender mcp를 활용하여 제작할 것이다", "기존 도시도 포함").

    Street_Car        the driving traffic's toy car: a rounded body and cabin, windows all round, four wheels
                      with hub caps, bumpers, head lamps that glow at night in front (+z) and red tail lamps behind.
                      The body is pure white: each car's material tints it (CityDressingShapes.CarColors). It keeps
                      inside the car's collider (1.6 x 1.3 x 3.1 m). The parked cars of the team's
                      CityDressing.prefab keep the old code-made shape (CityDressingShapes.Car), not replaced here.
    Street_Container  one shipping container of a harbour stack, as big as one place in it (4.52 x 2.54 x 4.8 m):
                      a framed box, ribbed on its sides and its back end, two doors with locking bars on its front
                      end (+z). The walls are pure white: the game paints each container one of the stack colours.
    Street_Fountain   the plaza's fountain, inside its 5 m blocker: a round basin of water with a pink rim, a stem
                      with two bowls whose water falls over their edges, a jet on top.

The pivot is on the ground at the middle. One mesh each with vertex colours (sRGB) for the toon shader; a colour
with alpha 0 glows at night (the car's lamps).

Design numbers are in Unity's axes (x right, y up, z forward, metres); U() turns them into Blender's. The parts kit
(Kit, U, export) is special_props.py's.

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/city_street.py -- --fbx Assets/Game/Art/Props --blend art/city/city_street.blend
Options after "--":
    --fbx <dir>        writes <dir>/CityStreet.fbx holding all three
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

SCENE = "CityStreet"
FILE = "CityStreet"

WHITE = "FFFFFF"
GLASS = "5D86B8"
WHEEL = "3A3F52"
HUB = "C9CCD8"
BUMPER = "C9CCD8"
HEAD_LAMP = "FFF4C2"
TAIL_LAMP = "FF5A6E"
METAL = "7A8099"
BASIN = "D9DCE8"
RIM = "F7B6CB"
WATER = "7CCBF2"
FALLING_WATER = "A8E0FA"
BEAD = "C9B6FF"

# The car (TrafficSystem's collider: 1.6 wide, 1.3 high from 0.05, 3.1 long).
CAR_WIDTH = 1.5
CAR_LENGTH = 3.0
WHEEL_RADIUS = 0.28
WHEEL_X = 0.68
WHEEL_Z = 0.95
# How far a window, a lamp or a hub cap stands off the surface under it: further than the 12 mm in which two
# surfaces facing the same way flicker against each other at a distance (the z-fight check, story 036).
PLATE_GAP = 0.02

# One place in a container stack (CityRuntime.AddContainers: a third of 14 m less 0.15, a 2.6 m layer less 0.06,
# the stack's 4.8 m depth).
CONTAINER = (4.52, 2.54, 4.8)
FRAME = 0.16

# The fountain (its blocker reaches 5 m from the middle).
BASIN_OUT = 4.85
RIM_OUT = 5.0
SEGMENTS = 32


def ring(kit, bottom, top, inner, outer, code, segments=SEGMENTS):
    """A hollow round wall from bottom to top, between two radii, about the y axis (Unity)."""
    bm = kit.bm
    rows = []
    for y, radius in ((bottom, outer), (top, outer), (top, inner), (bottom, inner)):
        rows.append([bm.verts.new(U(math.cos(a) * radius, y, math.sin(a) * radius))
                     for a in (2.0 * math.pi * k / segments for k in range(segments))])
    faces = []
    for r in range(4):
        a, b = rows[r], rows[(r + 1) % 4]
        for k in range(segments):
            j = (k + 1) % segments
            faces.append(bm.faces.new((a[k], a[j], b[j], b[k])))
    kit._paint(faces, code, False, True)
    # The flat top and bottom stay hard against the round sides.
    for face in faces:
        ys = {round(v.co.z, 4) for v in face.verts}
        if len(ys) == 1:
            face.smooth = False


def rounded_box(kit, centre, size, code, bevel):
    """Kit.box with a one-step bevel: round enough for a toy, half the triangles of the kit's two steps."""
    sx, sy, sz = size
    matrix = Matrix.Translation(U(*centre)) @ Matrix.Diagonal((sx, sz, sy, 1.0))
    verts = bmesh.ops.create_cube(kit.bm, size=1.0, matrix=matrix)["verts"]
    faces = kit._faces_of(verts)
    kit._paint(faces, code, False, True)
    edges = set()
    for face in faces:
        edges.update(face.edges)
    result = bmesh.ops.bevel(kit.bm, geom=list(edges) + list(verts), offset=bevel, offset_type="OFFSET",
                             segments=1, profile=0.5, affect="EDGES", clamp_overlap=True)
    kit._paint(set(result["faces"]) | kit._faces_of(result["verts"]), code, False, True)


def plate(kit, centre, width, height, outward, code, glow=False):
    """A flat quad just off a surface, facing `outward` ((x, z) Unity): a window or a lamp that costs two triangles."""
    ox, oz = outward
    ax, az = -oz, ox
    x, y, z = centre
    corners = [kit.bm.verts.new(U(x + ax * sx * width * 0.5, y + sy * height * 0.5, z + az * sx * width * 0.5))
               for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    kit._paint([kit.bm.faces.new(corners)], code, glow, False)


def disc(kit, centre, radius, segments, side, code):
    """A flat round face across x, facing the side's way: a wheel's hub cap."""
    x, y, z = centre
    ring = [kit.bm.verts.new(U(x, y + math.sin(a) * radius, z + math.cos(a) * radius))
            for a in (2.0 * math.pi * k / segments for k in range(segments))]
    kit._paint([kit.bm.faces.new(ring)], code, False, False)


def face_outwards(obj):
    """Turns every face standing on its own (a plate, a disc: Blender cannot tell their outside) away from the
    model's upright middle; the closed parts keep the outside Blender found for them."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    turned = 0
    for face in bm.faces:
        if not all(edge.is_boundary for edge in face.edges):
            continue
        normal, centre = face.normal, face.calc_center_median()
        if normal.x * centre.x + normal.y * centre.y < 0.0:
            face.normal_flip()
            turned += 1
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    return turned


def car(kit):
    # The body and the cabin, set back a little; both round-edged toys.
    rounded_box(kit, (0.0, 0.56, 0.0), (CAR_WIDTH, 0.56, CAR_LENGTH), WHITE, 0.16)
    cabin_z, cabin_length, cabin_width = -0.18, 1.6, 1.3
    rounded_box(kit, (0.0, 1.08, cabin_z), (cabin_width, 0.5, cabin_length), WHITE, 0.1)
    # Windows: windscreen, back window, one long pane each side.
    plate(kit, (0.0, 1.1, cabin_z + cabin_length * 0.5 + PLATE_GAP), 1.04, 0.28, (0.0, 1.0), GLASS)
    plate(kit, (0.0, 1.1, cabin_z - cabin_length * 0.5 - PLATE_GAP), 1.04, 0.28, (0.0, -1.0), GLASS)
    for side in (-1.0, 1.0):
        plate(kit, (side * (cabin_width * 0.5 + PLATE_GAP), 1.1, cabin_z), 1.3, 0.28, (side, 0.0), GLASS)
    # Wheels with hub caps.
    for x in (-WHEEL_X, WHEEL_X):
        side = 1.0 if x > 0.0 else -1.0
        for z in (-WHEEL_Z, WHEEL_Z):
            kit.cylinder((x - 0.1, WHEEL_RADIUS, z), (x + 0.1, WHEEL_RADIUS, z), WHEEL_RADIUS, WHEEL, segments=8)
            disc(kit, (x + side * (0.1 + PLATE_GAP), WHEEL_RADIUS, z), 0.13, 6, side, HUB)
    # Bumpers, head lamps in front (+z), tail lamps behind. A bumper's underside is kept PLATE_GAP above the body's:
    # two cars crossing at a junction put one car's bumper over the other's body.
    for end in (-1.0, 1.0):
        kit.box((0.0, 0.37, end * CAR_LENGTH * 0.5), (1.36, 0.14, 0.1), BUMPER)
        for x in (-0.5, 0.5):
            if end > 0.0:
                plate(kit, (x, 0.64, CAR_LENGTH * 0.5 + PLATE_GAP), 0.3, 0.14, (0.0, 1.0), HEAD_LAMP, glow=True)
            else:
                plate(kit, (x, 0.64, -CAR_LENGTH * 0.5 - PLATE_GAP), 0.28, 0.12, (0.0, -1.0), TAIL_LAMP, glow=True)


def container(kit):
    w, h, d = CONTAINER
    kit.box((0.0, h * 0.5, 0.0), (w - 0.12, h - 0.12, d - 0.2), WHITE)
    # The frame: a post at each corner, a rail along the top and the bottom of each end.
    for x in (-1.0, 1.0):
        for z in (-1.0, 1.0):
            kit.box((x * (w - FRAME) * 0.5, h * 0.5, z * (d - FRAME) * 0.5), (FRAME, h, FRAME), WHITE)
    for z in (-1.0, 1.0):
        for y in (0.07, h - 0.07):
            kit.box((0.0, y, z * (d - FRAME) * 0.5), (w - 2.0 * FRAME, 0.14, FRAME), WHITE)
    # The front end (+z): two doors, two locking bars on each.
    door_face = d * 0.5 - 0.1
    for side in (-1.0, 1.0):
        kit.box((side * (w * 0.25 - 0.03), h * 0.5, door_face + 0.03), (w * 0.5 - 0.26, h - 0.42, 0.06), WHITE)
        for bar in (-0.32, 0.32):
            kit.box((side * (w * 0.25 - 0.03) + bar, h * 0.5, door_face + 0.078), (0.06, h - 0.5, 0.04), METAL)
    # Ribs on the back end and the two long sides.
    back_face = -d * 0.5 + 0.1
    for x in (-1.2, 0.0, 1.2):
        kit.box((x, h * 0.5, back_face - 0.025), (0.16, h - 0.42, 0.05), WHITE)
    for side in (-1.0, 1.0):
        for z in (-1.4, 0.0, 1.4):
            kit.box((side * ((w - 0.12) * 0.5 + 0.025), h * 0.5, z), (0.05, h - 0.42, 0.16), WHITE)


def fountain(kit):
    # The basin: a low round wall with a pink rim and water inside, a row of beads on the rim.
    ring(kit, 0.0, 1.0, BASIN_OUT - 0.4, BASIN_OUT, BASIN)
    ring(kit, 1.0, 1.15, BASIN_OUT - 0.5, RIM_OUT, RIM)
    kit.cylinder((0.0, 0.0, 0.0), (0.0, 0.75, 0.0), BASIN_OUT - 0.38, WATER, segments=SEGMENTS)
    for k in range(8):
        a = 2.0 * math.pi * (k + 0.5) / 8
        kit.sphere((math.cos(a) * (RIM_OUT - 0.25), 1.25, math.sin(a) * (RIM_OUT - 0.25)), (0.2, 0.16, 0.2), BEAD, segments=8, rings=5)
    # The stem and the lower bowl, its water falling all round into the basin.
    kit.cylinder((0.0, 0.7, 0.0), (0.0, 1.3, 0.0), 1.2, BASIN, segments=16, radius_end=0.8)
    kit.cylinder((0.0, 1.3, 0.0), (0.0, 2.0, 0.0), 0.6, BASIN, segments=16)
    kit.cylinder((0.0, 2.0, 0.0), (0.0, 2.45, 0.0), 0.6, BASIN, segments=24, radius_end=2.3)
    kit.cylinder((0.0, 2.4, 0.0), (0.0, 2.5, 0.0), 2.12, WATER, segments=24)
    ring(kit, 2.4, 2.56, 2.1, 2.36, RIM, segments=24)
    kit.cylinder((0.0, 2.42, 0.0), (0.0, 0.6, 0.0), 2.26, FALLING_WATER, segments=24, radius_end=2.75)
    # The upper bowl, its water falling into the lower one, and the jet on top.
    kit.cylinder((0.0, 2.5, 0.0), (0.0, 3.3, 0.0), 0.32, BASIN, segments=12)
    kit.cylinder((0.0, 3.3, 0.0), (0.0, 3.6, 0.0), 0.3, BASIN, segments=16, radius_end=1.1)
    kit.cylinder((0.0, 3.56, 0.0), (0.0, 3.64, 0.0), 0.96, WATER, segments=16)
    ring(kit, 3.55, 3.68, 0.95, 1.16, RIM, segments=16)
    kit.cylinder((0.0, 3.58, 0.0), (0.0, 2.45, 0.0), 1.06, FALLING_WATER, segments=16, radius_end=1.42)
    kit.cylinder((0.0, 3.6, 0.0), (0.0, 4.6, 0.0), 0.16, FALLING_WATER, segments=8)
    kit.sphere((0.0, 4.7, 0.0), (0.46, 0.36, 0.46), FALLING_WATER, segments=12, rings=7)
    for k in range(4):
        a = 2.0 * math.pi * k / 4
        kit.sphere((math.cos(a) * 0.62, 4.35, math.sin(a) * 0.62), (0.14, 0.14, 0.14), FALLING_WATER, segments=6, rings=4)


def pieces():
    return [("Street_Car", car), ("Street_Container", container), ("Street_Fountain", fountain)]


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    objects = []
    for column, (name, maker) in enumerate(pieces()):
        kit = Kit()
        maker(kit)
        # Laid out to be looked at, side by side along x.
        obj = kit.finish(name, scene, U(column * 12.0, 0.0, 0.0))
        face_outwards(obj)
        objects.append(obj)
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
