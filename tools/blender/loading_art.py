"""The loading screen's illustrations (2026-11-29, the user: "블렌더로 애들 포징한다음에 재미있어보이는 일러스트
만들어서 로딩창에 넣어라" -> the four ideas, one with each monster in the lead):

    1  Mungchi, about to throw: a building held high, wound back; Todol hides behind a car held up as a
       shield, Suyeomi runs off with an ice cream, Joreumi dozes right in the line of the throw.
    2  Todol's tug of war: Todol and Mungchi yank one tall building between them; Joreumi sleeps on its
       roof; Suyeomi is the referee with a chequered flag.
    3  Joreumi naps through it: asleep on a rooftop with a bubble at its nose, while down in the street a
       building flies, a car turns over and the other three fight.
    4  Suyeomi's victory selfie: on a heap of toppled buildings Suyeomi holds the trophy up and the phone
       out; Mungchi cheers in a crown, Todol is stuck upside down, Joreumi dozes at the back.

Drawn exactly as the mode-select cards are (tools/blender/mode_cards.py, imported here, only read): the
game's rigged monsters posed by their bones, the two-tone toon with real sun shadows, the ink hull
outline the same width on screen at every distance, the pastel toy city, sky and clouds. What differs is
the camera (the user: "카메라 구도 역동적으로 짜라"): low and close with a wide lens, looking up and rolled
off level, so the near monster looms and the rest recede. Each is 1920x1080, the monsters kept in the
middle band: the loading screen puts its logo at the top left and its bar and tip along the foot.

Run headless from the repo root:
    blender -b --factory-startup -P tools/blender/loading_art.py -- [--out Assets/Resources/UI/Loading]
Options after "--":
    --only 1,3      only these pictures
    --draft         half size and 16 samples, for a quick look
    --layout        no render: print where each monster lands in the picture
    --blend <path>  also save the scenes as a .blend
"""
import math
import os
import random
import sys
import time

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import mode_cards as C  # noqa: E402

M = C.M
REPO = C.REPO

# A full screen instead of a card; the lines keep the cards' weight, a little heavier for the bigger picture.
C.WIDTH, C.HEIGHT = 1920, 1080
C.LINE_PX_MONSTER = 7.6
C.LINE_PX_SCENERY = 4.8
LINE_PROP = C.LINE_PX_MONSTER * 0.85

GOLD, GOLD_DEEP = "F9C846", "E8A23A"
NAVY = "343A6E"
RED = "EE4A57"
GLASS = "BFE3F7"
TYRE = "3A3550"
DUST = "F6EFE6"

# Where the loading screen covers the picture (shares, y up): the logo's corner and the bar's band.
LOGO_CORNER = (0.33, 0.76)
BAR_BAND = (0.19, 0.81, 0.20)


# --------------------------------------------------------------------------- placing things

def finish(card, geo, label, px=LINE_PROP, outline=True):
    obj = geo.finish("%s_%s" % (card.name, label), card.collection, card.toon, card.outline if outline else None)
    if outline:
        card.hull_groups.append(([obj], px))
    return obj


def place(obj, at, turn=(0.0, 0.0, 0.0)):
    obj.location = Vector(at)
    obj.rotation_euler = tuple(math.radians(a) for a in turn)
    return obj


def facing(yaw):
    """The way a monster turned `yaw` degrees looks (0 is towards -y, positive to the picture's right)."""
    a = math.radians(yaw)
    return Vector((math.sin(a), -math.cos(a), 0.0))


def stand(rig, at, yaw, lean=(0.0, 0.0)):
    """Feet at `at`, turned `yaw` as Card.monster turns it, and leaned `lean` degrees: towards its face
    (negative leans it back), then over to the picture's right as it faces the camera."""
    rig.matrix_world = (Matrix.Translation(Vector(at)) @ Matrix.Rotation(math.radians(yaw), 4, "Z")
                        @ Matrix.Rotation(math.radians(lean[0]), 4, "X") @ Matrix.Rotation(math.radians(lean[1]), 4, "Y")
                        @ Matrix.Rotation(math.pi / 2.0, 4, "X"))


def monster(card, name, at, yaw, the_pose, lean=(0.0, 0.0), spread=(0.0, 0.0), stretch=(1.0, 1.0)):
    rig, parts = card.monster(name, at[0], at[1], yaw, the_pose, spread=spread, stretch=stretch, z=at[2] if len(at) > 2 else 0.0)
    stand(rig, (at[0], at[1], at[2] if len(at) > 2 else 0.0), yaw, lean)
    card.named.append((name, parts))
    return rig, parts


def evaluated(card):
    layer = card.scene.view_layers[0]
    layer.update()
    return layer.depsgraph


def points_of(card, objects):
    return C.world_points(objects, evaluated(card))


def hand(card, rig, parts, bone):
    """The far end of an arm (the point of it furthest from its shoulder), in the world."""
    graph = evaluated(card)
    shoulder = rig.matrix_world @ rig.pose.bones[bone].head
    points = C.world_points([p for p in parts if p.parent_bone == bone], graph)
    far = np.linalg.norm(points - np.array(shoulder), axis=1)
    return Vector(points[int(np.argmax(far))])


def hands(card, rig, parts):
    return hand(card, rig, parts, M["ARM_LEFT"]), hand(card, rig, parts, M["ARM_RIGHT"])


def rest_on(card, rig, parts, z):
    """Lifts or lowers the monster until its lowest point is at `z`."""
    low = float(points_of(card, parts)[:, 2].min())
    rig.location.z += z - low


def bone_at(card, rig, bone):
    evaluated(card)
    return rig.matrix_world @ rig.pose.bones[bone].head


# --------------------------------------------------------------------------- props

def car(card, label, body, size=1.0):
    """A toy car along y, wheels on the ground at its origin."""
    s = size
    g = C.Geo()
    g.box(Vector((0.0, 0.0, 0.62 * s)), (1.5 * s, 2.8 * s, 0.6 * s), body)
    g.box(Vector((0.0, -0.1 * s, 1.17 * s)), (1.3 * s, 1.55 * s, 0.52 * s), body)
    for side in (-1.0, 1.0):
        x = side * 0.66 * s
        g.quad(((x, -0.75 * s, 0.98 * s), (x, 0.55 * s, 0.98 * s), (x, 0.55 * s, 1.36 * s), (x, -0.75 * s, 1.36 * s)), GLASS)
        for wy in (-0.85, 0.85):
            g.sphere((side * 0.7 * s, wy * s, 0.36 * s), (0.2 * s, 0.36 * s, 0.36 * s), TYRE, cuts=3)
        g.sphere((side * 0.45 * s, -1.41 * s, 0.7 * s), (0.17 * s, 0.06 * s, 0.13 * s), "FFF3B0", cuts=2)
    g.quad(((-0.6 * s, -0.885 * s, 0.98 * s), (0.6 * s, -0.885 * s, 0.98 * s), (0.6 * s, -0.885 * s, 1.36 * s), (-0.6 * s, -0.885 * s, 1.36 * s)), GLASS)
    return finish(card, g, label)


def ice_cream(card, label):
    """A cone, tip down at its origin, two scoops and a cherry."""
    g = C.Geo()
    g.bands((0.0, 0.0, 0.0), [(0.0, 0.03), (0.95, 0.32)], ["E8B77A"], segments=16)
    g.sphere((0.0, 0.0, 1.12), (0.42, 0.42, 0.38), "F7A8C8")
    g.sphere((0.04, 0.0, 1.5), (0.32, 0.32, 0.3), "FFF6C9")
    g.sphere((0.06, 0.0, 1.85), (0.11, 0.11, 0.11), RED, cuts=3)
    return finish(card, g, label)


def chequered_flag(card, label):
    """A pole, its foot at the origin, and a waving chequered flag off it towards +x."""
    g = C.Geo()
    g.bands((0.0, 0.0, 0.0), [(0.0, 0.07), (3.1, 0.06)], [NAVY], segments=8)
    g.sphere((0.0, 0.0, 3.2), (0.16, 0.16, 0.16), GOLD, cuts=3)
    cols, rows, cw, ch = 4, 3, 0.4, 0.3
    for i in range(cols):
        for j in range(rows):
            x = 0.08 + cw * (i + 0.5)
            wave = 0.14 * math.sin(i * 1.4)
            z = 3.0 - ch * (j + 0.5) - 0.05 * i
            g.box(Vector((x, wave, z)), (cw, 0.05, ch), "FFFFFF" if (i + j) % 2 == 0 else NAVY,
                  turn=Matrix.Rotation(0.35 * math.cos(i * 1.4), 4, "Z"))
    return finish(card, g, label)


def trophy(card, label):
    """A gold cup on a navy plinth, its foot at the origin; handles as two little gold rings."""
    g = C.Geo()
    g.box(Vector((0.0, 0.0, 0.14)), (0.95, 0.95, 0.28), NAVY)
    g.bands((0.0, 0.0, 0.28), [(0.0, 0.42), (0.12, 0.36), (0.2, 0.16), (0.62, 0.13), (0.78, 0.5), (1.25, 0.74), (1.5, 0.8)],
            [GOLD_DEEP, GOLD_DEEP, GOLD, GOLD, GOLD, GOLD], segments=24)
    g.sphere((0.0, -0.64, 1.3), (0.2, 0.06, 0.2), "FFF3B0", cuts=2)
    cup = finish(card, g, label)
    for side in (-1.0, 1.0):
        ring = C.Geo()
        C.torus(ring, 0.26, 0.07, GOLD, GOLD, segments=(28, 10))
        obj = finish(card, ring, label + ("L" if side < 0 else "R"))
        obj.parent = cup
        place(obj, (side * 0.78, 0.0, 1.32), (90.0, 0.0, 0.0))
    return cup


def crown(card, label, r=0.62):
    g = C.Geo()
    g.bands((0.0, 0.0, 0.0), [(0.0, r), (0.36, r * 1.08)], [GOLD], segments=24)
    for k in range(5):
        a = k / 5.0 * math.tau
        x, y = math.cos(a) * r, math.sin(a) * r
        g.bands((x, y, 0.3), [(0.0, 0.18), (0.46, 0.03)], [GOLD], segments=10)
        g.sphere((x * 1.06, y * 1.06, 0.82), (0.09, 0.09, 0.09), RED, cuts=2)
        g.sphere((math.cos(a + 0.63) * r * 1.09, math.sin(a + 0.63) * r * 1.09, 0.18), (0.07, 0.07, 0.07), "5FC4B0", cuts=2)
    return finish(card, g, label)


def bubble(card, label, r, toward):
    """A snot bubble with a white glint on the side `toward` the camera."""
    g = C.Geo()
    g.sphere((0.0, 0.0, 0.0), (r, r, r), "CFEAFB", cuts=5)
    toward = Vector(toward).normalized()
    side = toward.cross(Vector((0.0, 0.0, 1.0))).normalized()
    glint = toward * r * 0.86 + side * r * 0.3 + Vector((0.0, 0.0, r * 0.36))
    g.sphere(tuple(glint), (r * 0.17,) * 3, "FFFFFF", cuts=3)
    return finish(card, g, label, px=C.LINE_PX_SCENERY)


def letter_z(card, label, size, colour="FFFFFF"):
    """A "Z" of sleep from three bars, standing in its x-z plane (same in any language)."""
    g = C.Geo()
    t, d = size * 0.24, size * 0.2
    g.box(Vector((0.0, 0.0, size * 0.5 - t * 0.5)), (size, d, t), colour)
    g.box(Vector((0.0, 0.0, -size * 0.5 + t * 0.5)), (size, d, t), colour)
    rise = size - 2.0 * t
    g.box(Vector((0.0, 0.0, 0.0)), (math.hypot(size * 0.86, rise) + t * 0.4, d, t), colour,
          turn=Matrix.Rotation(-math.atan2(rise, size * 0.86), 4, "Y"))
    obj = finish(card, g, label, px=C.LINE_PX_SCENERY)
    obj.visible_shadow = False      # a Z floats in the air; its shadow on a face reads as a smudge
    return obj


def zzz(card, label, start, step, size, face_yaw, count=3):
    """A rising run of Zs, each a little bigger, all turned to face the camera."""
    out = []
    for k in range(count):
        z = letter_z(card, "%s%d" % (label, k), size * (1.0 + 0.32 * k))
        place(z, Vector(start) + Vector(step) * k, (0.0, -12.0 + 10.0 * k, face_yaw))
        out.append(z)
    card.named.append((label + "zz", out))
    return out


def burst(card, label, size, colour="F9D84A"):
    """The UI's deco-spark: three shards fanning up from a point, in the x-z plane."""
    g = C.Geo()
    for angle, length in ((-40.0, 1.0), (0.0, 1.25), (40.0, 1.0)):
        a = math.radians(angle)
        direction = Vector((math.sin(a), 0.0, math.cos(a)))
        g.box(direction * (0.9 + length * 0.5) * size, (0.3 * size, 0.12 * size, length * size), colour,
              turn=Matrix.Rotation(-a, 4, "Y"))
    return finish(card, g, label, px=C.LINE_PX_SCENERY)


def puff(card, label, spots, colour=DUST):
    """Little clouds of dust, each (x, y, z, size)."""
    g = C.Geo()
    rng = random.Random(len(label))
    for x, y, z, size in spots:
        for k in range(3):
            r = size * rng.uniform(0.7, 1.0)
            g.sphere((x + (k - 1) * size * 0.9, y + rng.uniform(-0.2, 0.2) * size, z + r * 0.5),
                     (r, r * 0.85, r * 0.8), colour, cuts=3)
    return finish(card, g, label, px=C.LINE_PX_SCENERY)


def streaks(card, label, spots):
    """Speed lines: long white drops, each (x, y, z, length, yaw of travel)."""
    out = []
    # One object per line so each can turn its own way.
    for k, (x, y, z, length, yaw) in enumerate(spots):
        line = C.Geo()
        line.sphere((0.0, 0.0, 0.0), (0.08, length * 0.5, 0.08), "FFFFFF", cuts=3)
        obj = finish(card, line, "%s%d" % (label, k), px=C.LINE_PX_SCENERY)
        out.append(place(obj, (x, y, z), (0.0, 0.0, yaw)))
    return out


def close_eyes(card, parts, label="Shut"):
    """Asleep with its eyes shut (the user: "눈 감겨라"): each eyeball is hidden and an ink line drawn
    along the lower rim of its lid, curving down, the way a shut eye is drawn. The line rides the eye's
    own object, so it turns with the face; its frame comes from how the eye sits on the unposed rig
    (rig space: forward +z, up +y, the picture's right +x when it faces the camera)."""
    for part in parts:
        if "_Eye" not in part.name:
            continue
        source = bpy.data.objects[part.name.split("_", 1)[1]]
        rel = (source.parent.matrix_world.inverted() @ source.matrix_world).to_3x3().normalized().inverted()
        right, up, forward = rel @ Vector((1.0, 0.0, 0.0)), rel @ Vector((0.0, 1.0, 0.0)), rel @ Vector((0.0, 0.0, 1.0))
        r = M["JOREUMI_EYE_R"]
        g = C.Geo()
        steps = 19
        for k in range(steps):
            t = k / (steps - 1)
            x = -0.92 * r * math.cos(math.pi * t)
            y = 0.36 * r - 0.5 * r * math.sin(math.pi * t)
            z = 0.12 + 0.05 * math.sin(math.pi * t)
            g.sphere(tuple(right * x + up * y + forward * z), (0.062, 0.062, 0.062), M["DARK"], cuts=2)
        line = finish(card, g, "%s%s" % (label, part.name[-1]), outline=False)
        line.parent = part
        line.matrix_parent_inverse = Matrix.Identity(4)
        part.hide_render = True


def trail(card, rig, yaw, label, heights=(1.3, 2.3, 3.2), length=2.6):
    """Speed lines behind a runner, along the way it runs."""
    way = facing(yaw)
    spots = []
    for k, z in enumerate(heights):
        at = rig.location - way * (2.2 + 0.4 * k + length * 0.5) + Vector((0.0, 0.0, z))
        spots.append((at.x, at.y, at.z, length * (1.0 - 0.18 * k), yaw))
    return streaks(card, label, spots)


def stars_round(card, label, centre, radius, count=5):
    """Dizzy stars circling a head: little yellow balls on a tilted ring."""
    g = C.Geo()
    for k in range(count):
        a = k / count * math.tau
        p = Vector((math.cos(a) * radius, math.sin(a) * radius, math.sin(a + 0.6) * radius * 0.25))
        g.sphere(tuple(p), (0.2, 0.2, 0.2), "F9D84A", cuts=3)
    obj = finish(card, g, label, px=C.LINE_PX_SCENERY)
    place(obj, centre, (0.0, 0.0, 0.0))
    return obj


def toppled(card, label, width, depth, height, wall, roof, at, turn):
    obj = card.small_building(label, width, depth, height, wall, roof, antenna=False)
    card.subjects.remove(obj)
    return place(obj, at, turn)


# --------------------------------------------------------------------------- the camera

def aim(card, eye, target, lens=22.0, roll=0.0, sun_turn=0.0):
    """A camera at `eye` looking at `target`, rolled `roll` degrees off level (positive tips the
    picture's right side down). The sun keeps the cards' place relative to the camera: behind it and
    to its left, so faces are lit and shadows fall away; `sun_turn` swings it round further."""
    scene = card.scene
    cam_data = bpy.data.cameras.new(card.name + "_Camera")
    cam_data.lens = lens
    cam_data.sensor_fit = "HORIZONTAL"
    cam_data.sensor_width = 36.0
    cam_data.clip_start = 0.1
    cam_data.clip_end = 1000.0
    cam = bpy.data.objects.new(card.name + "_Camera", cam_data)
    card.collection.objects.link(cam)
    scene.camera = cam
    cam.location = Vector(eye)
    look = (Vector(target) - Vector(eye)).to_track_quat("-Z", "Y")
    cam.rotation_euler = (look @ Quaternion(Vector((0.0, 0.0, 1.0)), math.radians(-roll))).to_euler()
    flat = Vector(target) - Vector(eye)
    flat.z = 0.0
    yaw = math.atan2(-flat.x, flat.y) + math.radians(sun_turn)
    travel = Matrix.Rotation(yaw, 3, "Z") @ C.SUN_TRAVEL
    sun = card.scene.objects.get(card.name + "_Sun")
    if sun is not None:
        sun.rotation_euler = travel.to_track_quat("-Z", "Y").to_euler()
    evaluated(card)
    card.size_outlines(cam)
    return cam


def report(card, cam):
    """Where each monster and key prop lands, as shares of the picture (x right, y up): observations
    to compare against the logo's corner and the bar's band, not a verdict."""
    graph = evaluated(card)
    for label, objects in card.named:
        points = C.world_points(objects, graph)
        x, y, depth = C.project(cam, points)
        notes = []
        if x.min() < LOGO_CORNER[0] and y.max() > LOGO_CORNER[1]:
            notes.append("box reaches the logo corner")
        if y.min() < BAR_BAND[2] and x.max() > BAR_BAND[0] and x.min() < BAR_BAND[1]:
            notes.append("box reaches the bar band")
        if x.min() < 0.0 or x.max() > 1.0 or y.min() < 0.0 or y.max() > 1.0:
            notes.append("past the edge")
        print("  %-9s %-9s x %.2f-%.2f  y %.2f-%.2f  depth %5.1f-%5.1f  %s"
              % (card.name, label, x.min(), x.max(), y.min(), y.max(), depth.min(), depth.max(), "; ".join(notes)))


# --------------------------------------------------------------------------- the four

def rows_back(front=16.0, haze_far=0.25, wide=90.0):
    return [
        (front, (5.0, 9.0), 5.0, 0.0, (-wide, wide)),
        (front + 10.0, (9.0, 15.0), 6.0, 0.12, (-wide - 10.0, wide + 10.0)),
        (front + 22.0, (12.0, 19.0), 7.0, haze_far, (-wide - 20.0, wide + 20.0)),
    ]


def art_throw(card):
    """1  Mungchi looms over the camera, a building wound back over its head; down the street Joreumi
    dozes in the line of the throw, Todol ducks behind a car and Suyeomi runs off with an ice cream,
    out of the picture towards the viewer."""
    card.light("8CC8F4", "DDF1FF")
    card.city(rows_back(15.0), C.CITY_HAZE, "D6D0E6", trees_y=12.5, tree_count=9)
    card.clouds([(-30.0, 75.0, 34.0, 5.0), (-4.0, 85.0, 44.0, 5.5), (26.0, 80.0, 40.0, 4.5)])

    mungchi, mparts = monster(card, "Mungchi", (2.6, 0.0), -42.0,
                              C.pose(body_scale=(0.95, 1.08, 0.95), body_turn=(0.0, 0.0, 5.0), arm_left=-172.0, arm_right=-172.0,
                                     step_left=(0.0, 0.0, 0.45), step_right=(0.0, 0.0, -0.25)),
                              lean=(-12.0, 0.0), spread=(-8.0, -8.0), stretch=(1.6, 1.6))
    held = card.hoist(mungchi, mparts, 2.3, 1.8, 2.4, "F9B4C8", "7C8BD9", tilt=(10.0, 26.0, 0.0))
    card.named.append(("Held", [held]))

    joreumi, jparts = monster(card, "Joreumi", (-1.6, 6.5), 14.0,
                              C.pose(body_scale=(1.05, 0.95, 1.05), body_turn=(6.0, 0.0, -12.0), arm_left=6.0, arm_right=6.0),
                              lean=(4.0, -8.0))
    close_eyes(card, jparts)
    head = float(points_of(card, jparts)[:, 2].max())
    zzz(card, "Z", (-0.2, 6.0, head + 0.5), (0.75, 0.0, 0.85), 0.5, 10.0)

    todol, tparts = monster(card, "Todol", (-8.4, 10.6), 34.0,
                            C.pose(body_scale=(1.08, 0.92, 1.08), arm_left=-62.0, arm_right=-62.0, step_left=(0.0, 0.0, -0.3)),
                            lean=(-10.0, 0.0), spread=(-14.0, -14.0), stretch=(1.25, 1.25))
    left, right = hands(card, todol, tparts)
    shield = car(card, "Shield", "8AA8FF", size=1.0)
    # Stood up on its tail in front of Todol, its side (wheels and windows) to the street, his hands on
    # its top and his eye peeking over.
    front = facing(34.0)
    at = (left + right) * 0.5 + front * 0.5
    place(shield, (at.x, at.y, 1.45), (-90.0, 0.0, math.degrees(math.atan2(front.y, front.x))))
    card.named.append(("Shield", [shield]))

    suyeomi, sparts = monster(card, "Suyeomi", (-9.6, 2.6), -8.0,
                              C.pose(body_scale=(0.9, 0.92, 1.24), arm_left=-166.0, arm_right=62.0,
                                     step_left=(0.0, 0.0, 0.5), step_right=(0.0, 0.55, -0.5)),
                              lean=(16.0, 0.0), stretch=(1.25, 1.0))
    cone_hand = hand(card, suyeomi, sparts, M["ARM_LEFT"])
    cone = ice_cream(card, "IceCream")
    place(cone, cone_hand - Vector((0.0, 0.0, 0.25)), (0.0, -14.0, 0.0))
    card.named.append(("IceCream", [cone]))

    cam = aim(card, (1.2, -9.8, 0.5), (-2.0, 6.0, 5.0), lens=19.0, roll=-7.0)
    return cam


def art_tug(card):
    """2  From low at Todol's heel: Todol and Mungchi yank one tall building between them so it tips
    and kicks up dust, Joreumi asleep on its roof, Suyeomi refereeing with a chequered flag."""
    card.light("A3B5F2", "E9E6FF")
    card.city(rows_back(17.0, 0.3), "ECE9FF", "D9D2EA", trees_y=14.0, tree_count=8)
    card.clouds([(-26.0, 80.0, 40.0, 5.0), (8.0, 90.0, 48.0, 5.5), (34.0, 78.0, 36.0, 4.5)])

    tower = card.small_building("Tower", 2.8, 2.4, 6.4, "B9C4F2", "EE7393", antenna=False)
    place(tower, (0.0, 6.0, 0.0), (0.0, -11.0, 8.0))
    card.named.append(("Tower", [tower]))
    puff(card, "Dust", [(-1.2, 5.0, 0.0, 0.55), (1.7, 5.4, 0.0, 0.5), (0.4, 7.2, 0.0, 0.45)])

    def pull(name, at, yaw, side):
        rig, parts = monster(card, name, at, yaw,
                             C.pose(body_scale=(1.1, 0.9, 1.1), arm_left=-88.0, arm_right=-88.0,
                                    step_left=(0.0, 0.0, 0.5), step_right=(0.0, 0.0, -0.35)),
                             lean=(-17.0, 0.0), spread=(-12.0, -12.0), stretch=(1.55, 1.55))
        # Slide it along x until its hands just bite into the tower's side.
        for _ in range(3):
            left, right = hands(card, rig, parts)
            reach = max(left.x, right.x) if side < 0 else min(left.x, right.x)
            z = (left.z + right.z) * 0.5
            wall = points_of(card, [tower])
            band = wall[np.abs(wall[:, 2] - z) < 0.5]
            face = band[:, 0].min() if side < 0 else band[:, 0].max()
            rig.location.x += face - reach - side * 0.12
        puff(card, name + "Skid", [(rig.location.x + side * 0.6, rig.location.y, 0.0, 0.45)])
        return rig, parts

    pull("Todol", (-3.6, 4.6), 44.0, -1.0)
    pull("Mungchi", (3.6, 7.2), -44.0, 1.0)

    top = tower.matrix_world @ Vector((0.0, -0.3, 6.8))
    joreumi, jparts = monster(card, "Joreumi", tuple(top), 4.0,
                              C.pose(body_scale=(1.12, 0.86, 1.12), body_turn=(0.0, 0.0, -16.0), arm_left=8.0, arm_right=8.0,
                                     step_left=(0.0, 0.0, 0.35), step_right=(0.0, 0.0, 0.35)),
                              lean=(12.0, -11.0))
    rest_on(card, joreumi, jparts, top.z - 0.15)
    close_eyes(card, jparts)
    head = points_of(card, jparts)
    zzz(card, "Z", (float(head[:, 0].max()) + 0.1, top.y - 0.6, float(head[:, 2].max()) - 0.4), (0.75, 0.0, 0.5), 0.42, 6.0)

    suyeomi, sparts = monster(card, "Suyeomi", (9.6, 9.6), -36.0,
                              C.pose(body_turn=(0.0, 0.0, -10.0), arm_left=-70.0, arm_right=-168.0, step_left=(0.0, 0.3, 0.1)),
                              lean=(0.0, 6.0), spread=(30.0, -4.0), stretch=(1.0, 1.4))
    grip = hand(card, suyeomi, sparts, M["ARM_RIGHT"])
    pole = chequered_flag(card, "Flag")
    place(pole, grip - Vector((0.0, 0.0, 1.0)), (0.0, -8.0, -30.0))
    card.named.append(("Flag", [pole]))

    return aim(card, (-1.6, -7.2, 0.45), (-0.4, 6.0, 4.2), lens=19.0, roll=6.0)


def art_nap(card):
    """3  Up on a roof beside Joreumi, asleep with a bubble at its nose; past the roof's edge, down in the
    street, Mungchi has flung a building, a car flips, Todol sees stars and Suyeomi dashes in."""
    card.light("98C3F2", "FFE4D4")
    rows = [(30.0, (6.0, 10.0), 5.0, 0.0, (-90.0, 90.0)), (40.0, (10.0, 16.0), 6.0, 0.14, (-100.0, 100.0)),
            (52.0, (13.0, 20.0), 7.0, 0.3, (-110.0, 110.0))]
    card.city(rows, "FFEDE4", "D8D0E4", trees_y=26.0, tree_count=10)
    card.clouds([(-24.0, 85.0, 40.0, 5.0), (18.0, 95.0, 48.0, 5.5)])

    roof_top = 5.0
    geo = C.Geo()
    C.building(geo, 0.0, -10.0, 18.0, 12.0, 4.6, "FBE39A", C.mix("F5A04A", "FBF8F3", 0.42), card.rng, lit_share=0.3)
    finish(card, geo, "Roof", px=C.LINE_PX_SCENERY)

    joreumi, jparts = monster(card, "Joreumi", (2.6, 0.6, roof_top), -14.0,
                              C.pose(body_scale=(1.12, 0.86, 1.12), body_turn=(0.0, 0.0, 14.0), arm_left=10.0, arm_right=10.0,
                                     step_left=(0.0, 0.0, 0.4), step_right=(0.0, 0.0, 0.3)),
                              lean=(10.0, 12.0))
    rest_on(card, joreumi, jparts, roof_top)
    close_eyes(card, jparts)
    body = points_of(card, jparts)
    front = float(body[:, 1].min())
    face = body[body[:, 1] < front + 0.6]
    nose = Vector((float(face[:, 0].mean()), front, float(face[:, 2].mean()) - 0.2))
    snot = bubble(card, "Bubble", 0.5, (-0.3, -1.0, 0.3))
    place(snot, nose + Vector((-0.2, -0.45, 0.0)))
    card.named.append(("Bubble", [snot]))
    zzz(card, "Z", (nose.x - 0.1, nose.y + 0.2, float(body[:, 2].max()) - 0.5), (-0.32, 0.0, 0.3), 0.26, -14.0)

    mungchi, _ = monster(card, "Mungchi", (-7.5, 19.0), 40.0,
                         C.pose(body_turn=(0.0, 0.0, -6.0), arm_left=-40.0, arm_right=-40.0, step_left=(0.0, 0.0, 0.5)),
                         lean=(16.0, 0.0), spread=(6.0, 6.0), stretch=(1.3, 1.3))
    flying = card.small_building("Flying", 2.2, 1.8, 2.6, "AEE6CF", "B48CE0")
    place(flying, (-0.6, 15.0, 7.2), (24.0, 62.0, -18.0))
    card.named.append(("Flying", [flying]))
    puff(card, "Trail", [(-2.8, 15.6, 7.4, 0.45), (-4.6, 16.4, 6.8, 0.35), (-6.0, 17.2, 6.0, 0.28)], colour="FFFFFF")

    todol, tparts = monster(card, "Todol", (-11.5, 21.0), 30.0, C.pose("stunned", 0.25, arm_left=-30.0, arm_right=-150.0),
                            lean=(-14.0, -10.0), spread=(20.0, 20.0))
    crown_of = float(points_of(card, tparts)[:, 2].max())
    stars_round(card, "Dizzy", (todol.location.x, todol.location.y, crown_of + 0.3), 1.0)

    runner, _ = monster(card, "Suyeomi", (-2.0, 15.0), 70.0, C.pose("dash", 0.0, arm_left=60.0, arm_right=60.0), lean=(14.0, 0.0))
    flip = car(card, "Flip", "FF8A7A", size=1.1)
    place(flip, (2.6, 14.0, 3.0), (115.0, 20.0, 30.0))
    card.named.append(("Car", [flip]))
    hit = burst(card, "Bang", 0.7)
    place(hit, (2.6, 13.6, 0.3), (0.0, 0.0, 10.0))

    return aim(card, (-1.0, -7.4, 9.6), (0.6, 12.0, 2.6), lens=22.0, roll=-6.0)


def art_photo(card):
    """4  The victory photo, from above and close: Suyeomi on a heap of toppled buildings with the
    trophy held high; Mungchi cheers in a crown, Todol is stuck head first in the rubble with his feet
    up, Joreumi dozes at the back."""
    card.light("8DD2EA", "E2F7F4")
    card.city(rows_back(18.0), "E6F6F5", "D4D0E4", trees_y=15.0, tree_count=9)
    card.clouds([(-26.0, 80.0, 36.0, 4.5), (6.0, 88.0, 42.0, 5.0), (30.0, 76.0, 32.0, 4.0)])

    toppled(card, "Pile0", 2.4, 2.0, 3.0, "F9B4C8", "EE7393", (-1.6, 6.0, 1.0), (0.0, 90.0, 18.0))
    toppled(card, "Pile1", 2.2, 2.0, 3.2, "D2C2F2", "7C8BD9", (1.8, 6.4, 1.0), (0.0, -86.0, -14.0))
    toppled(card, "Pile2", 2.0, 1.8, 2.6, "AEE6CF", "8DC63F", (0.0, 7.0, 2.6), (8.0, 84.0, 74.0))
    toppled(card, "Pile3", 4.6, 4.0, 1.0, "FBE39A", "F5A04A", (0.0, 5.6, 0.0), (0.0, 0.0, 22.0))
    toppled(card, "Pile4", 1.3, 1.1, 1.7, "FFCCAA", "5FC4B0", (-2.8, 4.6, 0.65), (0.0, 84.0, -30.0))
    toppled(card, "Pile5", 1.2, 1.1, 1.5, "AEE6CF", "B48CE0", (2.9, 4.8, 0.6), (14.0, -80.0, 24.0))
    heap = 3.4

    suyeomi, sparts = monster(card, "Suyeomi", (0.9, 3.8, heap - 1.3), -16.0,
                              C.pose(body_scale=(1.03, 0.98, 1.03), body_turn=(0.0, 0.0, -6.0), arm_left=-168.0, arm_right=8.0),
                              lean=(6.0, 6.0), spread=(0.0, 28.0), stretch=(1.35, 1.1))
    up = hand(card, suyeomi, sparts, M["ARM_LEFT"])
    cup = trophy(card, "Trophy")
    place(cup, up - Vector((0.0, 0.0, 0.2)), (0.0, -10.0, -16.0))
    card.named.append(("Trophy", [cup]))

    mungchi, mparts = monster(card, "Mungchi", (-2.6, 7.6, 0.6), 22.0,
                              C.pose("celebrate_hop", 0.22, arm_left=-160.0, arm_right=-160.0), spread=(24.0, 24.0))
    hat = crown(card, "Crown")
    place(hat, bone_at(card, mungchi, M["HAT"]) - Vector((0.0, 0.0, 0.25)), (0.0, -10.0, 0.0))
    card.named.append(("Crown", [hat]))

    todol, tparts = monster(card, "Todol", (6.6, 7.8, 0.0), 150.0,
                            C.pose("airborne", 0.2, step_left=(0.0, 0.5, 0.3), step_right=(0.0, 0.3, -0.3)), lean=(180.0, 8.0))
    low = float(points_of(card, tparts)[:, 2].min())
    todol.location.z += 1.1 - low
    puff(card, "Dust", [(5.6, 7.4, 0.0, 0.5), (7.4, 8.2, 0.0, 0.4)])

    joreumi, jparts = monster(card, "Joreumi", (-7.6, 13.0), 20.0,
                              C.pose(body_scale=(1.08, 0.9, 1.08), arm_left=10.0, arm_right=10.0), lean=(-6.0, 12.0))
    close_eyes(card, jparts)
    head = float(points_of(card, jparts)[:, 2].max())
    zzz(card, "Z", (-8.4, 12.6, head + 0.1), (-0.55, 0.0, 0.55), 0.4, 6.0)

    return aim(card, (-0.6, -4.2, 5.6), (1.0, 7.4, 3.7), lens=19.0, roll=-10.0)


ART = [("loading-1", art_throw, 11), ("loading-2", art_tug, 12), ("loading-3", art_nap, 13), ("loading-4", art_photo, 14)]


# --------------------------------------------------------------------------- main

def main(argv):
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    options = {}
    for k, a in enumerate(args):
        if a.startswith("--"):
            options[a] = args[k + 1] if k + 1 < len(args) and not args[k + 1].startswith("--") else True
    out = os.path.abspath(str(options.get("--out", os.path.join(REPO, "Assets", "Resources", "UI", "Loading"))))
    only = str(options["--only"]).split(",") if "--only" in options else None
    draft = "--draft" in options
    layout = "--layout" in options
    scale, samples = (50, 16) if draft else (100, 64)

    started = time.time()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    first = bpy.context.scene
    toon = C.toon_material("shader_to_rgb")
    outline = C.outline_material()
    C.build_monster_parts(toon, outline)
    print("monsters built in %.1fs" % (time.time() - started))

    os.makedirs(out, exist_ok=True)
    made = []
    for number, (name, build, seed) in enumerate(ART, start=1):
        if only and str(number) not in only:
            continue
        card = C.Card(name, toon, outline, seed, samples, scale, "BLENDER_EEVEE", None if made else first)
        card.named = []
        cam = build(card)
        made.append(card)
        report(card, cam)
        if layout:
            continue
        card.scene.render.filepath = os.path.join(out, name + ".png")
        t = time.time()
        bpy.ops.render.render(write_still=True, scene=card.scene.name)
        print("rendered %s in %.1fs" % (card.scene.render.filepath, time.time() - t))

    if "--blend" in options:
        path = os.path.abspath(str(options["--blend"]))
        os.makedirs(os.path.dirname(path), exist_ok=True)
        for card in made:
            card.scene.render.filepath = "//renders/%s" % card.name
        if os.path.exists(path):
            os.remove(path)
        bpy.ops.wm.save_as_mainfile(filepath=path, compress=True)
        print("wrote", path)
    print("done in %.1fs" % (time.time() - started))


if __name__ == "__main__":
    main(sys.argv)
