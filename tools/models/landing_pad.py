"""
Foothold test model: a rocket landing pad for moons (Foothold_LandingPad_L).

A large six-sided platform (5 cells on a side, 25 cells) with the Foothold ground (see foothold_static.py): asphalt top, a concrete
band along the outer edge, yellow landing markings (ring, cross, border line), glowing edge markers and launchPos for
a KK launch site.

    python tools/models/landing_pad.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402
import numpy as np  # noqa: E402
import math  # noqa: E402
import scifi as sf  # noqa: E402

args = fs.parse_args()
fs.shared_textures()

CONCRETE_BAND = 1.5       # concrete along the outer edge (m)
BORDER_LINE = (1.5, 2.3)  # yellow border line, distance from the outer edge (m)

s = fs.Static("Foothold_LandingPad_L", side=fs.SIZES["L"], folder="LandingPad")
s.build_ground()
s.build_collider()
s.add_snap_points()
for i, v in enumerate(s.loop):
    # a low light at every corner, clear of anything that lands
    p = v - s.offsets[i] * 1.0
    s.add_part("light%d_foot" % i, sf.MECH_DARK, lambda bm, p=p: sf.lathe(bm, (p.x, p.y, fs.TOP), [(0.7, 0), (0.5, 0.35), (0, 0.35)], 8), mat="Mech", collider=False)
    s.add_part("light%d" % i, sf.LED if i % 3 else (1.0, 0.45, 0.1), lambda bm, p=p: sf.lathe(bm, (p.x, p.y, fs.TOP), [(0.34, 0.3), (0.26, 0.75), (0, 0.8)], 8), shader="KSP/Unlit", collider=False)
s.add_transform("launchPos", (0, 0, fs.TOP + 0.5))

X, Y = s.mask_grid()
edge = s.edge_distance(X, Y)
px = s.px
R = np.hypot(X, Y)
paint = fs.band(edge, *BORDER_LINE, px)
A = np.degrees(np.arctan2(Y, X)) % 360


def arcs(count, share, turn=0.0):
    """1 on `count` arcs around the middle that together cover this share of the circle, cut square to it"""
    step = 360.0 / count
    d = np.abs((A - turn + step / 2) % step - step / 2)
    return fs.cover((share * step / 2 - d) * np.radians(1) * np.maximum(R, 0.1), px)


# the target: an inner hexagon, a ring in three thick arcs, a thin ring, a ring of dashes far out
hexagon = np.max([X * math.cos(math.radians(30 + 60 * i)) + Y * math.sin(math.radians(30 + 60 * i)) for i in range(6)], axis=0)
paint = np.maximum(paint, fs.band(hexagon, 3.4, 4.2, px))
paint = np.maximum(paint, fs.band(R, 9.0, 11.0, px) * arcs(3, 0.72, 90))
paint = np.maximum(paint, fs.band(R, 14.0, 14.5, px))
paint = np.maximum(paint, fs.band(R, 21.0, 22.0, px) * arcs(36, 0.45))
for i in range(6):
    # chevrons from the middle of every side towards the target
    a = math.radians(30 + 60 * i)
    along, across = X * math.cos(a) + Y * math.sin(a), np.abs(-X * math.sin(a) + Y * math.cos(a))
    for r in (25.5, 28.5, 31.5):
        paint = np.maximum(paint, fs.band(along - 0.6 * across, r, r + 1.3, px) * fs.cover(3.4 - across, px))
red = fs.cover(edge, px)
s.save_mask(red, paint * red, red * fs.cover(CONCRETE_BAND - edge, px))

s.finish(title="Foothold Landing Pad (large)",
         description="A large six-sided platform for landing rockets on moons, with a sloped skirt.",
         launch_site=True)

if args.render:
    s.render([("landing_pad_perspective", (95, -85, 55), (0, 0, -2)),
              ("landing_pad_top", (0, 0, 160), (0, 0.01, 0)),
              ("landing_pad_edge", (58, -28, 4), (40, -5, -1))])
