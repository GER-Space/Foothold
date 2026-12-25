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

import numpy as np
from mathutils import Vector

import foothold_static as fs
import scifi as sf

T = fs.TOP

# the tunnel's cross-section (tunnels.py): 5.2 m wide, upright walls 1 m high, then a half circle: 3.6 m high
TUBE_HALF_WIDTH = 2.6
TUBE_WALL = 1.0

GLASS = (0.62, 0.80, 0.95, 0.22)
LIGHTS = sf.LED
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


def straight_tube(bm, a, b, prof, z0=T, u0=0.0, v0=0.0):
    """the profile swept from a to b (x, y), closed (floor and caps), with its own UVs (from u0, v0; own_uv=True)"""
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
    sf.sweep_uvs(bm, rings, prof, [0.0, float(np.linalg.norm(b - a))], u0, v0)


# the dome's lattice: rings of points at these elevations (degrees), every other ring turned by half a step
ELEVATIONS = (0.0, 13.0, 26.0, 39.0, 52.0, 65.0, 78.0)
AROUND = 24


def lattice(radius, height, z0):
    rings = []
    for k, e in enumerate(ELEVATIONS):
        r, z = radius * math.cos(math.radians(e)), z0 + height * math.sin(math.radians(e))
        rings.append([Vector((r * math.cos(math.radians((j + 0.5 * (k % 2)) * 360 / AROUND)), r * math.sin(math.radians((j + 0.5 * (k % 2)) * 360 / AROUND)), z))
                      for j in range(AROUND)])
    return rings


def _triangles(k, j):
    """the two panes above point j of ring k: indices (ring, point)"""
    n = (j + 1) % AROUND
    if k % 2 == 0:
        return ((k, j), (k, n), (k + 1, j)), ((k, n), (k + 1, n), (k + 1, j))
    return ((k, j), (k, n), (k + 1, n)), ((k, j), (k + 1, n), (k + 1, j))


def dome_shell(bm, radius, height, z0):
    """the glass: triangles between the rings and a flat pane in the crown"""
    rings = [[bm.verts.new(p) for p in ring] for ring in lattice(radius, height, z0)]
    for k in range(len(rings) - 1):
        for j in range(AROUND):
            for tri in _triangles(k, j):
                bm.faces.new([rings[r][i] for r, i in tri])
    top = bm.verts.new((0, 0, z0 + height))
    for j in range(AROUND):
        bm.faces.new((rings[-1][j], rings[-1][(j + 1) % AROUND], top))


def dome_struts(bm, radius, height, z0, thickness=0.1):
    """a thin bar along every edge of the panes"""
    rings = lattice(radius + 0.05, height + 0.05, z0)
    done = set()
    for k in range(len(rings) - 1):
        for j in range(AROUND):
            for tri in _triangles(k, j):
                for p, q in zip(tri, tri[1:] + tri[:1]):
                    key = tuple(sorted((p, q)))
                    if key not in done:
                        done.add(key)
                        sf.tube(bm, [rings[p[0]][p[1]], rings[q[0]][q[1]]], thickness, 4, caps=False)


def dome_rib(bm, radius, height, z0, angle, width=0.7, depth=0.55):
    """a structural rib from the ring wall to the crown, just outside the glass, narrowing upwards"""
    a = math.radians(angle)
    side = Vector((-math.sin(a), math.cos(a), 0))
    rings = []
    for k in range(13):
        e = math.radians(ELEVATIONS[-1] * k / 12)
        out = Vector((math.cos(a) * math.cos(e) / radius, math.sin(a) * math.cos(e) / radius, math.sin(e) / height)).normalized()
        p = Vector((radius * math.cos(e) * math.cos(a), radius * math.cos(e) * math.sin(a), z0 + height * math.sin(e))) + out * 0.12
        w = width / 2 * (1 - 0.45 * k / 12)
        rings.append([p - side * w, p + side * w, p + side * w * 0.6 + out * depth, p - side * w * 0.6 + out * depth])
    sf.loft(bm, rings)


# ---------------------------------------------------------------- the dome

def add_dome(s, radius, height, accent, wall=1.2, glass=GLASS):
    """ring wall, glass, frame and the airlocks to every tunnel port of the base, in the building's accent colour. Two
    ports close together (on both sides of a corner of the base) share an entrance pod with one passage into the dome;
    a port on its own gets a straight airlock. Returns the floor height inside.

    Every airlock is a group of its own at its port, "airlock_NN"; the pod with its passage is the group "airlocks_NN"
    around its two airlocks. Foothold shows them only where something stands at the port (src/Core/Airlocks.cs)."""
    z0 = T + wall
    o = (0, 0)
    s.add_part("dome_wall", sf.HULL, lambda bm: sf.lathe(bm, (0, 0, T), [(radius + 1.7, 0), (radius + 1.1, 1.1), (radius + 0.5, 1.45), (radius - 0.5, 1.45), (radius - 0.5, 0)], 48),
               collider=False, mat="Hull", around=o)
    s.add_part("dome_wall_band", accent, lambda bm: sf.lathe(bm, (0, 0, T), [(radius + 1.62, 0.42), (radius + 1.44, 0.8), (radius + 1.0, 0.8), (radius + 1.0, 0.42)], 48, closed=True), collider=False, mat="Hull", around=o)
    s.add_part("dome_wall_light", LIGHTS, lambda bm: sf.lathe(bm, (0, 0, T), sf.ring_profile(radius + 0.75, radius + 1.0, 1.3, 1.52), 48, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("dome_glass", glass, lambda bm: dome_shell(bm, radius, height, z0), shader=GLASS_SHADER)
    s.add_part("dome_struts", sf.HULL_GREY, lambda bm: dome_struts(bm, radius, height, z0), collider=False, mat=None, gloss=0.5)
    for k in range(12):
        s.add_part("dome_rib%d" % k, sf.HULL, lambda bm, k=k: dome_rib(bm, radius, height, z0, 30 * k, 0.9 if k % 2 else 0.6), collider=False, mat="Hull")
        if k % 2:
            a = math.radians(30 * k)
            foot = Vector((math.cos(a), math.sin(a), 0))
            s.add_part("dome_foot%d" % k, accent, lambda bm, foot=foot: sf.taper(bm, foot * (radius + 1.9) + Vector((0, 0, T)), foot * (radius + 0.4) + Vector((0, 0, T + 3.4)), (2.2, 1.6), (1.1, 0.9), (-foot.y, foot.x, 0)),
                       mat="Hull", collider=False)
    # the crown: a ring that takes the ribs, lit from below
    e = math.radians(ELEVATIONS[-1])
    cr, cz = radius * math.cos(e), z0 + height * math.sin(e)
    s.add_part("crown", sf.HULL, lambda bm: sf.lathe(bm, (0, 0, cz), sf.ring_profile(cr - 0.7, cr + 0.7, -0.25, 0.75, 0.25), 24, closed=True), collider=False, mat="Hull")
    s.add_part("crown_band", accent, lambda bm: sf.lathe(bm, (0, 0, cz), sf.ring_profile(cr + 0.3, cr + 0.85, 0.1, 0.4), 24, closed=True), collider=False, mat="Hull")
    s.add_part("crown_light", LIGHTS, lambda bm: sf.lathe(bm, (0, 0, cz), sf.ring_profile(cr - 0.4, cr + 0.4, -0.45, -0.2), 24, closed=True), shader="KSP/Unlit", collider=False)
    all_ports = ports(s.side)
    used = set()
    k = 0
    for i, (p, n) in enumerate(all_ports):
        if i in used:
            continue
        partner = next((j for j, (q, m) in enumerate(all_ports) if j != i and j not in used and np.linalg.norm(q - p) < 15.0), None)
        if partner is None:
            # alone (the middle of a side): straight in, square to the edge and towards the center
            _airlock(s, k, p, n, _enter(p, -n, radius - 1.5), accent, None)
            used.add(i)
            k += 1
            continue
        q, m = all_ports[partner]
        used.update((i, partner))
        # the pod between them, a bit inside the base's corner, and a passage from it into the dome
        mid = (p + q) / 2
        towards = mid / np.linalg.norm(mid)
        pod = towards * (np.linalg.norm(mid) - POD_RADIUS - 1.0)
        group = s.add_group("airlocks_%02d" % (k // 2), (pod[0], pod[1], T))
        for port, normal in ((p, n), (q, m)):
            _airlock(s, k, port, normal, port - normal * (np.dot(port - pod, normal)), accent, group)
            k += 1
        name = "pod%d" % (k // 2)
        start = math.degrees(math.atan2(towards[1], towards[0])) + 22.5
        c = (pod[0], pod[1], T)

        def turned(part, color, profile, closed=False, style="pod", **kw):
            s.add_part(name + part, color, lambda bm: sf.octagon(bm, c, profile, start, style, closed), group=group, own_uv=True, **kw)
        turned("", sf.HULL, [(0, 0), (4.3, 0), (4.7, 1.5), (4.7, 3.3), (3.5, 4.7), (0, 4.7)], mat="Hull")
        turned("_band", accent, sf.ring_profile(4.3, 4.85, 3.0, 3.45, 0.08), True, "band", mat="Hull", collider=False)
        turned("_light", LIGHTS, sf.ring_profile(4.3, 4.82, 2.72, 2.9), True, shader="KSP/Unlit", collider=False)
        turned("_hatch", sf.MECH_DARK, [(2.6, 4.5), (2.6, 4.95), (2.2, 5.15), (0, 5.15)], style="vents", mat="Mech", collider=False)
        # a lantern: one lit pane on every side under a dark lid
        turned("_window", (1, 1, 1), [(1.7, 5.0), (1.5, 5.6), (0, 5.6)], style="lantern", mat="Glazing", collider=False)
        turned("_lid", sf.MECH_DARK, [(0, 5.55), (1.66, 5.55), (1.66, 5.67), (1.35, 5.8), (0, 5.8)], style="plate", mat="Mech", collider=False)
        inside = towards * (radius - 1.5)
        s.add_part("passage%d" % (k // 2), sf.HULL, lambda bm, a=pod, b=inside: straight_tube(bm, a, b, tube_profile()), mat="Hull", group=group, own_uv=True)
    return z0


POD_RADIUS = 4.2


def _airlock(s, k, port, normal, inner_end, accent, pod):
    """a tube with the tunnel's cross-section from inner_end out to the port: a heavy dark frame there with an arch of
    light, a ring in the accent colour behind it"""
    group = s.add_group("airlock_%02d" % k, (port[0], port[1], T), pod)
    # the tube ends inside the door frame: its end cap on the frame's would flicker (z-fighting)
    s.add_part("airlock%02d" % k, sf.HULL, lambda bm, a=inner_end, b=port - normal * 0.3: straight_tube(bm, a, b, tube_profile()), mat="Hull", group=group, own_uv=True)
    # (u0, v0: the frame gets the map's column of slots and plates, the ring the inside of a panel without seams along it)
    for part, color, lo, hi, scale, uv0, kw in (("frame", sf.MECH_DARK, 0.9, 0.0, 1.13, (1.53, 0.0), dict(mat="Mech")), ("ring", accent, 1.7, 0.95, 1.08, (1.4, 2.1), dict(mat="Hull")),
                                           ("light", LIGHTS, 0.62, 0.38, 1.17, (0.0, 0.0), dict(shader="KSP/Unlit"))):
        s.add_part("airlock%02d_%s" % (k, part), color, lambda bm, lo=lo, hi=hi, scale=scale, uv0=uv0: straight_tube(bm, port - normal * lo, port - normal * hi, tube_profile(scale), u0=uv0[0], v0=uv0[1]),
                   collider=False, group=group, own_uv=True, **kw)


def _enter(p, d, r):
    """the point along p + t d (t > 0) at distance r from the center"""
    b = 2 * float(np.dot(p, d))
    c = float(np.dot(p, p)) - r * r
    t = (-b - math.sqrt(max(0.0, b * b - 4 * c))) / 2      # the first crossing, coming from outside
    return p + d * t
