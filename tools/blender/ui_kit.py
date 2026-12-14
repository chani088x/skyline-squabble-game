"""UI pieces for Skyline Squabble, modelled and rendered in Blender so they are drawn the way the game
is: every surface in two flat tones (the colour where the light falls, the colour times the game's
lilac shade tint elsewhere, a hard edge between), and one thin dark-plum outline. No textures, no
gloss.

Each piece is a small solid lying flat (a pill, a disc, a slab, a star), seen from the front and a
little above by an orthographic camera, so its face shows with the shaded side wall under it, the way
a building shows its roof and its shaded wall. Faces are stretched in depth by 1 / sin(view angle), so
a disc's face comes out round on screen.

Sizes are in screen pixels at 1080p; pictures are rendered at twice that. The outline is the game's
(1.6 px at 720p, so 2.4 px at 1080p).

Run headless from the repo root (writes one transparent PNG per piece):
    blender -b --factory-startup -P tools/blender/ui_kit.py -- --out design/art/ui-kit-blender
Options after "--":
    --out <dir>      where the PNGs go (default design/art/ui-kit-blender)
    --only a,b       render only these pieces
    --blend <path>   also save the scene with every piece laid out
"""
import math
import os
import runpy
import sys

import bmesh
import bpy
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))

# The game's own numbers (ToonVertexColor.shader, ProjectBuilder): outline colour and width, shade tint.
OUTLINE = "332645"
SHADE_TINT = (0.72, 0.70, 0.90)
OUTLINE_PX = 2.4            # at 1080p
PX = 100.0                  # screen pixels (1080p) per Blender unit
SCALE = 2                   # pictures are rendered at this many times 1080p
VIEW = math.radians(58.0)   # how far above the horizon the camera looks from
SUN = Vector((-0.30, 0.42, 0.86)).normalized()   # towards the light: above and behind, a little left
LIT_ABOVE = 0.52            # a face is lit when its normal leans this far towards the light

# The art reference sheet's palette.
CREAM, PINK, YELLOW, MINT, BLUE, RED, LILAC, PLUM, WHITE = (
    "FFF8EC", "FF9EC4", "FFD66B", "7FE0C3", "8EB8FF", "FF8A7A", "B58AFF", "3A2A44", "FFFFFF")
TRACK_OFF = "CFC8DE"


def lin(code):
    def channel(text):
        v = int(text, 16) / 255.0
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    return (channel(code[0:2]), channel(code[2:4]), channel(code[4:6]), 1.0)


def lin_value(v):
    return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4


# --------------------------------------------------------------------------- materials

def two_tone(tree, colour_socket_source):
    """Wires: emission = colour * (shade tint where the face turns from the light, white where lit)."""
    nodes, links = tree.nodes, tree.links
    output = next(n for n in nodes if n.type == "OUTPUT_MATERIAL")
    geometry = nodes.new("ShaderNodeNewGeometry")
    facing = nodes.new("ShaderNodeVectorMath")
    facing.operation = "DOT_PRODUCT"
    facing.inputs[1].default_value = tuple(SUN)
    links.new(geometry.outputs["Normal"], facing.inputs[0])
    lit = nodes.new("ShaderNodeMath")
    lit.operation = "GREATER_THAN"
    lit.inputs[1].default_value = LIT_ABOVE
    links.new(facing.outputs["Value"], lit.inputs[0])
    tone = nodes.new("ShaderNodeMix")
    tone.data_type = "RGBA"
    tone.inputs["A"].default_value = tuple(lin_value(v) for v in SHADE_TINT) + (1.0,)
    tone.inputs["B"].default_value = (1.0, 1.0, 1.0, 1.0)
    links.new(lit.outputs[0], tone.inputs["Factor"])
    multiply = nodes.new("ShaderNodeMix")
    multiply.data_type = "RGBA"
    multiply.blend_type = "MULTIPLY"
    multiply.inputs["Factor"].default_value = 1.0
    links.new(colour_socket_source, multiply.inputs["A"])
    links.new(tone.outputs["Result"], multiply.inputs["B"])
    emit = nodes.new("ShaderNodeEmission")
    links.new(multiply.outputs["Result"], emit.inputs["Color"])
    links.new(emit.outputs[0], output.inputs["Surface"])


def clean_tree(material):
    tree = material.node_tree
    for node in list(tree.nodes):
        if node.type != "OUTPUT_MATERIAL":
            tree.nodes.remove(node)
    return tree


MATERIALS = {}


def toon(code):
    """The two-tone material in one colour."""
    if code not in MATERIALS:
        material = bpy.data.materials.new("UI_" + code)
        material.use_nodes = True
        tree = clean_tree(material)
        colour = tree.nodes.new("ShaderNodeRGB")
        colour.outputs[0].default_value = lin(code)
        two_tone(tree, colour.outputs[0])
        MATERIALS[code] = material
    return MATERIALS[code]


def toon_vertex_colours():
    """The same two tones over a mesh's own vertex colours (the podium)."""
    if "vertex" not in MATERIALS:
        material = bpy.data.materials.new("UI_VertexColours")
        material.use_nodes = True
        tree = clean_tree(material)
        colour = tree.nodes.new("ShaderNodeVertexColor")
        colour.layer_name = "Col"
        two_tone(tree, colour.outputs["Color"])
        MATERIALS["vertex"] = material
    return MATERIALS["vertex"]


def outline_material():
    """The inverted hull: ink on the faces seen from inside the shell, nothing on the near side."""
    if "outline" not in MATERIALS:
        material = bpy.data.materials.new("UI_Outline")
        material.use_nodes = True
        tree = clean_tree(material)
        nodes, links = tree.nodes, tree.links
        output = next(n for n in nodes if n.type == "OUTPUT_MATERIAL")
        ink = nodes.new("ShaderNodeEmission")
        ink.inputs["Color"].default_value = lin(OUTLINE)
        clear = nodes.new("ShaderNodeBsdfTransparent")
        geometry = nodes.new("ShaderNodeNewGeometry")
        pick = nodes.new("ShaderNodeMixShader")
        links.new(geometry.outputs["Backfacing"], pick.inputs[0])
        links.new(ink.outputs[0], pick.inputs[1])
        links.new(clear.outputs[0], pick.inputs[2])
        links.new(pick.outputs[0], output.inputs["Surface"])
        material.use_backface_culling = True
        MATERIALS["outline"] = material
    return MATERIALS["outline"]


# --------------------------------------------------------------------------- shapes

def rounded_rect(width, height, radius, steps=10):
    """Outline points (x, y) of a rounded rectangle centred on the origin, counter-clockwise."""
    radius = min(radius, width / 2.0, height / 2.0)
    points = []
    for cx, cy, start in ((width / 2 - radius, height / 2 - radius, 0.0), (-width / 2 + radius, height / 2 - radius, 90.0),
                          (-width / 2 + radius, -height / 2 + radius, 180.0), (width / 2 - radius, -height / 2 + radius, 270.0)):
        for k in range(steps + 1):
            a = math.radians(start + 90.0 * k / steps)
            points.append((cx + radius * math.cos(a), cy + radius * math.sin(a)))
    return points


def circle(radius, steps=56):
    return [(radius * math.cos(2 * math.pi * k / steps), radius * math.sin(2 * math.pi * k / steps)) for k in range(steps)]


def star(outer, inner, points=5):
    out = []
    for k in range(points * 2):
        a = math.pi / 2 + k * math.pi / points
        r = outer if k % 2 == 0 else inner
        out.append((r * math.cos(a), r * math.sin(a)))
    return out


def heart(size, steps=48):
    out = []
    for k in range(steps):
        t = 2 * math.pi * k / steps
        x = 16 * math.sin(t) ** 3
        y = 13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t)
        out.append((-x * size / 32.0, (y + 2.5) * size / 32.0))
    return list(reversed(out))


def plus(size, arm):
    s, a = size / 2.0, arm / 2.0
    return [(a, s), (-a, s), (-a, a), (-s, a), (-s, -a), (-a, -a), (-a, -s), (a, -s), (a, -a), (s, -a), (s, a), (a, a)]


def turned(points, degrees):
    c, s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
    return [(x * c - y * s, x * s + y * c) for x, y in points]


def arrow_left(size):
    s = size / 2.0
    return [(-s, 0.0), (-0.05 * s, -0.92 * s), (-0.05 * s, -0.4 * s), (s, -0.4 * s), (s, 0.4 * s), (-0.05 * s, 0.4 * s), (-0.05 * s, 0.92 * s)]


def check(size):
    s = size / 2.0
    return [(-s, -0.02 * s), (-0.6 * s, 0.38 * s), (-0.22 * s, 0.0), (0.62 * s, 0.84 * s), (s, 0.44 * s), (-0.22 * s, -0.8 * s)]


def gem(size):
    s = size / 2.0
    return [(-s, 0.25 * s), (-0.55 * s, 0.8 * s), (0.55 * s, 0.8 * s), (s, 0.25 * s), (0.0, -0.9 * s)]


def crown(size):
    s = size / 2.0
    return [(-s, -0.6 * s), (s, -0.6 * s), (s, 0.6 * s), (0.5 * s, 0.05 * s), (0.0, 0.8 * s), (-0.5 * s, 0.05 * s), (-s, 0.6 * s)]


def slab(name, outline, thickness, colour, bevel=None, at=(0.0, 0.0, 0.0)):
    """A solid with the outline as its face (in px, stretched in depth for the view), `thickness` px tall."""
    stretch = 1.0 / math.sin(VIEW)
    # A pill's two end arcs meet in one point: drop a point that repeats its neighbour, or the
    # doubled corner throws a spike out of the outline shell.
    points = []
    for point in outline:
        if not points or (Vector(point) - Vector(points[-1])).length > 0.01:
            points.append(point)
    if len(points) > 1 and (Vector(points[0]) - Vector(points[-1])).length <= 0.01:
        points.pop()
    bm = bmesh.new()
    verts = [bm.verts.new((x / PX, y * stretch / PX, 0.0)) for x, y in points]
    face = bm.faces.new(verts)
    face.normal_update()
    if face.normal.z < 0.0:
        face.normal_flip()
    top = bmesh.ops.extrude_face_region(bm, geom=[face])
    top_verts = [g for g in top["geom"] if isinstance(g, bmesh.types.BMVert)]
    bmesh.ops.translate(bm, verts=top_verts, vec=(0.0, 0.0, thickness / PX))
    top_edges = [e for e in bm.edges if all(v in top_verts for v in e.verts)]
    amount = (bevel if bevel is not None else min(thickness * 0.45, 9.0)) / PX
    bmesh.ops.bevel(bm, geom=top_edges, offset=amount, segments=4, profile=0.5, affect="EDGES")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > math.radians(50.0):
            e.smooth = False
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(toon(colour))
    mesh.materials.append(outline_material())
    obj = bpy.data.objects.new(name, mesh)
    obj.location = at
    return obj


def add_outline(obj):
    hull = obj.modifiers.new("Outline", "SOLIDIFY")
    hull.thickness = OUTLINE_PX / PX
    hull.offset = 1.0
    hull.use_even_offset = True
    hull.use_flip_normals = True
    hull.use_rim = False
    hull.material_offset = len(obj.data.materials) - 1
    return hull


def pill(name, width, height, colour, thickness=26.0):
    return [slab(name, rounded_rect(width, height, height / 2.0), thickness, colour)]


def toggle(name, on):
    track = slab(name + "_Track", rounded_rect(150.0, 76.0, 38.0), 14.0, MINT if on else TRACK_OFF, bevel=5.0)
    knob = slab(name + "_Knob", circle(31.0), 24.0, CREAM, at=((37.0 if on else -37.0) / PX, 0.0, 14.0 / PX))
    return [track, knob]


def slider(name):
    track = slab(name + "_Track", rounded_rect(380.0, 30.0, 15.0), 10.0, TRACK_OFF, bevel=4.0)
    fill = slab(name + "_Fill", rounded_rect(210.0, 30.0, 15.0), 12.0, PINK, bevel=4.0, at=(-85.0 / PX, 0.0, 0.0))
    knob = slab(name + "_Knob", circle(30.0), 22.0, CREAM, at=(20.0 / PX, 0.0, 6.0 / PX))
    return [track, fill, knob]


def checkbox(name):
    box = slab(name + "_Box", rounded_rect(96.0, 96.0, 26.0), 18.0, CREAM)
    mark = slab(name + "_Mark", check(64.0), 9.0, PLUM, bevel=3.0, at=(0.0, 0.0, 18.0 / PX))
    return [box, mark]


def podium(name):
    """The home screen's podium, as modelled in tools/blender/podium.py, in the same two tones."""
    module = runpy.run_path(os.path.join(HERE, "podium.py"))
    here = bpy.context.scene
    obj = module["build"]()
    # podium.py builds into a scene of its own and shows it: come back to this one.
    if bpy.context.window is not None:
        bpy.context.window.scene = here
    for user in list(obj.users_collection):
        user.objects.unlink(obj)
    obj.name = name
    obj.data.materials.clear()
    obj.data.materials.append(toon_vertex_colours())
    obj.data.materials.append(outline_material())
    obj.scale = (0.72, 0.72, 0.72)
    return [obj]


PIECES = {
    "btn-pink": lambda n: pill(n, 460.0, 150.0, PINK, 34.0),
    "btn-cream": lambda n: pill(n, 460.0, 150.0, CREAM, 34.0),
    "btn-yellow": lambda n: pill(n, 460.0, 150.0, YELLOW, 34.0),
    "btn-small-cream": lambda n: pill(n, 300.0, 96.0, CREAM, 24.0),
    "btn-small-mint": lambda n: pill(n, 300.0, 96.0, MINT, 24.0),
    "round-cream": lambda n: [slab(n, circle(60.0), 26.0, CREAM)],
    "round-pink": lambda n: [slab(n, circle(60.0), 26.0, PINK)],
    "tag-cream": lambda n: pill(n, 200.0, 60.0, CREAM, 14.0),
    "panel-cream": lambda n: [slab(n, rounded_rect(620.0, 400.0, 48.0), 30.0, CREAM)],
    "title-pink": lambda n: [slab(n, rounded_rect(420.0, 96.0, 30.0), 28.0, PINK)],
    "toggle-on": lambda n: toggle(n, True),
    "toggle-off": lambda n: toggle(n, False),
    "slider": slider,
    "checkbox-on": checkbox,
    "podium": podium,
    "icon-star": lambda n: [slab(n, star(58.0, 30.0), 22.0, YELLOW, bevel=7.0)],
    "icon-heart": lambda n: [slab(n, heart(112.0), 22.0, PINK, bevel=8.0)],
    "icon-plus": lambda n: [slab(n, plus(100.0, 36.0), 20.0, PLUM, bevel=6.0)],
    "icon-close": lambda n: [slab(n, turned(plus(112.0, 36.0), 45.0), 20.0, RED, bevel=6.0)],
    "icon-check": lambda n: [slab(n, check(112.0), 20.0, MINT, bevel=6.0)],
    "icon-back": lambda n: [slab(n, arrow_left(112.0), 20.0, PINK, bevel=6.0)],
    "icon-gem": lambda n: [slab(n, gem(112.0), 24.0, BLUE, bevel=9.0)],
    "icon-crown": lambda n: [slab(n, crown(112.0), 20.0, YELLOW, bevel=6.0)],
}


# --------------------------------------------------------------------------- rendering

def setup(scene):
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    try:
        scene.eevee.taa_render_samples = 64
    except AttributeError:
        pass
    data = bpy.data.cameras.new("UiCamera")
    data.type = "ORTHO"
    data.sensor_fit = "HORIZONTAL"
    camera = bpy.data.objects.new("UiCamera", data)
    scene.collection.objects.link(camera)
    scene.camera = camera
    # Looking from the front (-y) and above, down at the piece.
    camera.rotation_euler = (math.pi / 2.0 - VIEW, 0.0, 0.0)
    return camera


def frame(scene, camera, objects):
    """Fits the picture to the objects: PX * SCALE pixels per unit, a few pixels of margin for the outline."""
    up = Vector((0.0, math.sin(VIEW), math.cos(VIEW)))
    us, vs = [], []
    depsgraph = bpy.context.evaluated_depsgraph_get()
    for obj in objects:
        for corner in obj.bound_box:
            world = obj.matrix_world @ Vector(corner)
            us.append(world.x)
            vs.append(world.dot(up))
    margin = (OUTLINE_PX + 4.0) / PX
    width = max(us) - min(us) + 2 * margin
    height = max(vs) - min(vs) + 2 * margin
    scene.render.resolution_x = int(math.ceil(width * PX * SCALE / 2.0) * 2)
    scene.render.resolution_y = int(math.ceil(height * PX * SCALE / 2.0) * 2)
    scene.render.resolution_percentage = 100
    camera.data.ortho_scale = scene.render.resolution_x / (PX * SCALE)
    centre_u = (max(us) + min(us)) / 2.0
    centre_v = (max(vs) + min(vs)) / 2.0
    look = Vector((0.0, math.cos(VIEW), -math.sin(VIEW)))
    camera.location = Vector((centre_u, 0.0, 0.0)) + up * centre_v - look * 20.0


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = dict(zip(args[::2], args[1::2]))
    out = os.path.abspath(options.get("--out", os.path.join(REPO, "design", "art", "ui-kit-blender")))
    os.makedirs(out, exist_ok=True)
    only = options["--only"].split(",") if "--only" in options else list(PIECES)
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    camera = setup(scene)
    made = {}
    for name in only:
        objects = PIECES[name](name)
        for obj in objects:
            scene.collection.objects.link(obj)
            add_outline(obj)
            obj.hide_render = True
        made[name] = objects
    bpy.context.view_layer.update()
    for name, objects in made.items():
        for obj in objects:
            obj.hide_render = False
        frame(scene, camera, objects)
        scene.render.filepath = os.path.join(out, name + ".png")
        bpy.ops.render.render(write_still=True, scene=scene.name)
        print("wrote", scene.render.filepath, scene.render.resolution_x, scene.render.resolution_y)
        for obj in objects:
            obj.hide_render = True
    if "--blend" in options:
        x = 0.0
        for objects in made.values():
            for obj in objects:
                obj.hide_render = False
                obj.location.x += x
            x += 7.0
        path = os.path.abspath(options["--blend"])
        os.makedirs(os.path.dirname(path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=path)
        print("wrote", path)


if __name__ == "__main__":
    main(sys.argv)
