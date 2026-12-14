"""Draws the two kit-style icons the image kit lacks, into Assets/Resources/UI: icon-shop (a bag) and
icon-gem. Same recipe as the kit's: a flat shape, a thick ink outline, a small highlight and a lilac
shadow down and to the right.
    python tools/make_sticker_icons.py
"""
from PIL import Image, ImageChops, ImageDraw, ImageFilter

S = 4                       # drawn at four times the size, then shrunk
SIZE = 250
INK, LILAC = (21, 19, 31, 255), (164, 140, 200, 255)


def rounded(mask, radius):
    """Rounds a mask's corners: blur, then cut back at half."""
    return mask.filter(ImageFilter.GaussianBlur(radius)).point(lambda v: 255 if v > 127 else 0)


def sticker(shape, colour, shine, details=None):
    big = SIZE * S
    ink = shape.filter(ImageFilter.MaxFilter(4 * 9 * 2 + 1))
    out = Image.new("RGBA", (big, big), (0, 0, 0, 0))
    shadow = ImageChops.offset(ink, 7 * S, 9 * S)
    out.paste(Image.new("RGBA", (big, big), LILAC), (0, 0), shadow)
    out.paste(Image.new("RGBA", (big, big), INK), (0, 0), ink)
    out.paste(Image.new("RGBA", (big, big), colour), (0, 0), shape)
    if details is not None:
        out.paste(Image.new("RGBA", (big, big), details[1]), (0, 0), ImageChops.multiply(details[0], shape))
    gloss = Image.new("L", (big, big), 0)
    ImageDraw.Draw(gloss).ellipse([c * S for c in shine], fill=150)
    out.paste(Image.new("RGBA", (big, big), (255, 255, 255, 255)), (0, 0), ImageChops.multiply(gloss, shape))
    return out.resize((SIZE, SIZE), Image.LANCZOS)


def bag():
    big = SIZE * S
    mask = Image.new("L", (big, big), 0)
    d = ImageDraw.Draw(mask)
    d.polygon([(62 * S, 96 * S), (176 * S, 96 * S), (190 * S, 206 * S), (48 * S, 206 * S)], fill=255)
    mask = rounded(mask, 9 * S)
    d = ImageDraw.Draw(mask)
    d.arc([84 * S, 34 * S, 154 * S, 150 * S], 180, 360, fill=255, width=13 * S)
    stripe = Image.new("L", (big, big), 0)
    ImageDraw.Draw(stripe).rectangle([0, 96 * S, big, 122 * S], fill=255)
    return sticker(mask, (247, 163, 188, 255), (70, 132, 104, 150), (stripe, (232, 112, 159, 255)))


def gem():
    big = SIZE * S
    mask = Image.new("L", (big, big), 0)
    ImageDraw.Draw(mask).polygon([(119 * S, 214 * S), (30 * S, 104 * S), (72 * S, 46 * S), (166 * S, 46 * S), (208 * S, 104 * S)], fill=255)
    mask = rounded(mask, 6 * S)
    lower = Image.new("L", (big, big), 0)
    ImageDraw.Draw(lower).polygon([(119 * S, 214 * S), (30 * S, 104 * S), (208 * S, 104 * S)], fill=255)
    return sticker(mask, (143, 200, 255, 255), (64, 60, 104, 84), (lower, (91, 156, 232, 255)))


bag().save("Assets/Resources/UI/icon-shop.png")
gem().save("Assets/Resources/UI/icon-gem.png")
print("wrote icon-shop.png, icon-gem.png")
