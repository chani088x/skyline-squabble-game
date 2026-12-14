"""The tank shell (story 104): a chubby cartoon bullet, glowing orange with two navy bands, about one metre thick.
Both shells use it, the patrolling tanks' and the ones a monster fires from a tank in hand (DefenceForce.ShellPrefab);
the game tilts it along its arc and trails cartoon smoke behind it.

    Shell   its middle at the origin, its nose forward (+z). About 1.08 m across the bands and 1.45 m long: one
            turned outline (a round back, a short can, a fat rounded point), so there is no seam, with two navy
            bands standing proud of it. Low (sixteen sides) for phones. The orange glows (alpha 0), so it is bright
            at night too; the bands do not.

Design numbers are in Unity's axes (x right, y up, z forward); U() turns them into Blender's. The parts kit
(Kit, U, export) is special_props.py's.

Run in a live Blender through the MCP (exec this file with sys.argv set), or headless from the repo root:
    blender -b --factory-startup -P tools/blender/shell.py -- --fbx Assets/Game/Art/Props --blend art/props/shell.blend
Options after "--":
    --fbx <dir>        writes <dir>/Shell.fbx
    --blend <path>     saves the .blend
"""
import math
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from special_props import Kit, U, export  # noqa: E402

SCENE = "Shell"
FILE = "Shell"

ORANGE = "FF9B3D"
NAVY = "2B2A4C"
CREAM = "FFF4DA"

SIDES = 16
RADIUS = 0.5
BAND = 0.54

# The outline turned round the z axis, back to nose: (radius, z, colour of the strip from this point to the next).
# Each band is a step out and a step back in, so it stands proud with a hard edge.
OUTLINE = [
    (0.0, -0.62, ORANGE), (0.24, -0.61, ORANGE), (0.38, -0.58, ORANGE), (0.46, -0.53, ORANGE), (RADIUS, -0.45, ORANGE),
    (RADIUS, -0.35, ORANGE), (BAND, -0.35, NAVY), (BAND, -0.24, NAVY), (RADIUS, -0.24, ORANGE),
    (RADIUS, -0.13, ORANGE), (BAND, -0.13, NAVY), (BAND, -0.02, NAVY), (RADIUS, -0.02, ORANGE),
    (RADIUS, 0.16, ORANGE), (0.49, 0.29, ORANGE), (0.46, 0.41, ORANGE), (0.41, 0.53, ORANGE), (0.33, 0.65, ORANGE),
    (0.23, 0.75, ORANGE), (0.11, 0.81, ORANGE), (0.0, 0.83, ORANGE),
]


def lathe(kit, outline, sides):
    """Turns (radius, z, colour) points round the z axis (Unity axes): rings of `sides` corners, one point at radius 0."""
    rings = []
    for radius, z, _ in outline:
        if radius <= 0.0:
            rings.append([kit.bm.verts.new(U(0.0, 0.0, z))])
            continue
        rings.append([kit.bm.verts.new(U(radius * math.cos(2.0 * math.pi * k / sides), radius * math.sin(2.0 * math.pi * k / sides), z))
                      for k in range(sides)])
    for i in range(len(outline) - 1):
        a, b = rings[i], rings[i + 1]
        colour = outline[i][2]
        # A strip across a step (the same z twice) is a flat ring; the rest are smooth.
        smooth = abs(outline[i + 1][1] - outline[i][1]) > 1e-6
        faces = []
        for k in range(sides):
            j = (k + 1) % sides
            if len(a) == 1:
                faces.append(kit.bm.faces.new((a[0], b[j], b[k])))
            elif len(b) == 1:
                faces.append(kit.bm.faces.new((a[k], a[j], b[0])))
            else:
                faces.append(kit.bm.faces.new((a[k], a[j], b[j], b[k])))
        kit._paint(faces, colour, colour != NAVY, smooth)


def shell(kit):
    lathe(kit, OUTLINE, SIDES)
    # A cartoon shine on the nose, up and to the left, half sunk into it.
    kit.sphere((-0.26, 0.29, 0.45), (0.1, 0.07, 0.15), CREAM, segments=8, rings=4, glow=True)


def pieces():
    return [("Shell", shell)]


def build():
    scene = bpy.data.scenes.get(SCENE) or bpy.data.scenes.new(SCENE)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    objects = []
    for column, (name, maker) in enumerate(pieces()):
        kit = Kit()
        maker(kit)
        objects.append(kit.finish(name, scene, U(column * 1.5, 0.0, 0.0)))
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
    picture = options.get("--png")
    if picture:
        look(scene, objects[0], picture if os.path.isabs(picture) else os.path.join(root, picture))


def look(scene, obj, path):
    """A quick picture of the shell from the side and a little above, in the viewport colours, to check it by eye."""
    import math
    from mathutils import Euler
    layer = scene.view_layers[0]
    obj.location = (0.0, 0.0, 0.0)
    camera_data = bpy.data.cameras.new("ShellLook")
    camera_data.type = "ORTHO"
    camera_data.ortho_scale = 2.2
    camera = bpy.data.objects.new("ShellLook", camera_data)
    scene.collection.objects.link(camera)
    camera.location = U(2.4, 1.1, 0.9)
    direction = (obj.location - camera.location).normalized()
    camera.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    scene.camera = camera
    sun_data = bpy.data.lights.new("ShellSun", "SUN")
    sun_data.energy = 3.0
    sun = bpy.data.objects.new("ShellSun", sun_data)
    sun.rotation_euler = Euler((math.radians(50), 0.0, math.radians(30)))
    scene.collection.objects.link(sun)
    material = bpy.data.materials.new("ShellLook")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    principled = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    attribute = nodes.new("ShaderNodeVertexColor")
    attribute.layer_name = "Col"
    material.node_tree.links.new(attribute.outputs["Color"], principled.inputs["Base Color"])
    obj.data.materials.append(material)
    scene.render.resolution_x = 640
    scene.render.resolution_y = 420
    try:
        scene.render.engine = "BLENDER_EEVEE"
    except TypeError:
        pass
    scene.world = scene.world or bpy.data.worlds.new("ShellWorld")
    scene.render.filepath = path
    with bpy.context.temp_override(scene=scene, view_layer=layer):
        bpy.ops.render.render(write_still=True, scene=scene.name)
    print("pictured " + path)


if __name__ == "__main__":
    main(sys.argv)
