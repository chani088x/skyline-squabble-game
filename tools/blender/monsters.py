"""The monsters of Skyline Squabble, modeled, rigged and animated in Blender for Unity: Mungchi and
Todol (story 040), then Joreumi and Suyeomi (story 047, from the user's reference pictures).

Each monster is an armature with the bones the game moves (Body, ArmLeft, ArmRight, HatSocket,
FootLeft/StepLeft, FootRight/StepRight) and mesh parts riding those bones rigidly: a body, an
arm, a foot and an eye mesh (used as many times as the monster has eyes). Parts ride their bones
instead of being skinned because the toon outline reads normals stored in the mesh, which skinning
would not turn with the bone. The clips (actions) are keyed here on the bones and exported with the
model; every rig shares bone names, so the game drives them all with one set. Colours are vertex
colours (sRGB) that the game's toon shader reads; there are no textures.

The design numbers below are in Unity's axes (x right, y up, z forward, in metres) so they can
be checked against the game; U() turns them into Blender's. The monsters face Blender's -Y.

Run it headless (rebuilds the .blend and every FBX file; "--only Joreumi,Suyeomi" writes just those):
    blender -b --factory-startup -P tools/blender/monsters.py -- --blend art/monsters/monsters.blend --fbx Assets/Game/Art/Monsters
Or inside a running Blender, to look at it (builds into a scene called "Monsters"):
    import runpy; runpy.run_path(r"<repo>/tools/blender/monsters.py")["build"]()
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

DARK = "3A2A44"
WHITE = "FFFFFF"
SCENE_NAME = "Monsters"
COLOUR_LAYER = "Col"
PAINT_LAYER = "paint"


# --------------------------------------------------------------------------- axes and colours

def U(x, y, z):
    """A Unity position (x right, y up, z forward) as a Blender vector."""
    return Vector((-x, -z, y))


def F(x, y, z):
    """A Unity position in a rig's own space: y up like Unity's, x mirrored (FBX is right-handed)."""
    return Vector((-x, y, z))


# From Blender's world (z up) into a rig's own space (y up). A rig stands on its side, turned +90
# degrees about x, so in Blender's world it looks upright; the FBX exporter's z-up-to-y-up turn on
# the armature then cancels that turn, and in Unity the root and every bone rest unturned. (The
# exporter bakes the axis change into meshes but only ever puts it on an armature's root.)
TO_RIG = Matrix.Rotation(-math.pi / 2.0, 4, "X")


def UR(rx, ry, rz):
    """Unity radii (along x, y, z) as Blender radii."""
    return Vector((rx, rz, ry))


def srgb(code):
    return (int(code[0:2], 16) / 255.0, int(code[2:4], 16) / 255.0, int(code[4:6], 16) / 255.0, 1.0)


# --------------------------------------------------------------------------- shapes

class Ellipsoid:
    """A solid that a blob's surface wraps around."""

    def __init__(self, centre, radii):
        self.c = U(*centre)
        self.r = UR(*radii)

    def far_hit(self, origin, direction):
        """How far along the ray the ray leaves this solid, or None if it misses or is behind."""
        o = Vector(((origin.x - self.c.x) / self.r.x, (origin.y - self.c.y) / self.r.y, (origin.z - self.c.z) / self.r.z))
        d = Vector((direction.x / self.r.x, direction.y / self.r.y, direction.z / self.r.z))
        a = d.dot(d)
        b = 2.0 * o.dot(d)
        c = o.dot(o) - 1.0
        disc = b * b - 4.0 * a * c
        if disc < 0.0:
            return None
        t = (-b + math.sqrt(disc)) / (2.0 * a)
        return t if t > 0.0 else None


def smooth_max(values, blend):
    """The largest value, rounded off where two are close, so solids melt into each other."""
    result = values[0]
    for value in values[1:]:
        h = max(blend - abs(result - value), 0.0) / blend
        result = max(result, value) + h * h * blend * 0.25
    return result


class Blob:
    """A soft union of solids, sampled along rays from a point inside all the big ones."""

    def __init__(self, centre, solids, blend):
        self.p = U(*centre)
        self.solids = solids
        self.blend = blend

    def project(self, co):
        direction = (co - self.p).normalized()
        hits = [t for t in (s.far_hit(self.p, direction) for s in self.solids) if t is not None]
        return self.p + direction * smooth_max(hits, self.blend)


class Patch:
    """A coloured area: an ellipse (rx, ry) seen along `axis`, reaching `reach` behind `centre`.

    `smile` bends the ellipse so its corners rise (a grin) by that share of ry at the ends.
    """

    def __init__(self, centre, axis, rx, ry, colour, reach=0.6, up=(0.0, 1.0, 0.0), smile=0.0):
        self.c = U(*centre)
        self.a = U(*axis).normalized()
        self.side = U(*up).cross(self.a).normalized()
        self.up = self.a.cross(self.side).normalized()
        self.rx = rx
        self.ry = ry
        self.reach = reach
        self.colour = colour
        self.smile = smile

    def spread(self, co):
        """Squared distance from the centre in ellipse units: 1 on the edge."""
        w = co - self.c
        x = w.dot(self.side) / self.rx
        y = w.dot(self.up) / self.ry - self.smile * x * x
        return x * x + y * y

    def value(self, co, scale=1.0):
        """Below zero inside the area (grown by `scale`), above zero outside, zero on its edge."""
        behind = (-(co - self.c).dot(self.a) - self.reach) / 0.25
        return max(self.spread(co) / (scale * scale) - 1.0, behind)


# --------------------------------------------------------------------------- mesh building

class Part:
    """One mesh being built: geometry in a bmesh, and a palette index on every face."""

    def __init__(self):
        self.bm = bmesh.new()
        self.paint = self.bm.faces.layers.int.new(PAINT_LAYER)
        self.palette = []

    def colour(self, code):
        if code not in self.palette:
            self.palette.append(code)
        return self.palette.index(code)

    def add_faces(self, vertex_rings_faces, code):
        index = self.colour(code)
        for face in vertex_rings_faces:
            face[self.paint] = index
            face.smooth = True

    def append(self, other_bm, code):
        """Copies a separate shell into this part, all in one colour."""
        mapping = {v: self.bm.verts.new(v.co) for v in other_bm.verts}
        faces = [self.bm.faces.new([mapping[v] for v in f.verts]) for f in other_bm.faces]
        self.add_faces(faces, code)
        other_bm.free()
        return faces


def quad_sphere(cuts):
    """A cube split into a grid and blown up into a sphere with even squares."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2.0)
    bmesh.ops.subdivide_edges(bm, edges=bm.edges[:], cuts=cuts, use_grid_fill=True)
    for v in bm.verts:
        v.co = Vector(tuple(math.tan(c * math.pi / 4.0) for c in v.co)).normalized()
    return bm


def blob_shell(blob, cuts, stretch, relax=3):
    """A closed quad mesh lying on the blob's surface."""
    bm = quad_sphere(cuts)
    s = UR(*stretch)
    for v in bm.verts:
        v.co = blob.project(blob.p + Vector((v.co.x * s.x, v.co.y * s.y, v.co.z * s.z)))
    for _ in range(relax):
        bmesh.ops.smooth_vert(bm, verts=bm.verts[:], factor=0.5, use_axis_x=True, use_axis_y=True, use_axis_z=True)
        for v in bm.verts:
            v.co = blob.project(v.co)
    return bm


def crossing(field, a, b, fa):
    """Where along a->b the field changes sign, found by halving (a straight-line guess lands far off
    on long edges, because the field is not linear)."""
    lo, hi = 0.0, 1.0
    for _ in range(24):
        mid = (lo + hi) * 0.5
        if (field(a.lerp(b, mid)) < 0.0) == (fa < 0.0):
            lo = mid
        else:
            hi = mid
    return (lo + hi) * 0.5


def iso_cut(bm, field, surface=None):
    """Cuts the mesh along field == 0 so a colour edge follows a smooth line, not the grid."""
    values = {v: field(v.co) for v in bm.verts}
    # A crossing very near a vertex moves that vertex onto the line instead of making a sliver.
    for e in list(bm.edges):
        a, b = e.verts
        fa, fb = values[a], values[b]
        if fa * fb >= 0.0:
            continue
        t = crossing(field, a.co, b.co, fa)
        if t < 0.18 and values[a] != 0.0:
            a.co = a.co.lerp(b.co, t)
            values[a] = 0.0
        elif t > 0.82 and values[b] != 0.0:
            b.co = a.co.lerp(b.co, t)
            values[b] = 0.0
    on_line = {v for v, value in values.items() if value == 0.0}
    for e in list(bm.edges):
        a, b = e.verts
        fa, fb = values[a], values[b]
        if fa * fb >= 0.0:
            continue
        _, nv = bmesh.utils.edge_split(e, a, crossing(field, a.co, b.co, fa))
        values[nv] = 0.0
        on_line.add(nv)
    if surface is not None:
        for v in on_line:
            v.co = surface(v.co)
    for face in list(bm.faces):
        cut = [v for v in face.verts if v in on_line]
        if len(cut) != 2:
            continue
        v0, v1 = cut
        if any(e.other_vert(v0) is v1 for e in v0.link_edges):
            continue
        bmesh.utils.face_split(face, v0, v1)


def paint_patch(part, patch, surface=None):
    iso_cut(part.bm, patch.value, surface)
    index = part.colour(patch.colour)
    faces = [f for f in part.bm.faces if patch.value(f.calc_center_median()) < 0.0]
    for f in faces:
        f[part.paint] = index
    return faces


def refine(part, patch, surface, cuts=3, margin=1.6):
    """Splits the faces around an area finer, so a cut along its edge comes out round, not polygonal."""
    bm = part.bm
    faces = [f for f in bm.faces if patch.value(f.calc_center_median(), margin) < 0.0]
    before = set(bm.verts)
    edges = list({e for f in faces for e in f.edges})
    bmesh.ops.subdivide_edges(bm, edges=edges, cuts=cuts, use_grid_fill=True)
    for v in bm.verts:
        if v not in before:
            v.co = surface(v.co)


def dent(part, patch, depth):
    """Sinks a painted area into a bowl with steep sides (a mouth) and makes its rim a crisp edge."""
    bm = part.bm
    inside = {f for f in bm.faces if patch.value(f.calc_center_median()) < 0.0}
    verts = {v for f in inside for v in f.verts}
    rim = {v for v in verts if any(f not in inside for f in v.link_faces)}
    for v in verts - rim:
        spread = min(patch.spread(v.co), 1.0)
        v.co -= patch.a * (depth * math.sqrt(max(1.0 - spread ** 3, 0.0)))
    for f in inside:
        for e in f.edges:
            if any(o not in inside for o in e.link_faces):
                e.smooth = False


def front_of(blob, x, y):
    """How far forward (Unity z) the skin is at x across and y up."""
    lo, hi = 0.0, 4.0
    for _ in range(40):
        mid = (lo + hi) * 0.5
        q = U(x, y, mid)
        if (q - blob.p).length < (blob.project(q) - blob.p).length:
            lo = mid
        else:
            hi = mid
    return lo


def mouth(part, blob, centre_x, centre_y, rx, ry, smile, depth, tongue, teeth):
    """An open grin: cut round, sunk into a bowl, a tongue at the bottom and teeth from the top lip.

    `teeth` lists (x, width, length); each hangs from the upper lip, its front just behind the skin.
    """
    z = front_of(blob, centre_x, centre_y)
    shape = Patch((centre_x, centre_y, z), (0, 0, 1), rx, ry, DARK, reach=0.35, smile=smile)
    refine(part, shape, blob.project, cuts=5, margin=1.15)
    paint_patch(part, shape, blob.project)
    dent(part, shape, depth)
    tongue_patch = Patch((centre_x, centre_y - 0.42 * ry, z), (0, 0, 1), 0.55 * rx, 0.48 * ry, tongue, reach=0.35 + depth)
    paint_patch(part, tongue_patch)
    for x, width, length in teeth:
        xn = x / rx
        lip = centre_y + ry * (math.sqrt(max(1.0 - xn * xn, 0.0)) + smile * xn * xn)
        thick = width * 0.6
        front = front_of(blob, x, lip)
        # Sunk a little behind the skin so the part hidden in the lip never pokes out above it.
        part.append(rounded_box((x, lip - length * 0.5 + 0.02, front - thick * 0.5 - 0.022),
                                (width, length + 0.04, thick), width * 0.28), WHITE)


def horn(base, direction, radius, height, bend=(0.0, 0.0, 0.0), flatten=1.0, segments=10, rings=5):
    """A tapering cone with a rounded tip that curls towards `bend`; returns its own bmesh."""
    bm = bmesh.new()
    axis = U(*direction).normalized()
    curl = U(*bend)
    side = axis.cross(Vector((0.0, 0.0, 1.0)) if abs(axis.z) < 0.9 else Vector((1.0, 0.0, 0.0))).normalized()
    other = axis.cross(side).normalized()
    origin = U(*base)
    ring_verts = []
    for i in range(rings):
        t = i / rings
        r = radius * (1.0 - t) ** 0.8
        centre = origin + axis * (height * t) + curl * (t * t)
        ring = []
        for k in range(segments):
            angle = k / segments * math.tau
            offset = side * (math.cos(angle) * r * flatten) + other * (math.sin(angle) * r)
            ring.append(bm.verts.new(centre + offset))
        ring_verts.append(ring)
    tip = bm.verts.new(origin + axis * height + curl)
    for i in range(rings - 1):
        lower, upper = ring_verts[i], ring_verts[i + 1]
        for k in range(segments):
            j = (k + 1) % segments
            bm.faces.new((lower[k], lower[j], upper[j], upper[k]))
    top = ring_verts[-1]
    for k in range(segments):
        bm.faces.new((top[k], top[(k + 1) % segments], tip))
    bm.faces.new(list(reversed(ring_verts[0])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def rounded_box(centre, size, round_off):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    s = UR(*size)
    for v in bm.verts:
        v.co = Vector((v.co.x * s.x, v.co.y * s.y, v.co.z * s.z)) + U(*centre)
    bmesh.ops.bevel(bm, geom=bm.edges[:] + bm.verts[:], offset=round_off, segments=2, profile=0.5, affect="EDGES")
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def ellipsoid_shell(centre, radii, cuts):
    solid = Ellipsoid(centre, radii)
    return blob_shell(Blob(centre, [solid], 0.1), cuts, radii, relax=0)


def finish(part, name, material):
    """Turns the part into a mesh with smooth normals and per-corner sRGB colours."""
    bm = part.bm
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    for f in bm.faces:
        f.smooth = True
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    colours = mesh.color_attributes.new(COLOUR_LAYER, "BYTE_COLOR", "CORNER")
    paint = mesh.attributes[PAINT_LAYER]
    palette = [srgb(code) for code in part.palette]
    for poly in mesh.polygons:
        colour = palette[paint.data[poly.index].value]
        for loop in poly.loop_indices:
            colours.data[loop].color_srgb = colour
    mesh.attributes.remove(mesh.attributes[PAINT_LAYER])
    mesh.color_attributes.active_color = mesh.color_attributes[COLOUR_LAYER]
    mesh.color_attributes.render_color_index = 0
    mesh.materials.append(material)
    mesh.transform(TO_RIG)
    return mesh


# --------------------------------------------------------------------------- shared parts

def build_eye(radius, pupil, cuts=6):
    part = Part()
    centre = (0.0, 0.0, 0.0)
    radii = (radius, radius, radius * 0.72)
    part.append(ellipsoid_shell(centre, radii, cuts), WHITE)
    surface = Blob(centre, [Ellipsoid(centre, radii)], 0.1).project
    front = (0.0, 0.0, radius * 0.72)
    paint_patch(part, Patch(front, (0, 0, 1), pupil, pupil, DARK, reach=radius * 0.5), surface)
    glint = Patch((pupil * 0.4, pupil * 0.45, radius * 0.72), (0, 0, 1), pupil * 0.34, pupil * 0.34, WHITE, reach=radius * 0.3)
    refine(part, glint, surface, cuts=2, margin=1.4)
    paint_patch(part, glint, surface)
    return part


def build_sleepy_eye(radius, cuts=5):
    """An eyeball for a half-shut eye: the pupil sits low, so the lid (on the body) hides its top.
    The lid is not on the eye because the game turns eyes towards what they look at and squashes
    them to blink; a lid on the eye would turn and squash with it."""
    part = Part()
    centre = (0.0, 0.0, 0.0)
    radii = (radius, 0.85 * radius, 0.62 * radius)
    part.append(ellipsoid_shell(centre, radii, cuts), WHITE)
    surface = Blob(centre, [Ellipsoid(centre, radii)], 0.1).project
    pupil = 0.56 * radius
    paint_patch(part, Patch((0.0, -0.12 * radius, radii[2]), (0, 0, 1), pupil, pupil, DARK, reach=radius * 0.5), surface)
    glint = Patch((0.22 * radius, -0.04 * radius, radii[2]), (0, 0, 1), 0.13 * radius, 0.13 * radius, WHITE, reach=radius * 0.3)
    refine(part, glint, surface, cuts=2, margin=1.4)
    paint_patch(part, glint, surface)
    return part


def build_arm(skin, r, length):
    """A plain oval hanging from the shoulder (the object's origin), as in the original design."""
    part = Part()
    centre = (0.0, -0.75 * length, 0.0)
    part.append(ellipsoid_shell(centre, (r, length, r), 4), skin)
    return part


def build_foot(colour, centre=(0.0, 0.34, 0.2), radii=(0.64, 0.36, 0.82)):
    """A plain flattened oval; the object's origin is on the ground, as in the original design."""
    part = Part()
    part.append(ellipsoid_shell(centre, radii, 4), colour)
    return part


# --------------------------------------------------------------------------- the monsters

def mungchi_body():
    """Monster one: a round pink fluffball with two little horns, painted cheeks and a pom-pom tail."""
    skin, belly, horn_colour, cheek = "FF9EC4", "FFE3EE", "FFD66B", "FF6F91"
    centre = (0.0, 1.75, 0.0)
    blob = Blob(centre, [
        Ellipsoid(centre, (1.8, 1.62, 1.7)),
        Ellipsoid((0.0, 1.42, 0.45), (1.3, 1.08, 1.3)),
    ], 0.3)
    part = Part()
    part.append(blob_shell(blob, 9, (1.8, 1.62, 1.7)), skin)
    paint_patch(part, Patch((0.0, 1.38, 1.6), (0, -0.15, 1), 1.12, 0.98, belly, reach=0.9), blob.project)
    # The cheeks are colour on the skin, not bumps.
    for x in (-1.08, 1.08):
        axis = (x, 0.12, 1.05)
        paint_patch(part, Patch((x, 2.0, 1.32), axis, 0.31, 0.21, cheek, reach=0.3), blob.project)
    mouth(part, blob, 0.0, 1.95, 0.27, 0.15, smile=0.45, depth=0.1, tongue="E8577A", teeth=[(0.07, 0.1, 0.1)])
    for x in (-0.72, 0.72):
        lean = 0.18 if x > 0 else -0.18
        part.append(horn((x, 2.98, 0.0), (lean, 1.0, 0.0), 0.33, 0.8, bend=(lean * 0.6, 0.0, -0.04)), horn_colour)
    part.append(ellipsoid_shell((0.0, 1.05, -1.6), (0.36, 0.34, 0.32), 3), belly)
    return part


def todol_body():
    """Monster two: a tall pear-shaped mint creature with a horn, a wide grin and back spikes."""
    skin, belly, horn_colour, spike = "7FE0C3", "DFFBF0", "FF9A76", "3FA98F"
    blob = Blob((0.0, 2.2, 0.0), [
        Ellipsoid((0.0, 1.5, 0.0), (1.92, 1.46, 1.76)),
        Ellipsoid((0.0, 2.88, 0.0), (1.26, 1.26, 1.2)),
        Ellipsoid((0.0, 1.3, 0.6), (1.38, 0.98, 1.24)),
    ], 0.45)
    part = Part()
    part.append(blob_shell(blob, 9, (1.7, 1.9, 1.6)), skin)
    paint_patch(part, Patch((0.0, 1.28, 1.8), (0, -0.1, 1), 1.18, 0.9, belly, reach=0.9), blob.project)
    mouth(part, blob, 0.0, 1.93, 0.58, 0.2, smile=0.4, depth=0.12, tongue="FF8FA3",
          teeth=[(-0.2, 0.13, 0.11), (0.2, 0.13, 0.11)])
    part.append(horn((0.0, 3.9, 0.05), (0.0, 1.0, -0.12), 0.47, 1.22, bend=(0.0, 0.0, -0.22)), horn_colour)
    # Raised enough to read from the camera behind the player, not only from the side.
    for height, size, rise in ((3.35, 1.0, 0.75), (2.5, 0.92, 0.6), (1.65, 0.8, 0.45)):
        base = skin_point(blob, (0.0, height, -3.0), 0.14 * size)
        part.append(horn(base, (0.0, rise, -1.0), 0.36 * size, 0.9 * size,
                         bend=(0.0, 0.12 * size, 0.0), flatten=0.7), spike)
    return part


def skin_point(blob, toward, sink):
    """The Unity point where a ray from the blob's centre towards `toward` leaves the skin, `sink` deeper."""
    direction = (U(*toward) - blob.p).normalized()
    point = blob.project(blob.p + direction) - direction * sink
    return (-point.x, point.z, -point.y)


# --------------------------------------------------------------------------- face pieces (story 047)

def skin_frame(blob, x, y, step=0.02):
    """The skin point in front at x across and y up (Unity), and the skin's outward normal there."""
    def at(px, py):
        return Vector((px, py, front_of(blob, px, py)))
    normal = (at(x + step, y) - at(x - step, y)).cross(at(x, y + step) - at(x, y - step)).normalized()
    return at(x, y), (normal if normal.z >= 0.0 else -normal)


def catmull(points, steps):
    """A smooth curve through `points` (tuples), `steps` samples per span."""
    out = []
    padded = [points[0]] + list(points) + [points[-1]]
    for i in range(1, len(padded) - 2):
        p0, p1, p2, p3 = padded[i - 1], padded[i], padded[i + 1], padded[i + 2]
        for s in range(steps):
            t = s / steps
            out.append(tuple(0.5 * (2 * p1[k] + (p2[k] - p0[k]) * t + (2 * p0[k] - 5 * p1[k] + 4 * p2[k] - p3[k]) * t * t
                                    + (3 * p1[k] - p0[k] - 3 * p2[k] + p3[k]) * t * t * t) for k in range(3)))
    out.append(tuple(points[-1]))
    return out


def skin_tube(blob, path, segments, flat=0.85, sink=0.15):
    """A tube lying on the skin along `path` ((x, y, radius), Unity), flattened against the skin by
    `flat`, sunk `sink` of its radius into it, both ends drawn to points; returns its own bmesh."""
    bm = bmesh.new()
    centres = []
    for x, y, r in path:
        point, normal = skin_frame(blob, x, y)
        centres.append((point - normal * (sink * r), normal, r))
    rings = []
    for i, (c, normal, r) in enumerate(centres):
        along = (centres[min(i + 1, len(centres) - 1)][0] - centres[max(i - 1, 0)][0]).normalized()
        side = normal.cross(along).normalized()
        out = along.cross(side).normalized()
        if out.dot(normal) < 0.0:
            out = -out
        ring = []
        for k in range(segments):
            angle = k / segments * math.tau
            ring.append(bm.verts.new(U(*(c + side * (math.cos(angle) * r) + out * (math.sin(angle) * r * flat)))))
        rings.append((ring, c, along, r))
    for (lower, *_), (upper, *_) in zip(rings, rings[1:]):
        for k in range(segments):
            j = (k + 1) % segments
            bm.faces.new((lower[k], lower[j], upper[j], upper[k]))
    for (ring, c, along, r), sign in ((rings[0], -1.0), (rings[-1], 1.0)):
        tip = bm.verts.new(U(*(c + along * (sign * r * 0.9))))
        for k in range(segments):
            bm.faces.new((ring[k], ring[(k + 1) % segments], tip))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def mustache(blob, cx, cy):
    """A handlebar moustache: two fat lobes from the middle, thinning into tips that curl up and in."""
    right = [(0.0, 0.01, 0.095), (0.1, -0.02, 0.14), (0.23, -0.06, 0.155), (0.36, -0.075, 0.135),
             (0.47, -0.05, 0.105), (0.55, 0.01, 0.078), (0.58, 0.09, 0.058), (0.545, 0.155, 0.042),
             (0.48, 0.17, 0.03), (0.445, 0.135, 0.018)]
    both = [(-x, y, r) for x, y, r in reversed(right[1:])] + right
    path = [(cx + x, cy + y, r) for x, y, r in catmull(both, 2)]
    return skin_tube(blob, path, 8)


def fang(blob, x, top, length, radius):
    """A fang hanging from `top`, leaning out with the skin below it so it never sinks into a belly."""
    root = front_of(blob, x, top) - 0.07
    tip = front_of(blob, x, top - length) + 0.07
    reach = Vector((0.0, -length, tip - root))
    return horn((x, top, root), tuple(reach.normalized()), radius, reach.length, flatten=0.72, segments=8, rings=4)


def wedge(base, direction, depth_axis, half_width, length, thick, segments=6, rings=3):
    """A flat tooth from `base` to a point at `direction` * `length` (Unity), `thick` deep along
    `depth_axis` for its width; returns its own bmesh."""
    bm = bmesh.new()
    along = Vector(direction).normalized()
    side = along.cross(Vector(depth_axis)).normalized()
    depth = side.cross(along).normalized()
    base = Vector(base)
    ring_verts = []
    for i in range(rings):
        t = i / rings
        r = half_width * (1.0 - t) ** 0.9
        c = base + along * (length * t)
        ring_verts.append([bm.verts.new(U(*(c + side * (math.cos(k / segments * math.tau) * r)
                                              + depth * (math.sin(k / segments * math.tau) * r * thick))))
                           for k in range(segments)])
    tip = bm.verts.new(U(*(base + along * length)))
    for lower, upper in zip(ring_verts, ring_verts[1:]):
        for k in range(segments):
            j = (k + 1) % segments
            bm.faces.new((lower[k], lower[j], upper[j], upper[k]))
    for k in range(segments):
        bm.faces.new((ring_verts[-1][k], ring_verts[-1][(k + 1) % segments], tip))
    bm.faces.new(list(reversed(ring_verts[0])))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def round_mouth(part, blob, cy, r, depth, teeth):
    """A round mouth: a thin white rim, a dark sunken disc and `teeth` flat teeth pointing in from the rim."""
    z = front_of(blob, 0.0, cy)
    rim = Patch((0.0, cy, z), (0, 0, 1), r * 1.12, r * 1.12, WHITE, reach=0.35)
    hole = Patch((0.0, cy, z), (0, 0, 1), r, r, DARK, reach=0.35)
    refine(part, rim, blob.project, cuts=4, margin=1.25)
    paint_patch(part, rim, blob.project)
    paint_patch(part, hole, blob.project)
    dent(part, hole, depth)
    for k in range(teeth):
        a = math.pi / 2.0 + k * math.tau / teeth
        bx, by = math.cos(a) * r * 0.96, cy + math.sin(a) * r * 0.96
        tx, ty = math.cos(a) * r * 0.36, cy + math.sin(a) * r * 0.36
        bz = front_of(blob, bx, by) - 0.02
        tz = front_of(blob, tx, ty) - depth * 0.75
        reach = Vector((tx - bx, ty - by, tz - bz))
        part.append(wedge((bx, by, bz), tuple(reach), (0, 0, 1), r * 0.3, reach.length, 0.4), WHITE)


# --------------------------------------------------------------------------- monsters three and four

JOREUMI_EYE_R, JOREUMI_EYE_X, JOREUMI_EYE_Y = 0.47, 1.0, 2.14


def joreumi_blob():
    return Blob((0.0, 1.85, 0.0), [
        Ellipsoid((0.0, 1.85, 0.0), (1.88, 1.72, 1.72)),
        Ellipsoid((0.0, 1.3, 0.4), (1.4, 1.05, 1.3)),
    ], 0.3)


def joreumi_eye_at(blob, x):
    return (x, JOREUMI_EYE_Y, round(front_of(blob, x, JOREUMI_EYE_Y) - 0.07, 3))


def joreumi_body():
    """Monster three: a round yellow ball with orange horns, sleepy lidded eyes, a round toothy mouth
    between them and blush. The user's picture had a belly button; it is left off, as on Suyeomi."""
    skin, belly, horn_colour, cheek = "FFD96B", "FFF0B8", "FF9A45", "FF9580"
    blob = joreumi_blob()
    part = Part()
    part.append(blob_shell(blob, 9, (1.88, 1.72, 1.72)), skin)
    paint_patch(part, Patch((0.0, 0.85, front_of(blob, 0.0, 0.85)), (0, -0.35, 1), 1.12, 0.66, belly, reach=0.9), blob.project)
    for x in (-1.3, 1.3):
        shape = Patch((x, 1.55, front_of(blob, x, 1.55)), (x * 0.7, 0.0, 1.0), 0.32, 0.23, cheek, reach=0.3)
        refine(part, shape, blob.project, cuts=2, margin=1.5)
        paint_patch(part, shape, blob.project)
    round_mouth(part, blob, JOREUMI_EYE_Y, 0.33, 0.1, 6)
    # The lids are skin on the body, over the top of each eye (see build_sleepy_eye).
    r = JOREUMI_EYE_R
    for x in (-JOREUMI_EYE_X, JOREUMI_EYE_X):
        cx, cy, cz = joreumi_eye_at(blob, x)
        part.append(ellipsoid_shell((cx, cy + 0.5 * r, cz - 0.02), (1.12 * r, 0.58 * r, 0.7 * r), 3), skin)
    for s in (-1.0, 1.0):
        base = skin_point(blob, (s * 1.25, 3.55, 0.0), 0.12)
        part.append(horn(base, (s * 0.55, 1.0, 0.05), 0.32, 0.76, bend=(s * 0.08, 0.06, 0.0)), horn_colour)
    return part


SUYEOMI_EYE_Y = 3.38


def suyeomi_blob():
    return Blob((0.0, 2.3, 0.0), [
        Ellipsoid((0.0, 1.75, 0.0), (1.56, 1.55, 1.38)),
        Ellipsoid((0.0, 2.95, 0.0), (1.22, 1.37, 1.1)),
    ], 0.55)


def suyeomi_body():
    """Monster four: a tall blue bean with three eyes, a curled moustache, two fangs and a pale belly
    (the user's picture, in blue and without its belly button, as the user asked)."""
    skin, belly = "8EB8FF", "C9DEFF"
    blob = suyeomi_blob()
    part = Part()
    part.append(blob_shell(blob, 9, (1.56, 2.06, 1.32)), skin)
    paint_patch(part, Patch((0.0, 1.3, front_of(blob, 0.0, 1.3)), (0, -0.1, 1), 0.98, 0.9, belly, reach=0.9), blob.project)
    part.append(mustache(blob, 0.0, 2.86), DARK)
    for x in (-0.28, 0.28):
        part.append(fang(blob, x, 2.81, 0.4, 0.105), WHITE)
    return part


# Per monster: `skin` is the arms' colour; `eye` is the eye part's arguments, made by `eye_part`
# (build_eye unless named); `foot_shape` is build_foot's (centre, radii) when not the original.
MONSTERS = {
    "Mungchi": dict(
        body=mungchi_body, skin="FF9EC4", foot="E97AA8", arm=(0.42, 0.74), eye=(0.44, 0.26),
        eyes=[(-0.6, 2.55, 1.25), (0.6, 2.55, 1.25)], arm_at=(1.72, 2.12, 0.1), foot_at=(0.82, 0.0, 0.1),
        hat_at=(0.0, 3.3, 0.1), hat_tilt=0.0, show_at=(-2.6, 0.0, 0.0)),
    "Todol": dict(
        body=todol_body, skin="7FE0C3", foot="56BFA3", arm=(0.46, 0.8), eye=(0.66, 0.38),
        eyes=[(0.0, 3.02, 0.94)], arm_at=(1.82, 1.95, 0.1), foot_at=(0.9, 0.0, 0.1),
        hat_at=(0.72, 3.82, 0.1), hat_tilt=-24.0, show_at=(2.6, 0.0, 0.0)),
    "Joreumi": dict(
        body=joreumi_body, skin="FF9A45", foot="F5C94E", arm=(0.34, 0.62), eye=(JOREUMI_EYE_R, 5),
        eye_part=build_sleepy_eye, foot_shape=((0.0, 0.3, 0.0), (0.5, 0.32, 0.56)),
        eyes=[joreumi_eye_at(joreumi_blob(), x) for x in (-JOREUMI_EYE_X, JOREUMI_EYE_X)],
        arm_at=(1.95, 1.95, 0.0), foot_at=(0.95, 0.0, 0.0), hat_at=(0.0, 3.6, 0.1), hat_tilt=0.0, show_at=(7.8, 0.0, 0.0)),
    "Suyeomi": dict(
        body=suyeomi_body, skin="6B95E8", foot="6B95E8", arm=(0.36, 0.78), eye=(0.35, 0.22, 5),
        eyes=[(x, SUYEOMI_EYE_Y, round(front_of(suyeomi_blob(), x, SUYEOMI_EYE_Y) - 0.07, 3)) for x in (-0.7, 0.0, 0.7)],
        arm_at=(1.55, 2.3, 0.0), foot_at=(0.72, 0.0, 0.1), hat_at=(0.0, 4.25, 0.1), hat_tilt=0.0, show_at=(13.0, 0.0, 0.0)),
}


# --------------------------------------------------------------------------- scene

def preview_material():
    """Shows the vertex colours in Blender. Unity does not import it; the game uses its toon shader."""
    material = bpy.data.materials.get("M_MonsterVertexColour")
    if material is None:
        material = bpy.data.materials.new("M_MonsterVertexColour")
        nodes = material.node_tree.nodes
        shader = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
        attribute = nodes.new("ShaderNodeVertexColor")
        attribute.layer_name = COLOUR_LAYER
        material.node_tree.links.new(attribute.outputs["Color"], shader.inputs["Base Color"])
        shader.inputs["Roughness"].default_value = 0.8
    return material


# --------------------------------------------------------------------------- rig

# Bones the game knows by name. Every bone points along the rig's +y (up) with no turn, so its axes
# are the rig's: in Unity each one rests unturned, and the clips' angles mean what they meant when
# the clips were built in code. The hat socket alone is turned, by its lean.
BODY, ARM_LEFT, ARM_RIGHT, HAT = "Body", "ArmLeft", "ArmRight", "HatSocket"
FOOT_LEFT, FOOT_RIGHT, STEP_LEFT, STEP_RIGHT = "FootLeft", "FootRight", "StepLeft", "StepRight"


def add_bone(rig_data, name, head, parent=None, length=0.35, lean=0.0):
    """A bone at a Unity place, unturned in the rig's space; `lean` turns it about Unity's forward
    axis (degrees), which in the mirrored rig space is the opposite turn about z."""
    bone = rig_data.edit_bones.new(name)
    bone.head = (0.0, 0.0, 0.0)
    bone.tail = (0.0, length, 0.0)
    bone.matrix = Matrix.Translation(F(*head)) @ Matrix.Rotation(-math.radians(lean), 4, "Z")
    bone.parent = parent
    bone.use_connect = False
    return bone


def build_rig(scene, collection, name, spec, layer):
    """The armature: the body (its root on the ground) carries the arms and the hat; each foot is a
    fixed bone at its resting place with a step bone under it that the walk moves."""
    data = bpy.data.armatures.new(name + "_Rig")
    data.display_type = "STICK"
    rig = bpy.data.objects.new(name + "_Rig", data)
    collection.objects.link(rig)
    rig.location = U(*spec["show_at"])
    rig.rotation_euler = (math.pi / 2.0, 0.0, 0.0)
    rig.show_in_front = True

    layer.objects.active = rig
    with bpy.context.temp_override(scene=scene, view_layer=layer, active_object=rig, object=rig, selected_objects=[rig]):
        bpy.ops.object.mode_set(mode="EDIT")
        _add_bones(data, spec)
        bpy.ops.object.mode_set(mode="OBJECT")
    for bone in rig.pose.bones:
        bone.rotation_mode = "ZXY"
    return rig


def _add_bones(data, spec):
    body = add_bone(data, BODY, (0.0, 0.0, 0.0), length=1.2)
    ax, ay, az = spec["arm_at"]
    add_bone(data, ARM_LEFT, (-ax, ay, az), body)
    add_bone(data, ARM_RIGHT, (ax, ay, az), body)
    add_bone(data, HAT, spec["hat_at"], body, lean=spec["hat_tilt"])
    fx, fy, fz = spec["foot_at"]
    for foot, step, x in ((FOOT_LEFT, STEP_LEFT, -fx), (FOOT_RIGHT, STEP_RIGHT, fx)):
        holder = add_bone(data, foot, (x, fy, fz), length=0.3)
        add_bone(data, step, (x, fy, fz), holder, length=0.22)


def attach(collection, rig, name, mesh, bone, at):
    """A part rides its bone rigidly; its origin sits on the bone's head."""
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    obj.parent = rig
    obj.parent_type = "BONE"
    obj.parent_bone = bone
    # Blender hangs a bone's children from the bone's tail; place the part by the rest pose instead
    # of waiting for the scene to evaluate.
    rest = rig.data.bones[bone]
    parent = rest.matrix_local @ Matrix.Translation((0.0, rest.length, 0.0))
    obj.matrix_parent_inverse = Matrix.Identity(4)
    obj.matrix_basis = parent.inverted() @ Matrix.Translation(F(*at))
    return obj


def remove_collection(name):
    collection = bpy.data.collections.get(name)
    if collection is None:
        return
    meshes = {o.data for o in collection.objects if o.type == "MESH"}
    rigs = {o.data for o in collection.objects if o.type == "ARMATURE"}
    for obj in list(collection.objects):
        bpy.data.objects.remove(obj)
    bpy.data.collections.remove(collection)
    for mesh in meshes:
        if mesh.users == 0:
            bpy.data.meshes.remove(mesh)
    for data in rigs:
        if data.users == 0:
            bpy.data.armatures.remove(data)


def build_monster(scene, name, spec, material, layer):
    remove_collection(name)
    collection = bpy.data.collections.new(name)
    scene.collection.children.link(collection)
    rig = build_rig(scene, collection, name, spec, layer)

    body = finish(spec["body"](), name + "_Body", material)
    arm = finish(build_arm(spec["skin"], *spec["arm"]), name + "_Arm", material)
    foot = finish(build_foot(spec["foot"], *spec.get("foot_shape", ())), name + "_Foot", material)
    eye = finish(spec.get("eye_part", build_eye)(*spec["eye"]), name + "_Eye", material)

    attach(collection, rig, name + "_Body", body, BODY, (0.0, 0.0, 0.0))
    ax, ay, az = spec["arm_at"]
    attach(collection, rig, name + "_ArmLeft", arm, ARM_LEFT, (-ax, ay, az))
    attach(collection, rig, name + "_ArmRight", arm, ARM_RIGHT, (ax, ay, az))
    fx, fy, fz = spec["foot_at"]
    attach(collection, rig, name + "_FootLeft", foot, STEP_LEFT, (-fx, fy, fz))
    attach(collection, rig, name + "_FootRight", foot, STEP_RIGHT, (fx, fy, fz))
    for i, at in enumerate(spec["eyes"]):
        attach(collection, rig, name + "_Eye" + str(i), eye, BODY, at)
    return rig


# --------------------------------------------------------------------------- animation

FPS = 100          # every clip length below is a whole number of frames at this rate
ARMS_UP = -172.0   # degrees about x: arms straight up, a little forward


class Pose:
    """One moment of a clip, in the game's terms (Unity axes, degrees)."""

    def __init__(self):
        self.body_scale = (1.0, 1.0, 1.0)
        self.body_position = (0.0, 0.0, 0.0)
        self.body_turn = (0.0, 0.0, 0.0)
        self.arm_left = 0.0
        self.arm_right = 0.0
        # Turns of the arms about the forward axis (story 095): + raises the right arm out to the right,
        # - raises the left arm out to the left.
        self.arm_left_roll = 0.0
        self.arm_right_roll = 0.0
        self.step_left = (0.0, 0.0, 0.0)
        self.step_right = (0.0, 0.0, 0.0)


def channels(pose, arms_only):
    """The pose as bone channels in the rig's space (Unity's axes with x mirrored): positions go
    through F(), turns about y and z change sign, and the order is Unity's (z, then x, then y)."""
    out = [(ARM_LEFT, "rotation_euler", (math.radians(pose.arm_left), 0.0, -math.radians(pose.arm_left_roll))),
           (ARM_RIGHT, "rotation_euler", (math.radians(pose.arm_right), 0.0, -math.radians(pose.arm_right_roll)))]
    if arms_only:
        return out
    rx, ry, rz = pose.body_turn
    sx, sy, sz = pose.body_scale
    out += [(BODY, "scale", (sx, sy, sz)),
            (BODY, "location", tuple(F(*pose.body_position))),
            (BODY, "rotation_euler", (math.radians(rx), -math.radians(ry), -math.radians(rz))),
            (STEP_LEFT, "location", tuple(F(*pose.step_left))),
            (STEP_RIGHT, "location", tuple(F(*pose.step_right)))]
    return out


def make_action(name, length, pose_at, arms_only=False, loop=True):
    """Keys every frame of a clip from `pose_at(phase)`, phase 0 to 1."""
    from bpy_extras import anim_utils
    old = bpy.data.actions.get(name)
    if old is not None:
        bpy.data.actions.remove(old)
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    slot = action.slots.new(id_type="OBJECT", name="Rig")
    bag = anim_utils.action_ensure_channelbag_for_slot(action, slot)
    frames = round(length * FPS)
    samples = [channels(pose_at(i / frames), arms_only) for i in range(frames + 1)]
    for index, (bone, prop, values) in enumerate(samples[0]):
        group = bag.groups.get(bone) or bag.groups.new(bone)
        for axis in range(len(values)):
            curve = bag.fcurves.new('pose.bones["%s"].%s' % (bone, prop), index=axis)
            curve.group = group
            curve.keyframe_points.add(frames + 1)
            flat = []
            for frame, sample in enumerate(samples):
                flat += [float(frame), float(sample[index][2][axis])]
            curve.keyframe_points.foreach_set("co", flat)
            for key in curve.keyframe_points:
                key.interpolation = "LINEAR"
            curve.update()
    action.use_frame_range = True
    action.frame_start = 0
    action.frame_end = frames
    action.use_cyclic = loop
    return action


def sin_tau(p, times=1.0):
    return math.sin(p * math.tau * times)


def clamp01(x):
    return max(0.0, min(1.0, x))


def lerp(a, b, t):
    return a + (b - a) * t


def idle(p):
    pose = Pose()
    breathe = sin_tau(p) * 0.025
    pose.body_scale = (1 - breathe, 1 + breathe, 1 - breathe)
    pose.arm_left = pose.arm_right = sin_tau(p) * 3.0
    return pose


def walk(sideways, forward, roll):
    """One walk cycle: the feet travel along (sideways, forward) and the body leans by `roll`."""
    arm_swing = 34.0 * math.copysign(1.0, forward) if abs(forward) > 0.01 else 12.0

    def at(p):
        pose = Pose()
        bounce = sin_tau(p, 2) * 0.09
        pose.body_scale = (1 - bounce * 0.6, 1 + bounce, 1 - bounce * 0.6)
        pose.body_turn = (0.0, 0.0, roll)
        swing = sin_tau(p)
        pose.step_left = (swing * sideways, max(0.0, swing) * 0.4, swing * forward)
        pose.step_right = (-swing * sideways, max(0.0, -swing) * 0.4, -swing * forward)
        pose.arm_left = -swing * arm_swing
        pose.arm_right = swing * arm_swing
        return pose
    return at


def dash(p):
    pose = Pose()
    pose.body_scale = (0.82, 0.82, 1.38)
    pose.arm_left = pose.arm_right = 55.0
    pose.step_left = pose.step_right = (0.0, 0.2, -0.3)
    return pose


def heave(p):
    pose = Pose()
    lift = abs(sin_tau(p)) * 0.14
    pose.body_scale = (1.1 + lift, 0.88 - lift, 1.1 + lift)
    return pose


def airborne(p):
    pose = Pose()
    flutter = sin_tau(p) * 0.02
    pose.body_scale = (0.93 - flutter, 1.12 + flutter, 0.93 - flutter)
    pose.arm_left = ARMS_UP * 0.72 + sin_tau(p) * 9.0
    pose.arm_right = ARMS_UP * 0.72 - sin_tau(p) * 9.0
    pose.step_left = (0.0, 0.3, 0.12)
    pose.step_right = (0.0, 0.42, -0.1)
    return pose


def stunned(p):
    pose = Pose()
    wobble = sin_tau(p) * 0.16
    pose.body_scale = (1.12 + wobble, 0.86 - wobble, 1.12 + wobble)
    return pose


def roar(p):
    """For the opening: the body swells and shakes, leans back, and the arms go up."""
    pose = Pose()
    swell = math.sin(p * math.pi)
    shake = sin_tau(p, 9) * 0.035 * swell
    pose.body_scale = (1 + swell * 0.16 + shake, 1 + swell * 0.1 - shake, 1 + swell * 0.16 + shake)
    pose.body_turn = (-14.0 * swell, 0.0, 0.0)
    pose.arm_left = pose.arm_right = ARMS_UP * 0.8 * swell
    return pose


def hop_height(p, height):
    return abs(sin_tau(p)) * height


def hop_foot(p, height, push_off, side):
    """On the ground for the push-off, then up with the body, tucked a little."""
    lift = max(0.0, hop_height(p, height) - push_off)
    in_air = clamp01(lift / (height * 0.5))
    return (0.0, lift, side * 0.12 * in_air)


def hop_squash(p, height):
    low = 1 - clamp01(hop_height(p, height) / (height * 0.3))
    stretch = abs(math.cos(p * math.tau)) * (1 - low) * 0.06
    squash = low * 0.12
    return (1 + squash - stretch * 0.5, 1 - squash + stretch, 1 + squash - stretch * 0.5)


def celebrate_hop(p):
    pose = Pose()
    pose.body_position = (0.0, hop_height(p, 1.1), 0.0)
    pose.step_left = hop_foot(p, 1.1, 0.12, 1.0)
    pose.step_right = hop_foot(p, 1.1, 0.12, -1.0)
    pose.body_scale = hop_squash(p, 1.1)
    pose.arm_left = -150.0 + sin_tau(p, 2) * 18.0
    pose.arm_right = -150.0 - sin_tau(p, 2) * 18.0
    return pose


def celebrate_spin(p):
    pose = Pose()
    pose.body_turn = (0.0, p * 360.0, 0.0)
    pose.body_position = (0.0, hop_height(p, 0.5), 0.0)
    pose.step_left = hop_foot(p, 0.5, 0.06, 1.0)
    pose.step_right = hop_foot(p, 0.5, 0.06, -1.0)
    pose.arm_left = pose.arm_right = -95.0
    return pose


def celebrate_sway(p):
    pose = Pose()
    pose.body_turn = (0.0, 0.0, sin_tau(p) * 14.0)
    bounce = sin_tau(p, 2) * 0.07
    pose.body_scale = (1 - bounce, 1 + bounce, 1 - bounce)
    pose.arm_left = -150.0 * clamp01(sin_tau(p) + 0.5)
    pose.arm_right = -150.0 * clamp01(-sin_tau(p) + 0.5)
    return pose


def arms(left, right):
    def at(p):
        pose = Pose()
        pose.arm_left = left(p)
        pose.arm_right = right(p)
        return pose
    return at


# --------------------------------------------------------------------------- actions and hits (story 095)
#
# The rules strike the moment the button is pressed, so each of these lands its blow within 0.05-0.06 s:
# the wind-up is a flick, and the weight comes from the speed of the swing, the body turning and leaning
# into it, a moment held at the end of the swing and a settle that overshoots a little.

def ease_in(u):
    """Speeding up into the key: a swing that is fastest at the blow."""
    return u * u


def ease_out(u):
    """Slowing into the key: a body coming to rest."""
    return 1.0 - (1.0 - u) * (1.0 - u)


def ease(u):
    return u * u * (3.0 - 2.0 * u)


def mix(a, b, t):
    if isinstance(a, tuple):
        return tuple(lerp(x, y, t) for x, y in zip(a, b))
    return lerp(a, b, t)


def track(keys, at):
    """The value at `at` seconds along timed keys [(seconds, value[, shape])]; a key's shape eases the way
    into it (smooth by default). Held before the first key and after the last."""
    if at <= keys[0][0]:
        return keys[0][1]
    for before, key in zip(keys, keys[1:]):
        if at <= key[0]:
            shape = key[2] if len(key) > 2 else ease
            u = (at - before[0]) / (key[0] - before[0]) if key[0] > before[0] else 1.0
            return mix(before[1], key[1], shape(u))
    return keys[-1][1]


def keyed(seconds, **tracks):
    """A clip from timed keys per pose field (see Pose); fields not given stay at rest."""
    def at(p):
        pose = Pose()
        for field, keys in tracks.items():
            setattr(pose, field, track(keys, p * seconds))
        return pose
    return at


REST = (1.0, 1.0, 1.0)
STILL = (0.0, 0.0, 0.0)

# Where the right arm is held out while a weapon is in hand (story 093, HeldWeaponsView.ArmHoldDirection
# (0.2, 0.25, 1)): about 104 degrees forward and 11 out. The hammer swing starts and ends there.
HOLD_PITCH, HOLD_ROLL = -104.0, 11.0

SLAP_SECONDS, SLAP_IMPACT = 0.45, 0.05
HAMMER_SECONDS, HAMMER_IMPACT = 0.5, 0.06
THROW_SECONDS, THROW_RELEASE = 0.5, 0.05
TANK_SHOT_SECONDS = 0.32
HIT_SECONDS = 0.42

# The slap: the right arm out to the side, then across the front and on to the left, the body turning with it.
slap = keyed(
    SLAP_SECONDS,
    body_turn=[(0.0, STILL), (0.02, (-3.0, 12.0, 0.0)), (0.05, (6.0, -28.0, 3.0), ease_in), (0.09, (8.0, -36.0, 4.0), ease_out),
               (0.16, (6.0, -32.0, 3.0)), (0.32, (-1.0, 4.0, 0.0)), (0.45, STILL)],
    body_scale=[(0.0, REST), (0.05, (1.07, 0.95, 1.0), ease_in), (0.12, (1.02, 0.99, 1.0)), (0.45, REST)],
    body_position=[(0.0, STILL), (0.05, (0.0, 0.0, 0.14), ease_in), (0.16, (0.0, 0.0, 0.12)), (0.45, STILL)],
    arm_right=[(0.0, 0.0), (0.02, -30.0), (0.05, -88.0, ease_in), (0.09, -80.0, ease_out), (0.16, -70.0), (0.32, -8.0), (0.45, 0.0)],
    arm_right_roll=[(0.0, 0.0), (0.02, 62.0), (0.05, 10.0, ease_in), (0.09, -35.0, ease_out), (0.16, -30.0), (0.32, 4.0), (0.45, 0.0)],
    arm_left=[(0.0, 0.0), (0.05, 32.0, ease_in), (0.16, 26.0), (0.45, 0.0)],
    arm_left_roll=[(0.0, 0.0), (0.05, -12.0, ease_in), (0.16, -10.0), (0.45, 0.0)])

# The hammer: from held out, up over the head and down in front; the body rears back, then bows and squashes.
hammer_swing = keyed(
    HAMMER_SECONDS,
    body_turn=[(0.0, STILL), (0.025, (-10.0, 4.0, 0.0)), (0.06, (20.0, -4.0, 0.0), ease_in), (0.13, (22.0, -5.0, 0.0), ease_out),
               (0.3, (-3.0, 0.0, 0.0)), (0.5, STILL)],
    body_scale=[(0.0, REST), (0.025, (0.95, 1.08, 0.95)), (0.06, (1.12, 0.86, 1.12), ease_in), (0.13, (1.05, 0.95, 1.05)), (0.5, REST)],
    body_position=[(0.0, STILL), (0.06, (0.0, -0.04, 0.16), ease_in), (0.13, (0.0, -0.03, 0.15)), (0.5, STILL)],
    arm_right=[(0.0, HOLD_PITCH), (0.025, -176.0), (0.06, -50.0, ease_in), (0.13, -44.0, ease_out), (0.3, -98.0), (0.5, HOLD_PITCH)],
    arm_right_roll=[(0.0, HOLD_ROLL), (0.025, 6.0), (0.06, 4.0), (0.3, HOLD_ROLL), (0.5, HOLD_ROLL)],
    arm_left=[(0.0, 0.0), (0.06, 26.0, ease_in), (0.13, 22.0), (0.5, 0.0)])

# The throw: from carrying, the arms go back over the head and whip down in front, the body lunging into it.
throw = keyed(
    THROW_SECONDS,
    body_turn=[(0.0, STILL), (0.02, (-10.0, 0.0, 0.0)), (0.05, (22.0, 0.0, 0.0), ease_in), (0.1, (26.0, 0.0, 0.0), ease_out),
               (0.2, (18.0, 0.0, 0.0)), (0.36, (-4.0, 0.0, 0.0)), (0.5, STILL)],
    body_scale=[(0.0, REST), (0.02, (0.95, 1.07, 0.95)), (0.05, (1.04, 0.92, 1.12), ease_in), (0.12, (1.02, 0.97, 1.04)), (0.5, REST)],
    body_position=[(0.0, STILL), (0.05, (0.0, 0.0, 0.25), ease_in), (0.2, (0.0, 0.0, 0.2)), (0.5, STILL)],
    arm_left=[(0.0, ARMS_UP), (0.02, -195.0), (0.05, -95.0, ease_in), (0.1, -40.0, ease_out), (0.2, -25.0), (0.36, -8.0), (0.5, 0.0)],
    arm_right=[(0.0, ARMS_UP), (0.02, -195.0), (0.05, -95.0, ease_in), (0.1, -40.0, ease_out), (0.2, -25.0), (0.36, -8.0), (0.5, 0.0)])

# A shot from a tank held overhead: the arms kick back and the body is pushed back, then comes forward again.
tank_shot = keyed(
    TANK_SHOT_SECONDS,
    body_turn=[(0.0, STILL), (0.025, (-12.0, 0.0, 0.0), ease_out), (0.1, (-8.0, 0.0, 0.0)), (0.22, (3.0, 0.0, 0.0)), (0.32, STILL)],
    body_scale=[(0.0, REST), (0.025, (1.08, 0.92, 1.08), ease_out), (0.12, (1.02, 0.98, 1.02)), (0.32, REST)],
    body_position=[(0.0, STILL), (0.025, (0.0, 0.0, -0.2), ease_out), (0.12, (0.0, 0.0, -0.14)), (0.32, STILL)],
    arm_left=[(0.0, ARMS_UP), (0.025, -196.0, ease_out), (0.1, -185.0), (0.22, -168.0), (0.32, ARMS_UP)],
    arm_right=[(0.0, ARMS_UP), (0.025, -196.0, ease_out), (0.1, -185.0), (0.22, -168.0), (0.32, ARMS_UP)])


def hit(lean):
    """Struck: the body snaps away from the blow (lean +1 forward, for a blow from behind; -1 back, for one
    from the front), is pushed that way, the arms fly the other way, and it rocks back past rest once."""
    return keyed(
        HIT_SECONDS,
        body_turn=[(0.0, STILL), (0.04, (24.0 * lean, 0.0, 0.0), ease_out), (0.12, (18.0 * lean, 0.0, 0.0)),
                   (0.22, (-6.0 * lean, 0.0, 0.0)), (0.32, (2.0 * lean, 0.0, 0.0)), (0.42, STILL)],
        body_scale=[(0.0, REST), (0.04, (1.1, 0.88, 1.1), ease_out), (0.14, (0.97, 1.04, 0.97)), (0.26, (1.02, 0.98, 1.02)), (0.42, REST)],
        body_position=[(0.0, STILL), (0.04, (0.0, 0.0, 0.3 * lean), ease_out), (0.14, (0.0, 0.0, 0.26 * lean)), (0.42, STILL)],
        arm_left=[(0.0, 0.0), (0.04, -120.0 if lean < 0 else 70.0, ease_out), (0.12, -100.0 if lean < 0 else 55.0),
                  (0.22, -20.0 if lean < 0 else 10.0), (0.42, 0.0)],
        arm_right=[(0.0, 0.0), (0.04, -120.0 if lean < 0 else 70.0, ease_out), (0.12, -100.0 if lean < 0 else 55.0),
                   (0.22, -20.0 if lean < 0 else 10.0), (0.42, 0.0)],
        arm_left_roll=[(0.0, 0.0), (0.04, -35.0, ease_out), (0.12, -28.0), (0.42, 0.0)],
        arm_right_roll=[(0.0, 0.0), (0.04, 35.0, ease_out), (0.12, 28.0), (0.42, 0.0)],
        step_right=[(0.0, STILL), (0.06, (0.0, 0.18, 0.22 * lean)), (0.16, (0.0, 0.0, 0.26 * lean)), (0.42, STILL)])


# name: (seconds, pose at phase, arms only, loops). The game adds the events and loop flags on import
# (Assets/Game/Editor/MonsterModels.cs), keyed by these names.
CLIPS = {
    "Idle": (2.4, idle, False, True),
    "WalkForward": (0.8, walk(0.0, 0.75, 0.0), False, True),
    "WalkBack": (0.8, walk(0.0, -0.6, 0.0), False, True),
    "StrafeLeft": (0.8, walk(-0.6, 0.0, 7.0), False, True),
    "StrafeRight": (0.8, walk(0.6, 0.0, -7.0), False, True),
    "Dash": (0.3, dash, False, True),
    "Heave": (0.35, heave, False, True),
    "Stunned": (0.15, stunned, False, True),
    "Airborne": (0.5, airborne, False, True),
    "CelebrateHop": (0.9, celebrate_hop, False, True),
    "CelebrateSpin": (1.2, celebrate_spin, False, True),
    "CelebrateSway": (1.0, celebrate_sway, False, True),
    "Roar": (3.6, roar, False, False),
    "ArmsGrab": (0.35, arms(lambda p: ARMS_UP + sin_tau(p) * 7.0, lambda p: ARMS_UP - sin_tau(p) * 7.0), True, True),
    "ArmsCarry": (1.0, arms(lambda p: ARMS_UP + sin_tau(p) * 4.0, lambda p: ARMS_UP + sin_tau(p) * 4.0), True, True),
    # Story 095: played over the body and both arms by the Action layer (the hits by the body's own layer).
    "Slap": (SLAP_SECONDS, slap, False, False),
    "HammerSwing": (HAMMER_SECONDS, hammer_swing, False, False),
    "Throw": (THROW_SECONDS, throw, False, False),
    "TankShot": (TANK_SHOT_SECONDS, tank_shot, False, False),
    "HitFront": (HIT_SECONDS, hit(-1.0), False, False),
    "HitBack": (HIT_SECONDS, hit(1.0), False, False),
}


def build_actions():
    return [make_action(name, seconds, at, arms_only, loop) for name, (seconds, at, arms_only, loop) in CLIPS.items()]


def play(rig, action):
    rig.animation_data_create()
    rig.animation_data.action = action
    rig.animation_data.action_slot = action.slots[0]


# --------------------------------------------------------------------------- scene

def build(scene_name=SCENE_NAME):
    """Builds both rigged monsters and their clips into their own scene and makes it the one on screen."""
    scene = bpy.data.scenes.get(scene_name)
    if scene is None and bpy.app.background:
        scene = bpy.context.scene
        scene.name = scene_name
    elif scene is None:
        scene = bpy.data.scenes.new(scene_name)
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    scene.render.fps = FPS
    scene.render.fps_base = 1.0
    layer = scene.view_layers[0]
    material = preview_material()
    rigs = [build_monster(scene, name, spec, material, layer) for name, spec in MONSTERS.items()]
    actions = build_actions()
    for rig in rigs:
        play(rig, actions[0])
    scene.frame_start = 0
    scene.frame_end = round(CLIPS["Idle"][0] * FPS)
    return rigs


def export(folder, scene_name=SCENE_NAME, names=None):
    """Writes <folder>/<Monster>.fbx for each monster (or each of `names`) at the origin, with every clip."""
    scene = bpy.data.scenes[scene_name]
    os.makedirs(folder, exist_ok=True)
    layer = scene.view_layers[0]
    written = []
    for name in names or MONSTERS:
        rig = bpy.data.objects[name + "_Rig"]
        saved = rig.location.copy()
        rig.location = (0.0, 0.0, 0.0)
        for obj in scene.objects:
            obj.select_set(False, view_layer=layer)
        parts = [rig] + list(rig.children)
        for obj in parts:
            obj.select_set(True, view_layer=layer)
        layer.objects.active = rig
        path = os.path.join(folder, name + ".fbx")
        with bpy.context.temp_override(scene=scene, view_layer=layer, active_object=rig, selected_objects=parts):
            bpy.ops.export_scene.fbx(
                filepath=path, use_selection=True, object_types={"ARMATURE", "MESH"}, use_mesh_modifiers=True,
                mesh_smooth_type="FACE", use_triangles=True, use_tspace=False, use_custom_props=False,
                add_leaf_bones=False, use_armature_deform_only=False, primary_bone_axis="Y", secondary_bone_axis="X",
                armature_nodetype="NULL", apply_scale_options="FBX_SCALE_ALL", bake_space_transform=False,
                axis_forward="-Z", axis_up="Y", colors_type="SRGB", prioritize_active_color=True,
                bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0,
                path_mode="AUTO", embed_textures=False)
        rig.location = saved
        written.append(path)
    return written



def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = dict(zip(args[::2], args[1::2]))
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    build()
    if "--fbx" in options:
        # An FBX carries the time it was written, so leave the monsters that did not change alone.
        names = options["--only"].split(",") if "--only" in options else None
        for path in export(os.path.abspath(options["--fbx"]), names=names):
            print("wrote", path, os.path.getsize(path))
    if "--blend" in options:
        path = os.path.abspath(options["--blend"])
        os.makedirs(os.path.dirname(path), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=path)
        print("wrote", path, os.path.getsize(path))


if __name__ == "__main__":
    main(sys.argv)
