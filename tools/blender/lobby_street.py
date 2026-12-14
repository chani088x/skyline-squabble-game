"""A draft of the signboard lobby (2026-11-29): a short pedestrian street with the player's monster on
its podium in the middle, and on each side two toy shop buildings whose signboards are the menu:
the shop (상점) and dress-up (꾸미기) on the left, achievements (도전 과제) and the battle pass (배틀 패스)
on the right. The city carries on behind; there is no arena at the end (the user's call).

Concept art: design/art/ui-signboard-lobby/ (a-overview.png, b-camera-turn.png, c-layout-plan.png).

Everything is in Blender's axes (x right, y away from the camera, z up, metres) at the game's monster
scale of two: the podium's top is 2.8 m up, the monster stands 7.2 m tall, and the camera stands
where the home stage puts it (HomeStage.CameraPose: 26 m in front, 11.8 m up, looking at 5.2 m,
52.15 degrees high). Meshes carry vertex colours (sRGB) like the podium and the monsters; the draft
render lights them with a two-tone toon ramp and draws a navy outline.

Run headless from the repo root (Blender 5.x):
    blender -b --factory-startup -P tools/blender/lobby_street.py -- --renders design/art/ui-signboard-lobby/draft --blend art/lobby/lobby_street.blend --fbx Assets/Game/Art/Props
Options after "--":
    --renders <dir>   renders the lobby from the home camera and from each signboard's camera
    --blend <path>    saves the .blend
    --fbx <dir>       writes each shop as <dir>/Lobby<Name>.fbx (story 053: the game's lobby is the city
                      copied, with these four in it) and <dir>/LobbyShops.json, where each sign stands;
                      and <dir>/LobbyStreet.fbx, the street round them as drafted here (the ground, the
                      street and its dressing, the trees and lamps, the houses near it), cut to the
                      ground the game clears for it (EXPORT_ALONG, EXPORT_ACROSS).
                      A sign's face is mapped by its UV onto the signs' picture; draw that next with
                      python tools/blender/lobby_sign_pictures.py (it reads the JSON), once per change.
"""
import math
import os
import random
import sys
from functools import partial

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
from lobby_shapes import (TILE_OF_ICON, crown_outline, label_outline, notch_of, sign_layout, sign_uv,  # noqa: E402
                          star_outline, trophy_outline)

# The signs' picture the draft renders show (drawn by lobby_sign_pictures.py; the game swaps in the English one).
SIGN_PICTURE = os.path.join(REPO, "Assets", "Game", "Art", "Props", "LobbySigns.ko.png")
WHITE = "FFFFFF"
FONT = os.path.join(REPO, "Assets", "Resources", "Fonts", "DoHyeon-Regular.ttf")
COLOUR_LAYER = "Col"

SCALE = 2.0                       # GameConfig.MonsterScale
PODIUM_TOP = 1.4 * SCALE          # the podium's depth, times the scale
# The monster stands between the near pair of shops and the far pair (the user's call), 9 m up the
# street; the camera stays where the home stage put it for a monster at the street's start, and looks
# at the monster there, so the monster stands among the buildings rather than in front of them.
MONSTER_Y = 9.0
FOCUS = Vector((0.0, MONSTER_Y, PODIUM_TOP + 1.2 * SCALE))
HOME_CAMERA = Vector((0.0, -13.0 * SCALE, PODIUM_TOP + 1.2 * SCALE + 3.3 * SCALE))
FIELD_OF_VIEW = 52.15             # degrees, high

# Colours: the game's city (CityRuntime) and UI (story 052).
INK = "2B2A4C"
OUTLINE = "332645"
CREAM = "FBF8F3"
NAVY = "343A6E"
PINK = "F27DAB"
YELLOW = "F9D84A"
GOLD = "F2B33D"
SKY = "BFE0F7"
STREET = "E6E1D3"
STREET_EDGE = "D9DCE6"
PLAZA = "F2E3C9"
PLAZA_RING = "E4DCEF"
GRASS = "A8E08A"
GLASS = "5D86B8"
GLASS_SHOP = "CFE6F7"
TRUNK = "B98762"
LEAF = "6CCB86"
LAMP = "7A8099"
BULB = "FFE9A8"
PLANTER = "F4F1EA"
HILL = "9DB8D0"
TOWERS = ["B9C4F2", "F2C6D8", "C6EBDD", "F4E3B5", "D8C9F5"]


def srgb(code):
    return (int(code[0:2], 16) / 255.0, int(code[2:4], 16) / 255.0, int(code[4:6], 16) / 255.0, 1.0)


def linear(code):
    def one(c):
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4
    r, g, b, a = srgb(code)
    return (one(r), one(g), one(b), a)


def darker(code, amount):
    r, g, b, _ = srgb(code)
    return "%02X%02X%02X" % tuple(int(max(0.0, c * (1.0 - amount)) * 255 + 0.5) for c in (r, g, b))


# ------------------------------------------------------------------------------------------- meshes

class Mesh:
    """Collects faces with a colour each, in a local frame given by a matrix, then becomes one object."""

    def __init__(self, name):
        self.name = name
        self.bm = bmesh.new()
        self.paint = self.bm.faces.layers.int.new("paint")
        self.part = self.bm.faces.layers.int.new("part")
        self.uv = self.bm.loops.layers.uv.new("UVMap")
        self.palette = []
        self.frame = Matrix.Identity(4)

    def colour(self, code):
        if code not in self.palette:
            self.palette.append(code)
        return self.palette.index(code)

    def face(self, points, code, uvs=None):
        """A face in one colour; with `uvs` (one per point) it is a picture's face instead, in white
        (the picture's own colours show) and in the picture's part."""
        verts = [self.bm.verts.new(self.frame @ Vector(p)) for p in points]
        f = self.bm.faces.new(verts)
        f[self.paint] = self.colour(WHITE if uvs else code)
        if uvs:
            f[self.part] = 1
            for loop, uv in zip(f.loops, uvs):
                loop[self.uv].uv = uv
        return f

    def box(self, centre, size, code, rotation=(0.0, 0.0, 0.0), sides=None):
        """A box; `sides` may give other colours to 'top', 'front' (-y), 'back', 'left', 'right', 'bottom'."""
        sides = sides or {}
        hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
        turn = Euler([math.radians(a) for a in rotation]).to_matrix().to_4x4()
        place = Matrix.Translation(Vector(centre)) @ turn

        def p(x, y, z):
            return (place @ Vector((x, y, z)))[:]

        quads = {
            "top": [p(-hx, -hy, hz), p(hx, -hy, hz), p(hx, hy, hz), p(-hx, hy, hz)],
            "bottom": [p(-hx, hy, -hz), p(hx, hy, -hz), p(hx, -hy, -hz), p(-hx, -hy, -hz)],
            "front": [p(-hx, -hy, -hz), p(hx, -hy, -hz), p(hx, -hy, hz), p(-hx, -hy, hz)],
            "back": [p(hx, hy, -hz), p(-hx, hy, -hz), p(-hx, hy, hz), p(hx, hy, hz)],
            "left": [p(-hx, hy, -hz), p(-hx, -hy, -hz), p(-hx, -hy, hz), p(-hx, hy, hz)],
            "right": [p(hx, -hy, -hz), p(hx, hy, -hz), p(hx, hy, hz), p(hx, -hy, hz)],
        }
        for side, quad in quads.items():
            self.face(quad, sides.get(side, code))

    def slab(self, outline, y, depth, code, back_code=None, front_uv=None):
        """A flat shape (x, z points, counter-clockwise seen from the front) standing at y, `depth` deep.
        With `front_uv` ((x, z) to UV) its front is a picture's face, mapped by that."""
        front = [(x, y, z) for x, z in outline]
        back = [(x, y + depth, z) for x, z in reversed(outline)]
        self.face(front, code, [front_uv(x, z) for x, z in outline] if front_uv else None)
        self.face(back, back_code or code)
        n = len(outline)
        for i in range(n):
            a, b = outline[i], outline[(i + 1) % n]
            self.face([(a[0], y, a[1]), (a[0], y + depth, a[1]), (b[0], y + depth, b[1]), (b[0], y, b[1])], back_code or code)

    def cylinder(self, centre, radius, height, code, segments=12, top_code=None):
        cx, cy, cz = centre
        ring = [(cx + radius * math.cos(2 * math.pi * k / segments), cy + radius * math.sin(2 * math.pi * k / segments)) for k in range(segments)]
        for k in range(segments):
            a, b = ring[k], ring[(k + 1) % segments]
            self.face([(a[0], a[1], cz), (b[0], b[1], cz), (b[0], b[1], cz + height), (a[0], a[1], cz + height)], code)
        self.face([(x, y, cz + height) for x, y in ring], top_code or code)
        self.face([(x, y, cz) for x, y in reversed(ring)], code)

    def ball(self, centre, radius, code, light_code=None):
        """A low-poly ball (an icosphere), its upper faces in the lighter colour if given."""
        temp = bmesh.new()
        bmesh.ops.create_icosphere(temp, subdivisions=1, radius=radius)
        for f in temp.faces:
            pts = [(Vector(centre) + v.co)[:] for v in f.verts]
            up = sum(v.co.z for v in f.verts) / 3.0 > radius * 0.35
            self.face(pts, light_code if (light_code and up) else code)
        temp.free()

    def taper_box(self, bottom_centre, bottom, top, height, code, sides=None):
        """A box narrowing upward: bottom and top are (width, depth); its front leans back as it narrows."""
        sides = sides or {}
        x, y, z = bottom_centre
        bw, bd = bottom[0] * 0.5, bottom[1] * 0.5
        tw, td = top[0] * 0.5, top[1] * 0.5
        b = [(x - bw, y - bd, z), (x + bw, y - bd, z), (x + bw, y + bd, z), (x - bw, y + bd, z)]
        t = [(x - tw, y - td, z + height), (x + tw, y - td, z + height), (x + tw, y + td, z + height), (x - tw, y + td, z + height)]
        self.face([t[0], t[1], t[2], t[3]], sides.get("top", code))
        self.face([b[3], b[2], b[1], b[0]], sides.get("bottom", code))
        self.face([b[0], b[1], t[1], t[0]], sides.get("front", code))
        self.face([b[2], b[3], t[3], t[2]], sides.get("back", code))
        self.face([b[3], b[0], t[0], t[3]], sides.get("left", code))
        self.face([b[1], b[2], t[2], t[1]], sides.get("right", code))

    def lathe(self, centre, profile, code, segments=16, bands=None):
        """Turns (radius, height) points round the vertical axis through centre; bands colours each span."""
        cx, cy, cz = centre
        rings = []
        for r, h in profile:
            if r <= 0.0:
                rings.append([(cx, cy, cz + h)])
            else:
                rings.append([(cx + r * math.cos(2 * math.pi * k / segments), cy + r * math.sin(2 * math.pi * k / segments), cz + h) for k in range(segments)])
        for i in range(len(profile) - 1):
            colour = (bands[i] if bands and i < len(bands) and bands[i] else code)
            a, b = rings[i], rings[i + 1]
            for k in range(segments):
                n = (k + 1) % segments
                if len(a) == 1:
                    self.face([a[0], b[n], b[k]], colour)
                elif len(b) == 1:
                    self.face([a[k], a[n], b[0]], colour)
                else:
                    self.face([a[k], a[n], b[n], b[k]], colour)
        if len(rings[0]) > 1:
            self.face(list(reversed(rings[0])), code)

    def tube(self, points, radius, code, sides=8):
        """A round tube along a path of points, closed at both ends."""
        pts = [Vector(p) for p in points]
        rings = []
        for i, p in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            ref = Vector((0.0, 1.0, 0.0)) if abs(t.y) < 0.9 else Vector((1.0, 0.0, 0.0))
            u = t.cross(ref).normalized()
            v = t.cross(u).normalized()
            rings.append([(p + (u * math.cos(2 * math.pi * k / sides) + v * math.sin(2 * math.pi * k / sides)) * radius)[:] for k in range(sides)])
        for i in range(len(rings) - 1):
            for k in range(sides):
                n = (k + 1) % sides
                self.face([rings[i][k], rings[i][n], rings[i + 1][n], rings[i + 1][k]], code)
        self.face(rings[0], code)
        self.face(list(reversed(rings[-1])), code)

    def build(self, collection, bevel=0.0):
        # Faces that share corners become one surface, so the outline is drawn round shapes, not round every face.
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts[:], dist=0.0005)
        bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces[:])
        mesh = bpy.data.meshes.new(self.name)
        colours_by_face = [self.palette[f[self.paint]] for f in self.bm.faces]
        parts_by_face = [f[self.part] for f in self.bm.faces]
        self.bm.to_mesh(mesh)
        self.bm.free()
        layer = mesh.color_attributes.new(COLOUR_LAYER, "BYTE_COLOR", "CORNER")
        for poly in mesh.polygons:
            c = srgb(colours_by_face[poly.index])
            for loop in poly.loop_indices:
                layer.data[loop].color_srgb = c
        mesh.color_attributes.active_color = mesh.color_attributes[COLOUR_LAYER]
        mesh.color_attributes.render_color_index = 0
        obj = bpy.data.objects.new(self.name, mesh)
        collection.objects.link(obj)
        obj.data.materials.append(toon_material())
        if any(parts_by_face):
            # The picture's faces are a part of their own (the second material), as the game wants them.
            obj.data.materials.append(picture_material())
            for poly in mesh.polygons:
                poly.material_index = parts_by_face[poly.index]
        if bevel > 0.0:
            mod = obj.modifiers.new("Round", "BEVEL")
            mod.width = bevel
            mod.segments = 2
            mod.limit_method = "ANGLE"
        return obj


# ---------------------------------------------------------------------------------------- materials

_materials = {}


def toon_material():
    """Vertex colour lit in two tones: full where the sun reaches, a cool lilac shade where it does not."""
    if "Toon" in _materials:
        return _materials["Toon"]
    mat = bpy.data.materials.new("LobbyToon")
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    attr = nt.nodes.new("ShaderNodeAttribute")
    attr.attribute_type = "GEOMETRY"
    attr.attribute_name = COLOUR_LAYER
    diffuse = nt.nodes.new("ShaderNodeBsdfDiffuse")
    to_rgb = nt.nodes.new("ShaderNodeShaderToRGB")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "CONSTANT"
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (0.70, 0.68, 0.86, 1.0)
    ramp.color_ramp.elements[1].position = 0.12
    ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    mix = nt.nodes.new("ShaderNodeVectorMath")
    mix.operation = "MULTIPLY"
    nt.links.new(diffuse.outputs[0], to_rgb.inputs[0])
    nt.links.new(to_rgb.outputs["Color"], ramp.inputs["Fac"])
    nt.links.new(attr.outputs["Color"], mix.inputs[0])
    nt.links.new(ramp.outputs["Color"], mix.inputs[1])
    nt.links.new(mix.outputs[0], emit.inputs["Color"])
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    _materials["Toon"] = mat
    return mat


def picture_material():
    """The signs' picture on the faces mapped to it, lit like the rest; plain cream until it is drawn."""
    if "Picture" in _materials:
        return _materials["Picture"]
    mat = bpy.data.materials.new("LobbySigns")
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    diffuse = nt.nodes.new("ShaderNodeBsdfDiffuse")
    to_rgb = nt.nodes.new("ShaderNodeShaderToRGB")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "CONSTANT"
    ramp.color_ramp.elements[0].position = 0.0
    ramp.color_ramp.elements[0].color = (0.70, 0.68, 0.86, 1.0)
    ramp.color_ramp.elements[1].position = 0.12
    ramp.color_ramp.elements[1].color = (1.0, 1.0, 1.0, 1.0)
    mix = nt.nodes.new("ShaderNodeVectorMath")
    mix.operation = "MULTIPLY"
    nt.links.new(diffuse.outputs[0], to_rgb.inputs[0])
    nt.links.new(to_rgb.outputs["Color"], ramp.inputs["Fac"])
    if os.path.exists(SIGN_PICTURE):
        image = nt.nodes.new("ShaderNodeTexImage")
        image.image = bpy.data.images.load(SIGN_PICTURE, check_existing=True)
        image.extension = "EXTEND"
        nt.links.new(image.outputs["Color"], mix.inputs[0])
    else:
        mix.inputs[0].default_value = linear(CREAM)[:3]
    nt.links.new(ramp.outputs["Color"], mix.inputs[1])
    nt.links.new(mix.outputs[0], emit.inputs["Color"])
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    _materials["Picture"] = mat
    return mat


def flat_material(name, code):
    if name in _materials:
        return _materials[name]
    mat = bpy.data.materials.new(name)
    nt = mat.node_tree
    for n in list(nt.nodes):
        nt.nodes.remove(n)
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Color"].default_value = linear(code)
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    _materials[name] = mat
    return mat


# ------------------------------------------------------------------------------------------- shapes

# ---------------------------------------------------------------------------------------- buildings
#
# Each building looks like what its sign opens (concept: design/art/ui-signboard-lobby/d-buildings.png):
# the shop is a giant shopping bag, dress-up a boutique under a top hat, achievements a hall of fame
# with a trophy on its roof, and the battle pass a tower of level tiers with a star on top. Built in
# a local frame: x along the front, y into the building, z up, the front at y = 0.

STREET_HALF = 11.5                 # from the middle of the street to the near building fronts
FAR_STREET_HALF = 9.0              # where the far pair is first set, before it is pushed back off the street
CURB = 11.6                        # nothing of the far pair (awning, steps) may come nearer the middle than this
TURN_TO_CAMERA = 40.0              # degrees each building's front turns from the street toward the camera

# The ground the game's lobby takes from the city for this street (story 053, the user's call: the
# small park's street, turned to look toward downtown, "블렌더로 만든거하고 거의 완전히 똑같이"): from the
# monster, metres along the street (from behind the camera to the next crossing) and across it (to the
# edges of the blocks on either side). LobbyBaker.cs clears the same in the copied city; what of the draft
# lies past it (the outer houses, the skyline, the hills) is the city's own there.
EXPORT_ALONG = (-44.0, 64.0)
EXPORT_ACROSS = 45.0


def signboard(mesh, texts, label, icon, width, height, centre_z, front_y=0.0):
    """A label-shaped board in a navy rim. Its face is one flat shape mapped by its UV onto the signs'
    picture, where its icon and its name are drawn (tools/blender/lobby_sign_pictures.py): the user's
    call, 2026-11-29, "간판은 uv로 그려라" and not from the generated sticker kit."""
    notch = notch_of(height)
    rim = [(x, z + centre_z) for x, z in label_outline(width + 0.5, height + 0.5, notch + 0.12)]
    face = [(x, z + centre_z) for x, z in label_outline(width, height, notch)]
    mesh.slab(rim, front_y - 0.3, 0.3, INK)
    face_y = front_y - 0.55
    mesh.slab(face, face_y, 0.25, CREAM, front_uv=lambda x, z: sign_uv(icon, width, height, x, z, centre_z))
    layout = sign_layout(width, height)
    room = layout["text_room"]
    letters = len(label.replace(" ", "")) + 0.35 * label.count(" ")
    text_size = min(layout["text_height"], room / (letters * 1.02))
    # Kept for the shop's view and the sign's pressable plate; the name itself is in the picture.
    texts.append((label, Vector((layout["text_x"], face_y - 0.04, centre_z)), text_size))
    _last_sign.clear()
    _last_sign.update(width=width, height=height, centre_z=centre_z, face=-face_y,
                      text_x=layout["text_x"], text_room=room, text_size=text_size, icon=icon, tile=TILE_OF_ICON[icon])


_last_sign = {}
KEEP_CLEAR = []       # the shops' footprints (x, y, radius), which the neighbourhood keeps out of
SHOPS = {}            # name -> what the game needs to know of each shop (see export_shops)


def awning(mesh, width, z, colour, other=CREAM, stripes=8):
    """A striped awning sloping out from the wall at height z, with a scalloped edge hanging from it."""
    w = width / stripes
    for k in range(stripes):
        cx = -width * 0.5 + w * (k + 0.5)
        code = colour if k % 2 == 0 else other
        mesh.box((cx, -1.0, z), (w, 2.2, 0.16), code, rotation=(-24.0, 0.0, 0.0))
        # The scallop under each stripe's end.
        edge_y = -1.0 - 1.1 * math.cos(math.radians(24.0)) - 0.02
        edge_z = z - 1.1 * math.sin(math.radians(24.0))
        half = [(cx + (w * 0.5) * math.cos(math.radians(a)), edge_z + (w * 0.5) * math.sin(math.radians(a))) for a in range(180, 361, 20)]
        mesh.slab(half, edge_y - 0.08, 0.08, code)


def shop_front(mesh, width, glass_x, glass_w, door_x, door_code, frame=CREAM):
    """A display window with a ledge in front of it and a door, on the ground floor."""
    mesh.box((glass_x, -0.05, 2.3), (glass_w + 0.4, 0.2, 3.4), frame)
    mesh.box((glass_x, -0.12, 2.35), (glass_w, 0.2, 2.9), GLASS_SHOP)
    mesh.box((glass_x, -0.55, 0.95), (glass_w + 0.2, 1.0, 0.25), frame)
    mesh.box((door_x, -0.1, 1.7), (1.7, 0.3, 3.4), door_code)
    mesh.ball((door_x + 0.5, -0.32, 1.7), 0.14, YELLOW)


def gift(mesh, x, z, size, colour, ribbon):
    mesh.box((x, -0.6, z + size * 0.5), (size, size, size), colour)
    mesh.box((x, -0.6, z + size * 0.5), (size * 0.18, size + 0.04, size + 0.04), ribbon)
    mesh.box((x, -0.6, z + size * 0.5), (size + 0.04, size + 0.04, size * 0.18), ribbon)


def little_hat(mesh, x, z, colour, band):
    mesh.cylinder((x, -0.6, z), 0.6, 0.12, colour)
    mesh.cylinder((x, -0.6, z + 0.12), 0.38, 0.55, colour)
    mesh.cylinder((x, -0.6, z + 0.14), 0.4, 0.16, band)


def build_shop(mesh, texts, width, depth, label, icon):
    """The shop: a giant pink shopping bag with its handle over the roof."""
    height = 8.6
    pink, side, deep = "F59BBE", "E886AE", "D96A98"
    mesh.taper_box((0.0, depth * 0.5, 0.0), (width, depth), (width * 0.93, depth * 0.9), height, pink,
                   sides={"left": side, "right": side, "back": side, "top": deep})
    mesh.box((0.0, depth * 0.5, height + 0.3), (width * 0.95, depth * 0.92, 0.6), deep)
    lean = depth * 0.05 / height        # how far back the tapered front is per metre up
    # The handle: one thick arch over the roof, across the bag.
    arch = [(0.31 * width * math.cos(math.radians(a)), depth * 0.5, height + 0.5 + 4.6 * math.sin(math.radians(a))) for a in range(0, 181, 10)]
    mesh.tube(arch, 0.5, deep, sides=10)
    shop_front(mesh, width, -width * 0.14, width * 0.5, width * 0.3, deep)
    gift(mesh, -width * 0.32, 1.08, 0.9, "7FE0C3", PINK)
    gift(mesh, -width * 0.2, 1.08, 0.7, "8AA8FF", YELLOW)
    little_hat(mesh, -width * 0.06, 1.08, YELLOW, PINK)
    awning(mesh, width * 0.92, 4.5, PINK)
    signboard(mesh, texts, label, icon, width * 0.76, 3.2, 6.6, front_y=6.6 * lean)
    return height + 5.6


def build_dress_up(mesh, texts, width, depth, label, icon):
    """Dress-up: a lilac boutique under a giant navy top hat with a pink ribbon and bow.

    Kept low enough that from the home camera its hat stays under the profile in the screen's top-left corner.
    """
    height = 12.0
    lilac, side, trim = "D8C9F5", "C2AEEB", "A996D9"
    mesh.box((0.0, depth * 0.5, height * 0.5), (width, depth, height), lilac, sides={"left": side, "right": side, "back": side})
    mesh.box((0.0, depth * 0.5, 0.35), (width + 0.3, depth + 0.3, 0.7), trim)
    shop_front(mesh, width, -width * 0.12, width * 0.52, width * 0.3, trim)
    # Two mannequin heads on the ledge, a crown on one and a party hat on the other.
    for k, x in enumerate((-width * 0.25, -width * 0.02)):
        mesh.cylinder((x, -0.6, 1.08), 0.22, 0.55, CREAM)
        mesh.ball((x, -0.6, 2.05), 0.5, "FFFFFF")
        if k == 0:
            mesh.slab(crown_outline(x, 2.75, 0.42), -1.15, 1.1, YELLOW)
        else:
            mesh.lathe((x, -0.6, 2.45), [(0.42, 0.0), (0.0, 1.05)], PINK, segments=10)
            mesh.ball((x, -0.6, 3.5), 0.15, "FFFFFF")
    awning(mesh, width * 0.92, 4.5, "F2A7C8")
    # Round windows under the sign.
    for x in (-width * 0.3, 0.0, width * 0.3):
        ring = [(x + 0.7 * math.cos(2 * math.pi * k / 16), 6.1 + 0.7 * math.sin(2 * math.pi * k / 16)) for k in range(16)]
        mesh.slab(ring, -0.12, 0.14, GLASS)
    signboard(mesh, texts, label, icon, width * 0.86, 4.0, 9.5)
    # The top hat: brim, crown flaring a little, a pink band and a bow at the front.
    hat_y = depth * 0.5
    mesh.lathe((0.0, hat_y, height), [(0.0, 0.0), (6.3, 0.0), (6.4, 0.25), (6.2, 0.5), (0.0, 0.5)], NAVY, segments=24)
    mesh.lathe((0.0, hat_y, height + 0.5), [(3.9, 0.0), (4.4, 5.0), (0.0, 5.0)], NAVY, segments=24, bands=[NAVY, "4A5290"])
    mesh.lathe((0.0, hat_y, height + 0.55), [(3.98, 0.0), (4.12, 1.2), (0.0, 1.2)], PINK, segments=24, bands=[PINK, None])
    bow_y = hat_y - 4.1
    bow_z = height + 1.15
    mesh.slab([(0.0, bow_z), (-1.9, bow_z + 1.0), (-1.9, bow_z - 1.0)], bow_y - 0.35, 0.35, "F59BBE")
    mesh.slab([(0.0, bow_z), (1.9, bow_z - 1.0), (1.9, bow_z + 1.0)], bow_y - 0.35, 0.35, "F59BBE")
    mesh.box((0.0, bow_y - 0.25, bow_z), (0.7, 0.5, 0.7), PINK)
    return height + 5.5


def build_hall(mesh, texts, width, depth, label, icon):
    """Achievements: a hall of fame with steps, columns, a pediment with a star and a trophy on top.

    Kept low (its trophy tops out near 13.5 m) so that from the home camera the trophy stays under the
    screen's top-right corner, where the gems and settings are.
    """
    cream, stone, gold, deep_gold = "F7EFD9", "F4E3B5", "E9C35A", "D9A93E"
    column = 3.7                       # column height above the platform
    frieze = 2.7                       # the band the sign hangs on
    rise = 1.9                         # the pediment's height
    floor = 1.2
    capital = floor + 0.15 + column
    beam = capital + 0.15              # bottom of the entablature
    band = beam + 0.6                  # bottom of the frieze
    cornice = band + frieze
    eaves = cornice + 0.5
    apex = eaves + rise
    mesh.box((0.0, depth * 0.5 - 0.5, floor * 0.5), (width, depth + 1.0, floor), cream)
    for k in range(3):
        top = floor - 0.4 * k
        front = -1.0 - 0.8 * (k + 1)
        mesh.box((0.0, (front - 1.0) * 0.5, top - 0.2), (width * 0.5, -1.0 - front, 0.4), cream)
    hall_front = depth * 0.5 - depth * 0.375
    mesh.box((0.0, depth * 0.5, (floor + beam) * 0.5), (width * 0.84, depth * 0.75, beam - floor), stone)
    mesh.box((0.0, hall_front - 0.08, floor + 1.7), (2.6, 0.2, 3.4), "8AA8FF")
    for x in (-width * 0.36, -width * 0.13, width * 0.13, width * 0.36):
        mesh.box((x, -0.4, floor + 0.15), (1.1, 1.1, 0.3), gold)
        mesh.cylinder((x, -0.4, floor + 0.3), 0.45, column - 0.3, cream, segments=12)
        mesh.box((x, -0.4, capital), (1.1, 1.1, 0.3), gold)
    for x in (-width * 0.245, width * 0.245):
        mesh.slab([(x - 0.55, floor + 1.0), (x + 0.55, floor + 1.0), (x + 0.55, capital - 0.5), (x - 0.55, capital - 0.5)], hall_front - 0.2, 0.1, "6E86E0")
        mesh.slab(star_outline(x, capital - 1.3, 0.4, 0.18), hall_front - 0.3, 0.1, YELLOW)
    mesh.box((0.0, depth * 0.5 - 0.5, beam + 0.3), (width + 0.2, depth + 1.0, 0.6), gold)
    mesh.box((0.0, depth * 0.5, band + frieze * 0.5), (width * 0.95, depth * 0.85, frieze), cream)
    mesh.box((0.0, depth * 0.5 - 0.5, cornice + 0.25), (width + 0.4, depth + 1.0, 0.5), gold)
    mesh.slab([(-width * 0.5 - 0.2, eaves), (width * 0.5 + 0.2, eaves), (0.0, apex)], -0.9, depth + 0.8, cream)
    medal_z = eaves + rise * 0.38
    disc = [(0.65 * math.cos(2 * math.pi * k / 20), medal_z + 0.65 * math.sin(2 * math.pi * k / 20)) for k in range(20)]
    mesh.slab(disc, -1.0, 0.12, gold)
    mesh.slab(star_outline(0.0, medal_z, 0.48, 0.22), -1.1, 0.1, YELLOW)
    signboard(mesh, texts, label, icon, width * 0.8, frieze + 0.1, band + frieze * 0.5, front_y=-0.4)
    # The trophy on the ridge: a plinth, the cup turned on a lathe, two handles, a star on its front.
    ty = depth * 0.35
    base = apex - 0.7
    k = 0.7
    mesh.box((0.0, ty, base + 0.3), (2.0, 2.0, 0.6), deep_gold)
    cup = [(1.4 * k, 0.0), (1.4 * k, 0.4 * k), (0.8 * k, 0.55 * k), (0.32 * k, 0.95 * k), (0.32 * k, 1.8 * k), (0.75 * k, 2.1 * k),
           (1.75 * k, 2.6 * k), (2.0 * k, 4.0 * k), (1.9 * k, 4.15 * k), (0.0, 4.15 * k)]
    mesh.lathe((0.0, ty, base + 0.6), cup, gold, segments=20, bands=[deep_gold, deep_gold, gold, gold, gold, gold, gold, gold, "F5D98A"])
    for s in (-1.0, 1.0):
        handle = [(s * (1.85 + 0.9 * math.sin(math.radians(a))) * k, ty, base + 0.6 + (3.0 + 0.75 * math.cos(math.radians(a))) * k) for a in range(0, 181, 15)]
        mesh.tube(handle, 0.2 * k, gold, sides=8)
    mesh.slab(star_outline(0.0, base + 0.6 + 3.0 * k, 0.75 * k, 0.34 * k), ty - 2.0 * k, 0.12, "FFF3B0")
    return base + 0.6 + 4.15 * k


def build_tower(mesh, texts, width, depth, label, icon, low=False):
    """The battle pass: a round tower of level tiers (25, 50, 75, 100) with a star on top.

    `low` is the tower for a near place: shorter, so that from the home camera its star stays on the
    screen and under the top-right corner's gems and settings.
    """
    cy = depth * 0.5
    base_r = 5.0 if low else 5.6
    base_h = 8.0 if low else 9.4
    narrow = 0.9 if low else 1.0
    squash = 0.62 if low else 1.0
    mesh.lathe((0.0, cy, 0.0), [(base_r + 0.3, 0.0), (base_r + 0.3, 0.6), (base_r, 0.6), (base_r, base_h), (0.0, base_h)], "E6E1EE", segments=28,
               bands=["C9C3DA", "C9C3DA", "E6E1EE", "D5CDE6"])
    front = cy - base_r
    mesh.box((0.0, front - 0.05, 1.6), (2.4, 0.4, 3.0), "8AA8FF")
    mesh.ball((0.0, front - 0.05, 3.1), 1.15, "8AA8FF")
    for x in (-2.9, 2.9):
        mesh.slab([(x - 0.55, 1.2), (x + 0.55, 1.2), (x + 0.55, 3.5), (x - 0.55, 3.5)], front + 0.55 - 0.15, 0.1, "6E86E0")
        mesh.slab(star_outline(x, 2.8, 0.38, 0.17), front + 0.55 - 0.25, 0.1, YELLOW)
    if low:
        signboard(mesh, texts, label, icon, width * 0.86, 3.3, 6.3, front_y=front + 0.3)
    else:
        signboard(mesh, texts, label, icon, width * 0.9, 4.0, 7.0, front_y=front + 0.3)
    tiers = [(5.0, 2.0, "D8C9F5", "25"), (4.3, 1.8, "B9C4F2", "50"), (3.6, 1.6, "C6EBDD", "75"), (2.9, 1.4, "F9D84A", "100")]
    z = base_h
    for radius, h, colour, number in tiers:
        h *= squash
        radius *= narrow
        mesh.lathe((0.0, cy, z), [(radius, 0.0), (radius, h), (0.0, h)], colour, segments=28, bands=[colour, darker(colour, 0.06)])
        texts.append((number, Vector((0.0, cy - radius - 0.06, z + h * 0.5)), h * 0.6))
        z += h
    mesh.lathe((0.0, cy, z), [(1.6, 0.0), (1.2, 0.6), (0.0, 0.6)], "E9C35A", segments=20)
    z += 0.6
    mesh.cylinder((0.0, cy, z), 0.18, 0.4, "E9C35A", segments=8)
    star = 1.3 if low else 1.9
    mesh.slab(star_outline(0.0, z + 0.4 + star * 1.05, star, star * 0.45), cy - 0.45, 0.9, YELLOW)
    for x in (-4.4 * narrow, 4.4 * narrow):
        mesh.cylinder((x, cy - 1.0, base_h), 0.08, 2.4, LAMP, segments=6)
        mesh.slab([(x, base_h + 2.3), (x + (1.3 if x > 0 else -1.3), base_h + 1.85), (x, base_h + 1.4)], cy - 1.05, 0.08, "F27DAB")
    return z + 0.4 + star * 2.1


BUILDINGS = [
    # name, label, icon, side (-1 left, +1 right), where along the street, width, depth, builder[, scale]
    ("Shop", "상점", "bag", -1, -1.5, 11.0, 9.0, build_shop),
    ("DressUp", "꾸미기", "crown", -1, 18.0, 12.0, 9.0, build_dress_up),
    # Swapped by the user: the battle pass near on the right (its low tower), achievements far (the hall, larger).
    ("BattlePass", "배틀 패스", "star", 1, 0.5, 12.0, 9.0, partial(build_tower, low=True)),
    # Further back than dress-up: pushed off the street, at 18 m its sign's end went behind the tower.
    ("Achievements", "도전 과제", "trophy", 1, 23.0, 12.0, 9.0, build_hall, 1.3),
]


def make_building(collection, spec):
    name, label, icon, side, along, width, depth, builder = spec[:8]
    scale = spec[8] if len(spec) > 8 else 1.0
    root = bpy.data.objects.new(name, None)
    collection.objects.link(root)
    # The root is the middle of the front; it stands back so the front's street-side end meets the street.
    half = STREET_HALF if along < 5.0 else FAR_STREET_HALF
    root.location = (side * (half + width * scale * 0.5 * math.sin(math.radians(TURN_TO_CAMERA))), along, 0.0)
    root.scale = (scale, scale, scale)
    root.rotation_euler = (0.0, 0.0, math.radians(-side * (90.0 - TURN_TO_CAMERA)))

    mesh = Mesh(name + "_Mesh")
    texts = []
    top = builder(mesh, texts, width, depth, label, icon)
    obj = mesh.build(collection, bevel=0.05)
    obj.parent = root
    # In the shop's own front view, scaled: x to the right, z up, "face" out from the front toward the viewer.
    sign = dict(_last_sign)
    SHOPS[name] = {
        "name": name, "scale": scale, "width": width * scale, "depth": depth * scale, "top": top * scale,
        "sign": {k: v * scale if k not in ("icon", "tile") else v for k, v in sign.items()},
        "numbers": [{"text": t, "x": at.x * scale, "z": at.z * scale, "face": -at.y * scale, "size": size * scale}
                    for t, at, size in texts[1:]],
    }
    if along >= 5.0:
        # The far pair must not stand on the street (the user: "꾸미기, 도전과제 길에 침범 안하게"):
        # pushed out until the nearest of it, awning and steps included, is at the curb.
        bpy.context.view_layer.update()
        xs = [(obj.matrix_world @ v.co).x for v in obj.data.vertices]
        nearest = max(xs) if side < 0 else min(xs)
        root.location.x += side * CURB - nearest

    font = bpy.data.fonts.load(FONT, check_existing=True)
    for k, (text, at, size) in enumerate(texts):
        if k == 0:
            continue
        curve = bpy.data.curves.new("%s_Label%d" % (name, k), "FONT")
        curve.body = text
        curve.font = font
        curve.size = size
        curve.align_x = "CENTER"
        curve.align_y = "CENTER"
        curve.extrude = 0.03
        label_obj = bpy.data.objects.new("%s_Label%d" % (name, k), curve)
        labels_collection().objects.link(label_obj)
        label_obj.parent = root
        label_obj.location = at
        label_obj.rotation_euler = (math.radians(90.0), 0.0, 0.0)
        label_obj.data.materials.append(flat_material("Ink", INK))
    return root, top, scale


def labels_collection():
    """The signboards' lettering, kept out of the outline pass: at a distance the outline would fill it in."""
    found = bpy.data.collections.get("Labels")
    if found is None:
        found = bpy.data.collections.new("Labels")
        bpy.context.scene.collection.children.link(found)
    return found


# ------------------------------------------------------------------------------------- the street

def make_lobby_ground(collection):
    """The draft's ground (make_street's), cut to the ground the game clears: the lawn, the street and its
    edges, and the plaza round the podium. For the game's lobby."""
    near, far = MONSTER_Y + EXPORT_ALONG[0], MONSTER_Y + EXPORT_ALONG[1]
    ground = Mesh("LobbyGround")
    half = STREET_HALF + 6
    for a, b in ((-EXPORT_ACROSS, -half), (half, EXPORT_ACROSS)):
        ground.face([(a, near, -0.02), (b, near, -0.02), (b, far, -0.02), (a, far, -0.02)], GRASS)
    ground.face([(-half, near, 0.0), (half, near, 0.0), (half, far, 0.0), (-half, far, 0.0)], STREET)
    for side in (-1, 1):
        x0 = side * (STREET_HALF - 1.2)
        x1 = side * (STREET_HALF - 0.4)
        a, b = (min(x0, x1), max(x0, x1))
        ground.face([(a, near, 0.01), (b, near, 0.01), (b, far, 0.01), (a, far, 0.01)], STREET_EDGE)
    segments = 64
    for k in range(segments):
        a0 = 2 * math.pi * k / segments
        a1 = 2 * math.pi * (k + 1) / segments
        for r0, r1, code, z in ((0.0, 7.4, PLAZA, 0.02), (7.4, 8.4, PLAZA_RING, 0.02), (8.4, 9.6, PLAZA, 0.02)):
            pts = [(r0 * math.cos(a0), MONSTER_Y + r0 * math.sin(a0), z), (r1 * math.cos(a0), MONSTER_Y + r1 * math.sin(a0), z),
                   (r1 * math.cos(a1), MONSTER_Y + r1 * math.sin(a1), z), (r0 * math.cos(a1), MONSTER_Y + r0 * math.sin(a1), z)]
            if r0 == 0.0:
                pts = pts[1:]
            ground.face(pts, code)
    return ground.build(collection)


def make_street(collection, keep_clear=()):
    """The street, the plaza, the trees and lamps, and the hills behind. `keep_clear` lists the shops'
    footprints (x, y, radius), for whatever is set round them to keep out of."""
    ground = Mesh("Ground")
    ground.face([(-300, -200, -0.02), (300, -200, -0.02), (300, 400, -0.02), (-300, 400, -0.02)], GRASS)
    ground.face([(-STREET_HALF - 6, -60, 0.0), (STREET_HALF + 6, -60, 0.0), (STREET_HALF + 6, 260, 0.0), (-STREET_HALF - 6, 260, 0.0)], STREET)
    for side in (-1, 1):
        x0 = side * (STREET_HALF - 1.2)
        x1 = side * (STREET_HALF - 0.4)
        a, b = (min(x0, x1), max(x0, x1))
        ground.face([(a, -60, 0.01), (b, -60, 0.01), (b, 260, 0.01), (a, 260, 0.01)], STREET_EDGE)
    # The plaza round the podium, with its lilac ring.
    segments = 64
    for k in range(segments):
        a0 = 2 * math.pi * k / segments
        a1 = 2 * math.pi * (k + 1) / segments
        for r0, r1, code, z in ((0.0, 7.4, PLAZA, 0.02), (7.4, 8.4, PLAZA_RING, 0.02), (8.4, 9.6, PLAZA, 0.02)):
            pts = [(r0 * math.cos(a0), MONSTER_Y + r0 * math.sin(a0), z), (r1 * math.cos(a0), MONSTER_Y + r1 * math.sin(a0), z),
                   (r1 * math.cos(a1), MONSTER_Y + r1 * math.sin(a1), z), (r0 * math.cos(a1), MONSTER_Y + r0 * math.sin(a1), z)]
            if r0 == 0.0:
                pts = pts[1:]
            ground.face(pts, code)
    ground.build(collection)

    props = Mesh("StreetProps")
    for y in (-22.0, 3.0, 26.0, 44.0, 64.0):
        for side in (-1, 1):
            x = side * (STREET_HALF - 3.2)
            props.box((x, y, 0.45), (1.6, 1.6, 0.9), PLANTER)
            props.cylinder((x, y, 0.9), 0.18, 1.1, TRUNK, segments=6)
            props.ball((x, y, 2.9), 1.45, LEAF, light_code="82DB98")
    for y in (-14.0, 18.0, 38.0, 58.0):
        for side in (-1, 1):
            x = side * (STREET_HALF - 1.8)
            props.cylinder((x, y, 0.0), 0.12, 5.2, LAMP, segments=6)
            props.ball((x, y, 5.4), 0.4, BULB)
    props.build(collection)

    # The straight rows of plain towers that lined the street and closed its far end are gone (the
    # user: "뒤에 일자로 늘어진 빌딩들 밀자"); only the hills stay behind for now.
    hills = Mesh("Hills")
    for i, (x, r, h) in enumerate(((-140.0, 90.0, 70.0), (-20.0, 110.0, 90.0), (120.0, 95.0, 75.0))):
        temp = bmesh.new()
        bmesh.ops.create_cone(temp, cap_ends=False, segments=8, radius1=r, radius2=0.0, depth=h)
        for f in temp.faces:
            hills.face([(v.co.x + x, v.co.y + 420.0, v.co.z + h * 0.5) for v in f.verts], HILL)
        temp.free()
    hills.build(collection)


# ------------------------------------------------------------------------------- the surroundings
#
# What fills the lawn round the shops (the user: "주위가 너무 허허벌판이다" → "제안대로 채워, 관람차도
# 넣어라"): little houses and middling buildings in loose groups, never a straight row, each turned a
# little its own way; clumps of trees; a scattered, paler skyline at the far end (a Ferris wheel stood
# there for a while; the user took it out); and on the street, paving, crossings, flower beds, bunting, benches, a balloon cart
# and a parked toy car. Placed from a fixed seed, so every run builds the same town.

HOUSE_WALLS = ["F7D9C4", "F2C6D8", "C6EBDD", "F4E3B5", "D8C9F5", "CFE0F7", "FBE7B0"]
ROOFS = ["FF8A7A", "8AA8FF", "F2A7C8", "9C88D8", "7FC8A8", "F2C14E"]


def paler(code, amount):
    """A colour mixed toward the sky: things far off fade into it."""
    r, g, b, _ = srgb(code)
    sr, sg, sb, _ = srgb(SKY)
    return "%02X%02X%02X" % tuple(int((c + (s - c) * amount) * 255 + 0.5) for c, s in ((r, sr), (g, sg), (b, sb)))


def turned(mesh, x, y, yaw_degrees):
    """Points the mesh's frame at (x, y), turned about z; parts are then laid out in that local frame."""
    mesh.frame = Matrix.Translation(Vector((x, y, 0.0))) @ Matrix.Rotation(math.radians(yaw_degrees), 4, "Z")


def house(mesh, w, d, h, wall, roof, chimney):
    """A little house: walls, a gable roof, a door and two windows on its front (-y)."""
    mesh.box((0.0, 0.0, h * 0.5), (w, d, h), wall, sides={"left": darker(wall, 0.08), "right": darker(wall, 0.08)})
    mesh.slab([(-w * 0.5 - 0.4, h), (w * 0.5 + 0.4, h), (0.0, h + w * 0.42)], -d * 0.5 - 0.4, d + 0.8, roof, back_code=darker(roof, 0.12))
    mesh.box((w * 0.22, -d * 0.5 - 0.06, 1.1), (1.0, 0.2, 2.2), darker(wall, 0.25))
    mesh.box((-w * 0.22, -d * 0.5 - 0.06, 1.9), (1.1, 0.2, 1.0), GLASS)
    if h > 5.0:
        for x in (-w * 0.22, w * 0.22):
            mesh.box((x, -d * 0.5 - 0.06, h * 0.7), (1.1, 0.2, 1.0), GLASS)
    if chimney:
        mesh.box((w * 0.25, d * 0.15, h + w * 0.3), (0.7, 0.7, w * 0.4), darker(roof, 0.2))


def block(mesh, w, d, h, wall):
    """A middling building: a flat roof with a rim, rows of windows on its front and one side."""
    mesh.box((0.0, 0.0, h * 0.5), (w, d, h), wall, sides={"left": darker(wall, 0.08), "right": darker(wall, 0.08), "top": darker(wall, 0.05)})
    mesh.box((0.0, 0.0, h + 0.25), (w + 0.4, d + 0.4, 0.5), darker(wall, 0.18))
    columns = max(2, int(w // 3))
    z = 2.0
    while z + 1.2 < h - 0.6:
        for c in range(columns):
            x = -w * 0.5 + w * (c + 0.5) / columns
            mesh.box((x, -d * 0.5 - 0.06, z + 0.6), (w * 0.12, 0.2, 1.2), GLASS)
        for c in range(max(2, int(d // 3))):
            y = -d * 0.5 + d * (c + 0.5) / max(2, int(d // 3))
            mesh.box((w * 0.5 + 0.06, y, z + 0.6), (0.2, d * 0.12, 1.2), GLASS)
        z += 3.0


def tree(mesh, x, y, size):
    mesh.cylinder((x, y, 0.0), 0.22 * size, 1.6 * size, TRUNK, segments=6)
    mesh.ball((x, y, 2.6 * size), 1.5 * size, LEAF, light_code="82DB98")


def clear_of(x, y, r, placed, keep_clear):
    for cx, cy, cr in list(keep_clear) + placed:
        if math.hypot(x - cx, y - cy) < r + cr + 1.5:
            return False
    return True


def make_neighbourhood(collection, keep_clear, across_limit=None, skyline_too=True, name="Neighbourhood"):
    """The houses, middling blocks and tree clumps round the street, and the skyline at its far end.
    With `across_limit` what reaches further from the street's middle than that is drawn but not built
    (the same random draws, so what is built stands exactly where the draft has it)."""
    rng = random.Random(29)
    town = Mesh(name)

    def inside(x, r):
        return across_limit is None or abs(x) + r <= across_limit
    placed = []
    # The plaza and the street itself stay clear.
    keep = list(keep_clear) + [(0.0, MONSTER_Y, 10.0)]
    for side in (-1, 1):
        tries = 0
        count = 0
        while count < 15 and tries < 400:
            tries += 1
            big = rng.random() < 0.35
            w = rng.uniform(8.0, 12.0) if big else rng.uniform(5.0, 7.5)
            d = rng.uniform(7.0, 10.0) if big else rng.uniform(5.0, 7.0)
            r = math.hypot(w, d) * 0.5
            x = side * rng.uniform(STREET_HALF + 3.0 + r, 52.0)
            y = rng.uniform(-22.0, 62.0)
            if not clear_of(x, y, r, placed, keep):
                continue
            placed.append((x, y, r))
            yaw = -side * (90.0 - rng.uniform(-20.0, 45.0))
            scratch = Mesh("_Unbuilt") if not inside(x, r) else town
            turned(scratch, x, y, yaw)
            if big:
                block(scratch, w, d, rng.uniform(9.0, 16.0), rng.choice(TOWERS))
            else:
                house(scratch, w, d, rng.uniform(3.6, 6.2), rng.choice(HOUSE_WALLS), rng.choice(ROOFS), rng.random() < 0.5)
            if scratch is not town:
                scratch.bm.free()
            count += 1
        # Clumps of trees in what lawn is left.
        clumps = 0
        tries = 0
        while clumps < 9 and tries < 300:
            tries += 1
            x = side * rng.uniform(STREET_HALF + 4.0, 55.0)
            y = rng.uniform(-24.0, 70.0)
            if not clear_of(x, y, 3.0, placed, keep):
                continue
            placed.append((x, y, 3.0))
            scratch = Mesh("_Unbuilt") if not inside(x, 5.5) else town
            scratch.frame = Matrix.Identity(4)
            for k in range(rng.randint(2, 4)):
                tree(scratch, x + rng.uniform(-2.5, 2.5), y + rng.uniform(-2.5, 2.5), rng.uniform(0.9, 1.5))
            if scratch is not town:
                scratch.bm.free()
            clumps += 1
    town.frame = Matrix.Identity(4)
    town.build(collection, bevel=0.04)
    if not skyline_too:
        return placed

    # The far end: towers scattered in depth and height, paler the further they stand.
    skyline = Mesh("Skyline")
    spots = []
    tries = 0
    while len(spots) < 22 and tries < 500:
        tries += 1
        w = rng.uniform(8.0, 14.0)
        x = rng.uniform(-90.0, 90.0)
        y = rng.uniform(85.0, 190.0)
        r = w * 0.75
        if not clear_of(x, y, r, spots, []):
            continue
        spots.append((x, y, r))
        h = rng.uniform(14.0, 38.0)
        fade = min(0.55, 0.15 + (y - 85.0) / 260.0)
        wall = paler(rng.choice(TOWERS), fade)
        turned(skyline, x, y, rng.uniform(-30.0, 30.0))
        deep = w * rng.uniform(0.7, 1.1)
        skyline.box((0.0, 0.0, h * 0.5), (w, deep, h), wall, sides={"top": paler(darker(wall, 0.06), 0.0)})
        skyline.box((0.0, 0.0, h + 0.3), (w + 0.4, deep + 0.4, 0.6), paler(darker(wall, 0.15), 0.0))
        rows = int((h - 3.0) // 3.2)
        for row in range(rows):
            for c in range(3):
                skyline.box((-w * 0.5 + w * (c + 0.5) / 3, -deep * 0.5 - 0.06, 2.4 + row * 3.2), (w * 0.14, 0.2, 1.3), paler(GLASS, fade))
    skyline.frame = Matrix.Identity(4)
    skyline.build(collection)
    return placed


def bunting(mesh, start, end, sag, flag_every, low_side):
    """A string with triangular flags hanging off it, between two points, sagging in the middle."""
    a, b = Vector(start), Vector(end)
    length = (b - a).length
    steps = max(8, int(length / 0.8))
    pts = []
    for i in range(steps + 1):
        t = i / steps
        p = a.lerp(b, t)
        p.z -= sag * 4.0 * t * (1.0 - t)
        pts.append(p[:])
    mesh.tube(pts, 0.05, INK, sides=5)
    along = (b - a).normalized()
    colours = ["F27DAB", "F9D84A", "8AA8FF", "7FE0C3", "FBF8F3"]
    n = int(length / flag_every)
    for i in range(1, n):
        t = i / n
        p = a.lerp(b, t)
        p.z -= sag * 4.0 * t * (1.0 - t)
        left = p - along * 0.45
        right = p + along * 0.45
        tip = p + Vector((0.0, 0.0, -0.95))
        mesh.face([left[:], right[:], tip[:]], colours[i % len(colours)])


def make_street_dressing(collection):
    rng = random.Random(5)
    deco = Mesh("StreetDressing")
    # Paving: a light checker of slabs down the walk, every slab laid (both tones), so they join into one
    # surface and the outline is not drawn round each one.
    tile = 2.5
    x0 = -(STREET_HALF - 1.2)
    nx = int((2 * (STREET_HALF - 1.2)) // tile)
    last = int((MONSTER_Y + EXPORT_ALONG[1]) // tile)
    for i in range(nx):
        for j in range(-12, last):
            xa = x0 + i * tile
            ya = j * tile
            deco.face([(xa, ya, 0.005), (xa + tile, ya, 0.005), (xa + tile, ya + tile, 0.005), (xa, ya + tile, 0.005)], "EDE8DA" if (i + j) % 2 else STREET)
    # Two crossings: one in front, under the camera, one behind the far shops.
    for cy in (-12.0, 31.0):
        x = -(STREET_HALF - 2.0)
        while x < STREET_HALF - 2.0:
            deco.face([(x, cy - 1.6, 0.012), (x + 0.7, cy - 1.6, 0.012), (x + 0.7, cy + 1.6, 0.012), (x, cy + 1.6, 0.012)], "FFF6C9")
            x += 1.3
    # Flower beds along the walk.
    for y in (-8.0, 36.0, 52.0, 70.0):
        for side in (-1, 1):
            x = side * (STREET_HALF - 3.0)
            deco.box((x, y, 0.3), (1.4, 3.2, 0.6), PLANTER)
            deco.box((x, y, 0.62), (1.1, 2.9, 0.1), "8B6A4E")
            for k in range(8):
                deco.ball((x + rng.uniform(-0.4, 0.4), y + rng.uniform(-1.25, 1.25), 0.85), 0.24, rng.choice(["F27DAB", "F9D84A", "FFFFFF", "C9B6FF", "FF8A7A"]))
    # Benches facing the plaza.
    for side in (-1, 1):
        x = side * (STREET_HALF - 2.6)
        turned(deco, x, 22.0, side * 90.0)
        deco.box((0.0, 0.0, 0.55), (2.4, 0.65, 0.14), "C68B59")
        deco.box((0.0, 0.3, 0.95), (2.4, 0.12, 0.55), "C68B59")
        for lx in (-1.0, 1.0):
            deco.box((lx, 0.0, 0.25), (0.14, 0.55, 0.5), LAMP)
        deco.frame = Matrix.Identity(4)
    # A balloon cart by the plaza, on the left.
    turned(deco, -6.8, -2.5, 15.0)
    deco.box((0.0, 0.0, 0.85), (1.8, 1.1, 0.9), CREAM, sides={"front": PINK})
    for wx in (-0.6, 0.6):
        deco.ball((wx, -0.55, 0.35), 0.35, INK)
    deco.tube([(0.0, 0.0, 1.3), (0.0, 0.0, 3.0)], 0.06, LAMP, sides=5)
    for k, (bx, bz, colour) in enumerate(((-0.7, 3.6, "F27DAB"), (0.1, 4.0, "8AA8FF"), (0.8, 3.5, "F9D84A"), (-0.2, 3.3, "7FE0C3"), (0.5, 4.3, "FF8A7A"))):
        deco.tube([(0.0, 0.0, 3.0), (bx, 0.0, bz - 0.45)], 0.025, INK, sides=4)
        deco.ball((bx, 0.0, bz), 0.48, colour)
    deco.frame = Matrix.Identity(4)
    # A toy car parked at the walk's edge, in front on the left.
    turned(deco, -(STREET_HALF - 1.6), -17.0, 0.0)
    deco.box((0.0, 0.0, 0.8), (1.8, 3.8, 0.9), "FF8A7A")
    deco.box((0.0, 0.2, 1.65), (1.6, 2.0, 0.8), "FF8A7A", sides={"front": GLASS_SHOP, "back": GLASS_SHOP})
    for wx in (-0.85, 0.85):
        for wy in (-1.2, 1.2):
            deco.ball((wx, wy, 0.45), 0.45, INK)
    deco.frame = Matrix.Identity(4)
    # Bunting: along the left walk in front of the shop (on the right it would cross the battle pass's
    # sign), and across the street behind the far shops.
    x = -(STREET_HALF - 1.0)
    bunting(deco, (x, -4.0, 4.9), (x, 9.0, 4.9), 0.4, 1.1, -1)   # under the shop's sign, over its awning
    for side in (-1, 1):
        deco.cylinder((side * 9.8, 33.5, 0.0), 0.14, 9.2, LAMP, segments=6)
    bunting(deco, (-9.8, 33.5, 9.0), (9.8, 33.5, 9.0), 1.3, 1.1, 0)
    deco.build(collection)


def import_model(path, collection, location, scale):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=path)
    new = [o for o in bpy.data.objects if o not in before]
    for o in new:
        for c in list(o.users_collection):
            c.objects.unlink(o)
        collection.objects.link(o)
        if o.type == "MESH":
            o.data.materials.clear()
            o.data.materials.append(toon_material())
    for o in new:
        if o.type == "ARMATURE":
            # Stood at rest: the first frame of an imported action is not a pose for a podium.
            o.animation_data_clear()
            for bone in o.pose.bones:
                bone.location = (0.0, 0.0, 0.0)
                bone.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)
                bone.rotation_euler = (0.0, 0.0, 0.0)
                bone.scale = (1.0, 1.0, 1.0)
        if o.parent is None:
            o.location = location
            o.scale = (o.scale[0] * scale, o.scale[1] * scale, o.scale[2] * scale)
    return new


# ------------------------------------------------------------------------------------------ render

def setup_render(scene):
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError as error:
        print("engine:", error)
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x = 1536
    scene.render.resolution_y = 864
    scene.render.film_transparent = False
    try:
        scene.eevee.taa_render_samples = 32
    except AttributeError:
        pass

    world = bpy.data.worlds.new("LobbySky")
    if world.node_tree is None:
        world.use_nodes = True
    background = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    background.inputs["Color"].default_value = linear(SKY)
    background.inputs["Strength"].default_value = 1.0
    scene.world = world

    sun_data = bpy.data.lights.new("Sun", "SUN")
    sun_data.energy = 3.0
    sun_data.angle = math.radians(2.0)
    sun = bpy.data.objects.new("Sun", sun_data)
    scene.collection.objects.link(sun)
    sun.rotation_euler = Euler((math.radians(50.0), math.radians(-25.0), math.radians(-35.0)))

    scene.render.use_freestyle = True
    scene.render.line_thickness_mode = "ABSOLUTE"
    scene.render.line_thickness = 2.0
    layer = scene.view_layers[0]
    layer.use_freestyle = True
    settings = layer.freestyle_settings
    lineset = settings.linesets[0] if len(settings.linesets) else settings.linesets.new("Lines")
    lineset.select_silhouette = True
    lineset.select_border = True
    lineset.select_crease = False
    lineset.select_external_contour = True
    lineset.select_by_collection = True
    lineset.collection = labels_collection()
    lineset.collection_negation = "EXCLUSIVE"
    if lineset.linestyle is None:
        lineset.linestyle = bpy.data.linestyles.new("Outline")
    lineset.linestyle.color = linear(OUTLINE)[:3]
    lineset.linestyle.thickness = 2.0


def add_camera(scene, name, position, look_at):
    data = bpy.data.cameras.new(name)
    data.lens_unit = "FOV"
    data.sensor_fit = "VERTICAL"
    data.angle_y = math.radians(FIELD_OF_VIEW)
    data.clip_end = 1000.0
    cam = bpy.data.objects.new(name, data)
    scene.collection.objects.link(cam)
    cam.location = position
    cam.rotation_euler = (Vector(look_at) - Vector(position)).to_track_quat("-Z", "Y").to_euler()
    return cam


def render(scene, camera, png):
    scene.camera = camera
    scene.render.filepath = png
    bpy.ops.render.render(write_still=True)
    return png


def build():
    scene = bpy.context.scene
    scene.name = "LobbyStreet"
    collection = bpy.data.collections.new("Lobby")
    scene.collection.children.link(collection)

    shops = []
    for spec in BUILDINGS:
        root, top, scale = make_building(collection, spec)
        shops.append((spec[0], root, top, scale))
    # Each shop's footprint, with room for its awning or steps in front.
    bpy.context.view_layer.update()
    clear = []
    for spec, (name, root, top, scale) in zip(BUILDINGS, shops):
        width, depth = spec[5], spec[6]
        centre = root.matrix_world @ Vector((0.0, depth * 0.5, 0.0))
        clear.append((centre.x, centre.y, math.hypot(width * 0.5, depth * 0.5 + 2.0) * scale))
    KEEP_CLEAR[:] = clear
    make_street(collection, clear)
    make_neighbourhood(collection, clear)
    make_street_dressing(collection)
    import_model(os.path.join(REPO, "Assets", "Game", "Art", "Props", "Podium.fbx"), collection, (0.0, MONSTER_Y, PODIUM_TOP), SCALE)
    import_model(os.path.join(REPO, "Assets", "Game", "Art", "Monsters", "Mungchi.fbx"), collection, (0.0, MONSTER_Y, PODIUM_TOP), SCALE)
    bpy.context.view_layer.update()
    setup_render(scene)

    cameras = [("00-home", add_camera(scene, "HomeCamera", HOME_CAMERA, FOCUS))]
    # Each sign's own view: the camera crosses to the other side of the street and looks back at the
    # building, a little from the camera's end. Straight out from a far building's front it would stand
    # inside the monster, which stands between the near shops and the far ones.
    for name, root, top, scale in shops:
        world = root.matrix_world
        middle = world @ Vector((0.0, 0.0, top * 0.45))
        side = 1.0 if middle.x > 0.0 else -1.0
        eye = Vector((-side * 9.0, middle.y - 6.0, middle.z + 0.5))
        if middle.y > MONSTER_Y:
            # A far shop is seen past the monster: from above its head, so it does not fill the view.
            eye = Vector((-side * 8.0, middle.y - 4.0, PODIUM_TOP + 4.6 * SCALE))
        cameras.append(("view-" + name, add_camera(scene, "Camera" + name, eye, middle)))
    return scene, cameras


def export_shops(folder):
    """Writes each shop as one FBX (its bevel applied, its scale baked in, in its own frame: the middle of its
    front at the origin) and LobbyShops.json beside them. Exported like the podium: upright for Unity."""
    import json
    os.makedirs(folder, exist_ok=True)
    scene = bpy.context.scene
    layer = scene.view_layers[0]
    depsgraph = bpy.context.evaluated_depsgraph_get()
    written = []
    for name, info in SHOPS.items():
        # Where it stands and which way its front faces, with the monster at the origin (x right, z away from the camera).
        root = bpy.data.objects[name]
        yaw = root.rotation_euler.z
        info["root"] = [root.location.x, root.location.y - MONSTER_Y]
        info["front"] = [math.sin(yaw), -math.cos(yaw)]
        source = bpy.data.objects[name + "_Mesh"]
        mesh = bpy.data.meshes.new_from_object(source.evaluated_get(depsgraph), preserve_all_data_layers=True, depsgraph=depsgraph)
        mesh.name = "Lobby" + name
        temp = bpy.data.objects.new("Lobby" + name, mesh)
        scene.collection.objects.link(temp)
        s = info["scale"]
        temp.matrix_world = Matrix.Diagonal((s, s, s, 1.0))
        for other in scene.objects:
            other.select_set(other == temp, view_layer=layer)
        layer.objects.active = temp
        path = os.path.join(folder, "Lobby" + name + ".fbx")
        with bpy.context.temp_override(scene=scene, view_layer=layer, active_object=temp, selected_objects=[temp]):
            bpy.ops.export_scene.fbx(
                filepath=path, use_selection=True, object_types={"MESH"}, use_mesh_modifiers=True,
                mesh_smooth_type="FACE", use_triangles=True, use_tspace=False, use_custom_props=False,
                apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
                axis_forward="-Z", axis_up="Y", colors_type="SRGB", prioritize_active_color=True,
                bake_anim=False, path_mode="AUTO", embed_textures=False)
        written.append((path, os.path.getsize(path), sum(len(p.vertices) - 2 for p in mesh.polygons)))
        bpy.data.objects.remove(temp, do_unlink=True)
    json_path = os.path.join(folder, "LobbyShops.json")
    with open(json_path, "w", encoding="utf-8") as handle:
        json.dump({"shops": list(SHOPS.values())}, handle, ensure_ascii=False, indent=2)
    written.append((json_path, os.path.getsize(json_path), 0))
    return written


def export_street(folder):
    """Writes LobbyStreet.fbx: the street as drafted, in the shops' frame (the monster at the origin, x to the
    right, the street away from the camera), cut to the ground the game clears: the ground, the trees and
    lamps, the dressing, and the houses near the street. One mesh, vertex colours, bevels applied."""
    scene = bpy.context.scene
    layer = scene.view_layers[0]
    work = bpy.data.collections.new("LobbyExport")
    scene.collection.children.link(work)
    parts = [make_lobby_ground(work),
             make_neighbourhood(work, KEEP_CLEAR, across_limit=EXPORT_ACROSS - 2.0, skyline_too=False, name="LobbyHouses")]
    parts = [o for o in work.objects]
    for name in ("StreetProps", "StreetDressing"):
        parts.append(bpy.data.objects[name])
    depsgraph = bpy.context.evaluated_depsgraph_get()
    joined = bmesh.new()
    for obj in parts:
        mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph), preserve_all_data_layers=True, depsgraph=depsgraph)
        mesh.transform(Matrix.Translation(Vector((0.0, -MONSTER_Y, 0.0))) @ obj.matrix_world)
        joined.from_mesh(mesh)
        bpy.data.meshes.remove(mesh)
    mesh = bpy.data.meshes.new("LobbyStreet")
    joined.to_mesh(mesh)
    joined.free()
    mesh.materials.clear()
    temp = bpy.data.objects.new("LobbyStreet", mesh)
    scene.collection.objects.link(temp)
    for other in scene.objects:
        other.select_set(other == temp, view_layer=layer)
    layer.objects.active = temp
    path = os.path.join(folder, "LobbyStreet.fbx")
    with bpy.context.temp_override(scene=scene, view_layer=layer, active_object=temp, selected_objects=[temp]):
        bpy.ops.export_scene.fbx(
            filepath=path, use_selection=True, object_types={"MESH"}, use_mesh_modifiers=True,
            mesh_smooth_type="FACE", use_triangles=True, use_tspace=False, use_custom_props=False,
            apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
            axis_forward="-Z", axis_up="Y", colors_type="SRGB", prioritize_active_color=True,
            bake_anim=False, path_mode="AUTO", embed_textures=False)
    triangles = sum(len(p.vertices) - 2 for p in mesh.polygons)
    bpy.data.objects.remove(temp, do_unlink=True)
    for obj in list(work.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.data.collections.remove(work)
    return path, os.path.getsize(path), triangles


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = dict(zip(args[::2], args[1::2]))
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    scene, cameras = build()
    triangles = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in scene.objects if o.type == "MESH")
    print("lobby: %d objects, %d triangles" % (len(scene.objects), triangles))
    if "--fbx" in options:
        for path, size, triangles in export_shops(os.path.abspath(options["--fbx"])):
            print("wrote", path, size, "bytes", triangles, "triangles")
        path, size, triangles = export_street(os.path.abspath(options["--fbx"]))
        print("wrote", path, size, "bytes", triangles, "triangles")
    if "--blend" in options:
        path = os.path.abspath(options["--blend"])
        os.makedirs(os.path.dirname(path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=path)
        print("wrote", path, os.path.getsize(path))
    if "--renders" in options:
        folder = os.path.abspath(options["--renders"])
        os.makedirs(folder, exist_ok=True)
        only = options.get("--only")
        for name, camera in cameras:
            if only and only not in name:
                continue
            print("wrote", render(scene, camera, os.path.join(folder, name + ".png")))


if __name__ == "__main__":
    main(sys.argv)
