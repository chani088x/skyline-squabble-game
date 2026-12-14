"""Draws the lobby signs' pictures (story 053): what is on each shop's sign, its icon and its name, in
one atlas per language, which the signs' faces are mapped onto by their UV (tools/blender/lobby_street.py
lays each face over its row, tools/blender/lobby_shapes.py holds the layout both use).

The user's call (2026-11-29): "간판은 uv로 그려라", and not from the generated sticker kit ("간판은 에셋
쓰지마라"). So it is drawn here, in the signs' own look: the cream face, the icon in its colours with a
navy line round it, the name in the game's lettering (Do Hyeon) in navy.

The names come from Assets/Game/App/Strings.cs, so the signs say what the game says. Run after
lobby_street.py --fbx (it reads the LobbyShops.json that writes), from the repo root:
    python tools/blender/lobby_sign_pictures.py
Writes Assets/Game/Art/Props/LobbySigns.ko.png and LobbySigns.en.png.
"""
import json
import os
import re
import sys

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)
from lobby_shapes import ATLAS_SIZE, icon_shapes, sign_layout, sign_tile  # noqa: E402

PROPS = os.path.join(REPO, "Assets", "Game", "Art", "Props")
SHOPS_JSON = os.path.join(PROPS, "LobbyShops.json")
STRINGS = os.path.join(REPO, "Assets", "Game", "App", "Strings.cs")
FONT = os.path.join(REPO, "Assets", "Resources", "Fonts", "DoHyeon-Regular.ttf")

# Drawn this many times larger, then shrunk: smooth edges.
SUPERSAMPLE = 4

# The signs' look (story 052's colours): the face, the line, and the icons' fills.
CREAM = "#FBF8F3"
INK = "#2B2A4C"
FILLS = {"pink": "#F27DAB", "handle": "#C2648A", "yellow": "#F9D84A", "gold": "#F2B33D"}

# The icon's line, as a share of the sign's height; the name's letters, an em of this share of the
# sign's height (Do Hyeon's Hangul stands about 0.8 em, so they stand about 0.46 of it, as the signs
# were lettered before), smaller only where the name would not fit this share of its room.
LINE = 0.035
NAME_EM = 0.575
NAME_FILL = 0.94

# Which of the game's words each shop's sign says.
WORD_OF_SHOP = {"Shop": "Shop", "DressUp": "Customize", "Achievements": "AchievementsTitle", "BattlePass": "BattlePass"}


def words_of(key):
    """A word in both languages, read from Strings.cs: (Korean, English)."""
    source = open(STRINGS, encoding="utf-8").read()
    found = re.search(r'public static string %s => L\("([^"]*)", "([^"]*)"\);' % re.escape(key), source)
    if not found:
        raise SystemExit("Strings.cs has no two-language " + key)
    return found.group(1), found.group(2)


def fit_font(text, wide, em):
    """The game's font at `em` pixels, or smaller until the text fits `wide` pixels."""
    size = int(em)
    while size > 8:
        font = ImageFont.truetype(FONT, size)
        left, _, right, _ = font.getbbox(text)
        if right - left <= wide:
            return font
        size -= 2
    return ImageFont.truetype(FONT, 8)


def draw_sign(atlas, sign, words):
    """One sign into its row of the atlas: the face, the icon, the name."""
    width, height, icon = sign["width"], sign["height"], sign["icon"]
    left, top, wide, high = sign_tile(icon, width, height)
    big = Image.new("RGB", (wide * SUPERSAMPLE, high * SUPERSAMPLE), CREAM)
    pen = ImageDraw.Draw(big)
    scale = big.width / width

    def px(x, z):
        """A point of the sign's front view (from its middle, metres) in the drawing's pixels."""
        return ((x + width * 0.5) * scale, (height * 0.5 - z) * scale)

    layout = sign_layout(width, height)
    line = max(1, int(round(height * LINE * scale)))
    for outline, fill in icon_shapes(icon, layout["icon_x"], 0.0, layout["icon_size"]):
        points = [px(x, z) for x, z in outline]
        pen.polygon(points, fill=FILLS[fill])
        # The line drawn as one stroke with round joints, so its corners close cleanly.
        pen.line(points + [points[0], points[1]], fill=INK, width=line, joint="curve")

    font = fit_font(words, layout["text_room"] * NAME_FILL * scale, height * NAME_EM * scale)
    centre = px(layout["text_x"], 0.0)
    pen.text(centre, words, font=font, fill=INK, anchor="mm")
    atlas.paste(big.resize((wide, high), Image.LANCZOS), (left, top))


def main():
    shops = json.load(open(SHOPS_JSON, encoding="utf-8"))["shops"]
    for language, index in (("ko", 0), ("en", 1)):
        atlas = Image.new("RGB", (ATLAS_SIZE, ATLAS_SIZE), CREAM)
        for shop in shops:
            draw_sign(atlas, shop["sign"], words_of(WORD_OF_SHOP[shop["name"]])[index])
        path = os.path.join(PROPS, "LobbySigns.%s.png" % language)
        atlas.save(path)
        print("wrote", path, os.path.getsize(path), "bytes")


if __name__ == "__main__":
    main()
