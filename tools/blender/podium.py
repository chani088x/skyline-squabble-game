"""The podium the player's monster stands on in the home screen (story 049): a round stage with a
cream top (a lilac ring set into it), a body in the colour the game tints to the chosen monster's,
six white stars standing out of the body, and a darker foot.

It is one mesh, turned on a lathe from a profile, with vertex colours (sRGB) that the game's toon
shader reads; there are no textures. The body and foot are painted in Mungchi's deep pink and a
darker pink: the game marks those vertices and turns them to the chosen monster's colour, the way it
turns a monster's skin to a player's colour. The top is at y = 0 and the centre on the y axis, so
the monster's feet stand on it where it stands. Sized for a monster of scale one (Mungchi is about
3.6 m tall and 3.2 m wide with its feet).

Design numbers are in Unity's axes (x right, y up, z forward, metres); U() turns them into Blender's.

Run headless from the repo root:
    blender -b --factory-startup -P tools/blender/podium.py -- --fbx Assets/Game/Art/Props --blend art/podium/podium.blend
Options after "--":
    --fbx <dir>        writes <dir>/Podium.fbx
    --blend <path>     saves the .blend
    --preview <png>    renders Mungchi (from Assets/Game/Art/Monsters/Mungchi.fbx) standing on it
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))

NAME = "Podium"
COLOUR_LAYER = "Col"
SEGMENTS = 72

CREAM = "FBF8F3"
LILAC = "E4DCEF"
# Painted in Mungchi's deep pink (CharacterTheme.DeepOf(0)) and a darker pink. The game reads
# these two as the tintable part: keep them in step with PodiumModel.TintColours.
BODY = "E8709F"
FOOT = "B9507E"
STAR = "FFFFFF"

# The lathe profile, top centre outwards and down: (radius, height) points and the colour of the band
# from each point to the next. Bands that meet at a sharp turn get a hard edge.
PROFILE = [
    ((0.0, 0.0), CREAM),
    ((1.96, 0.0), LILAC),        # the ring set into the top
    ((2.22, 0.0), CREAM),
    ((2.44, 0.0), CREAM),        # the top's rounded edge
    ((2.53, -0.03), CREAM),
    ((2.59, -0.1), CREAM),
    ((2.61, -0.18), CREAM),
    ((2.61, -0.3), CREAM),       # its side, then the lip it overhangs the body with
    ((2.56, -0.37), CREAM),
    ((2.42, -0.39), BODY),
    ((2.42, -0.4), BODY),        # the body, widening a little to the foot
    ((2.5, -1.1), FOOT),
    ((2.62, -1.15), FOOT),       # the foot
    ((2.68, -1.23), FOOT),
    ((2.68, -1.33), FOOT),
    ((2.6, -1.4), FOOT),
    ((0.0, -1.4), None),
]

# Stars on the body: their angles from the front (degrees), height, outer and inner radius, and how far
# they stand out. Two sit either side of the front, as on the flat podium they replace.
STAR_ANGLES = (30.0, -30.0, 90.0, -90.0, 150.0, -150.0)
STAR_HEIGHT = -0.76
STAR_OUTER = 0.3
STAR_INNER = 0.135
STAR_RISE = 0.07

SHARP_TURN = math.radians(35.0)


def U(x, y, z):
    """A Unity position (x right, y up, z forward) as a Blender vector."""
    return Vector((-x, -z, y))


def srgb(code):
    return (int(code[0:2], 16) / 255.0, int(code[2:4], 16) / 255.0, int(code[4:6], 16) / 255.0, 1.0)


def body_radius(y):
    """The body's radius at height y, between its top and the foot."""
    (r0, y0), _ = PROFILE[10]
    (r1, y1), _ = PROFILE[11]
    t = (y - y0) / (y1 - y0)
    return r0 + (r1 - r0) * t


def around(radius, angle, y):
    """The Unity point at `radius` from the axis, `angle` radians from the front (+z), height y."""
    return U(radius * math.sin(angle), y, radius * math.cos(angle))


def lathe(bm, paint):
    """Turns PROFILE round the y axis; returns nothing, adds faces with their colour index."""
    rings = []
    for (r, y), _ in PROFILE:
        if r == 0.0:
            rings.append([bm.verts.new(U(0.0, y, 0.0))])
        else:
            rings.append([bm.verts.new(around(r, 2.0 * math.pi * k / SEGMENTS, y)) for k in range(SEGMENTS)])
    bm.verts.ensure_lookup_table()

    faces_by_band = []
    for i in range(len(PROFILE) - 1):
        colour = PROFILE[i][1]
        a, b = rings[i], rings[i + 1]
        band = []
        for k in range(SEGMENTS):
            n = (k + 1) % SEGMENTS
            if len(a) == 1:
                face = bm.faces.new((a[0], b[k], b[n]))
            elif len(b) == 1:
                face = bm.faces.new((a[n], a[k], b[0]))
            else:
                face = bm.faces.new((a[k], b[k], b[n], a[n]))
            face[paint] = PALETTE.index(colour if colour else FOOT)
            band.append(face)
        faces_by_band.append(band)

    # A hard edge wherever the profile turns sharply, smooth round the circle.
    for i in range(1, len(PROFILE) - 1):
        (r0, y0), _ = PROFILE[i - 1]
        (r1, y1), _ = PROFILE[i]
        (r2, y2), _ = PROFILE[i + 1]
        d0 = Vector((r1 - r0, y1 - y0)).normalized()
        d1 = Vector((r2 - r1, y2 - y1)).normalized()
        if d0.angle(d1) > SHARP_TURN and len(rings[i]) > 1:
            ring = set(rings[i])
            for edge in bm.edges:
                if edge.verts[0] in ring and edge.verts[1] in ring:
                    edge.smooth = False


def star(bm, paint, angle_deg):
    """A five-pointed star wrapped on the body at `angle_deg` from the front, standing out of it."""
    centre_angle = math.radians(angle_deg)
    radius = body_radius(STAR_HEIGHT)
    points = []
    for k in range(10):
        a = math.pi / 2.0 + k * math.pi / 5.0
        r = STAR_OUTER if k % 2 == 0 else STAR_INNER
        points.append((r * math.cos(a), r * math.sin(a)))

    def place(s, t, out):
        return around(radius + out, centre_angle - s / radius, STAR_HEIGHT + t)

    front = [bm.verts.new(place(s, t, STAR_RISE)) for s, t in points]
    back = [bm.verts.new(place(s, t, -0.04)) for s, t in points]
    middle = bm.verts.new(place(0.0, 0.0, STAR_RISE + 0.015))
    buried = bm.verts.new(place(0.0, 0.0, -0.04))
    index = PALETTE.index(STAR)
    # Closed, so its faces can be turned outwards with the rest; the back is inside the body.
    for k in range(10):
        n = (k + 1) % 10
        for corners in ((middle, front[k], front[n]), (front[k], back[k], back[n], front[n]), (buried, back[n], back[k])):
            face = bm.faces.new(corners)
            face[paint] = index
            face.smooth = False


PALETTE = [CREAM, LILAC, BODY, FOOT, STAR]


def build():
    """Builds the podium into a scene called Podium and returns its object."""
    scene = bpy.data.scenes.get(NAME) or bpy.data.scenes.new(NAME)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    old = bpy.data.objects.get(NAME)
    if old is not None:
        bpy.data.objects.remove(old, do_unlink=True)

    bm = bmesh.new()
    paint = bm.faces.layers.int.new("paint")
    lathe(bm, paint)
    for angle in STAR_ANGLES:
        star(bm, paint, angle)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    for face in bm.faces:
        if face[paint] != PALETTE.index(STAR):
            face.smooth = True

    mesh = bpy.data.meshes.new(NAME)
    colours_by_face = [PALETTE[face[paint]] for face in bm.faces]
    bm.to_mesh(mesh)
    bm.free()
    colours = mesh.color_attributes.new(COLOUR_LAYER, "BYTE_COLOR", "CORNER")
    for poly in mesh.polygons:
        colour = srgb(colours_by_face[poly.index])
        for loop in poly.loop_indices:
            colours.data[loop].color_srgb = colour
    mesh.color_attributes.active_color = mesh.color_attributes[COLOUR_LAYER]
    mesh.color_attributes.render_color_index = 0

    obj = bpy.data.objects.new(NAME, mesh)
    scene.collection.objects.link(obj)
    print("podium: %d vertices, %d triangles" % (len(mesh.vertices), sum(len(p.vertices) - 2 for p in mesh.polygons)))
    return obj


def export(obj, folder):
    scene = obj.users_scene[0]
    layer = scene.view_layers[0]
    os.makedirs(folder, exist_ok=True)
    for other in scene.objects:
        other.select_set(other == obj, view_layer=layer)
    layer.objects.active = obj
    path = os.path.join(folder, NAME + ".fbx")
    with bpy.context.temp_override(scene=scene, view_layer=layer, active_object=obj, selected_objects=[obj]):
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH"}, use_mesh_modifiers=True,
            mesh_smooth_type="FACE", use_triangles=True, use_tspace=False, use_custom_props=False,
            # The axis turn goes into the vertices (a lone mesh has no armature root to carry it), so
            # the mesh itself stands upright in Unity.
            apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", colors_type="SRGB", prioritize_active_color=True,
            bake_anim=False, path_mode="AUTO", embed_textures=False)
    return path


def preview(obj, png):
    """Renders Mungchi standing on the podium, from where the home screen's camera looks, to check sizes."""
    scene = obj.users_scene[0]
    before = set(bpy.data.objects)
    with bpy.context.temp_override(scene=scene, view_layer=scene.view_layers[0]):
        bpy.ops.import_scene.fbx(filepath=os.path.join(REPO, "Assets", "Game", "Art", "Monsters", "Mungchi.fbx"))
    for imported in set(bpy.data.objects) - before:
        if imported.name not in scene.objects:
            scene.collection.objects.link(imported)

    camera_data = bpy.data.cameras.new("PreviewCamera")
    camera_data.lens_unit = "FOV"
    camera_data.angle = math.radians(38.0)
    camera = bpy.data.objects.new("PreviewCamera", camera_data)
    scene.collection.objects.link(camera)
    camera.location = U(0.0, 5.0, 13.0)
    direction = U(0.0, 1.6, 0.0) - camera.location
    camera.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    scene.camera = camera

    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.color_type = "VERTEX"
    scene.display.shading.show_object_outline = True
    scene.display.shading.show_cavity = False
    scene.render.resolution_x = 768
    scene.render.resolution_y = 768
    scene.render.film_transparent = True
    scene.render.filepath = png
    with bpy.context.temp_override(scene=scene):
        bpy.ops.render.render(write_still=True)
    return png


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = dict(zip(args[::2], args[1::2]))
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = build()
    if "--fbx" in options:
        path = export(obj, os.path.abspath(options["--fbx"]))
        print("wrote", path, os.path.getsize(path))
    if "--blend" in options:
        path = os.path.abspath(options["--blend"])
        os.makedirs(os.path.dirname(path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=path)
        print("wrote", path, os.path.getsize(path))
    if "--preview" in options:
        print("wrote", preview(obj, os.path.abspath(options["--preview"])))


if __name__ == "__main__":
    main(sys.argv)
