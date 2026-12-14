"""The weapons of the item step (story 076), as cute toys:

- ToyHammer: the squeaky hammer (story 076), its grip at the origin, the handle up +y, the head across x.
- ToyWaterGun: the water gun (story 076), its grip at the origin, the nozzle along +z.
- WheelTicket: the Ferris wheel ticket (story 087), standing on its bottom edge at the origin, its faces along z.

The special buildings' gas station, power plant and icons (story 077) were made here too; they went with
the special buildings (story 083).

Each is one mesh of simple parts with vertex colours (sRGB) that the game's toon shader reads, no
textures. A colour with alpha 0 glows at night (MeshBuilder.Emissive in the game). Bevelled boxes and
smooth cylinders give the soft toy look of the rest of the city.

Design numbers are in Unity's axes (x right, y up, z forward, metres); U() turns them into Blender's.

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/special_props.py -- --fbx Assets/Game/Art/Props --blend art/props/special_props.blend
Options after "--":
    --fbx <dir>        writes <dir>/<Prop>.fbx for each prop
    --only <Prop>      with --fbx, writes that prop's file alone
    --blend <path>     saves the .blend
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

SCENE = "SpecialProps"
COLOUR_LAYER = "Col"

WHITE = "FFFFFF"
CREAM = "FBF1DC"
INK = "3A3355"
CONCRETE = "D9D6E0"
RED = "F25C5C"
PINK = "FF8FC4"
YELLOW = "FFD34D"
ORANGE = "FF9F43"
SKY = "9FD8FF"
BLUE = "4FA3FF"
STEEL = "B8C4D9"
GREY = "8C8AA0"
PLUM = "6B5B95"
STEAM = "F4F3F8"


def U(x, y, z):
    """A Unity position (x right, y up, z forward) as a Blender vector."""
    return Vector((-x, -z, y))


def srgb(code, glow=False):
    """A colour from its hex code; one that glows has alpha 0."""
    return (int(code[0:2], 16) / 255.0, int(code[2:4], 16) / 255.0, int(code[4:6], 16) / 255.0, 0.0 if glow else 1.0)


class Kit:
    """Builds one prop's mesh from parts, each painted one colour."""

    def __init__(self):
        self.bm = bmesh.new()
        self.paint = self.bm.faces.layers.int.new("paint")
        self.palette = []

    def _index(self, code, glow):
        key = (code, glow)
        if key not in self.palette:
            self.palette.append(key)
        return self.palette.index(key)

    def _paint(self, faces, code, glow, smooth):
        index = self._index(code, glow)
        for face in faces:
            face[self.paint] = index
            face.smooth = smooth

    @staticmethod
    def _faces_of(verts):
        faces = set()
        for vert in verts:
            faces.update(vert.link_faces)
        return faces

    def box(self, centre, size, code, bevel=0.0, glow=False):
        """A box; `size` is its full width, height and depth (Unity axes)."""
        sx, sy, sz = size
        matrix = Matrix.Translation(U(*centre)) @ Matrix.Diagonal((sx, sz, sy, 1.0))
        verts = bmesh.ops.create_cube(self.bm, size=1.0, matrix=matrix)["verts"]
        faces = self._faces_of(verts)
        # Painted before the bevel, so the faces it keeps keep their colour; then its new faces too.
        self._paint(faces, code, glow, bevel > 0.0)
        if bevel > 0.0:
            edges = set()
            for face in faces:
                edges.update(face.edges)
            result = bmesh.ops.bevel(self.bm, geom=list(edges) + list(verts), offset=min(bevel, 0.45 * min(size)), offset_type="OFFSET",
                                     segments=2, profile=0.5, affect="EDGES", clamp_overlap=True)
            self._paint(set(result["faces"]) | self._faces_of(result["verts"]), code, glow, True)

    def cylinder(self, start, end, radius, code, segments=16, radius_end=None, glow=False, smooth=True):
        """A capped cylinder (or cone, with radius_end) from one Unity point to another."""
        a, b = U(*start), U(*end)
        axis = b - a
        depth = axis.length
        rotation = Vector((0.0, 0.0, 1.0)).rotation_difference(axis.normalized()).to_matrix().to_4x4()
        matrix = Matrix.Translation((a + b) * 0.5) @ rotation
        verts = bmesh.ops.create_cone(self.bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius,
                                      radius2=radius if radius_end is None else radius_end, depth=depth, matrix=matrix)["verts"]
        faces = self._faces_of(verts)
        self._paint(faces, code, glow, smooth)
        # The caps are flat: keep them hard against the side.
        for face in faces:
            if len(face.verts) > 4:
                face.smooth = False

    def sphere(self, centre, radii, code, segments=16, rings=10, glow=False):
        """A sphere stretched to the radii (Unity axes)."""
        rx, ry, rz = radii
        matrix = Matrix.Translation(U(*centre)) @ Matrix.Diagonal((rx, rz, ry, 1.0))
        verts = bmesh.ops.create_uvsphere(self.bm, u_segments=segments, v_segments=rings, radius=1.0, matrix=matrix)["verts"]
        self._paint(self._faces_of(verts), code, glow, True)

    def prism(self, outline, depth, code, z=0.0, glow=False):
        """A flat sign: an outline in Unity x, y pushed through depth along z, centred on z."""
        front = [self.bm.verts.new(U(x, y, z + depth * 0.5)) for x, y in outline]
        back = [self.bm.verts.new(U(x, y, z - depth * 0.5)) for x, y in outline]
        faces = [self.bm.faces.new(front), self.bm.faces.new(list(reversed(back)))]
        n = len(outline)
        for k in range(n):
            j = (k + 1) % n
            faces.append(self.bm.faces.new((front[k], back[k], back[j], front[j])))
        self._paint(faces, code, glow, False)

    def finish(self, name, scene, offset):
        """Turns the parts into an object with vertex colours, its faces outwards, placed at offset for a look."""
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces[:])
        colours_by_face = [self.palette[face[self.paint]] for face in self.bm.faces]
        mesh = bpy.data.meshes.new(name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        colours = mesh.color_attributes.new(COLOUR_LAYER, "BYTE_COLOR", "CORNER")
        for poly in mesh.polygons:
            code, glow = colours_by_face[poly.index]
            colour = srgb(code, glow)
            for loop in poly.loop_indices:
                colours.data[loop].color_srgb = colour
        mesh.color_attributes.active_color = mesh.color_attributes[COLOUR_LAYER]
        mesh.color_attributes.render_color_index = 0
        old = bpy.data.objects.get(name)
        if old is not None:
            bpy.data.objects.remove(old, do_unlink=True)
        obj = bpy.data.objects.new(name, mesh)
        obj.location = offset
        scene.collection.objects.link(obj)
        print("%s: %d vertices, %d triangles" % (name, len(mesh.vertices), sum(len(p.vertices) - 2 for p in mesh.polygons)))
        return obj


def hammer(scene, offset):
    """The squeaky hammer: a yellow handle with a pink grip, a red head with white bellows ends and a yellow band."""
    k = Kit()
    k.cylinder((0.0, -0.1, 0.0), (0.0, 2.45, 0.0), 0.16, YELLOW, segments=14)
    k.cylinder((0.0, -0.15, 0.0), (0.0, 0.5, 0.0), 0.21, PINK, segments=14)
    k.sphere((0.0, -0.15, 0.0), (0.21, 0.08, 0.21), PINK, segments=14, rings=6)
    k.cylinder((-0.85, 2.75, 0.0), (0.85, 2.75, 0.0), 0.58, RED, segments=20)
    k.cylinder((-0.2, 2.75, 0.0), (0.2, 2.75, 0.0), 0.62, YELLOW, segments=20, glow=True)
    for side in (-1.0, 1.0):
        k.cylinder((side * 0.85, 2.75, 0.0), (side * 1.02, 2.75, 0.0), 0.5, WHITE, segments=20)
        k.cylinder((side * 1.02, 2.75, 0.0), (side * 1.12, 2.75, 0.0), 0.42, WHITE, segments=20)
    return k.finish("ToyHammer", scene, offset)


def water_gun(scene, offset):
    """The water gun: an orange grip, a blue body, a see-through blue tank on top, an orange nozzle with a yellow tip."""
    k = Kit()
    k.box((0.0, -0.3, -0.15), (0.32, 0.85, 0.4), ORANGE, bevel=0.1)
    k.box((0.0, 0.3, 0.35), (0.56, 0.6, 1.5), BLUE, bevel=0.14)
    k.sphere((0.0, 0.9, 0.15), (0.42, 0.4, 0.56), "8FE3FF", segments=18, rings=10, glow=True)
    k.cylinder((0.0, 0.3, 1.0), (0.0, 0.3, 1.62), 0.13, ORANGE, segments=14)
    k.sphere((0.0, 0.3, 1.66), (0.17, 0.17, 0.17), YELLOW, segments=12, rings=8)
    k.cylinder((0.0, 0.0, 0.65), (0.0, 0.0, 1.15), 0.12, YELLOW, segments=12)
    k.box((0.0, -0.04, 0.18), (0.09, 0.28, 0.12), WHITE, bevel=0.03)
    return k.finish("ToyWaterGun", scene, offset)


def wheel_ticket(scene, offset):
    """The Ferris wheel ticket: a pink fairground ticket with round notches at its ends, a cream face on each side
    with a little yellow wheel on its stand, and a dotted tear line by the stub."""
    k = Kit()
    width, height, depth = 2.2, 1.3, 0.16
    half, notch = width * 0.5, 0.2
    outline = [(-half, 0.0), (half, 0.0)]
    # The right end, bottom to top, round a notch.
    for i in range(1, 8):
        a = -math.pi * 0.5 + (math.pi * i / 8.0)
        outline.append((half - math.cos(a) * notch, height * 0.5 + math.sin(a) * notch))
    outline += [(half, height), (-half, height)]
    # The left end, top to bottom, round a notch.
    for i in range(1, 8):
        a = math.pi * 0.5 - (math.pi * i / 8.0)
        outline.append((-half + math.cos(a) * notch, height * 0.5 + math.sin(a) * notch))
    k.prism(outline, depth, PINK)
    for side in (-1.0, 1.0):
        z = side * (depth * 0.5 + 0.02)
        # The cream face, left of the tear line.
        k.box((-0.22, height * 0.5, z), (1.35, 0.98, 0.04), CREAM, bevel=0.06)
        # The tear line: small ink dots across the stub.
        for j in range(5):
            k.box((0.68, 0.25 + j * 0.2, z), (0.06, 0.09, 0.04), INK)
        # Two yellow dots on the stub, above and below its notch.
        for y in (0.25, height - 0.25):
            k.sphere((0.9, y, z), (0.1, 0.1, 0.05), YELLOW, segments=12, rings=6, glow=True)
        # The little wheel on its stand on the face.
        cx, cy, r = -0.22, height * 0.5 + 0.06, 0.32
        k.cylinder((cx - 0.2, cy - 0.42, z), (cx, cy, z), 0.035, INK, segments=8)
        k.cylinder((cx + 0.2, cy - 0.42, z), (cx, cy, z), 0.035, INK, segments=8)
        for n in range(12):
            a0, a1 = 2.0 * math.pi * n / 12.0, 2.0 * math.pi * (n + 1) / 12.0
            k.cylinder((cx + math.cos(a0) * r, cy + math.sin(a0) * r, z), (cx + math.cos(a1) * r, cy + math.sin(a1) * r, z), 0.04, ORANGE, segments=8)
        for n in range(4):
            a = math.pi * n / 4.0
            k.cylinder((cx - math.cos(a) * r, cy - math.sin(a) * r, z), (cx + math.cos(a) * r, cy + math.sin(a) * r, z), 0.022, INK, segments=6)
        for n in range(6):
            a = 2.0 * math.pi * n / 6.0 + 0.3
            k.sphere((cx + math.cos(a) * r, cy + math.sin(a) * r, z + side * 0.02), (0.07, 0.07, 0.04), RED if n % 2 == 0 else SKY, segments=10, rings=6)
        k.sphere((cx, cy, z + side * 0.02), (0.06, 0.06, 0.04), YELLOW, segments=10, rings=6)
    return k.finish("WheelTicket", scene, offset)


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    props = {
        "ToyHammer": [hammer(scene, U(1.0, 0.0, 0.0) * 1.0)],
        "ToyWaterGun": [water_gun(scene, U(3.5, 0.0, 0.0))],
        "WheelTicket": [wheel_ticket(scene, U(6.5, 0.0, 0.0))],
    }
    return scene, props


def export(scene, name, objects, folder):
    layer = scene.view_layers[0]
    os.makedirs(folder, exist_ok=True)
    # Exported where the game wants them: at the origin, not where they are laid out to be looked at.
    places = [obj.location.copy() for obj in objects]
    for obj in objects:
        obj.location = (0.0, 0.0, 0.0)
    for other in scene.objects:
        other.select_set(other in objects, view_layer=layer)
    layer.objects.active = objects[0]
    path = os.path.join(folder, name + ".fbx")
    with bpy.context.temp_override(scene=scene, view_layer=layer, active_object=objects[0], selected_objects=objects):
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH"}, use_mesh_modifiers=True,
            mesh_smooth_type="FACE", use_triangles=True, use_tspace=False, use_custom_props=False,
            apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", colors_type="SRGB", prioritize_active_color=True,
            bake_anim=False, path_mode="AUTO", embed_textures=False)
    for obj, place in zip(objects, places):
        obj.location = place
    print("wrote " + path)
    return path


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = {args[i]: args[i + 1] for i in range(0, len(args) - 1, 2)}
    scene, props = build()
    folder = options.get("--fbx")
    if folder:
        if not os.path.isabs(folder):
            folder = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), folder)
        only = options.get("--only")
        for name, objects in props.items():
            if only is None or name == only:
                export(scene, name, objects, folder)
    blend = options.get("--blend")
    if blend:
        if not os.path.isabs(blend):
            blend = os.path.join(os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__)))), blend)
        os.makedirs(os.path.dirname(blend), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend, copy=True)
        print("saved " + blend)


if __name__ == "__main__":
    main(sys.argv)
