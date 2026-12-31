#!/usr/bin/env python3
"""Builds the menu's text fonts: the shipped faces with their capitals in the middle of the line.

A label is centred by the font's own ascent and descent. Gothic A1 draws its capitals 1px high at 14px, Roboto Mono
and our CJK face low, so no two buttons looked alike. Only the line metrics and the names change. The height of a line
stays the same, so nothing in the layout moves. The game keeps the first copy of a family it finds, and other addons
ship Gothic A1 too, so ours need names of their own. Server designs keep using the original families.

    python3 addon/Tools/SuperuserTextFont/build_text_fonts.py     (needs fonttools, see SuperuserIconFont/requirements.txt)
"""
import os

from fontTools.pens.boundsPen import BoundsPen
from fontTools.ttLib import TTFont

FONTS = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../Assets/fonts"))
FACES = [
    ("gothic-a1/GothicA1-Medium.ttf", "superuser-sans/SuperuserSans-Medium.ttf", "Superuser Sans", "Medium", "H"),
    ("gothic-a1/GothicA1-Bold.ttf", "superuser-sans/SuperuserSans-Bold.ttf", "Superuser Sans", "Bold", "H"),
    ("roboto-mono/RobotoMono-Regular.ttf", "superuser-mono/SuperuserMono-Regular.ttf", "Superuser Mono", "Regular", "H"),
    ("roboto-mono/RobotoMono-Medium.ttf", "superuser-mono/SuperuserMono-Medium.ttf", "Superuser Mono", "Medium", "H"),
    ("superuser-cjk/SuperuserCJK-Regular.otf", "superuser-cjk/SuperuserCJK-Regular.otf", "Superuser CJK", "Regular", "\u56fd\u8a9e"),
    ("superuser-cjk/SuperuserCJK-Bold.otf", "superuser-cjk/SuperuserCJK-Bold.otf", "Superuser CJK", "Bold", "\u56fd\u8a9e"),
]


def middle(font, characters):
    glyphs, cmap = font.getGlyphSet(), font.getBestCmap()
    low, high = 0, 0
    for character in characters:
        pen = BoundsPen(glyphs)
        glyphs[cmap[ord(character)]].draw(pen)
        low, high = min(low, pen.bounds[1]), max(high, pen.bounds[3])
    return (low + high) / 2


def build(source, target, family, style, sample):
    font = TTFont(os.path.join(FONTS, source), recalcTimestamp=False)
    line, os2 = font["hhea"], font["OS/2"]
    height = line.ascent - line.descent
    ascent = round(height / 2 + middle(font, sample))
    descent = height - ascent
    line.ascent, line.descent = ascent, -descent
    os2.sTypoAscender, os2.sTypoDescender, os2.sTypoLineGap = ascent, -descent, line.lineGap
    os2.usWinAscent, os2.usWinDescent = ascent, descent
    os2.fsSelection |= 1 << 7  # Windows reads these same numbers too
    os2.version = max(os2.version, 4)
    if source != target:
        names = font["name"]
        names.names = [name for name in names.names if name.nameID not in (1, 2, 3, 4, 6, 16, 17, 18, 21, 22)]
        file = os.path.splitext(os.path.basename(target))[0]
        plain = style in ("Regular", "Bold")  # names 1 and 2 only know these; the full family is in 16 and 17
        for name, text in ((1, family if plain else family + " " + style), (2, style if plain else "Regular"), (3, file),
                           (4, family + " " + style), (6, file), (16, family), (17, style)):
            names.setName(text, name, 3, 1, 0x409)
    font.save(os.path.join(FONTS, target))


if __name__ == "__main__":
    for face in FACES:
        build(*face)
