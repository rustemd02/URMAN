"""Print the two МИЛӘШ shelf atlases from the in-game catalogue.

Run python3 tools/world/build_milash_signage.py after building MilashStock.cs.
Pillow and fontTools are required. No package photographs are read or modified.
Indices run from top left, row-major. Each print includes its own ink-safe edge.
"""
import json
import re
from functools import lru_cache
from math import cos, pi, sin
from pathlib import Path

from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFont


GAME = Path(__file__).resolve().parents[2] / "game"
DEST = GAME / "assets/generated/milash"
FONTS = [GAME / "assets/fonts" / f"PT_Sans{width}-Web-Bold.ttf" for width in ("", "-Narrow")]
COLS, ROWS = 8, 13
TAG, SIGN = (512, 140), (1728, 192)
SCALE = 3
INK, PINE, RIVER = "#102f27", "#07543e", "#174b73"
RED, BERRY, GOLD = "#c32925", "#a41d24", "#ffcb45"
CREAM, PAPER = "#fff1cd", "#fff8e4"
DEPARTMENTS = (
    "ЭЧЕМЛЕКЛӘР", "СӨТ РИЗЫКЛАРЫ", "ТУҢДЫРЫЛГАН РИЗЫКЛАР",
    "ИПИ ҺӘМ КАМЫР АШЛАРЫ", "ТӘМ-ТОМ", "ЭШ КОРАЛЛАРЫ",
    "МӘКТӘП ӨЧЕН", "ЯРМАЛАР ҺӘМ ОН", "КОНСЕРВЛАР",
    "ХУҖАЛЫК ТОВАРЛАРЫ", "ЧӘЙ ҺӘМ КАҺВӘ", "ЧӘЙ ТАБЫНЫ",
)
ORIGINS = {"Село": "АВЫЛДАН", "Привоз": "ЧИТТӘН", "Татарстан": "ТАТАРСТАН"}


def stock():
    source = (GAME / "scripts/MilashStock.cs").read_text(encoding="utf-8")
    # The stock builder writes each constructor argument with json.dumps.
    rows = [json.loads("[" + line + "]") for line in
            re.findall(r"^\s*new\((.*)\),\s*$", source, re.MULTILINE)]
    if len(rows) != source.count("new("):
        raise ValueError(f"Unmatched stock rows or atlas overflow: {len(rows)}")
    labels = [(sku, name, unit.replace("коробок", "кап"), ORIGINS[origin], str(price))
              for sku, _, name, _, unit, origin, price, _, _ in rows]
    if len(labels) != COLS*ROWS or labels[-1][0] != "22-it-0":
        raise ValueError("Check catalogue order and atlas dimensions before printing")
    return labels


@lru_cache(None)
def font(size, narrow=True):
    return ImageFont.truetype(str(FONTS[narrow]), size * SCALE)


def check_type(rows):
    letters = set("ӘәӨөҮүҖҗҢңҺһМИЛӘШсум/кгОТЫШЛЫСАЙЛАНМА0123456789" + "".join(DEPARTMENTS))
    for _, name, unit, origin, _ in rows:
        letters.update(name + unit + origin)
    for path in FONTS:
        with TTFont(path) as face:
            table = face.getBestCmap()
            missing = sorted(c for c in letters if ord(c) not in table)
            if missing:
                raise ValueError(f"{path.name}: missing {missing}")


class Plate:
    """Local design coordinates for type and the two-colour screenprinted symbols."""
    def __init__(self, size, paper):
        self.size = size
        self.image = Image.new("RGB", tuple(a * SCALE for a in size), paper)
        self.draw = ImageDraw.Draw(self.image)
        self.place(0, 0)

    def place(self, x, y, scale=1):
        self.x, self.y, self.scale = x, y, scale

    def xy(self, *values):
        return tuple(round((offset + value * self.scale) * SCALE)
                     for value, offset in zip(values, (self.x, self.y) * (len(values) // 2)))

    def oval(self, fill, x, y, rx, ry=None):
        ry = rx if ry is None else ry
        self.draw.ellipse(self.xy(x-rx, y-ry, x+rx, y+ry), fill)

    def box(self, fill, x0, y0, x1, y1, radius=0):
        self.draw.rounded_rectangle(self.xy(x0, y0, x1, y1), round(radius*SCALE*self.scale), fill)

    def poly(self, fill, *points):
        self.draw.polygon(self.xy(*points), fill)

    def line(self, ink, width, *points):
        self.draw.line(self.xy(*points), ink, round(width * SCALE * self.scale), joint="curve")
        for i in [0, -2]:
            self.oval(ink, points[i], points[i+1], width/2)

    def text(self, word, area, ink, cap, narrow=True, left=False, tracking=0):
        # Fit actual ink bounds including Ё/Й, descenders and the Tatar accents.
        x0, y0, x1, y1 = self.xy(*area)
        for size in range(cap, 15, -1):
            face = font(size, narrow)
            x, y, u, v = face.getbbox(word)
            if tracking:
                # Extra space between words keeps the long department labels
                # readable across the aisle, even on the short end-cap.
                widths = [face.getlength(c) + (tracking + (12 if c == " " else 0))*SCALE
                          for c in word]
                u = sum(widths) - tracking*SCALE
            if u-x <= x1-x0 and v-y <= y1-y0:
                px, py = x0-x if left else (x0+x1-x-u)//2, (y0+y1-y-v)//2
                if tracking:
                    for glyph, width in zip(word, widths):
                        self.draw.text((round(px), py), glyph, ink, face)
                        px += width
                else:
                    self.draw.text((px, py), word, ink, face)
                return (u-x)/SCALE
        raise ValueError(f"Cannot fit {word!r} in {area}")

    def finish(self):
        return self.image.resize(self.size, Image.Resampling.LANCZOS)


def rowan(p, x, y, scale):
    """Seven berries in a 3/3/1 cluster, with two carved leaves."""
    p.place(x, y, scale)
    p.poly(PINE, 49, 26, 34, 27, 21, 21, 8, 5, 24, 5, 40, 11)
    p.poly(PINE, 50, 26, 57, 14, 70, 5, 94, 1, 84, 16, 68, 25)
    p.line(PINE, 4, 17, 47, 49, 24, 84, 45)
    p.line(PINE, 4, 48, 24, 52, 48)
    for cx, cy in [(16, 48), (49, 44), (82, 48), (24, 75), (76, 75), (50, 71), (50, 96)]:
        p.oval(RED, cx, cy, 13)
        p.oval(PAPER, cx-4, cy-5, 3)
    p.place(0, 0)


def house(p, x, y):
    p.place(x, y)
    p.poly(CREAM, 0, 13, 14, 1, 23, 8, 23, 3, 27, 3, 27, 12, 31, 15, 25, 15,
           25, 26, 5, 26, 5, 15, 0, 15)
    p.box(BERRY, 11, 14, 18, 21)
    p.place(0, 0)


def product_name(p, name):
    if font(44).getlength(name) <= 291*SCALE:
        p.text(name, (16, 8, 307, 80), INK, 71, left=True)
        return
    # Keep a quoted brand on one line. Balance long compound product names.
    breaks = [i for i, c in enumerate(name) if c == " " and "«" not in name[:i]]
    if not breaks:
        p.text(name, (16, 8, 307, 80), INK, 44, left=True)
        return
    split = min(breaks, key=lambda i: max(font(42).getlength(name[:i]), font(42).getlength(name[i+1:])))
    p.text(name[:split], (16, 6, 307, 42), INK, 44, left=True)
    p.text(name[split+1:], (16, 45, 307, 81), INK, 44, left=True)


def tag(sku, name, unit, origin, price):
    p = Plate(TAG, PAPER)
    rural = origin == "АВЫЛДАН"
    tier = None
    if sku.startswith("20-range-"):
        tier = "ОТЫШЛЫ" if int(sku.split("-")[-1]) % 2 == 0 else "САЙЛАНМА"
    band = BERRY if rural else PINE
    paper, digits, currency = PAPER, BERRY, BERRY
    if tier == "ОТЫШЛЫ":
        paper, digits, currency = GOLD, INK, INK
    elif tier:
        paper, digits, currency = INK, GOLD, CREAM
    split = 321 if len(price) < 4 else 275
    if sku == "22-it-0":
        per_kg = int(price)/float(unit.split()[0].replace(",", "."))
        p.text(name, (14, 8, 110, 80), INK, 100)
        p.text(unit, (115, 8, 263, 49), INK, 52)
        p.text(f"{per_kg:g} сум/кг", (110, 51, 267, 82), INK, 36)
    else:
        product_name(p, name)
    p.poly(band, 50, 88, 326, 88, 326, 140, 62, 140)
    rowan(p, 7, 86, .44)
    divider = 164 if split == 321 else 148
    if sku != "22-it-0":
        p.text(unit, (64, 94, divider-6, 133), PAPER, 40)
        p.box(CREAM, divider, 99, divider+2, 129)
    else:
        divider = 66
    if rural:
        house(p, divider+9, 100)
    p.text(tier or origin, (divider+(44 if rural else 8), 95, split-11, 132), PAPER, 34)
    p.box(paper, split, 0, 512, 140)
    if tier is None:
        p.box("#c9bb93", split-1, 11, split+1, 128)
    p.text(price, (split+6, 7, 505, 95), digits, 129)
    center = (split+512)//2
    p.text("сум", (center-49, 97, center+49, 133), currency, 39, narrow=False)
    for x in [center-76, center+49]:
        p.box(currency, x, 114, x+27, 117)
    return p.finish()


def department_icon(p, index, ink):
    """Original little shop-window illustrations, 140 x 140 local grid."""
    p.place(39, 26)
    if index == 0:  # Crown cap, returnable pop bottle, faceted tumbler.
        p.box(ink, 29, 6, 59, 16, 3)
        p.poly(ink, 32, 20, 56, 20, 57, 41, 74, 65, 74, 124, 14, 124, 14, 65, 31, 41)
        p.box(ink, 14, 100, 74, 132, 7)
        p.box(CREAM, 14, 74, 74, 109)
        p.oval(ink, 43, 91, 13)
        p.poly(ink, 82, 65, 137, 65, 129, 131, 90, 131)
        p.poly(CREAM, 88, 71, 131, 71, 129, 82, 89, 82)
        for x, y, r in [(96, 43, 6), (115, 29, 9), (126, 53, 5)]:
            p.oval(ink, x, y, r)
    elif index == 1:  # Milk in a glass bottle and a painted drop.
        p.box(ink, 41, 4, 99, 16, 4)
        p.poly(ink, 45, 21, 95, 21, 95, 36, 112, 59, 112, 119, 28, 119, 28, 59, 45, 36)
        p.box(ink, 28, 85, 112, 134, 12)
        p.poly(CREAM, 47, 96, 70, 53, 93, 96)
        p.oval(CREAM, 70, 95, 23)
        p.line(ink, 5, 58, 95, 60, 101, 65, 105)
    elif index == 2:
        for spoke in range(6):
            a = pi*spoke/3

            def at(r, t=0):
                return 70+r*sin(a)+t*cos(a), 70-r*cos(a)+t*sin(a)

            p.line(ink, 10, 70, 70, *at(62))
            p.line(ink, 8, *at(49, -17), *at(33), *at(49, 17))
        p.oval(ink, 70, 70, 23)
        p.oval(CREAM, 70, 70, 12)
    elif index == 3:  # Sliced loaf rising above an enamel pan.
        for x in [38, 70, 102]:
            p.line(ink, 7, x-4, 7, x+2, 18, x-4, 29)
        p.oval(ink, 70, 81, 66, 42)
        p.box(CREAM, 1, 94, 139, 130)
        p.poly(ink, 9, 100, 131, 100, 117, 124, 23, 124)
        for x in [43, 73, 103]:
            p.line(CREAM, 9, x, 42, x-11, 68)
    elif index == 4:
        p.poly(ink, 4, 37, 45, 61, 45, 79, 4, 103, 10, 70)
        p.poly(ink, 136, 37, 95, 61, 95, 79, 136, 103, 130, 70)
        p.oval(CREAM, 70, 70, 42)
        p.oval(ink, 70, 70, 36)
        p.line(CREAM, 8, 49, 91, 76, 43)
        p.line(CREAM, 8, 64, 97, 91, 49)
    elif index == 5:  # Ring and jaw spanner.
        p.line(ink, 25, 30, 110, 99, 41)
        p.oval(ink, 30, 110, 25)
        p.oval(CREAM, 30, 110, 11)
        p.oval(ink, 98, 42, 37)
        p.poly(CREAM, 110, 1, 90, 28, 91, 48, 111, 50, 140, 27, 140, 0)
    elif index == 6:
        p.box(ink, 20, 16, 99, 127, 8)
        for y in range(28, 120, 21):
            p.box(CREAM, 11, y-2, 37, y+8, 4)
            p.box(ink, 9, y, 34, y+6, 3)
        p.box(CREAM, 40, 35, 86, 65, 3)
        p.box(ink, 47, 48, 79, 52)
        p.box(ink, 110, 13, 130, 27, 3)
        p.box(ink, 110, 32, 130, 104)
        p.poly(ink, 110, 109, 130, 109, 120, 132)
    elif index == 7:
        for middle, y in [(37, 27), (70, 5), (103, 27)]:
            p.line(ink, 6, middle, y+29, middle, 129)
            p.oval(ink, middle, y+11, 6, 14)
            for h in range(y+20, y+80, 19):
                for d in (-1, 1):
                    edge = middle+14*d
                    p.poly(ink, middle, h+13, edge, h, edge, h+12, middle, h+22)
    elif index == 8:  # Preserving jar, tomato.
        p.box(ink, 25, 10, 115, 26, 5)
        p.box(ink, 34, 30, 106, 57)
        p.box(ink, 22, 38, 118, 130, 15)
        p.box(CREAM, 28, 54, 112, 113, 6)
        p.oval(RED, 70, 88, 27, 21)
        p.poly(PINE, 51, 65, 66, 67, 70, 56, 74, 67, 89, 65, 76, 73, 81, 80, 70, 76, 59, 80, 64, 73)
    elif index == 9:  # Laundry detergent, open handle.
        p.box(ink, 30, 9, 77, 26, 4)
        p.box(ink, 39, 30, 68, 61)
        p.box(ink, 20, 42, 119, 131, 16)
        p.box(CREAM, 82, 54, 108, 91, 9)
        for x, y, r in [(48, 92, 15), (63, 109, 8), (59, 69, 6)]:
            p.oval(CREAM, x, y, r)
        for x, y, r in [(97, 21, 11), (121, 31, 7)]:
            p.oval(ink, x, y, r)
            p.oval(CREAM, x, y, r-4)
    elif index == 10:
        for x in [39, 64, 89]:
            p.line(ink, 7, x-3, 10, x+3, 21, x-3, 33, x+2, 44)
        p.oval(ink, 112, 78, 24)
        p.oval(CREAM, 112, 78, 14)
        p.box(ink, 18, 55, 109, 84)
        p.oval(ink, 63.5, 81, 45.5, 32)
        p.box(CREAM, 15, 48, 101, 55)
        p.box(CREAM, 24, 61, 102, 65)
        p.poly(ink, 2, 116, 134, 116, 121, 127, 15, 127)
    else:  # Tea table end-cap, samovar with two handles and a tap.
        p.box(ink, 55, 5, 85, 26)
        p.box(ink, 22, 19, 118, 28, 4)
        p.box(ink, 5, 41, 135, 80, 14)
        p.box(CREAM, 15, 50, 125, 70, 6)
        p.oval(ink, 70, 62, 44, 49)
        p.box(CREAM, 19, 28, 121, 34)
        p.box(ink, 52, 94, 88, 125)
        p.box(ink, 36, 119, 104, 132, 4)
        p.line(CREAM, 8, 69, 77, 69, 89, 87, 89, 87, 96)
        p.line(CREAM, 6, 58, 74, 80, 74)
    p.place(0, 0)


def department(index, name):
    paint = (BERRY, PINE, RIVER)[index] if index < 3 else "#084733"
    p = Plate(SIGN, paint)
    for start, direction in [(0, 1), (SIGN[0], -1)]:
        p.place(start, 0)
        p.poly(CREAM, 0, 0, direction*183, 0, direction*222, 96, direction*183, 192, 0, 192)
        p.line(CREAM, 4, direction*195, 0, direction*234, 96, direction*195, 192)
    p.place(0, 0)
    for y in [10, 181]:
        p.box(CREAM, 200, y, 1528, y+3)
    department_icon(p, index, paint)
    rowan(p, 1563, 10, 1.03)
    p.text("МИЛӘШ", (1538, 132, 1692, 174), PINE, 52, tracking=1)
    width = p.text(name, (256, 27, 1472, 161), CREAM, 154, narrow=len(name) > 14, tracking=3)
    space = round((SIGN[0]-width)/2)
    if space > 337:
        for start, d in [(0, 1), (SIGN[0], -1)]:
            p.poly(CREAM, start+d*272, 96, start+d*(space-36), 91, start+d*(space-36), 101)
    return p.finish()


def main():
    rows = stock()
    check_type(rows)
    prices = Image.new("RGB", (TAG[0]*COLS, TAG[1]*ROWS), PAPER)
    for i, row in enumerate(rows):
        prices.paste(tag(*row), (i%COLS*TAG[0], i//COLS*TAG[1]))
    signs = Image.new("RGB", (SIGN[0], SIGN[1]*len(DEPARTMENTS)))
    for i, name in enumerate(DEPARTMENTS):
        signs.paste(department(i, name), (0, i*SIGN[1]))
    DEST.mkdir(parents=True, exist_ok=True)
    prices.save(DEST / "prices.png")
    signs.save(DEST / "departments.png")
    print(f"МИЛӘШ: {len(rows)} prices, {len(DEPARTMENTS)} departments")


if __name__ == "__main__":
    main()
