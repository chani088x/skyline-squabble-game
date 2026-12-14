"""The six mode-select card pictures of Skyline Squabble: versus2, versus3, versus4, solo, training, online.

Each card is its own Blender scene: the rigged monsters from tools/blender/monsters.py (built once
into a scene called MonsterParts, then copied into each card and posed by their bones), a toy pastel
city built here from boxes, a sky, a sun, and a camera fitted to the monsters. Everything is drawn
with a flat two-tone toon shader (EEVEE's Shader to RGB) and a dark inverted-hull outline sized to
the same width on screen at every distance, to match the sticker UI. monsters.py is only read.

Run headless from the repo root (writes the six PNGs and the .blend):
    blender -b --factory-startup -P tools/blender/mode_cards.py
Options after "--":
    --out <dir>        where the PNGs go (default Assets/Resources/UI/modes)
    --blend <path>     where the .blend goes (default art/mode-cards/mode_cards.blend; "none" skips it)
    --only a,b         render only these cards (the .blend still holds all six)
    --scale <percent>  render size for quick looks (default 100, which is 1200x700)
    --samples <n>      EEVEE samples (default 64)
    --engine cycles    fall back to Cycles on the CPU if EEVEE cannot render here (no cast shadows then)
"""
import math
import os
import random
import runpy
import sys
import time

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
M = runpy.run_path(os.path.join(HERE, "monsters.py"))

WIDTH, HEIGHT = 1200, 700
COLOUR_LAYER = M["COLOUR_LAYER"]
CARD_NAMES = ("versus2", "versus3", "versus4", "solo", "training", "online")

# Sticker palette (sRGB hex).
INK = "15131F"
SHADOW_TINT = "C9BDEB"      # lilac multiplied over anything in shade
WINDOW, WINDOW_LIT = "5B6BB5", "F9D84A"
WALLS = ["F9B4C8", "FBE39A", "D2C2F2", "AEE6CF", "FFCCAA"]   # pink, yellow, lavender, mint, peach
ROOFS = ["EE7393", "7C8BD9", "8DC63F", "F5A04A", "B48CE0", "5FC4B0"]
ANTENNA_POLE, ANTENNA_BALL = "3A3550", "EE4A57"
TREE, TREE_DARK, TRUNK = "8DC63F", "74B23A", "B07A55"
CLOUD = "FFFFFF"
SIDEWALK = "F2E8DE"
LINE_PX_MONSTER = 5.5       # outline width on screen at 1200 px wide
LINE_PX_SCENERY = 3.6

# Light: the sun gives up to SUN_LIT on a surface facing it and AMBIENT is added everywhere; the toon
# ramp splits that into shade and light (see toon_material).
AMBIENT = 0.25
SUN_LIT = 0.75
SUN_TRAVEL = Vector((0.55, 0.85, -0.95)).normalized()


# --------------------------------------------------------------------------- colours

def lin(code):
    """sRGB hex as linear RGBA."""
    def channel(text):
        v = int(text, 16) / 255.0
        return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4
    return (channel(code[0:2]), channel(code[2:4]), channel(code[4:6]), 1.0)


def mix(a, b, t):
    """Two sRGB hex colours mixed, as hex."""
    out = ""
    for i in (0, 2, 4):
        x, y = int(a[i:i + 2], 16), int(b[i:i + 2], 16)
        out += "%02X" % round(x + (y - x) * t)
    return out


# --------------------------------------------------------------------------- materials

def toon_material(capture):
    """Vertex colour times a two-tone ramp of the light: full colour in light, a lilac multiply in
    shade, a soft step between. `capture` is "shader_to_rgb" (EEVEE: real sun shadows) or "normal"
    (Cycles fallback: the facing to the sun only, no cast shadows)."""
    material = bpy.data.materials.new("MC_Toon")
    tree = material.node_tree
    nodes, links = tree.nodes, tree.links
    for node in list(nodes):
        if node.type != "OUTPUT_MATERIAL":
            nodes.remove(node)
    output = next(n for n in nodes if n.type == "OUTPUT_MATERIAL")
    colour = nodes.new("ShaderNodeVertexColor")
    colour.layer_name = COLOUR_LAYER
    ramp = nodes.new("ShaderNodeValToRGB")
    if capture == "shader_to_rgb":
        diffuse = nodes.new("ShaderNodeBsdfDiffuse")
        diffuse.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
        to_rgb = nodes.new("ShaderNodeShaderToRGB")
        links.new(diffuse.outputs[0], to_rgb.inputs[0])
        # Indirect light is off (see setup_render): its sampling noise would speckle the step
        # between light and shade, so the ambient is a constant added here.
        light = nodes.new("ShaderNodeMath")
        light.operation = "ADD"
        light.inputs[1].default_value = AMBIENT
        links.new(to_rgb.outputs["Color"], light.inputs[0])
        links.new(light.outputs[0], ramp.inputs["Fac"])
    else:
        geometry = nodes.new("ShaderNodeNewGeometry")
        facing = nodes.new("ShaderNodeVectorMath")
        facing.operation = "DOT_PRODUCT"
        facing.inputs[1].default_value = tuple(-SUN_TRAVEL)
        links.new(geometry.outputs["Normal"], facing.inputs[0])
        light = nodes.new("ShaderNodeMath")
        light.operation = "MULTIPLY_ADD"
        light.use_clamp = False
        light.inputs[1].default_value = SUN_LIT
        light.inputs[2].default_value = AMBIENT
        positive = nodes.new("ShaderNodeMath")
        positive.operation = "MAXIMUM"
        positive.inputs[1].default_value = 0.0
        links.new(facing.outputs["Value"], positive.inputs[0])
        links.new(positive.outputs[0], light.inputs[0])
        links.new(light.outputs[0], ramp.inputs["Fac"])
    shade = lin(SHADOW_TINT)
    elements = ramp.color_ramp.elements
    elements[0].position, elements[0].color = 0.0, shade
    elements[1].position, elements[1].color = 1.0, (1.0, 1.0, 1.0, 1.0)
    for position, value in ((0.34, shade), (0.42, (0.93, 0.93, 0.95, 1.0)), (0.8, (1.0, 1.0, 1.0, 1.0))):
        element = elements.new(position)
        element.color = value
    multiply = nodes.new("ShaderNodeVectorMath")
    multiply.operation = "MULTIPLY"
    links.new(colour.outputs["Color"], multiply.inputs[0])
    links.new(ramp.outputs["Color"], multiply.inputs[1])
    emit = nodes.new("ShaderNodeEmission")
    emit.inputs["Strength"].default_value = 1.0
    links.new(multiply.outputs["Vector"], emit.inputs["Color"])
    links.new(emit.outputs[0], output.inputs["Surface"])
    return material


def outline_material():
    """The inverted hull: ink on faces seen from inside the shell, nothing on the near side."""
    material = bpy.data.materials.new("MC_Outline")
    tree = material.node_tree
    nodes, links = tree.nodes, tree.links
    for node in list(nodes):
        if node.type != "OUTPUT_MATERIAL":
            nodes.remove(node)
    output = next(n for n in nodes if n.type == "OUTPUT_MATERIAL")
    ink = nodes.new("ShaderNodeEmission")
    ink.inputs["Color"].default_value = lin(INK)
    clear = nodes.new("ShaderNodeBsdfTransparent")
    geometry = nodes.new("ShaderNodeNewGeometry")
    pick = nodes.new("ShaderNodeMixShader")
    links.new(geometry.outputs["Backfacing"], pick.inputs[0])
    links.new(ink.outputs[0], pick.inputs[1])
    links.new(clear.outputs[0], pick.inputs[2])
    links.new(pick.outputs[0], output.inputs["Surface"])
    material.use_backface_culling = True
    material.use_backface_culling_shadow = True
    return material


def add_hull(obj, outline, even=True):
    """An inverted-hull outline: a shell pushed out along the normals, faces turned inward. `even`
    keeps a box's faces the full thickness out at its corners; it is off for the monsters, where it
    would throw spikes out of the deep corners of a mouth."""
    mesh = obj.data
    if len(mesh.materials) < 2:
        mesh.materials.append(outline)
    hull = obj.modifiers.new("Outline", "SOLIDIFY")
    hull.thickness = 0.05
    hull.offset = 1.0
    hull.use_even_offset = even
    hull.use_flip_normals = True
    hull.use_rim = False
    hull.material_offset = 1
    return hull


# --------------------------------------------------------------------------- geometry

class Geo:
    """A mesh being built in world or local space, with an sRGB colour on every face."""

    def __init__(self):
        self.bm = bmesh.new()
        self.paint = self.bm.faces.layers.int.new("paint")
        self.palette = []

    def colour(self, faces, code, smooth):
        if code not in self.palette:
            self.palette.append(code)
        index = self.palette.index(code)
        for face in faces:
            face[self.paint] = index
            face.smooth = smooth

    def box(self, centre, size, code, turn=None, smooth=False):
        matrix = Matrix.Translation(centre) @ (turn or Matrix.Identity(4)) @ Matrix.Diagonal((*size, 1.0))
        made = bmesh.ops.create_cube(self.bm, size=1.0, matrix=matrix)
        faces = {f for v in made["verts"] for f in v.link_faces}
        self.colour(faces, code, smooth)
        return faces

    def quad(self, corners, code):
        face = self.bm.faces.new([self.bm.verts.new(c) for c in corners])
        self.colour([face], code, False)
        return face

    def sphere(self, centre, radii, code, cuts=4):
        src = M["quad_sphere"](cuts)
        mapping = {v: self.bm.verts.new(Vector((v.co.x * radii[0], v.co.y * radii[1], v.co.z * radii[2])) + Vector(centre))
                   for v in src.verts}
        faces = [self.bm.faces.new([mapping[v] for v in f.verts]) for f in src.faces]
        src.free()
        self.colour(faces, code, True)
        return faces

    def bands(self, centre, profile, codes, segments=24, smooth=True):
        """A solid of revolution about z: `profile` is (height, radius) from bottom to top, `codes`
        the colour of each band between two profile points; capped at both ends."""
        cx, cy, cz = centre
        rings = []
        for h, r in profile:
            rings.append([self.bm.verts.new((cx + r * math.cos(k / segments * math.tau),
                                             cy + r * math.sin(k / segments * math.tau), cz + h))
                          for k in range(segments)])
        faces = []
        for i, (lower, upper) in enumerate(zip(rings, rings[1:])):
            band = [self.bm.faces.new((lower[k], lower[(k + 1) % segments], upper[(k + 1) % segments], upper[k]))
                    for k in range(segments)]
            self.colour(band, codes[i], smooth)
            faces += band
        bottom = self.bm.faces.new(list(reversed(rings[0])))
        top = self.bm.faces.new(rings[-1])
        self.colour([bottom], codes[0], False)
        self.colour([top], codes[-1], False)
        return faces + [bottom, top]

    def finish(self, name, collection, material, outline=None):
        """The mesh as an object, colours stored as the per-corner layer the toon shader reads."""
        bm = self.bm
        mesh = bpy.data.meshes.new(name)
        bm.to_mesh(mesh)
        bm.free()
        colours = mesh.color_attributes.new(COLOUR_LAYER, "BYTE_COLOR", "CORNER")
        paint = mesh.attributes["paint"]
        palette = [M["srgb"](code) for code in self.palette]
        flat = []
        for poly in mesh.polygons:
            colour = palette[paint.data[poly.index].value]
            flat.extend(colour * poly.loop_total)
        colours.data.foreach_set("color_srgb", flat)
        mesh.attributes.remove(mesh.attributes["paint"])
        mesh.color_attributes.active_color = mesh.color_attributes[COLOUR_LAYER]
        mesh.color_attributes.render_color_index = 0
        mesh.materials.append(material)
        obj = bpy.data.objects.new(name, mesh)
        collection.objects.link(obj)
        if outline is not None:
            add_hull(obj, outline)
        return obj


def facade_windows(geo, origin, right, normal, width, height, rng, lit_share, size=(1.1, 1.3), gap=(0.75, 0.95),
                   bottom=1.3, top=None, fade=0.0, haze=None):
    """A grid of window squares on a wall: `origin` is the wall's bottom-left corner seen from
    outside, `right` runs along it, `normal` points out of it."""
    ww, wh = size
    gx, gz = gap
    top = bottom * 0.7 if top is None else top
    cols = max(1, int((width - 0.6 + gx) / (ww + gx)))
    rows = max(1, int((height - bottom - top + gz) / (wh + gz)))
    used_w = cols * ww + (cols - 1) * gx
    if used_w > width - 0.4:
        cols, used_w = 1, ww
    x0 = (width - used_w) * 0.5
    up = Vector((0.0, 0.0, 1.0))
    lift = normal * 0.03
    for row in range(rows):
        z = bottom + row * (wh + gz)
        for col in range(cols):
            x = x0 + col * (ww + gx)
            code = WINDOW_LIT if rng.random() < lit_share else WINDOW
            if haze:
                code = mix(code, haze, fade)
            a = origin + right * x + up * z + lift
            b = a + right * ww
            geo.quad((a, b, b + up * wh, a + up * wh), code)


def building(geo, centre_x, front_y, width, depth, height, wall, roof, rng, lit_share=0.35, antenna=False,
             fade=0.0, haze=None, windows=(1.1, 1.3), window_gap=(0.75, 0.95), window_bottom=1.3):
    """A pastel box on the ground: windows on the front and both sides, a coloured roof cap, maybe
    an antenna with a red ball. `front_y` is its front face (the side towards the camera)."""
    if haze:
        wall, roof = mix(wall, haze, fade), mix(roof, haze, fade)
    cy = front_y + depth * 0.5
    geo.box(Vector((centre_x, cy, height * 0.5)), (width, depth, height), wall)
    geo.box(Vector((centre_x, cy, height + 0.2)), (width + 0.36, depth + 0.36, 0.4), roof)
    x0, x1 = centre_x - width * 0.5, centre_x + width * 0.5
    y0, y1 = front_y, front_y + depth
    faces = [
        (Vector((x0, y0, 0.0)), Vector((1.0, 0.0, 0.0)), Vector((0.0, -1.0, 0.0)), width),
        (Vector((x1, y0, 0.0)), Vector((0.0, 1.0, 0.0)), Vector((1.0, 0.0, 0.0)), depth),
        (Vector((x0, y1, 0.0)), Vector((0.0, -1.0, 0.0)), Vector((-1.0, 0.0, 0.0)), depth),
    ]
    for origin, right, normal, span in faces:
        facade_windows(geo, origin, right, normal, span, height, rng, lit_share, windows, window_gap,
                       bottom=window_bottom, fade=fade, haze=haze)
    if antenna:
        pole_h = rng.uniform(1.4, 2.2)
        ax = centre_x + rng.uniform(-0.25, 0.25) * width
        geo.bands((ax, cy, height + 0.4), [(0.0, 0.09), (pole_h, 0.07)], [mix(ANTENNA_POLE, haze, fade) if haze else ANTENNA_POLE],
                  segments=8)
        geo.sphere((ax, cy, height + 0.4 + pole_h + 0.22), (0.3, 0.3, 0.3), mix(ANTENNA_BALL, haze, fade) if haze else ANTENNA_BALL, cuts=3)


def tree(geo, x, y, size, rng):
    geo.bands((x, y, 0.0), [(0.0, 0.2 * size), (1.3 * size, 0.16 * size)], [TRUNK], segments=10)
    r = 1.15 * size
    geo.sphere((x, y, 1.3 * size + r * 0.8), (r, r, r * 0.95), TREE, cuts=4)
    for _ in range(2):
        a = rng.uniform(0.0, math.tau)
        geo.sphere((x + math.cos(a) * r * 0.6, y + math.sin(a) * r * 0.5 + 0.2, 1.3 * size + r * 0.55),
                   (r * 0.62,) * 3, TREE_DARK if rng.random() < 0.5 else TREE, cuts=3)


def cloud(geo, x, y, z, size, rng):
    puffs = [(0.0, 0.0, 1.0), (-1.1, 0.0, 0.72), (1.05, 0.05, 0.78), (-0.5, 0.1, 0.85), (0.55, -0.05, 0.9)]
    for px, pz, r in puffs:
        rr = r * size * rng.uniform(0.92, 1.08)
        geo.sphere((x + px * size * 1.2, y, z + pz * size + rr * 0.35), (rr * 1.15, rr * 0.7, rr * 0.82), CLOUD, cuts=4)


def icing_edge(a):
    """How far up the donut's tube (sine of the angle round it) the icing stops, at `a` round the ring."""
    return 0.24 + 0.2 * math.sin(5 * a + 0.4) + 0.08 * math.sin(13 * a + 1.3)


def torus(geo, major, minor, icing, dough, segments=(72, 30)):
    """A donut lying on local z: dough underneath, wavy icing on top (pushed out a little)."""
    n_major, n_minor = segments
    rings = []
    for i in range(n_major):
        a = i / n_major * math.tau
        ring = []
        for j in range(n_minor):
            b = j / n_minor * math.tau
            ring.append(geo.bm.verts.new(((major + minor * math.cos(b)) * math.cos(a),
                                          (major + minor * math.cos(b)) * math.sin(a), minor * math.sin(b))))
        rings.append(ring)
    iced, plain = [], []
    for i in range(n_major):
        a = (i + 0.5) / n_major * math.tau
        edge = icing_edge(a)
        for j in range(n_minor):
            b = (j + 0.5) / n_minor * math.tau
            face = geo.bm.faces.new((rings[i][j], rings[(i + 1) % n_major][j],
                                     rings[(i + 1) % n_major][(j + 1) % n_minor], rings[i][(j + 1) % n_minor]))
            (iced if math.sin(b) > edge else plain).append(face)
    geo.colour(iced, icing, True)
    geo.colour(plain, dough, True)
    iced_set = set(iced)
    for v in {v for f in iced for v in f.verts}:
        if all(f in iced_set for f in v.link_faces):
            a = math.atan2(v.co.y, v.co.x)
            centre = Vector((major * math.cos(a), major * math.sin(a), 0.0))
            v.co = centre + (v.co - centre) * 1.06


# --------------------------------------------------------------------------- monsters

PART_SCENE = "MonsterParts"


def build_monster_parts(material, outline):
    """The four rigged monsters, built once by monsters.py into their own scene, each part outlined."""
    scene = bpy.data.scenes.new(PART_SCENE)
    layer = scene.view_layers[0]
    for name, spec in M["MONSTERS"].items():
        rig = M["build_monster"](scene, name, spec, material, layer)
        for child in rig.children:
            add_hull(child, outline, even=False)
    return scene


class Card:
    """One card: its scene, what the camera must frame, and outlines to size by distance."""

    def __init__(self, name, toon, outline, seed, samples, scale, engine, scene=None):
        self.name = name
        self.scene = scene or bpy.data.scenes.new(name)
        self.scene.name = name
        self.collection = self.scene.collection
        self.toon, self.outline = toon, outline
        self.rng = random.Random(seed)
        self.subjects = []           # objects the camera keeps in frame
        self.hull_groups = []        # (objects, line width in px)
        self.engine = engine
        setup_render(self.scene, samples, scale, engine)

    # -- monsters

    def monster(self, name, x, y, yaw, pose, spread=(0.0, 0.0), stretch=(1.0, 1.0), z=0.0):
        """A copy of a built monster standing at (x, y), turned `yaw` degrees from facing the camera
        (positive turns it to face the picture's right), posed by `pose` (a monsters.Pose)."""
        src = bpy.data.objects[name + "_Rig"]
        rig = src.copy()
        rig.name = "%s_%s_Rig" % (self.name, name)
        self.collection.objects.link(rig)
        parts = []
        for child in src.children:
            part = child.copy()
            part.name = "%s_%s" % (self.name, child.name)
            part.parent = rig
            self.collection.objects.link(part)
            parts.append(part)
        rig.location = (x, y, z)
        rig.rotation_euler = (math.pi / 2.0, 0.0, math.radians(yaw))
        for bone in rig.pose.bones:
            bone.rotation_mode = "ZXY"
        apply_pose(rig, pose, spread, stretch)
        self.subjects += parts
        self.hull_groups.append((parts, LINE_PX_MONSTER))
        return rig, parts

    def hoist(self, rig, parts, width, depth, height, wall, roof, tilt=(0.0, 0.0, 0.0), sink=0.16):
        """A small building resting on the monster's raised hands."""
        layer = self.scene.view_layers[0]
        layer.update()
        graph = layer.depsgraph
        tips = []
        for part in parts:
            if part.parent_bone in (M["ARM_LEFT"], M["ARM_RIGHT"]):
                points = world_points([part], graph)
                tips.append(Vector(points[np.argmax(points[:, 2])]))
        mid = (tips[0] + tips[1]) * 0.5
        # Never down into the head or horns, even if the hands reach less high.
        head = world_points([p for p in parts if p.parent_bone not in (M["ARM_LEFT"], M["ARM_RIGHT"])], graph)
        bottom = max(min(t.z for t in tips) - sink, float(head[:, 2].max()) + 0.06)
        print("%s hoist: hands at %.2f, head top %.2f, building bottom %.2f"
              % (self.name, min(t.z for t in tips), float(head[:, 2].max()), bottom))
        obj = self.small_building("Held", width, depth, height, wall, roof)
        obj.location = (mid.x, mid.y, bottom)
        obj.rotation_euler = (math.radians(tilt[0]), math.radians(tilt[1]), rig.rotation_euler.z + math.radians(tilt[2]))
        return obj

    def small_building(self, label, width, depth, height, wall, roof, antenna=True, lit_share=0.5):
        """A little building with its origin at the middle of its bottom, for lifting or throwing."""
        geo = Geo()
        rng = random.Random(len(label) * 7 + int(width * 10))
        size, gap = (0.42, 0.5), (0.28, 0.32)
        building(geo, 0.0, -depth * 0.5, width, depth, height, wall, roof, rng, lit_share=lit_share, antenna=False,
                 windows=size, window_gap=gap, window_bottom=0.45)
        # Windows on the back too, for a building that turns in the air.
        facade_windows(geo, Vector((width * 0.5, depth * 0.5, 0.0)), Vector((-1.0, 0.0, 0.0)), Vector((0.0, 1.0, 0.0)),
                       width, height, rng, lit_share, size, gap, bottom=0.45)
        if antenna:
            geo.bands((width * 0.18, 0.0, height + 0.4), [(0.0, 0.06), (0.85, 0.05)], [ANTENNA_POLE], segments=8)
            geo.sphere((width * 0.18, 0.0, height + 1.4), (0.2, 0.2, 0.2), ANTENNA_BALL, cuts=3)
        obj = geo.finish("%s_%s" % (self.name, label), self.collection, self.toon, self.outline)
        self.subjects.append(obj)
        self.hull_groups.append(([obj], LINE_PX_MONSTER * 0.85))
        return obj

    def spark(self, x, y, z, size=1.0, turn=0.0):
        """Three yellow shards bursting from a point, like the UI's deco-spark, facing the camera."""
        geo = Geo()
        for k, (angle, length) in enumerate(((-38.0, 1.0), (0.0, 1.2), (38.0, 1.0))):
            a = math.radians(angle + turn)
            direction = Vector((math.sin(a), 0.0, math.cos(a)))
            centre = Vector((x, y, z)) + direction * (0.95 + length * 0.5) * size
            spin = Matrix.Rotation(-a, 4, "Y")
            geo.box(centre, (0.3 * size, 0.12 * size, length * size), "F9D84A", turn=spin)
        obj = geo.finish("%s_Spark%d" % (self.name, len(self.subjects)), self.collection, self.toon, self.outline)
        self.subjects.append(obj)
        self.hull_groups.append(([obj], LINE_PX_SCENERY))
        return obj

    # -- backdrop

    def city(self, rows, sky_haze, ground, trees_y=None, tree_count=6, sidewalk=True, clear_x=None):
        """Rows of buildings across the back: each row is (front y, height range, depth, fade to haze,
        x range). `clear_x` leaves a gap (x0, x1) in the first row so a far monster stands in a street."""
        rng = self.rng
        floor = Geo()
        floor.quad(((-400.0, -60.0, 0.0), (400.0, -60.0, 0.0), (400.0, 400.0, 0.0), (-400.0, 400.0, 0.0)), ground)
        floor.finish("%s_Ground" % self.name, self.collection, self.toon)
        if sidewalk:
            walk = Geo()
            first = rows[0][0]
            walk.box(Vector((0.0, first - 1.2, 0.11)), (300.0, 3.2, 0.22), SIDEWALK)
            obj = walk.finish("%s_Sidewalk" % self.name, self.collection, self.toon, self.outline)
            self.hull_groups.append(([obj], LINE_PX_SCENERY))
        previous = None
        for index, (front, (h_lo, h_hi), depth, fade, (x_lo, x_hi)) in enumerate(rows):
            geo = Geo()
            x = x_lo + rng.uniform(0.0, 2.0)
            while x < x_hi:
                width = rng.uniform(4.2, 7.2)
                centre = x + width * 0.5
                if index == 0 and clear_x and clear_x[0] - width * 0.5 < centre < clear_x[1] + width * 0.5:
                    x = clear_x[1] + rng.uniform(0.5, 1.5)
                    continue
                wall = rng.choice([w for w in WALLS if w != previous])
                previous = wall
                building(geo, centre, front + rng.uniform(-0.6, 0.6), width, depth, rng.uniform(h_lo, h_hi), wall,
                         rng.choice(ROOFS), rng, lit_share=0.3, antenna=rng.random() < 0.35, fade=fade, haze=sky_haze)
                x += width + rng.uniform(0.7, 1.8)
            obj = geo.finish("%s_City%d" % (self.name, index), self.collection, self.toon, self.outline)
            self.hull_groups.append(([obj], LINE_PX_SCENERY))
        if trees_y is not None:
            geo = Geo()
            xs = sorted(rng.uniform(-24.0, 24.0) for _ in range(tree_count))
            for tx in xs:
                tree(geo, tx, trees_y + rng.uniform(-0.4, 0.4), rng.uniform(0.85, 1.1), rng)
            obj = geo.finish("%s_Trees" % self.name, self.collection, self.toon, self.outline)
            self.hull_groups.append(([obj], LINE_PX_SCENERY))

    def clouds(self, spots):
        geo = Geo()
        for x, y, z, size in spots:
            cloud(geo, x, y, z, size, self.rng)
        obj = geo.finish("%s_Clouds" % self.name, self.collection, self.toon, self.outline)
        self.hull_groups.append(([obj], LINE_PX_SCENERY))

    # -- camera

    def shoot(self, height, pitch, box, lens=40.0, yaw=0.0):
        """A camera `height` up, tilted up by `pitch` degrees, moved and shifted until the subjects
        fill `box` (x0, x1, y0, y1 as shares of the picture) and touch it on one side."""
        scene = self.scene
        cam_data = bpy.data.cameras.new(self.name + "_Camera")
        cam_data.lens = lens
        cam_data.sensor_fit = "HORIZONTAL"
        cam_data.sensor_width = 36.0
        cam_data.clip_start = 0.1
        cam_data.clip_end = 1000.0
        cam = bpy.data.objects.new(self.name + "_Camera", cam_data)
        self.collection.objects.link(cam)
        scene.camera = cam
        cam.rotation_euler = Euler((math.radians(90.0 + pitch), 0.0, math.radians(yaw)))
        forward = cam.rotation_euler.to_matrix() @ Vector((0.0, 0.0, -1.0))
        flat = Vector((forward.x, forward.y, 0.0)).normalized()

        def fit():
            layer = scene.view_layers[0]
            layer.update()
            points = world_points(self.subjects, layer.depsgraph)
            centre = points.mean(axis=0)
            cam.location = Vector((centre[0], centre[1], height)) - flat * 14.0
            cam_data.shift_x = cam_data.shift_y = 0.0
            for _ in range(14):
                x, y, depth = project(cam, points)
                bx0, bx1, by0, by1 = x.min(), x.max(), y.min(), y.max()
                cam_data.shift_x += (bx0 + bx1) * 0.5 - (box[0] + box[1]) * 0.5
                # Feet on the bottom margin; whatever is left over goes to the sky.
                cam_data.shift_y += (by0 - box[2]) * HEIGHT / WIDTH
                grow = max((bx1 - bx0) / (box[1] - box[0]), (by1 - by0) / (box[3] - box[2]))
                cam.location = cam.location - flat * (float(np.median(depth)) * (1.0 - grow) * -1.0)
            return points

        fit()
        self.size_outlines(cam)
        points = fit()
        self.size_outlines(cam)
        x, y, _ = project(cam, points)
        return cam, (float(x.min()), float(x.max()), float(y.min()), float(y.max()))

    def size_outlines(self, cam):
        """Every outline the same width on screen: thickness grows with distance from the camera."""
        focal_px = cam.data.lens / cam.data.sensor_width * WIDTH
        forward = cam.rotation_euler.to_matrix() @ Vector((0.0, 0.0, -1.0))
        for objects, px in self.hull_groups:
            depths = []
            for obj in objects:
                corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
                centre = sum(corners, Vector()) / 8.0
                depths.append(max((centre - cam.location).dot(forward), 1.0))
            for obj, depth in zip(objects, depths):
                # A monster's parts share one width (its body's distance), scenery is per object.
                use = depths[0] if px == LINE_PX_MONSTER else depth
                for modifier in obj.modifiers:
                    if modifier.type == "SOLIDIFY":
                        modifier.thickness = px * use / focal_px

    # -- light

    def light(self, sky_top, sky_horizon):
        scene = self.scene
        world = bpy.data.worlds.new(self.name + "_Sky")
        scene.world = world
        tree = world.node_tree
        nodes, links = tree.nodes, tree.links
        for node in list(nodes):
            if node.type != "OUTPUT_WORLD":
                nodes.remove(node)
        output = next(n for n in nodes if n.type == "OUTPUT_WORLD")
        coords = nodes.new("ShaderNodeTexCoord")
        split = nodes.new("ShaderNodeSeparateXYZ")
        links.new(coords.outputs["Window"], split.inputs[0])
        ramp = nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].position = 0.25
        ramp.color_ramp.elements[0].color = lin(sky_horizon)
        ramp.color_ramp.elements[1].position = 1.0
        ramp.color_ramp.elements[1].color = lin(sky_top)
        links.new(split.outputs["Y"], ramp.inputs["Fac"])
        seen = nodes.new("ShaderNodeBackground")
        links.new(ramp.outputs["Color"], seen.inputs["Color"])
        links.new(seen.outputs[0], output.inputs["Surface"])

        sun_data = bpy.data.lights.new(self.name + "_Sun", "SUN")
        sun_data.energy = SUN_LIT * math.pi
        sun_data.angle = math.radians(2.0)
        sun = bpy.data.objects.new(self.name + "_Sun", sun_data)
        self.collection.objects.link(sun)
        sun.rotation_euler = SUN_TRAVEL.to_track_quat("-Z", "Y").to_euler()


# --------------------------------------------------------------------------- posing and measuring

def pose(clip=None, phase=0.0, **fields):
    """A monsters.Pose from a clip function at a phase (0 to 1), with fields overridden."""
    result = M[clip](phase) if clip else M["Pose"]()
    for key, value in fields.items():
        setattr(result, key, value)
    return result


def apply_pose(rig, the_pose, spread, stretch):
    """Sets the bones from a Pose, then spreads the arms sideways (degrees, outward positive) and
    stretches them along their length (a cartoon reach)."""
    for bone, prop, values in M["channels"](the_pose, False):
        setattr(rig.pose.bones[bone], prop, values)
    for bone, angle, length in ((M["ARM_LEFT"], spread[0], stretch[0]), (M["ARM_RIGHT"], -spread[1], stretch[1])):
        pose_bone = rig.pose.bones[bone]
        turn = pose_bone.rotation_euler.copy()
        turn.z = math.radians(angle)
        pose_bone.rotation_euler = turn
        pose_bone.scale = (1.0, length, 1.0)


def world_points(objects, graph):
    """Every vertex of the objects as evaluated (outline shells included), in world space."""
    arrays = []
    for obj in objects:
        evaluated = obj.evaluated_get(graph)
        mesh = evaluated.to_mesh()
        count = len(mesh.vertices)
        co = np.empty(count * 3, dtype=np.float32)
        mesh.vertices.foreach_get("co", co)
        matrix = np.array(evaluated.matrix_world, dtype=np.float64)
        arrays.append(co.reshape(count, 3).astype(np.float64) @ matrix[:3, :3].T + matrix[:3, 3])
        evaluated.to_mesh_clear()
    return np.concatenate(arrays)


def project(cam, points):
    """Points as shares of the picture (x right, y up, 0 to 1 inside) and their depth."""
    matrix = Matrix.LocRotScale(cam.location, cam.rotation_euler.to_quaternion(), None)
    rot = np.array(matrix.to_3x3(), dtype=np.float64)
    local = (points - np.array(cam.location)) @ rot
    depth = -local[:, 2]
    k = cam.data.lens / cam.data.sensor_width
    x = 0.5 + local[:, 0] / depth * k - cam.data.shift_x
    y = 0.5 + (local[:, 1] / depth * k - cam.data.shift_y) * WIDTH / HEIGHT
    return x, y, depth


def setup_render(scene, samples, scale, engine):
    try:
        scene.render.engine = engine
    except TypeError as error:
        raise SystemExit("render engine %s not available: %s" % (engine, error))
    scene.render.resolution_x = WIDTH
    scene.render.resolution_y = HEIGHT
    scene.render.resolution_percentage = scale
    scene.render.film_transparent = False
    scene.render.use_freestyle = False
    settings = scene.render.image_settings
    settings.file_format = "PNG"
    settings.color_mode = "RGB"
    settings.color_depth = "8"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    if engine == "CYCLES":
        scene.cycles.device = "CPU"
        scene.cycles.samples = max(16, samples // 2)
        scene.cycles.use_denoising = True
    else:
        scene.eevee.taa_render_samples = samples
        if hasattr(scene.eevee, "indirect_light_intensity"):
            scene.eevee.indirect_light_intensity = 0.0


# --------------------------------------------------------------------------- the five cards

CITY_HAZE = "E6EEFA"


def default_rows(haze_far=0.25):
    return [
        (12.0, (5.0, 9.0), 5.0, 0.0, (-34.0, 34.0)),
        (21.0, (9.0, 15.0), 6.0, 0.12, (-44.0, 44.0)),
        (32.0, (12.0, 19.0), 7.0, haze_far, (-56.0, 56.0)),
    ]


def card_versus2(card):
    """Two monsters squaring off: Mungchi hoists a little building overhead, Todol roars back."""
    card.light("8CC8F4", "DDF1FF")
    card.city(default_rows(), CITY_HAZE, "D6D0E6", trees_y=9.0, tree_count=7)
    card.clouds([(-16.0, 70.0, 30.0, 4.5), (14.0, 80.0, 36.0, 5.0), (34.0, 75.0, 26.0, 4.0)])
    rig, parts = card.monster("Mungchi", -2.7, 0.0, 24.0,
                              pose(body_scale=(1.07, 0.94, 1.07), body_turn=(-5.0, 0.0, 4.0), arm_left=-168.0, arm_right=-168.0),
                              spread=(-9.0, -9.0), stretch=(1.52, 1.52))
    card.hoist(rig, parts, 2.4, 1.8, 2.5, "6F7FD0", "EE7393", tilt=(0.0, -9.0, 0.0))
    card.monster("Todol", 2.9, 0.8, -26.0, pose("roar", 0.4), spread=(18.0, 18.0))
    card.spark(0.6, 0.4, 4.3, size=0.6, turn=-8.0)
    return card.shoot(1.3, 5.0, (0.08, 0.92, 0.08, 0.90))


def card_versus3(card):
    """Three in a scuffle: Joreumi leaps in the middle, Mungchi swings, Todol has just thrown a building."""
    card.light("A3B5F2", "E9E6FF")
    card.city(default_rows(0.3), "ECE9FF", "D9D2EA", trees_y=9.0, tree_count=6)
    card.clouds([(-20.0, 75.0, 32.0, 5.0), (10.0, 85.0, 38.0, 4.5)])
    card.monster("Joreumi", 0.2, 1.6, -4.0, pose("celebrate_hop", 0.22, arm_left=-168.0, arm_right=-168.0),
                 spread=(28.0, 28.0), stretch=(1.3, 1.3))
    card.monster("Mungchi", -4.4, 0.0, 34.0,
                 pose(body_turn=(10.0, 0.0, -6.0), arm_left=-105.0, arm_right=-40.0, step_left=(0.0, 0.0, 0.35)),
                 spread=(10.0, 8.0))
    card.monster("Todol", 4.6, 0.3, -32.0,
                 pose(body_turn=(12.0, 0.0, 5.0), arm_left=-70.0, arm_right=-70.0, step_right=(0.0, 0.0, 0.4)),
                 spread=(6.0, 6.0))
    flying = card.small_building("Flying", 2.0, 1.5, 2.2, "F48FB1", "7C8BD9")
    flying.location = (-2.0, 0.6, 5.0)
    flying.rotation_euler = (math.radians(-6.0), math.radians(-28.0), math.radians(16.0))
    card.spark(-4.4, 0.0, 4.2, size=0.55, turn=-20.0)
    return card.shoot(1.3, 5.0, (0.08, 0.92, 0.08, 0.86))


def card_versus4(card):
    """All four: Suyeomi hoists a building at the back, the others crowd round."""
    card.light("8DD2EA", "E2F7F4")
    card.city(default_rows(), "E6F6F5", "D4D0E4", trees_y=9.5, tree_count=7)
    card.clouds([(-24.0, 75.0, 33.0, 4.5), (6.0, 82.0, 38.0, 5.0), (30.0, 70.0, 28.0, 4.0)])
    rig, parts = card.monster("Suyeomi", 1.8, 2.6, -8.0,
                              pose(body_scale=(1.05, 0.96, 1.05), arm_left=-170.0, arm_right=-170.0),
                              spread=(-6.0, -6.0), stretch=(1.62, 1.62))
    card.hoist(rig, parts, 2.2, 1.7, 2.3, "A694EE", "F9D84A", tilt=(0.0, 8.0, 0.0))
    card.monster("Todol", -5.9, 2.4, 20.0, pose("roar", 0.45), spread=(22.0, 22.0))
    card.monster("Mungchi", -2.2, -0.6, 10.0, pose("celebrate_hop", 0.2, arm_left=-150.0, arm_right=-150.0), spread=(20.0, 20.0))
    card.monster("Joreumi", 5.9, -0.2, -24.0,
                 pose(body_turn=(8.0, 0.0, 0.0), arm_left=-95.0, arm_right=-95.0), spread=(12.0, 12.0))
    return card.shoot(1.3, 5.0, (0.08, 0.92, 0.08, 0.90))


def card_solo(card):
    """Solo against the computer: a confident Mungchi up front, Joreumi waiting down the street."""
    card.light("98C3F2", "FFE4D4")
    rows = [
        (20.0, (6.0, 10.0), 5.0, 0.0, (-40.0, 40.0)),
        (30.0, (10.0, 16.0), 6.0, 0.14, (-50.0, 50.0)),
        (42.0, (13.0, 20.0), 7.0, 0.3, (-64.0, 64.0)),
    ]
    card.city(rows, "FFEDE4", "D8D0E4", trees_y=17.0, tree_count=8, clear_x=(3.0, 10.0))
    card.clouds([(-14.0, 85.0, 36.0, 5.0), (22.0, 90.0, 42.0, 5.5)])
    card.monster("Mungchi", -2.2, 0.0, 14.0,
                 pose(body_turn=(-9.0, 0.0, -4.0), body_scale=(1.04, 1.03, 1.04), arm_left=-158.0, arm_right=-158.0),
                 spread=(34.0, 34.0))
    card.monster("Joreumi", 4.6, 12.5, -26.0, pose(arm_left=-150.0, arm_right=-150.0, body_turn=(6.0, 0.0, 0.0)),
                 spread=(18.0, 18.0))
    return card.shoot(1.2, 6.0, (0.08, 0.92, 0.08, 0.84))


def card_training(card):
    """Training: Mungchi hops towards a big pink donut on a lawn, cones laid out."""
    card.light("8DCEF2", "E8F8DC")
    rows = [
        (22.0, (5.0, 8.0), 5.0, 0.1, (-44.0, 44.0)),
        (32.0, (8.0, 13.0), 6.0, 0.25, (-56.0, 56.0)),
    ]
    card.city(rows, "EEF8EA", "B4DC7C", trees_y=16.0, tree_count=10, sidewalk=False)
    card.clouds([(-18.0, 80.0, 30.0, 5.0), (16.0, 85.0, 36.0, 4.5)])
    path = Geo()
    path.box(Vector((0.0, 1.0, 0.015)), (40.0, 3.4, 0.03), "F4E6CF")
    path.finish("training_Path", card.collection, card.toon)
    card.monster("Mungchi", -3.0, 0.2, 30.0, pose("celebrate_hop", 0.24, arm_left=-150.0, arm_right=-150.0), spread=(18.0, 18.0))
    # The donut, standing up, its iced face turned half to the camera and half to Mungchi, so its side shows.
    geo = Geo()
    major, minor = 1.22, 0.62
    torus(geo, major, minor, "F48FB1", "F2C48D")
    donut = geo.finish("training_Donut", card.collection, card.toon, card.outline)
    mesh = donut.data
    # Sprinkles on the icing only, kept off its wavy edge and off the donut's outline.
    sprinkles = Geo()
    colours = ["F9D84A", "8DC63F", "5B6BB5", "FFFFFF", "7FD3F7", "FF7A59"]
    rng = card.rng
    placed = 0
    while placed < 46:
        a = rng.uniform(0.0, math.tau)
        b = rng.uniform(0.0, math.pi)
        if math.sin(b) < max(icing_edge(a) + 0.12, 0.64):
            continue
        out = Vector((math.cos(b) * math.cos(a), math.cos(b) * math.sin(a), math.sin(b)))
        spot = Vector((major * math.cos(a), major * math.sin(a), 0.0)) + out * (minor * 1.06 + 0.02)
        turn = out.to_track_quat("Z", "Y").to_matrix().to_4x4() @ Matrix.Rotation(rng.uniform(0, math.pi), 4, "Z")
        sprinkles.box(spot, (0.26, 0.075, 0.075), rng.choice(colours), turn=turn, smooth=False)
        placed += 1
    bits = sprinkles.finish("training_Sprinkles", card.collection, card.toon)
    bits.parent = donut
    donut.rotation_euler = (math.radians(72.0), 0.0, math.radians(-38.0))
    donut.location = (3.1, 1.2, 0.0)
    card.scene.view_layers[0].update()
    low = min((donut.matrix_world @ v.co).z for v in mesh.vertices)
    donut.location.z = -low - 0.05
    card.subjects.append(donut)
    card.hull_groups.append(([donut], LINE_PX_MONSTER))
    cones = Geo()
    for x, y, s in ((-0.3, -1.3, 1.0), (5.7, -0.4, 0.95), (-6.0, 2.2, 0.9)):
        cones.box(Vector((x, y, 0.07 * s)), (0.95 * s, 0.95 * s, 0.14 * s), "F07A3A")
        cones.bands((x, y, 0.14 * s), [(0.0, 0.42 * s), (0.42 * s, 0.31 * s), (0.66 * s, 0.24 * s), (1.12 * s, 0.07 * s)],
                    ["FF8A3D", "FFFFFF", "FF8A3D"], segments=20)
    obj = cones.finish("training_Cones", card.collection, card.toon, card.outline)
    card.subjects.append(obj)
    card.hull_groups.append(([obj], LINE_PX_MONSTER * 0.85))
    return card.shoot(1.2, 6.0, (0.08, 0.92, 0.08, 0.78))


def card_online(card):
    """Online (story 088): all four monsters from all over gathered under a radio tower sending out its signal."""
    card.light("8FB8F2", "E4ECFF")
    card.city(default_rows(0.3), "E8EEFF", "D3CFE6", trees_y=10.0, tree_count=6, clear_x=(-2.2, 2.2))
    card.clouds([(-22.0, 78.0, 32.0, 4.5), (20.0, 84.0, 36.0, 5.0)])
    # The tower: red and white bands narrowing upward, a glowing ball on top, three arcs of signal each side.
    tower = Geo()
    heights = [0.0, 1.6, 3.2, 4.6, 5.8, 6.8, 7.5]
    radii = [0.95, 0.8, 0.64, 0.5, 0.38, 0.27, 0.18]
    tower.bands((0.0, 7.0, 0.0), list(zip(heights, radii)), ["EE4A57", "FFFFFF", "EE4A57", "FFFFFF", "EE4A57", "FFFFFF"], segments=20)
    tower.sphere((0.0, 7.0, 8.05), (0.62, 0.62, 0.62), "F9D84A", cuts=4)
    for side in (-1.0, 1.0):
        for ring, radius in enumerate((1.35, 2.15, 2.95)):
            steps = 7 + ring * 2
            for k in range(steps):
                a = math.radians(-46.0 + 92.0 * k / (steps - 1))
                centre = Vector((side * math.cos(a) * radius, 6.6, 8.05 + math.sin(a) * radius))
                spin = Matrix.Rotation(-side * a, 4, "Y")
                tower.box(centre, (0.2, 0.2, 0.34 + ring * 0.06), "F9D84A", turn=spin)
    obj = tower.finish("online_Tower", card.collection, card.toon, card.outline)
    card.subjects.append(obj)
    card.hull_groups.append(([obj], LINE_PX_MONSTER * 0.85))
    # The four, come together in front of it.
    card.monster("Todol", -6.4, 1.4, 26.0, pose("roar", 0.42), spread=(20.0, 20.0))
    card.monster("Mungchi", -2.3, -0.4, 10.0, pose("celebrate_hop", 0.2, arm_left=-150.0, arm_right=-150.0), spread=(20.0, 20.0))
    card.monster("Joreumi", 2.3, -0.2, -12.0, pose(arm_left=-160.0, arm_right=-60.0, body_turn=(6.0, 0.0, 0.0)), spread=(14.0, 10.0))
    card.monster("Suyeomi", 6.4, 1.2, -26.0, pose("celebrate_hop", 0.3, arm_left=-140.0, arm_right=-140.0), spread=(18.0, 18.0))
    return card.shoot(1.3, 5.0, (0.08, 0.92, 0.08, 0.92))


CARDS = {"versus2": (card_versus2, 2), "versus3": (card_versus3, 3), "versus4": (card_versus4, 4),
         "solo": (card_solo, 5), "training": (card_training, 6), "online": (card_online, 7)}


# --------------------------------------------------------------------------- main

def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = dict(zip(args[::2], args[1::2]))
    out_dir = os.path.abspath(options.get("--out", os.path.join(REPO, "Assets", "Resources", "UI", "modes")))
    blend = options.get("--blend", os.path.join(REPO, "art", "mode-cards", "mode_cards.blend"))
    only = options["--only"].split(",") if "--only" in options else list(CARD_NAMES)
    scale = int(options.get("--scale", "100"))
    samples = int(options.get("--samples", "64"))
    engine = {"eevee": "BLENDER_EEVEE", "cycles": "CYCLES"}[options.get("--engine", "eevee")]

    started = time.time()
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    first = bpy.context.scene
    toon = toon_material("shader_to_rgb" if engine == "BLENDER_EEVEE" else "normal")
    outline = outline_material()
    build_monster_parts(toon, outline)
    print("monsters built in %.1fs" % (time.time() - started))

    cards = {}
    for name in CARD_NAMES:
        build, seed = CARDS[name]
        # The first card takes over the start-up scene, so the .blend opens on it.
        card = Card(name, toon, outline, seed, samples, scale, engine, first if name == CARD_NAMES[0] else None)
        cam, frame = build(card)
        cards[name] = card
        print("%s: subjects span x %.3f-%.3f, y %.3f-%.3f; camera %s shift %.3f %.3f"
              % (name, frame[0], frame[1], frame[2], frame[3], tuple(round(c, 2) for c in cam.location),
                 cam.data.shift_x, cam.data.shift_y))

    os.makedirs(out_dir, exist_ok=True)
    for name in only:
        scene = cards[name].scene
        scene.render.filepath = os.path.join(out_dir, name + ".png")
        t = time.time()
        bpy.ops.render.render(write_still=True, scene=scene.name)
        print("rendered %s in %.1fs" % (scene.render.filepath, time.time() - t))

    if blend.lower() != "none":
        path = os.path.abspath(blend)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        # A render started inside the .blend goes beside it, never over the game's copies.
        for name in CARD_NAMES:
            cards[name].scene.render.filepath = "//renders/%s" % name
        if os.path.exists(path):
            os.remove(path)     # rebuilt from scratch, so no .blend1 backup is kept
        bpy.ops.wm.save_as_mainfile(filepath=path, compress=True)
        print("wrote", path)
    print("done in %.1fs" % (time.time() - started))


if __name__ == "__main__":
    main(sys.argv)
