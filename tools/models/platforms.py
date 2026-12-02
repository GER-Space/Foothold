"""
Foothold platforms: plain hex bases for buildings, plazas and outposts, in the four Foothold sizes.

    Foothold_Platform_S    1 cell  (radius 0)
    Foothold_Platform_M    7 cells (radius 1)
    Foothold_Platform_L   19 cells (radius 2)
    Foothold_Platform_XL  37 cells (radius 3)

The Foothold ground (see foothold_static.py): asphalt top, a concrete band along the outer edge, terrain skirt and
foundation, snap points at the middle of each outer cell edge. The tops are all at the same height, so platforms and
road pieces next to each other meet flush.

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
SIZES = [("S", 0, "small"), ("M", 1, "medium"), ("L", 2, "large"), ("XL", 3, "extra large")]
previews = []

for suffix, radius, word in SIZES:
    s = fs.Static("Foothold_Platform_" + suffix, radius=radius, folder="Platforms")
    s.build_ground()
    s.build_collider()
    s.add_snap_points()

    X, Y = s.mask_grid()
    edge = s.edge_distance(X, Y)
    red = fs.cover(edge, s.px)
    blue = red * fs.cover(CONCRETE_BAND - edge, s.px)
    s.save_mask(red, red * 0, blue)

    s.finish(title="Foothold Platform (%s)" % word,
             description="A plain hex platform with an asphalt top and a concrete edge, for buildings, plazas and outposts, with a sloped skirt and a buried foundation for uneven ground.")
    if args.render:
        d = s.half
        s.render([("platform_%s" % suffix.lower(), (d * 1.6, -d * 1.5, d * 1.0), (0, 0, -1))])
