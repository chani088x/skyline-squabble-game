"""A sheet that shows the cursor art to the user: its states, its sizes, on light and on dark."""
import sys
from PIL import Image, ImageDraw, ImageFont
from draw_cursor import cursor, INK, CREAM, PINK

out = sys.argv[1]
W, H = 1280, 720
PAPER = (0xF4, 0xEC, 0xE0, 255)
NIGHT = (0x23, 0x2A, 0x52, 255)
font = ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", 26)
small = ImageFont.truetype("C:/Windows/Fonts/malgun.ttf", 20)
sheet = Image.new("RGBA", (W, H), PAPER)
d = ImageDraw.Draw(sheet)

def plate(box, fill, radius=28, line=5):
    d.rounded_rectangle(box, radius=radius, fill=INK)
    d.rounded_rectangle([box[0] + line, box[1] + line, box[2] - line, box[3] - line], radius=radius - line, fill=fill)

def put(img, at):
    sheet.alpha_composite(img, at)

# Left: the art, large.
d.text((48, 36), "게임 커서 (스토리 129, 적용 전)", font=font, fill=INK)
put(cursor(256), (48, 96))
put(cursor(256, pressed=True), (330, 96))
d.text((120, 366), "보통", font=small, fill=INK)
d.text((408, 366), "누름", font=small, fill=INK)

# Right: on the UI, at the size it would be drawn (48 on a 1080-high screen), in its three states.
d.text((660, 36), "버튼 위에서 (48 크기)", font=font, fill=INK)
labels = ["보통", "버튼 위: 1.12배", "누름: 0.9배, 그림자 없음"]
for i, label in enumerate(labels):
    y = 96 + (i * 100)
    plate([660, y, 940, y + 76], PINK)
    d.text((712, y + 22), "시작하기", font=font, fill=(255, 255, 255, 255))
    size = [48, 54, 43][i]
    put(cursor(size, pressed=(i == 2)), (890, y + 34))
    d.text((972, y + 26), label, font=small, fill=INK)

# Bottom: sizes, on the cream paper and on the night city's navy.
d.text((48, 430), "크기 32 · 48 · 64 · 96", font=font, fill=INK)
x = 48
for size in (32, 48, 64, 96):
    put(cursor(size), (x, 490))
    x += size + 40
d.rectangle([640, 430, W, H], fill=NIGHT)
d.text((672, 446), "어두운 화면 위", font=font, fill=CREAM)
x = 672
for size in (32, 48, 64, 96):
    put(cursor(size), (x, 506))
    x += size + 40
put(cursor(96, pressed=True), (x + 20, 506))
sheet.convert("RGB").save(out + "/cursor-sheet.png")
print("sheet")
