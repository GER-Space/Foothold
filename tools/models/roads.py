"""
Foothold road piece: one model, one hex cell (Foothold_Road_S); the road's shape is its blend mask.

The default mask is a straight road. The shapes are the variants of the KK model, all with the same mesh: choose one with
the variant button of KK's editors; it brings its blend mask (blendMaskTexture). Turn the static in 60 degree steps to
point the road the right way. The masks are KK texture presets too (KK_TexturePreset, Usage = BlendMask). Edges are
numbered counter-clockwise from the one at +30 degrees (between the hex corners at 0 and 60 degrees).

    straight   0, 3          sharp     0, 1 (60 degree bend)     y        0, 2, 4
    bend       0, 2          end       0 (dead end)              x        0, 1, 3, 4
    branch_l   0, 1, 3       branch_r  0, 3, 5                   plaza    all six (asphalt over the whole cell)
    fan        0, 1, 2       four_a    0, 1, 2, 3                four_b   0, 1, 2, 4         five   0, 1, 2, 3, 4

In a Foothold colony the road lays itself out: Foothold picks the shape and heading from the neighbors (roads, and
buildings at a road's ends; the LAYOUT nodes of Foothold_Road with their edges).

Layers: asphalt road (red) 7 m wide, yellow edge lines (green), concrete kerbs (blue); the rest of the cell is the
planet's terrain, so a road looks like it was laid on the ground.

    python tools/models/roads.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402
import numpy as np  # noqa: E402

args = fs.parse_args()
fs.shared_textures()

ROAD_WIDTH = 7.0          # asphalt (m)
EDGE_LINE = (0.4, 0.7)    # yellow line, distance inside the asphalt edge (m)
KERB = 0.5                # concrete outside the asphalt (m)
# the variants' names: the titles of the LAYOUT nodes of Foothold_Road (Buildings.cfg)
TITLES = {"straight": "Straight", "bend": "Bend", "sharp": "Sharp bend", "end": "Dead end", "y": "Y junction",
          "branch_l": "Branch left", "branch_r": "Branch right", "x": "Crossing", "plaza": "Plaza", "fan": "Fan",
          "four_a": "Four", "four_b": "Four (split)", "five": "Five"}
VARIANTS = [
    ("straight", (0, 3)), ("bend", (0, 2)), ("sharp", (0, 1)), ("end", (0,)), ("y", (0, 2, 4)),
    ("branch_l", (0, 1, 3)), ("branch_r", (0, 3, 5)), ("x", (0, 1, 3, 4)), ("plaza", (0, 1, 2, 3, 4, 5)),
    # the rest of the shapes Foothold's automatic road layout can need (every set of edges, turned in 60° steps)
    ("fan", (0, 1, 2)), ("four_a", (0, 1, 2, 3)), ("four_b", (0, 1, 2, 4)), ("five", (0, 1, 2, 3, 4)),
]

s = fs.Static("Foothold_Road_S", side=1, folder="Roads")
s.build_ground()
s.build_collider()
s.add_snap_points()

X, Y = s.mask_grid()
px = s.px
edge = s.edge_distance(X, Y)
top = fs.cover(edge, px)
apothem = fs.CELL_EDGE * math.sqrt(3) / 2
corners = [np.array((fs.CELL_EDGE * math.cos(math.radians(60 * i)), fs.CELL_EDGE * math.sin(math.radians(60 * i)))) for i in range(6)]


def direction(i):
    a = math.radians(60 * i + 30)
    return np.array((math.cos(a), math.sin(a)))


def midpoint(i):
    return direction(i) * apothem


def centerline_distance(edges):
    """distance to the road's centre line: a line or an arc for two edges, spokes from the centre otherwise"""
    if len(edges) == 2:
        i, j = edges
        if (j - i) % 6 == 3:
            return fs.segment_distance(X, Y, midpoint(i) + direction(i) * 3, midpoint(j) + direction(j) * 3)
        # the arc through both edge midpoints, square to both edges: its centre is where the two edge lines meet
        p1, d1 = corners[i], corners[(i + 1) % 6] - corners[i]
        p2, d2 = corners[j], corners[(j + 1) % 6] - corners[j]
        cross = lambda a, b: a[0] * b[1] - a[1] * b[0]
        t = cross(p2 - p1, d2) / cross(d1, d2)
        c = p1 + t * d1
        r = np.linalg.norm(midpoint(i) - c)
        rho = np.hypot(X - c[0], Y - c[1])
        if r < ROAD_WIDTH:
            # a tight bend: asphalt up to the corner, no island of terrain inside it
            return np.maximum(rho - r, 0)
        return np.abs(rho - r)
    dist = np.full(X.shape, np.inf)
    for i in edges:
        dist = np.minimum(dist, fs.segment_distance(X, Y, (0.0, 0.0), midpoint(i) + direction(i) * 3))
    return dist


masks = []
previews = []
for name, edges in VARIANTS:
    if len(edges) == 6:
        inner = edge                                   # plaza: the whole cell, kerb along the outer edge
        red = top
        green = fs.band(inner, *EDGE_LINE, px) * 0
        blue = top * fs.cover(KERB - inner, px)
    else:
        inner = ROAD_WIDTH / 2 - centerline_distance(edges)   # distance inside the asphalt edge
        red = fs.cover(inner, px) * top
        green = fs.band(inner, *EDGE_LINE, px) * top
        blue = fs.band(inner, -KERB, 0, px) * top
    url = s.mask_image("Foothold_Road_" + name, red, green, blue)
    masks.append(url)
    previews.append(fs.preview_colors(red, green, blue))
    if name == "straight":
        s.mask_url = url
        s.preview = previews[-1]

with open(os.path.join(s.out, "Foothold_Road_Masks.cfg"), "w", newline="\n") as cfg:
    cfg.write("// Generated by tools/models/roads.py: the road shapes, offered as blend masks in KK's grass editor\n")
    for url in masks:
        cfg.write("KK_TexturePreset\n{\n\tTextureFile = %s\n\tUsage = BlendMask\n}\n" % url)

s.finish(title="Foothold Road",
         description="A road piece on one hex cell: straight, bends, junctions or a plaza (variants). Turn it in 60 degree steps.",
         variants=[(TITLES[name], None, url) for (name, _), url in zip(VARIANTS, masks)])
fs.save_preview_sheet("road_shapes", previews, columns=5)
if args.render:
    s.render([("road_straight", (26, -24, 16), (0, 0, -1))])
