"""
Foothold test model: a rocket landing pad for moons (Foothold_LandingPad_L).

A large hex platform (radius 2 = 19 cells) with the Foothold ground (see foothold_static.py): asphalt top, a concrete
band along the outer edge, yellow landing markings (ring, cross, border line), glowing edge markers and launchPos for
a KK launch site.

    python tools/models/landing_pad.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402
import numpy as np  # noqa: E402

args = fs.parse_args()
fs.shared_textures()

CONCRETE_BAND = 1.5       # concrete along the outer edge (m)
BORDER_LINE = (1.5, 2.3)  # yellow border line, distance from the outer edge (m)

s = fs.Static("Foothold_LandingPad_L", radius=2, folder="LandingPad")
s.build_ground()
s.build_collider()
s.add_snap_points()
s.add_edge_markers()
s.add_transform("launchPos", (0, 0, fs.TOP + 0.5))

X, Y = s.mask_grid()
edge = s.edge_distance(X, Y)
px = s.px
R = np.hypot(X, Y)
paint = fs.band(edge, *BORDER_LINE, px)
paint = np.maximum(paint, fs.band(R, 13.0, 14.5, px))
paint = np.maximum(paint, fs.band(R, 4.0, 4.8, px))
for along, across in ((np.abs(X), np.abs(Y)), (np.abs(Y), np.abs(X))):
    paint = np.maximum(paint, fs.band(along, 5.5, 11.5, px) * fs.cover(0.6 - across, px))
red = fs.cover(edge, px)
s.save_mask(red, paint * red, red * fs.cover(CONCRETE_BAND - edge, px))

s.finish(title="Foothold Landing Pad (large)",
         description="A large hex platform for landing rockets on moons, with a sloped skirt and a buried foundation for uneven ground.",
         launch_site=True)

if args.render:
    s.render([("landing_pad_perspective", (95, -85, 55), (0, 0, -2)),
              ("landing_pad_top", (0, 0, 160), (0, 0.01, 0)),
              ("landing_pad_edge", (58, -28, 4), (40, -5, -1))])
