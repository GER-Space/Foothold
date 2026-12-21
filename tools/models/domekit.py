"""
Domes for Foothold's living buildings (after Surviving Mars): a glass dome on a low ring wall over a six-sided base,
with a white frame, the building's life inside, and an airlock at every spot of the base where a tunnel can dock.

Tunnel ports: a tunnel is one whole cell; it docks at a whole cell of the base's edge, across one of its full edges
(a half cell's straight edge only meets the other half of its cell). ports(side) lists those edge middles and the
direction they face; an airlock runs from the dome to each of them with the tunnel's cross-section, so a tunnel
placed there meets it.

Shared by buildings.py (Colony Core, Habitat, Greenhouse).
"""
import math

import bmesh
import numpy as np
from mathutils import Matrix, Vector

import foothold_static as fs

T = fs.TOP

# the tunnel's cross-section (tunnels.py): 5.2 m wide, upright walls 1 m high, then a half circle: 3.6 m high
TUBE_HALF_WIDTH = 2.6
TUBE_WALL = 1.0

FRAME = (0.95, 0.95, 0.96)
WHITE_TINT = (1.0, 1.0, 1.0)
GLASS = (0.62, 0.80, 0.95, 0.22)
RING = (0.55, 0.55, 0.53)
TUBE = (0.92, 0.92, 0.90)
DOOR = (0.40, 0.41, 0.43)
LIGHTS = (0.65, 0.9, 1.0)
GLASS_SHADER = "KSP/Alpha/Translucent Specular"     # KK/PBR/Transparent for statics (foothold_static.material)


# ---------------------------------------------------------------- where tunnels dock

def _footprint(side):
    """(q, r, half side or -1) of the base, as in foothold_static.footprint_polygons / Foothold's Footprint"""
    apothem = side * math.sqrt(3) / 2
    out = []
    for q, r in fs.disk(side):
        x, y = 1.5 * q, math.sqrt(3) * (r + q / 2)
        reach = [x * math.cos(math.radians(30 - 60 * i)) + y * math.sin(math.radians(30 - 60 * i)) for i in range(6)]
        far = max(reach)
        if far < apothem - 0.01:
            out.append((q, r, -1))
        elif far < apothem + 0.01:
            out.append((q, r, (reach.index(far) + 3) % 6))
    return out


DIRS = [(1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1), (0, 1)]     # Foothold's HexCoord directions (30° - 60° i)


def ports(side):
    """the tunnel ports of a base: (point on the base's edge, outward unit normal), in model coordinates (x, y)"""
    cells = {(q, r): h for q, r, h in _footprint(side)}
    out = []
    for (q, r), half in cells.items():
        if half >= 0:
            continue
        for i, (dq, dr) in enumerate(DIRS):
            if (q + dq, r + dr) in cells:
                continue
            a = math.radians(30 - 60 * i)
            n = np.array((math.cos(a), math.sin(a)))
            c = fs.cell_center(q, r)
            p = np.array((c.x, c.y)) + n * fs.CELL_EDGE * math.sqrt(3) / 2
            out.append((p, n))
    out.sort(key=lambda pn: math.atan2(pn[0][1], pn[0][0]) % (2 * math.pi))
    return out


# ---------------------------------------------------------------- shapes

def tube_profile(scale=1.0, segments=12):
    r = TUBE_HALF_WIDTH * scale
    pts = [(-r, 0.0)]
    for k in range(segments + 1):
        a = math.pi - math.pi * k / segments
        pts.append((r * math.cos(a), TUBE_WALL * scale + r * math.sin(a)))
    pts.append((r, 0.0))
    return pts


def straight_tube(bm, a, b, prof, z0=T):
    """the profile swept from a to b (x, y), closed (floor and caps)"""
    a, b = np.array(a, float), np.array(b, float)
    t = (b - a) / np.linalg.norm(b - a)
    n = np.array((t[1], -t[0]))
    rings = [[bm.verts.new((p[0] + n[0] * u, p[1] + n[1] * u, z0 + w)) for u, w in prof] for p in (a, b)]
    m = len(prof)
    ra, rb = rings
    for k in range(m - 1):
        bm.faces.new((ra[k], rb[k], rb[k + 1], ra[k + 1]))
    bm.faces.new((ra[m - 1], rb[m - 1], rb[0], ra[0]))
    bm.faces.new(list(reversed(ra)))
    bm.faces.new(rb)


def dome_shell(bm, radius, height, z0, subdivisions=3):
    """a geodesic dome: the upper half of an icosphere (radius around, height up) standing on z0, cut flat at its foot"""
    new = bmesh.ops.create_icosphere(bm, subdivisions=subdivisions, radius=1.0)
    verts = new["verts"]
    # turn it so a vertex is at the top and the cut runs between rings, then cut at the equator
    geom = verts[:] + list({e for v in verts for e in v.link_edges}) + list({f for v in verts for f in v.link_faces})
    bmesh.ops.bisect_plane(bm, geom=geom, plane_co=(0, 0, 0), plane_no=(0, 0, 1), clear_inner=True)
    for v in bm.verts:
        v.co = Vector((v.co.x * radius, v.co.y * radius, z0 + max(0.0, v.co.z) * height))
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=radius * 0.04)


def dome_frame(bm, radius, height, z0, thickness=0.3, subdivisions=3):
    """the dome's frame: its triangle lattice as thin beams (bmesh wireframe of the shell, a bit outside the glass)"""
    dome_shell(bm, radius + 0.05, height + 0.05, z0, subdivisions)
    # the cut at the foot leaves slivers: merge their short edges, or the wireframe spikes out of them
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=radius * 0.04)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges[:], dist=radius * 0.01)
    bmesh.ops.wireframe(bm, faces=bm.faces[:], thickness=thickness, offset=0.0, use_replace=True, use_boundary=True,
                        use_even_offset=False, use_relative_offset=False)


def ring_wall(bm, radius, z0, height, width=0.8, segments=48):
    """the low wall the dome stands on"""
    outer = bmesh.ops.create_cone(bm, cap_ends=False, segments=segments, radius1=radius + width / 2, radius2=radius + width / 2,
                                  depth=height, matrix=Matrix.Translation((0, 0, z0 + height / 2)))
    inner = bmesh.ops.create_cone(bm, cap_ends=False, segments=segments, radius1=radius - width / 2, radius2=radius - width / 2,
                                  depth=height, matrix=Matrix.Translation((0, 0, z0 + height / 2)))
    inner_verts = set(inner["verts"])
    bmesh.ops.reverse_faces(bm, faces=[f for f in bm.faces if all(v in inner_verts for v in f.verts)])
    # tops: one quad strip between the two top rings
    top_o = sorted([v for v in outer["verts"] if v.co.z > z0 + height / 2], key=lambda v: math.atan2(v.co.y, v.co.x))
    top_i = sorted([v for v in inner["verts"] if v.co.z > z0 + height / 2], key=lambda v: math.atan2(v.co.y, v.co.x))
    for j in range(segments):
        k = (j + 1) % segments
        bm.faces.new((top_o[j], top_o[k], top_i[k], top_i[j]))


def disc(bm, radius, z, segments=48, inner=0.0):
    """a flat disc (or ring with inner > 0) at height z"""
    if inner <= 0:
        bmesh.ops.create_circle(bm, cap_ends=True, segments=segments, radius=radius, matrix=Matrix.Translation((0, 0, z)))
        return
    o = [bm.verts.new((radius * math.cos(2 * math.pi * j / segments), radius * math.sin(2 * math.pi * j / segments), z)) for j in range(segments)]
    i = [bm.verts.new((inner * math.cos(2 * math.pi * j / segments), inner * math.sin(2 * math.pi * j / segments), z)) for j in range(segments)]
    for j in range(segments):
        k = (j + 1) % segments
        bm.faces.new((i[j], o[j], o[k], i[k]))


# ---------------------------------------------------------------- the dome

def add_dome(s, radius, height, wall=1.2):
    """ring wall, glass, frame and the airlocks to every tunnel port of the base. Two ports close together (on both
    sides of a corner of the base) share an entrance pod with one passage into the dome; a port on its own gets a
    straight airlock. Returns the floor height inside."""
    z0 = T + wall
    s.add_part("dome_wall", WHITE_TINT, lambda bm: ring_wall(bm, radius, T, wall), collider=False, mat="Concrete")
    s.add_part("dome_glass", GLASS, lambda bm: dome_shell(bm, radius, height, z0), shader=GLASS_SHADER)
    s.add_part("dome_frame", FRAME, lambda bm: dome_frame(bm, radius, height, z0), collider=False, mat="Metal")
    all_ports = ports(s.side)
    used = set()
    k = 0
    for i, (p, n) in enumerate(all_ports):
        if i in used:
            continue
        partner = next((j for j, (q, m) in enumerate(all_ports) if j != i and j not in used and np.linalg.norm(q - p) < 15.0), None)
        if partner is None:
            # alone (the middle of a side): straight in, square to the edge and towards the center
            _airlock(s, k, p, n, _enter(p, -n, radius - 1.5))
            used.add(i)
            k += 1
            continue
        q, m = all_ports[partner]
        used.update((i, partner))
        # the pod between them, a bit inside the base's corner, and a passage from it into the dome
        mid = (p + q) / 2
        towards = mid / np.linalg.norm(mid)
        pod = towards * (np.linalg.norm(mid) - POD_RADIUS - 1.0)
        for port, normal in ((p, n), (q, m)):
            _airlock(s, k, port, normal, port - normal * (np.dot(port - pod, normal)))
            k += 1
        s.add_part("pod%d" % (k // 2), TUBE, lambda bm, c=pod: fs.cylinder(bm, (c[0], c[1], T + POD_WALL / 2), POD_RADIUS, POD_WALL, segments=20), mat="Panels")
        s.add_part("pod%d_roof" % (k // 2), TUBE, lambda bm, c=pod: fs.dome(bm, (c[0], c[1], T + POD_WALL), POD_RADIUS, segments=20), smooth=True, mat="Panels")
        s.add_part("pod%d_band" % (k // 2), LIGHTS, lambda bm, c=pod: fs.cylinder(bm, (c[0], c[1], T + POD_WALL - 0.4), POD_RADIUS + 0.12, 0.3, segments=20, caps=False),
                   shader="KSP/Unlit", collider=False, smooth=True)
        inside = towards * (radius - 1.5)
        s.add_part("passage%d" % (k // 2), TUBE, lambda bm, a=pod, b=inside: straight_tube(bm, a, b, tube_profile()), mat="Panels")
    return z0


POD_RADIUS = 4.2
POD_WALL = 3.2


def _airlock(s, k, port, normal, inner_end):
    """a tube with the tunnel's cross-section from inner_end out to the port, with a door frame and a lamp there"""
    # the tube ends inside the door frame: its end cap on the frame's would flicker (z-fighting)
    inner_port = port - normal * 0.3
    s.add_part("airlock%02d" % k, TUBE, lambda bm, a=inner_end, b=inner_port: straight_tube(bm, a, b, tube_profile()), mat="Panels")
    outer = port - normal * 0.6
    s.add_part("airlock%02d_frame" % k, DOOR, lambda bm, a=outer, b=port: straight_tube(bm, a, b, tube_profile(1.12)), collider=False, mat="Metal")
    lamp = port - normal * 0.3
    s.add_part("airlock%02d_lamp" % k, LIGHTS,
               lambda bm, c=lamp: fs.box(bm, (c[0], c[1], T + TUBE_WALL * 1.12 + TUBE_HALF_WIDTH * 1.12 + 0.15), (0.5, 0.5, 0.25)),
               shader="KSP/Unlit", collider=False)


def _enter(p, d, r):
    """the point along p + t d (t > 0) at distance r from the center"""
    b = 2 * float(np.dot(p, d))
    c = float(np.dot(p, p)) - r * r
    t = (-b - math.sqrt(max(0.0, b * b - 4 * c))) / 2      # the first crossing, coming from outside
    return p + d * t
