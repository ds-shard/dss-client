#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Makes the fonts of godot/GUO/src/Notatree/Text/fonts/ from the two they come from (see OFL.txt there).

    python3 tools/notatree_fonts/build.py BLACKLETTER.ttf FRAKTUR.ttf

BLACKLETTER is the variable font, FRAKTUR the static one. It needs fontTools. What it changes: one
weight to a file, only the letters of Latin languages, figures as tall as capitals, plain capitals in
running text, a line no taller than its letters need, and names of their own, which the license asks
of a changed font. It stops when a font cannot write Portuguese.
"""
import pathlib
import sys
import unicodedata

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

OUT = pathlib.Path(__file__).resolve().parents[2] / "godot/GUO/src/Notatree/Text/fonts"
LATIN = [*range(0x20, 0x7F), *range(0xA0, 0x180), *map(ord, "–—‘’‚“”„†‡•…‰‹›€™−")]
PORTUGUESE = "áàâãçéêíóôõúüÁÀÂÃÇÉÊÍÓÔÕÚÜªº°§–—‘’“”…«»"


def swap(font, feature, letters=None):
    """Writes with a feature's letters without having to ask for it: all of them, or only those and their accents."""
    table, found = font["GSUB"].table, {}
    for record in table.FeatureList.FeatureRecord:
        if record.FeatureTag == feature:
            for index in record.Feature.LookupListIndex:
                for sub in table.LookupList.Lookup[index].SubTable:
                    found.update(getattr(getattr(sub, "ExtSubTable", sub), "mapping", {}))
    for cmap in font["cmap"].tables:
        if cmap.isUnicode():
            cmap.cmap = {code: found.get(name, name) if letters is None or bare(code) in letters else name for code, name in cmap.cmap.items()}


def bare(code):
    return unicodedata.normalize("NFD", chr(code))[0]


def finish(font, role, em, ascent, descent):
    missing = [c for c in PORTUGUESE if ord(c) not in font.getBestCmap()]
    if missing:
        sys.exit(f"{role}: cannot write Portuguese, it lacks {''.join(missing)}")
    options = subset.Options(layout_features=["kern", "mark", "mkmk", "ccmp"], name_IDs=[0, 1, 2, 3, 4, 5, 6, 13, 14], notdef_outline=True)
    options.drop_tables += ["SVG", "FFTM", "DSIG"]
    cut = subset.Subsetter(options)
    cut.populate(unicodes=LATIN)
    cut.subset(font)

    # A smaller em is a bigger letter at the same size.
    font["head"].unitsPerEm = em
    font["hhea"].ascent, font["hhea"].descent, font["hhea"].lineGap = ascent, -descent, 0
    os2 = font["OS/2"]
    os2.sTypoAscender, os2.sTypoDescender, os2.sTypoLineGap = ascent, -descent, 0
    os2.usWinAscent, os2.usWinDescent = ascent, descent
    family = f"Notatree {role.capitalize()}"
    for record in list(font["name"].names):
        text = {1: family, 2: "Regular", 3: f"{family} 1", 4: family, 6: family.replace(" ", "")}.get(record.nameID)
        if text:
            record.string = text
    font.save(OUT / f"{role}.ttf")
    print(f"{role}.ttf: {len(font.getGlyphOrder())} glyphs, {(OUT / f'{role}.ttf').stat().st_size} bytes")


def main(blackletter, fraktur):
    for role, weight, plain in (("text", 500, True), ("bold", 700, True), ("title", 620, False)):
        font = instancer.instantiateVariableFont(TTFont(blackletter), {"wght": weight})
        swap(font, "lnum")
        # A blackletter A reads as an N, an N as an H and an X as an F.
        swap(font, "ss01", None if plain else "ANX")
        finish(font, role, em=900, ascent=830, descent=235)
    finish(TTFont(fraktur), "display", em=2048, ascent=1850, descent=440)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(*sys.argv[1:])
