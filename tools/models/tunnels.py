"""
Foothold tunnel pieces: covered walkways on one hex cell, after the idea of Planetary Domes, on the Foothold grid.
Unlike roads (one model, the shape in the blend mask), a tunnel's shape is its geometry, so each shape is a mesh; the
KK model Foothold_Tunnel_S has them as variants (Straight, Bend, Sharp bend, Y junction):

    Foothold_Tunnel_S        straight, edges 0 and 3
    Foothold_Tunnel_Bend_S   120 degree bend, edges 0 and 2
    Foothold_Tunnel_Sharp_S  60 degree bend, edges 0 and 1
    Foothold_Tunnel_Y_S      junction of edges 0, 2 and 4 with a domed hub

Edges are numbered as for the roads (counter-clockwise from the one at +30 degrees); turn the static in 60 degree
steps. The tube ends at the middle of the cell edges, square to them, so pieces next to each other (and buildings'
snap points) line up. The ground is concrete under the tube and the planet's terrain around it.

    python tools/models/tunnels.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402
import numpy as np  # noqa: E402
import scifi as sf  # noqa: E402

args = fs.parse_args()
fs.shared_textures()

T = fs.TOP
HALF_WIDTH = 2.6          # the tube: 5.2 m wide ...
WALL = 1.0                # ... upright walls 1 m high, then a half circle: 3.6 m high
CONCRETE_MARGIN = 0.8     # concrete beside the tube (m)
RIB_SPACING = 3.0
HUB_RADIUS = 3.6

apothem = fs.CELL_EDGE * math.sqrt(3) / 2
corners = [np.array((fs.CELL_EDGE * math.cos(math.radians(60 * i)), fs.CELL_EDGE * math.sin(math.radians(60 * i)))) for i in range(6)]


def direction(i):
    a = math.radians(60 * i + 30)
    return np.array((math.cos(a), math.sin(a)))


def midpoint(i):
    return direction(i) * apothem


def profile(scale=1.0, segments=12):
    """the tube's cross-section (u across, w up), from the left foot over the top to the right foot"""
    r = HALF_WIDTH * scale
    pts = [(-r, 0.0)]
    for k in range(segments + 1):
        a = math.pi - math.pi * k / segments
        pts.append((r * math.cos(a), WALL + r * math.sin(a)))
    pts.append((r, 0.0))
    return pts


def path_line(a, b, step=0.25):
    a, b = np.array(a, float), np.array(b, float)
    n = max(2, int(np.linalg.norm(b - a) / step) + 1)
    t = (b - a) / np.linalg.norm(b - a)
    return [(a + (b - a) * k / (n - 1), t) for k in range(n)]


def path_arc(i, j, step=0.25):
    """from the middle of edge i to the middle of edge j, square to both edges"""
    cross = lambda u, v: u[0] * v[1] - u[1] * v[0]
    p1, d1 = corners[i], corners[(i + 1) % 6] - corners[i]
    p2, d2 = corners[j], corners[(j + 1) % 6] - corners[j]
    c = p1 + cross(p2 - p1, d2) / cross(d1, d2) * d1
    a1 = math.atan2(*(midpoint(i) - c)[::-1])
    a2 = math.atan2(*(midpoint(j) - c)[::-1])
    da = (a2 - a1 + math.pi) % (2 * math.pi) - math.pi
    r = np.linalg.norm(midpoint(i) - c)
    n = max(2, int(abs(da) * r / step) + 1)
    out = []
    for k in range(n):
        a = a1 + da * k / (n - 1)
        p = c + r * np.array((math.cos(a), math.sin(a)))
        t = np.array((-math.sin(a), math.cos(a))) * (1 if da > 0 else -1)
        out.append((p, t))
    return out


def sweep(bm, path, prof, closed=True, u0=0.0, v0=0.0, repeat=None, arch=True):
    """the profile along the path; closed: floor and end caps (a solid tube). UVs of its own along the path (own_uv=True),
    repeat: stretched to whole multiples of this length (m), so pieces next to each other go on in the same place"""
    rings = []
    for p, t in path:
        n = np.array((t[1], -t[0]))          # to the right of the path
        rings.append([bm.verts.new((p[0] + n[0] * u, p[1] + n[1] * u, T + w)) for u, w in prof])
    m = len(prof)
    for a, b in zip(rings, rings[1:]):
        for k in range(m - 1):
            bm.faces.new((a[k], b[k], b[k + 1], a[k + 1]))
        if closed:
            bm.faces.new((a[m - 1], b[m - 1], b[0], a[0]))
    if closed:
        bm.faces.new(list(reversed(rings[0])))
        bm.faces.new(rings[-1])
    along = [0.0]
    for a, b in zip(path, path[1:]):
        along.append(along[-1] + float(np.linalg.norm(b[0] - a[0])))
    stretch = max(1, round(along[-1] / repeat)) * repeat / along[-1] if repeat else 1.0
    sf.sweep_uvs(bm, rings, prof, along, u0, v0, stretch, arch)


def path_length(path):
    return sum(np.linalg.norm(b[0] - a[0]) for a, b in zip(path, path[1:]))


def ribs(path):
    """short wider rings along the path, every RIB_SPACING meters"""
    out = []
    length = path_length(path)
    count = max(1, int(length / RIB_SPACING))
    done = 0.0
    marks = [length * (k + 0.5) / count for k in range(count)]
    for a, b in zip(path, path[1:]):
        seg = np.linalg.norm(b[0] - a[0])
        while marks and marks[0] <= done + seg:
            f = (marks.pop(0) - done) / seg
            p = a[0] + (b[0] - a[0]) * f
            t = a[1]
            out.append([(p - t * 0.15, t), (p + t * 0.15, t)])
        done += seg
    return out


def band_profile(a0, a1, out0, out1, steps=4):
    """a plate on the tube's round part between the angles a0 and a1 (degrees, 0 right, 90 the top), out0..out1 above it"""
    angles = [math.radians(a0 + (a1 - a0) * k / steps) for k in range(steps + 1)]
    outer = [((HALF_WIDTH + out1) * math.cos(a), WALL + (HALF_WIDTH + out1) * math.sin(a)) for a in angles]
    inner = [((HALF_WIDTH + out0) * math.cos(a), WALL + (HALF_WIDTH + out0) * math.sin(a)) for a in reversed(angles)]
    return outer + inner


def light_strips():
    """strips of light low along both walls"""
    return [[(side * (HALF_WIDTH - 0.05), 0.62), (side * (HALF_WIDTH + 0.12), 0.62), (side * (HALF_WIDTH + 0.12), 0.80), (side * (HALF_WIDTH - 0.05), 0.80)] for side in (-1, 1)]


def make(name, paths, hub=False, title="", description="", variants=None, hidden=False):
    s = fs.Static(name, side=1, folder="Tunnels")
    s.build_ground()
    s.build_collider()
    s.add_snap_points()

    # ground: concrete under the tube, terrain around it
    X, Y = s.mask_grid()
    edge = s.edge_distance(X, Y)
    top = fs.cover(edge, s.px)
    dist = np.full(X.shape, np.inf)
    for path in paths:
        for (a, _), (b, _) in zip(path[::4], path[4::4] + [path[-1]]):
            if np.linalg.norm(b - a) > 1e-6:
                dist = np.minimum(dist, fs.segment_distance(X, Y, a, b))
    if hub:
        dist = np.minimum(dist, np.hypot(X, Y) - HUB_RADIUS + HALF_WIDTH)
    blue = fs.cover(HALF_WIDTH + CONCRETE_MARGIN - dist, s.px) * top
    s.save_mask(top * 0, top * 0, blue)

    for k, path in enumerate(paths):
        s.add_part("tube%d" % k, sf.HULL, lambda bm, path=path: sweep(bm, path, profile(), repeat=8.0), collider="mesh", smooth=True, mat="Hull", own_uv=True)
        for r, rib in enumerate(ribs(path)):
            s.add_part("rib%d_%d" % (k, r), sf.MECH_DARK, lambda bm, rib=rib: sweep(bm, rib, profile(1.08), u0=1.85), collider=False, mat="Mech", own_uv=True)
        # a ribbon of windows on both shoulders, light along the walls
        for side, (a0, a1) in enumerate(((22, 58), (122, 158))):
            s.add_part("window%d_%d" % (k, side), (1, 1, 1), lambda bm, path=path, a0=a0, a1=a1: sweep(bm, path, band_profile(a0, a1, -0.05, 0.12), repeat=8.0, arch=False), collider=False, mat="Glazing", smooth=True, own_uv=True)
        for side, strip in enumerate(light_strips()):
            s.add_part("light%d_%d" % (k, side), sf.LED, lambda bm, path=path, strip=strip: sweep(bm, path, strip), shader="KSP/Unlit", collider=False)
    if hub:
        # the hub: an eight-sided pod like the domes' entrance pods
        for part, color, prof, closed, style, kw in (
                ("", sf.HULL, [(0, 0), (3.6, 0), (4.0, 1.4), (4.0, 3.0), (2.9, 4.2), (0, 4.2)], False, "pod", dict(mat="Hull")),
                ("_light", sf.LED, sf.ring_profile(3.6, 4.12, 2.72, 2.9), True, "band", dict(shader="KSP/Unlit", collider=False)),
                ("_hatch", sf.MECH_DARK, [(2.2, 4.0), (2.2, 4.45), (1.8, 4.65), (0, 4.65)], False, "vents", dict(mat="Mech", collider=False)),
                ("_window", (1, 1, 1), [(1.4, 4.5), (1.2, 5.05), (0, 5.05)], False, "lantern", dict(mat="Glazing", collider=False)),
                ("_lid", sf.MECH_DARK, [(0, 5.0), (1.36, 5.0), (1.36, 5.12), (1.05, 5.24), (0, 5.24)], False, "plate", dict(mat="Mech", collider=False))):
            s.add_part("hub" + part, color, lambda bm, prof=prof, closed=closed, style=style: sf.octagon(bm, (0, 0, T), prof, 22.5, style, closed), own_uv=True, **kw)
    s.finish(title=title, description=description, variants=variants, hidden=hidden)
    return s


# one KK model with the four shapes as variants (VARIANT with newMeshName: the other .mu files); each shape has its
# own ground mask, which Foothold's GroundShape module sets with the variant. The other shapes' statics stay as hidden models, for tunnels
# placed before.
SHAPES = [("Straight", "Foothold_Tunnel_S"), ("Bend", "Foothold_Tunnel_Bend_S"), ("Sharp bend", "Foothold_Tunnel_Sharp_S"),
          ("Y junction", "Foothold_Tunnel_Y_S")]
pieces = [
    ("Foothold_Tunnel_Y_S", [path_line((0, 0), midpoint(i)) for i in (0, 2, 4)], True, "Foothold Tunnel (Y junction)",
     "Three covered walkways meeting under a domed hub on one hex cell."),
    ("Foothold_Tunnel_Bend_S", [path_arc(0, 2)], False, "Foothold Tunnel (bend)",
     "A covered walkway on one hex cell, turning 120 degrees."),
    ("Foothold_Tunnel_Sharp_S", [path_arc(0, 1)], False, "Foothold Tunnel (sharp bend)",
     "A covered walkway on one hex cell, turning 60 degrees."),
    ("Foothold_Tunnel_S", [path_line(midpoint(3), midpoint(0))], False, "Foothold Tunnel",
     "A covered walkway on one hex cell, after the idea of Planetary Domes: straight, bend, sharp bend or Y junction (variants)."),
]
for name, paths, hub, title, description in pieces:
    main = name == "Foothold_Tunnel_S"
    s = make(name, paths, hub, title, description,
             variants=[(v, None if mesh == name else mesh) for v, mesh in SHAPES] if main else None, hidden=not main)
    if args.render:
        s.render([(name.lower().replace("foothold_", ""), (19, -17, 11), (0, 0, 1.5))])
