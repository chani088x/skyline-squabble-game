"""The snacks of a match (story 127), as toy food, one for each size of snack:

- SnackDonut: the small snack, a ring of dough leaning back, pink icing with sprinkles.
- SnackBurger: the middle snack, a bun with a patty, cheese, tomato and frilly lettuce, seeds on top.
- SnackCake: the large snack, a round cream cake with dripping pink icing, dollops of cream and a strawberry.

Each stands on the ground at the origin, about 2 m across, and is one mesh with vertex colours, made with
the kit of special_props.py (the hammer and the water gun): no textures, a colour with alpha 0 glows at night.

Design numbers are in Unity's axes (x right, y up, z forward, metres).

Run in a live Blender through the MCP (run this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/snacks.py -- --fbx Assets/Game/Art/Props --icons Assets/Resources/UI --blend art/props/snacks.blend
Options after "--":
    --fbx <dir>        writes <dir>/<Snack>.fbx for each snack
    --icons <dir>      renders <dir>/snack-donut.png, snack-burger.png and snack-cake.png: see-through behind, with
                       the UI's one navy line round each
    --only <Snack>     with --fbx or --icons, that snack alone
    --blend <path>     saves the .blend
"""
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from special_props import Kit, U, export  # noqa: E402

SCENE = "Snacks"
ICON_SIZE = 256

# The UI's ink (StickerInk) and how wide its one line is round a picture, as a share of the picture's side.
ICON_INK = (0x2B / 255.0, 0x2A / 255.0, 0x4C / 255.0)
ICON_LINE = 0.022

DOUGH = "E9A15B"
ICING = "FF8FC4"
BUN = "E8A85C"
PATTY = "8A5A44"
CHEESE = "FFD34D"
TOMATO = "F25C5C"
LETTUCE = "8EDB6B"
SEED = "FFF3D6"
CREAM = "FFF8EC"
JAM = "FF8FC4"
BERRY = "F25C5C"
LEAF = "6CCB6B"
SPRINKLES = ["FFFFFF", "FFD34D", "9FD8FF", "F25C5C", "8EDB6B"]

ICONS = {"SnackDonut": "snack-donut", "SnackBurger": "snack-burger", "SnackCake": "snack-cake"}


class SnackKit(Kit):
    """The toy kit, with shapes turned round an upright axis."""

    def lathe(self, centre, profile, code, segments=24, glow=False, wobble=None, caps=True):
        """A shape turned round the upright axis through `centre`. `profile` is (radius, height) points from the
        bottom up; `wobble(angle, index)` gives what to add to a ring's radius and height at an angle. Without
        `caps` its two ends are left open: a band, for a shape with a hole through it."""
        cx, cy, cz = centre
        rings = []
        for index, (radius, height) in enumerate(profile):
            ring = []
            for s in range(segments):
                angle = 2.0 * math.pi * s / segments
                more_radius, more_height = wobble(angle, index) if wobble else (0.0, 0.0)
                r = max(radius + more_radius, 0.01)
                ring.append(self.bm.verts.new(U(cx + math.cos(angle) * r, cy + height + more_height, cz + math.sin(angle) * r)))
            rings.append(ring)
        sides = []
        for lower, upper in zip(rings, rings[1:]):
            for s in range(segments):
                t = (s + 1) % segments
                sides.append(self.bm.faces.new((lower[s], lower[t], upper[t], upper[s])))
        self._paint(sides, code, glow, True)
        if caps:
            self._paint([self.bm.faces.new(list(reversed(rings[0]))), self.bm.faces.new(rings[-1])], code, glow, False)

    def torus(self, centre, major, minor, code, segments=28, tube=12, arc=None, glow=False, edge=None):
        """A ring lying flat round the upright axis through `centre`. With `arc`, only that part of the tube, in
        degrees (0 is outwards, 90 the top); `edge(angle)` gives the degrees to add to the arc's two ends at an
        angle round the ring, for a wavy edge."""
        cx, cy, cz = centre
        whole = arc is None
        rows = []
        for s in range(segments):
            angle = 2.0 * math.pi * s / segments
            start, end = (0.0, 360.0) if whole else arc
            if edge is not None:
                more = edge(angle)
                start, end = start + more[0], end + more[1]
            row = []
            steps = tube if whole else tube + 1
            for j in range(steps):
                phi = math.radians(start + (end - start) * j / tube)
                r = major + math.cos(phi) * minor
                row.append(self.bm.verts.new(U(cx + math.cos(angle) * r, cy + math.sin(phi) * minor, cz + math.sin(angle) * r)))
            rows.append(row)
        faces = []
        for s in range(segments):
            a, b = rows[s], rows[(s + 1) % segments]
            for j in range(len(a) - (0 if whole else 1)):
                k = (j + 1) % len(a)
                faces.append(self.bm.faces.new((a[j], a[k], b[k], b[j])))
        self._paint(faces, code, glow, True)

    def lean(self, degrees):
        """Leans everything made so far back about the x axis, and stands it on the ground again."""
        verts = self.bm.verts[:]
        bmesh.ops.rotate(self.bm, cent=(0.0, 0.0, 0.0), matrix=Matrix.Rotation(math.radians(degrees), 3, "X"), verts=verts)
        low = min(v.co.z for v in verts)
        bmesh.ops.translate(self.bm, vec=(0.0, 0.0, -low), verts=verts)


def donut(scene, offset):
    """The small snack: a fat ring of dough, pink icing over its top with a wavy edge, sprinkles on the icing."""
    k = SnackKit()
    major, minor = 0.68, 0.38
    k.torus((0.0, minor, 0.0), major, minor, DOUGH, segments=28, tube=12)
    # The icing leaves the dough bare round the outside and in the hole, with an edge that runs up and down.
    wave = lambda angle: (14.0 * math.sin(angle * 5.0), -9.0 * math.sin(angle * 5.0 + 1.3))
    k.torus((0.0, minor, 0.0), major, minor + 0.035, ICING, segments=40, tube=8, arc=(36.0, 150.0), glow=True, edge=wave)
    rng = random.Random(127)
    shell = minor + 0.06
    for n in range(16):
        angle = (2.0 * math.pi * n / 16.0) + rng.uniform(-0.12, 0.12)
        phi = math.radians(rng.uniform(62.0, 126.0))
        r = major + math.cos(phi) * shell
        at = Vector((math.cos(angle) * r, minor + math.sin(phi) * shell, math.sin(angle) * r))
        round_ring = Vector((-math.sin(angle), 0.0, math.cos(angle)))
        round_tube = Vector((-math.sin(phi) * math.cos(angle), math.cos(phi), -math.sin(phi) * math.sin(angle)))
        turn = rng.uniform(0.0, math.pi)
        along = (round_ring * math.cos(turn) + round_tube * math.sin(turn)).normalized() * 0.085
        k.cylinder(tuple(at - along), tuple(at + along), 0.036, SPRINKLES[n % len(SPRINKLES)], segments=6)
    k.lean(34.0)
    return k.finish("SnackDonut", scene, offset)


def burger(scene, offset):
    """The middle snack: a bun, a patty, a slice of cheese whose corners stick out, tomato, frilly lettuce, and a
    domed top with seeds."""
    k = SnackKit()
    k.lathe((0.0, 0.0, 0.0), [(0.78, 0.0), (0.93, 0.04), (0.98, 0.14), (0.98, 0.25), (0.92, 0.32)], BUN, segments=24)
    rough = lambda angle, index: (0.02 * math.sin(angle * 7.0), 0.0)
    k.lathe((0.0, 0.0, 0.0), [(0.9, 0.3), (1.02, 0.34), (1.06, 0.45), (1.02, 0.56), (0.9, 0.6)], PATTY, segments=28, wobble=rough)
    k.box((0.0, 0.635, 0.0), (1.72, 0.07, 1.72), CHEESE, bevel=0.02, glow=True)
    k.lathe((0.0, 0.0, 0.0), [(0.84, 0.67), (0.95, 0.7), (0.95, 0.78), (0.84, 0.81)], TOMATO, segments=24)
    frill = lambda angle, index: (0.07 * math.sin(angle * 9.0), 0.05 * math.sin(angle * 9.0 + 1.0)) if index == 1 else (0.0, 0.0)
    k.lathe((0.0, 0.0, 0.0), [(0.8, 0.81), (1.1, 0.86), (0.8, 0.92)], LETTUCE, segments=36, wobble=frill)
    dome = [(0.9, 0.9), (0.99, 0.96), (1.0, 1.08), (0.94, 1.28), (0.78, 1.46), (0.52, 1.59), (0.24, 1.65), (0.03, 1.67)]
    k.lathe((0.0, 0.0, 0.0), dome, BUN, segments=24)
    rng = random.Random(20)
    for n in range(11):
        angle = (2.0 * math.pi * n / 11.0) + rng.uniform(-0.2, 0.2)
        r = rng.uniform(0.2, 0.74)
        # The dome's height at that radius, between the points of its profile.
        height = dome[-1][1]
        for (r0, y0), (r1, y1) in zip(dome[3:], dome[4:]):
            if r1 <= r <= r0:
                height = y0 + (y1 - y0) * (r0 - r) / (r0 - r1)
        k.sphere((math.cos(angle) * r, height + 0.012, math.sin(angle) * r), (0.065, 0.035, 0.065), SEED, segments=8, rings=5)
    return k.finish("SnackBurger", scene, offset)


def cake(scene, offset):
    """The large snack: a round cream cake with a stripe of jam, pink icing dripping over its edge, a ring of
    cream dollops and a strawberry in the middle."""
    k = SnackKit()
    k.lathe((0.0, 0.0, 0.0), [(0.86, 0.0), (0.95, 0.03), (0.97, 0.1), (0.97, 0.74), (0.9, 0.8)], CREAM, segments=32)
    k.lathe((0.0, 0.0, 0.0), [(0.975, 0.3), (0.99, 0.32), (0.99, 0.4), (0.975, 0.42)], JAM, segments=32)
    # Eight drips with round ends: the icing's lower edge hangs lowest in the middle of each.
    drip = lambda angle, index: (0.0, -0.2 * abs(math.sin(angle * 4.0))) if index == 0 else (0.0, 0.0)
    k.lathe((0.0, 0.0, 0.0), [(0.995, 0.68), (1.01, 0.74), (0.97, 0.84), (0.5, 0.88), (0.03, 0.88)], ICING, segments=64, glow=True, wobble=drip)
    for n in range(8):
        angle = 2.0 * math.pi * (n + 0.5) / 8.0
        x, z = math.cos(angle) * 0.7, math.sin(angle) * 0.7
        k.sphere((x, 0.96, z), (0.16, 0.12, 0.16), CREAM, segments=10, rings=6)
        k.sphere((x, 1.07, z), (0.09, 0.09, 0.09), CREAM, segments=8, rings=5)
    k.sphere((0.0, 1.13, 0.0), (0.27, 0.3, 0.27), BERRY, segments=14, rings=8)
    k.cylinder((0.0, 1.38, 0.0), (0.0, 1.42, 0.0), 0.2, LEAF, segments=8, radius_end=0.14)
    k.cylinder((0.0, 1.42, 0.0), (0.0, 1.52, 0.0), 0.035, LEAF, segments=6)
    return k.finish("SnackCake", scene, offset)


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    props = {
        "SnackDonut": [donut(scene, U(0.0, 0.0, 0.0))],
        "SnackBurger": [burger(scene, U(3.0, 0.0, 0.0))],
        "SnackCake": [cake(scene, U(6.0, 0.0, 0.0))],
    }
    return scene, props


def icon_material():
    """Shows a mesh's vertex colours under soft light, for the pictures of the snacks."""
    material = bpy.data.materials.get("SnackIcon") or bpy.data.materials.new("SnackIcon")
    material.use_nodes = True
    nodes, links = material.node_tree.nodes, material.node_tree.links
    nodes.clear()
    colour = nodes.new("ShaderNodeVertexColor")
    colour.layer_name = "Col"
    shader = nodes.new("ShaderNodeBsdfDiffuse")
    output = nodes.new("ShaderNodeOutputMaterial")
    links.new(colour.outputs["Color"], shader.inputs["Color"])
    links.new(shader.outputs["BSDF"], output.inputs["Surface"])
    return material


def outline(path):
    """Draws the UI's navy line round the picture at `path`: every see-through point near the snack turns ink."""
    import numpy

    image = bpy.data.images.load(path, check_existing=False)
    width, height = image.size
    pixels = numpy.empty(width * height * 4, dtype=numpy.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(height, width, 4)
    alpha = pixels[:, :, 3]
    reach = max(1, int(round(ICON_LINE * width)))
    near = numpy.zeros_like(alpha)
    padded = numpy.pad(alpha, reach)
    for dy in range(-reach, reach + 1):
        for dx in range(-reach, reach + 1):
            far = math.hypot(dx, dy)
            if far > reach + 0.5:
                continue
            # The line's own edge is soft over its last point.
            weight = min(1.0, reach + 0.5 - far)
            moved = padded[reach + dy:reach + dy + height, reach + dx:reach + dx + width]
            near = numpy.maximum(near, moved * weight)
    out = numpy.empty_like(pixels)
    for channel in range(3):
        out[:, :, channel] = pixels[:, :, channel] * alpha + ICON_INK[channel] * (1.0 - alpha)
    out[:, :, 3] = numpy.maximum(alpha, near)
    # The snack stands in the middle of its picture, whatever its shape.
    rows = numpy.nonzero(out[:, :, 3].max(axis=1) > 0.02)[0]
    columns = numpy.nonzero(out[:, :, 3].max(axis=0) > 0.02)[0]
    if len(rows) > 0 and len(columns) > 0:
        down = (height - 1 - rows[-1] - rows[0]) // 2
        along = (width - 1 - columns[-1] - columns[0]) // 2
        centred = numpy.zeros_like(out)
        centred[rows[0] + down:rows[-1] + down + 1, columns[0] + along:columns[-1] + along + 1] = out[rows[0]:rows[-1] + 1, columns[0]:columns[-1] + 1]
        out = centred
    image.pixels.foreach_set(out.reshape(-1))
    image.filepath_raw = path
    image.file_format = "PNG"
    image.save()
    bpy.data.images.remove(image)


def render_icons(scene, props, folder, only=None):
    """A picture of each snack from a little above, see-through behind, for the HUD's snack slot."""
    os.makedirs(folder, exist_ok=True)
    material = icon_material()
    camera_data = bpy.data.cameras.get("SnackIconCamera") or bpy.data.cameras.new("SnackIconCamera")
    camera_data.type = "ORTHO"
    camera = bpy.data.objects.get("SnackIconCamera") or bpy.data.objects.new("SnackIconCamera", camera_data)
    if camera.name not in scene.collection.objects:
        scene.collection.objects.link(camera)
    sun_data = bpy.data.lights.get("SnackIconSun") or bpy.data.lights.new("SnackIconSun", "SUN")
    sun_data.energy = 3.2
    sun = bpy.data.objects.get("SnackIconSun") or bpy.data.objects.new("SnackIconSun", sun_data)
    if sun.name not in scene.collection.objects:
        scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(38.0), math.radians(-18.0), math.radians(25.0))
    world = bpy.data.worlds.get("SnackIconWorld") or bpy.data.worlds.new("SnackIconWorld")
    world.use_nodes = True
    background = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    background.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    background.inputs["Strength"].default_value = 0.75
    scene.world = world
    scene.camera = camera
    scene.render.film_transparent = True
    scene.render.resolution_x = ICON_SIZE
    scene.render.resolution_y = ICON_SIZE
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    everything = [obj for objects in props.values() for obj in objects]
    for name, objects in props.items():
        if only is not None and name != only:
            continue
        for obj in everything:
            obj.hide_render = obj not in objects
        for obj in objects:
            obj.data.materials.clear()
            obj.data.materials.append(material)
        corners = [obj.matrix_world @ Vector(corner) for obj in objects for corner in obj.bound_box]
        low = Vector((min(c.x for c in corners), min(c.y for c in corners), min(c.z for c in corners)))
        high = Vector((max(c.x for c in corners), max(c.y for c in corners), max(c.z for c in corners)))
        middle = (low + high) * 0.5
        # From the front and a little above (Blender's -y is the game's forward).
        away = Vector((0.0, -1.0, 0.62)).normalized()
        camera.location = middle + away * 10.0
        camera.rotation_euler = away.to_track_quat("Z", "Y").to_euler()
        # Room is left round the snack for the line.
        camera_data.ortho_scale = (high - low).length * 0.8
        scene.render.filepath = os.path.join(folder, ICONS[name] + ".png")
        bpy.ops.render.render(write_still=True, scene=scene.name)
        outline(scene.render.filepath)
        print("rendered " + scene.render.filepath)
    # The models go to the game without a material of their own: the game gives them its toon material.
    for obj in everything:
        obj.hide_render = False
        obj.data.materials.clear()


def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = {args[i]: args[i + 1] for i in range(0, len(args) - 1, 2)}
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    scene, props = build()
    only = options.get("--only")
    folder = options.get("--fbx")
    if folder:
        folder = folder if os.path.isabs(folder) else os.path.join(root, folder)
        for name, objects in props.items():
            if only is None or name == only:
                export(scene, name, objects, folder)
    icons = options.get("--icons")
    if icons:
        render_icons(scene, props, icons if os.path.isabs(icons) else os.path.join(root, icons), only)
    blend = options.get("--blend")
    if blend:
        blend = blend if os.path.isabs(blend) else os.path.join(root, blend)
        os.makedirs(os.path.dirname(blend), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=blend, copy=True)
        print("saved " + blend)


if __name__ == "__main__":
    main(sys.argv)
