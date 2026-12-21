"""
Foothold platforms: plain six-sided bases for buildings, plazas and outposts, in the four Foothold sizes.

    Foothold_Platform_S    1 cell   (1 cell on a side)
    Foothold_Platform_M    16 cells (4 cells on a side)
    Foothold_Platform_L    25 cells (5 cells on a side)
    Foothold_Platform_XL   49 cells (7 cells on a side)

A base is a regular hexagon around its center cell with straight edges: the cells its edges run through are cut in
half (see foothold_static.footprint_polygons). Asphalt top, a concrete band along the outer edge, terrain skirt,
snap points at the middle of each outer edge piece. The tops are all at the same height, so platforms and road pieces
next to each other meet flush.

    python tools/models/platforms.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402

args = fs.parse_args()
fs.shared_textures()

CONCRETE_BAND = 1.0       # concrete along the outer edge (m)
SIZES = [("S", "small"), ("M", "medium"), ("L", "large"), ("XL", "extra large")]
previews = []

for suffix, word in SIZES:
    s = fs.Static("Foothold_Platform_" + suffix, side=fs.SIZES[suffix], folder="Platforms")
    s.build_ground()
    s.build_collider()
    s.add_snap_points()

    X, Y = s.mask_grid()
    edge = s.edge_distance(X, Y)
    red = fs.cover(edge, s.px)
    blue = red * fs.cover(CONCRETE_BAND - edge, s.px)
    s.save_mask(red, red * 0, blue)

    s.finish(title="Foothold Platform (%s)" % word,
             description="A plain six-sided platform with an asphalt top and a concrete edge, for buildings, plazas and outposts, with a sloped skirt.")
    if args.render:
        d = s.half
        s.render([("platform_%s" % suffix.lower(), (d * 1.6, -d * 1.5, d * 1.0), (0, 0, -1))])
