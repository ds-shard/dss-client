#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Makes the fonts of godot/GUO/src/Dss/Text/fonts/ from the three they come from (see OFL.txt there).

    python3 tools/dss_fonts/build.py GOTHIC.ttf SANS-MEDIUM.ttf SANS-BOLD.ttf SPEECH.ttf

GOTHIC is a variable font, the others are static. It needs fontTools. What it changes: one weight to a
file, only the letters of Latin languages, figures as tall as capitals and all of one width, some plain
capitals in headings, a line no taller than its letters need, and names of their own, which the license
asks of a changed font. It stops when a font cannot write Portuguese.
"""
import pathlib
import sys
import unicodedata

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

OUT = pathlib.Path(__file__).resolve().parents[2] / "godot/GUO/src/Dss/Text/fonts"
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


def figures(font):
    """As tall as capitals, and one as wide as the other, so that numbers under each other line up."""
    swap(font, "lnum")
    swap(font, "tnum")
    widths = {font["hmtx"][font.getBestCmap()[ord(c)]][0] for c in "0123456789"}
    if len(widths) > 1:
        sys.exit(f"the figures have {len(widths)} widths")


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
    family = f"DSS {role.capitalize()}"
    for record in list(font["name"].names):
        text = {1: family, 2: "Regular", 3: f"{family} 1", 4: family, 6: family.replace(" ", "")}.get(record.nameID)
        if text:
            record.string = text
    font.save(OUT / f"{role}.ttf")
    print(f"{role}.ttf: {len(font.getGlyphOrder())} glyphs, {(OUT / f'{role}.ttf').stat().st_size} bytes")


def level(font):
    """Makes an accented letter as wide as the plain one: Almendra leaves a hole after its ê."""
    cmap, widths = font.getBestCmap(), font["hmtx"]
    for code, name in cmap.items():
        plain = cmap.get(ord(bare(code)))
        if code in LATIN and plain and bare(code) in "aeoucAEOUC":
            widths[name] = (widths[plain][0], widths[name][1])


def main(gothic, sans, bold, speech):
    for role, weight in (("title", 650), ("display", 700)):
        font = instancer.instantiateVariableFont(TTFont(gothic), {"wght": weight})
        figures(font)
        # A blackletter A reads as an N, an N as an H and an X as an F.
        swap(font, "ss01", "ANX")
        finish(font, role, em=1000, ascent=830, descent=235)
    # One line for both, so that a bold word stands on it like the others.
    for role, file in (("text", sans), ("bold", bold)):
        font = TTFont(file)
        figures(font)
        finish(font, role, em=1000, ascent=920, descent=260)
    font = TTFont(speech)
    level(font)
    finish(font, "speech", em=1000, ascent=910, descent=250)


if __name__ == "__main__":
    if len(sys.argv) != 5:
        sys.exit(__doc__)
    main(*sys.argv[1:])
