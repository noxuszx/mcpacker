"""Rebuilds DrxPixel.ttf. Needs fonttools: pip install fonttools

Each glyph is its width followed by 8 rows, one base-32 digit per row of bits.
Rows 1-7 sit above the baseline and row 8 is the descender.
One font pixel is 1/8 em, so use font sizes that are multiples of 8.
"""
from pathlib import Path

from fontTools.fontBuilder import FontBuilder
from fontTools.pens.ttGlyphPen import TTGlyphPen

PX = 100
TABLE = """
A 5ehvhhhh0  B 5uhuhhhu0  C 5ehggghe0  D 5uhhhhhu0  E 5vgsgggv0  F 5vgsgggg0  G 5fgjhhhe0
H 5hhvhhhh0  I 372222270  J 511111he0  K 5hisihhh0  L 5ggggggv0  M 5hrlhhhh0  N 5hpljhhh0
O 5ehhhhhe0  P 5uhugggg0  Q 5ehhhhid0  R 5uhuhhhh0  S 5fge11he0  T 5v4444440  U 5hhhhhhe0
V 5hhhhaa40  W 5hhhhlrh0  X 5ha4ahhh0  Y 5ha444440  Z 5v1248gv0
a 500e1fhf0  b 5ggmphhu0  c 500ehghe0  d 511djhhf0  e 500ehvgf0  f 434f44440  g 500fhhf1u
h 5ggmphhh0  i 110111110  j 510111hhe  k 4889aca90  l 222222210  m 500qllhh0  n 500uhhhh0
o 500ehhhe0  p 500mphugg  q 500djhf11  r 500mpggg0  s 500fge1u0  t 327222210  u 500hhhhf0
v 500hhha40  w 500hhllf0  x 500ha4ah0  y 500hhhf1u  z 500v248v0
0 5ehjlphe0  1 54c4444v0  2 5eh168hv0  3 5eh161he0  4 5359hv110  5 5vgu11he0  6 568guhhe0
7 5vh124440  8 5ehhehhe0  9 5ehhf12c0
. 100000110  , 100000111  : 101100110  ; 101100111  ! 111111010  ? 5eh124040  ' 111000000
" 355000000  - 5000v0000  + 50044v440  = 500v00v00  _ 50000000v  / 5122488g0  \\ 5g8842210
( 312444210  ) 342111240  [ 374444470  ] 371111170  < 412484210  > 484212480  * 352500000
& 54a4dmid0  % 5hi2489h0  # 5aavavaa0  @ 5ehlnmgf0  $ 54fge1u40
\u2026 500000ll0  \u2014 5000v0000  \u2013 4000f0000  \u2019 111000000
| 111111111
"""
_cells = TABLE.split()
GLYPHS = dict(zip(_cells[::2], _cells[1::2]))


def outline(rows, width, pen):
    """Trace the edges of the lit pixels, dropping edges shared by two of them."""
    edges = set()
    for r, bits in enumerate(rows):
        for c in range(width):
            if bits >> (width - 1 - c) & 1:
                x, y = c, 6 - r
                for edge in (((x, y), (x, y + 1)), ((x, y + 1), (x + 1, y + 1)),
                             ((x + 1, y + 1), (x + 1, y)), ((x + 1, y), (x, y))):
                    if edge[::-1] in edges:
                        edges.remove(edge[::-1])
                    else:
                        edges.add(edge)
    while edges:
        start, end = min(edges)
        edges.remove((start, end))
        points = [start]
        while end != start:
            points.append(end)
            following = min(e for e in edges if e[0] == end)
            edges.remove(following)
            end = following[1]
        pen.moveTo((points[0][0] * PX, points[0][1] * PX))
        for x, y in points[1:]:
            pen.lineTo((x * PX, y * PX))
        pen.closePath()


glyphs, metrics, cmap = {}, {}, {}

table = [(".notdef", "5vhhhhhv0"), ("space", "300000000")]
cmap[0x20] = cmap[0xA0] = "space"
for char, data in GLYPHS.items():
    name = f"uni{ord(char):04X}"
    cmap[ord(char)] = name
    table.append((name, data))
for name, data in table:
    pen = TTGlyphPen(None)
    width = int(data[0])
    outline([int(digit, 32) for digit in data[1:]], width, pen)
    glyph = pen.glyph()
    glyph.recalcBounds(None)
    glyphs[name] = glyph
    metrics[name] = ((width + 1) * PX, getattr(glyph, "xMin", 0))

font = FontBuilder(8 * PX, isTTF=True)
font.setupGlyphOrder(list(glyphs))
font.setupCharacterMap(cmap)
font.setupGlyf(glyphs)
font.setupHorizontalMetrics(metrics)
font.setupHorizontalHeader(ascent=9 * PX, descent=-2 * PX)
font.setupNameTable({"familyName": "DRX Pixel", "styleName": "Regular"})
font.setupOS2(sTypoAscender=9 * PX, sTypoDescender=-2 * PX, sTypoLineGap=0,
              usWinAscent=9 * PX, usWinDescent=2 * PX)
font.setupPost()
font.save(Path(__file__).with_name("DrxPixel.ttf"))
