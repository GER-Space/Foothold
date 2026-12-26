"""
The shapes of Foothold's buildings: what a colony far from home would bring and print. White composite hulls with
canted walls over dark machinery, ribbon glazing, painted accents in the building's own colour and strips of light.

    Hall            a long building with a faceted cross-section (canted walls, chamfered shoulders); ribs around it,
                    panels, glazing and lights on its facets, parts on its ends
    cbox            a box with chamfered edges
    lathe           a turned shape (tanks, towers, reactors, wheels, rings)
    arc_block       a curved building around a center
    tube            a pipe through points, with bends
    taper           a beam that gets thinner
    slab            a paved area with a sloped rim
and small things: masts, haulers, crates, dishes, tanks, conveyor belts.

Everything takes a bmesh and meters in model coordinates (x right, y forward, z up from the static's origin), or a
Static (add_... functions). Overlays stand 10 cm or more off what they lie on: closer flickers in KSP.
"""
import math

import bmesh
from mathutils import Matrix, Vector

import foothold_static as fs

T = fs.TOP

# the palette
HULL = (0.90, 0.91, 0.92)
HULL_GREY = (0.52, 0.55, 0.59)
MECH = (0.40, 0.42, 0.46)
MECH_DARK = (0.22, 0.235, 0.26)
BLACK = (0.03, 0.03, 0.035)
STEEL = (0.75, 0.77, 0.80)
LED = (0.55, 0.92, 1.0)
WARM = (1.0, 0.80, 0.48)
RED = (1.0, 0.16, 0.10)
MOLTEN = (1.0, 0.42, 0.08)
ORE = (0.95, 0.62, 0.45)
PAVING = (0.62, 0.63, 0.65)

# the buildings' own colours
ORANGE = (0.95, 0.42, 0.08)
CRIMSON = (0.80, 0.14, 0.10)
BLUE = (0.10, 0.32, 0.72)
TEAL = (0.05, 0.50, 0.52)
YELLOW = (0.95, 0.68, 0.08)
VIOLET = (0.40, 0.24, 0.66)
GREEN = (0.20, 0.55, 0.22)


# ---------------------------------------------------------------- shapes

class Frame:
    """a place and a heading: local (x, y, z) to model coordinates; rot in degrees, z from the platform's top"""

    def __init__(self, x=0.0, y=0.0, rot=0.0, z=T):
        self.m = Matrix.Translation((x, y, z)) @ Matrix.Rotation(math.radians(rot), 4, 'Z')
        self.rot = rot

    def __call__(self, x, y, z=0.0):
        return self.m @ Vector((x, y, z))


def loft(bm, rings, caps=True, closed=True):
    """skin over rings of points (all with the same number of corners)"""
    vr = [[bm.verts.new(p) for p in ring] for ring in rings]
    n = len(vr[0])
    for a, b in zip(vr, vr[1:]):
        for i in range(n if closed else n - 1):
            j = (i + 1) % n
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if caps:
        bm.faces.new(list(reversed(vr[0])))
        bm.faces.new(vr[-1])


def cbox(bm, frame, center, size, chamfer=0.25, tilt=None):
    """a box with chamfered edges, center and size in the frame; tilt: (axis, degrees)"""
    m = frame.m @ Matrix.Translation(Vector(center))
    if tilt:
        m = m @ Matrix.Rotation(math.radians(tilt[1]), 4, tilt[0])
    new = bmesh.ops.create_cube(bm, size=1.0, matrix=m @ Matrix.Diagonal(Vector(size).to_4d()))
    c = min(chamfer, min(size) * 0.45)
    if c > 0.01:
        edges = list({e for v in new["verts"] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=c, segments=1, affect='EDGES', profile=0.5)


def extrude(bm, frame, outline, y0, y1, chamfer=0.0):
    """an outline (x, z) drawn out along the frame's y from y0 to y1; chamfer: both ends taper in by this much"""
    rings = []
    if chamfer > 0:
        inner = offset(outline, -chamfer)
        steps = [(y0, inner), (y0 + chamfer, outline), (y1 - chamfer, outline), (y1, inner)]
    else:
        steps = [(y0, outline), (y1, outline)]
    for y, pts in steps:
        rings.append([frame(x, y, z) for x, z in pts])
    loft(bm, rings)


def offset(outline, d, floor=True):
    """the convex outline (counter-clockwise) moved out by d on every side; floor: its foot stays on the ground"""
    n = len(outline)
    out = []
    for i in range(n):
        p, a, b = Vector(outline[i]), Vector(outline[i - 1]), Vector(outline[(i + 1) % n])
        u, v = (p - a).normalized(), (b - p).normalized()
        nu, nv = Vector((u.y, -u.x)), Vector((v.y, -v.x))
        k = (nu + nv)
        k = k / max(0.2, k.dot(nu)) if k.length > 1e-6 else nu
        q = p + k * d
        out.append((q.x, max(0.0, q.y) if floor and p.y < 1e-6 else q.y))
    return out


def lathe(bm, center, profile, segments=24, axis='Z', rot=0.0, closed=False, matrix=None, start=0.0):
    """the profile [(radius, height), ...] turned around the axis through center; open at the ends unless their radius
    is 0; closed: the profile is a loop (a ring). start: angle of the first corner (degrees)"""
    m = matrix or (Matrix.Translation(Vector(center)) @ Matrix.Rotation(math.radians(rot), 4, 'Z'))
    if axis == 'X':
        m = m @ Matrix.Rotation(math.radians(90), 4, 'Y')
    elif axis == 'Y':
        m = m @ Matrix.Rotation(math.radians(-90), 4, 'X')
    rings = []
    for r, h in profile:
        if r < 1e-5:
            rings.append([bm.verts.new(m @ Vector((0, 0, h)))])
        else:
            rings.append([bm.verts.new(m @ Vector((r * math.cos(2 * math.pi * k / segments + math.radians(start)),
                                                    r * math.sin(2 * math.pi * k / segments + math.radians(start)), h)))
                          for k in range(segments)])
    pairs = list(zip(rings, rings[1:]))
    if closed:
        pairs.append((rings[-1], rings[0]))
    for a, b in pairs:
        for i in range(segments):
            j = (i + 1) % segments
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                bm.faces.new((a[0], b[j], b[i]))
            elif len(b) == 1:
                bm.faces.new((a[i], a[j], b[0]))
            else:
                bm.faces.new((a[i], a[j], b[j], b[i]))


# where on the material maps (materials.py; meters, the origin at the lower left) a side of an octagon has its middle
# (u) and its lower edge (v): so a seam, a hatch or a vent sits in the middle of the side instead of anywhere across it
HULL_PLAIN = 1.62          # the middle of a wide panel (seams 1.6 m to both sides)
HULL_HATCH = 4.50          # the middle of a 2.5 m panel with a hatch at v = 2.0 and 6.05


def octagon(bm, center, profile, start=22.5, style="pod", closed=False):
    """an eight-sided lathe whose sides have their own upright UVs (own_uv=True): the texture follows the slope and is
    centred on every side. style: "pod" (hull: walls and a roof with hatches on every other side), "band" (hull, no
    seams), "vents" (Mech: a ring with slots), "plate" (Mech, plain), "lantern" (Glazing: one pane per side)"""
    lathe(bm, center, profile, 8, start=start, closed=closed)
    uv = bm.loops.layers.uv.verify()
    c = Vector(center)
    flat = math.cos(math.radians(22.5))
    segments = list(zip(profile, profile[1:] + profile[:1]))
    if not closed:
        segments.pop()
    bm.normal_update()
    for f in bm.faces:
        m = f.calc_center_median() - c
        side = round((math.degrees(math.atan2(m.y, m.x)) - start - 22.5) / 45.0) % 8
        a = math.radians(start + 22.5 + 45.0 * side)
        out, right = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        up = right.cross(f.normal)
        if up.z < -1e-4 or abs(up.z) <= 1e-4 and up.dot(out) > 0:       # up the slope; on flat tops towards the middle
            up = -up
        # the profile's segment the face belongs to
        r, h = m.dot(out) / flat, m.z
        k = min(range(len(segments)), key=lambda i: abs((segments[i][0][1] + segments[i][1][1]) / 2 - h) + abs((segments[i][0][0] + segments[i][1][0]) / 2 - r))
        low = min((v.co - c).dot(up) for v in f.verts)
        u0, v0, scale = _side_uv(style, side, k, segments, up)
        for l in f.loops:
            p = l.vert.co - c
            l[uv].uv = (u0 + p.dot(right) * scale, v0 + (p.dot(up) - low) * scale)


def _side_uv(style, side, k, segments, up):
    """(u of the side's middle, v of its lower edge, scale)"""
    if style == "pod":
        if up.z < 0.1:
            return HULL_PLAIN, 4.4, 1.0                                 # floor and top
        if up.z > 0.95:                                                 # the walls: hatches on the odd sides
            below = sum(math.hypot(b[0] - a[0], b[1] - a[1]) for a, b in segments[:k] if a[1] != b[1])
            return (HULL_HATCH if side % 2 else HULL_PLAIN), below - 0.5, 1.0
        (r0, z0), (r1, z1) = segments[k]
        return (HULL_PLAIN if side % 2 else HULL_HATCH), 6.05 - math.hypot(r1 - r0, z1 - z0) / 2, 1.0      # the roof: on the even ones
    if style == "band":
        return HULL_PLAIN, 5.0, 1.0
    if style == "vents":
        # the wall a plain plate, the slope a row of slots
        return 2.0, (3.03 if 0.1 < up.z < 0.95 else 2.32), 1.0
    if style == "plate":
        return 0.88, 1.05, 1.0
    if style == "lantern":
        pane = (0, 1, 4, 0, 6, 1, 0, 4)[side]                           # the lit panes of the map
        return pane + 0.5, 1.0, 1.0 / (2 * segments[0][0][0] * math.sin(math.radians(22.5)))
    raise ValueError(style)


# plain fields of the material maps for turned() (meters, lower left origin): u from seam to seam, v without any detail
TURNED = {
    "hull": (0.0, 3.25, 4.15, 7.4),        # the large panel, below its vent
    "plate": (0.258, 1.508, 1.05, 1.94),   # Mech: a plain plate
    "slots": (1.758, 2.758, 0.76, 1.72),   # Mech: the field of slots
}


def turned(bm, center, profile, segments=24, style="hull", per=1, closed=False, details=()):
    """a lathe with UVs that follow its shape (own_uv=True): every panel is per segments wide, its seams lie exactly on
    the edges between the segments and run on over all the rings of the profile, on flat tops towards the middle; no
    hatch, vent or line of the map lies across an edge. style: "hull", "plate" (Mech) or "panes" (Glazing: one pane per
    segment). details: the profile's parts (0: between its first two points) that get something extra on every other
    panel: a hatch, flat on the panel's middle segment (hull), or slots (plate)"""
    n = len(bm.faces)
    lathe(bm, center, profile, segments, closed=closed)
    uv = bm.loops.layers.uv.verify()
    c = Vector(center)
    pairs = list(zip(range(len(profile)), list(range(1, len(profile))) + [0]))
    if not closed:
        pairs.pop()
    bm.faces.ensure_lookup_table()
    for part, (a, b) in enumerate(pairs):
        (ra, za), (rb, zb) = profile[a], profile[b]
        if ra < 1e-5 and rb < 1e-5:
            continue
        length = math.hypot(rb - ra, zb - za)
        up = zb >= za if abs(zb - za) > 1e-4 else rb < ra       # which end is the upper one (flat tops: the middle)
        for i in range(segments):
            f = bm.faces[n]
            n += 1
            q, panel = i % per, i // per
            # the corners as lathe makes them: (along the segment, along the profile); the middle has only one
            spots = [(0, 0), (1, 0), (1, 1), (0, 1)]
            if ra < 1e-5:
                spots = [(None, 0), (1, 1), (0, 1)]
            elif rb < 1e-5:
                spots = [(0, 0), (1, 0), (None, 1)]
            if style == "hull" and part in details and panel % 2 == 0 and q == per // 2:
                m = f.calc_center_median() - c
                right = Vector((-m.y, m.x, 0)).normalized()
                slope = Vector((m.x, m.y, 0)).normalized() * (rb - ra) + Vector((0, 0, zb - za))
                slope = slope.normalized() * (1 if up else -1)
                for l in f.loops:
                    d = l.vert.co - c - m
                    l[uv].uv = (HULL_HATCH + d.dot(right), 2.0 + d.dot(slope))
                continue
            if style == "panes":
                u0, u1, v0, v1 = i % 8, i % 8 + 1, 0.0, 8.0
            else:
                u0, u1, v0, v1 = TURNED["slots" if style == "plate" and part in details and panel % 2 == 0 else style]
            fill = style == "plate" and part in details         # slots fill the face
            scale = (v1 - v0) / length if fill or length > v1 - v0 else 1.0
            start = v0 + (0 if style == "panes" else (v1 - v0 - length * scale) / 2)
            for l, (x, y) in zip(f.loops, spots):
                if x is None:
                    x = 0.0 if q < (per - 1) / 2 else 1.0 if q > (per - 1) / 2 else 0.5
                    u = x
                else:
                    u = (q + x) / per
                l[uv].uv = (u0 + (u1 - u0) * u, start + (y if up else 1 - y) * length * scale)


def sweep_uvs(bm, rings, profile, along, u0=0.0, v0=0.0, stretch=1.0, arch=True):
    """UVs (own_uv=True) for a profile [(across, up)] swept along a path: u along the path, upright on both sides. arch:
    v runs up both flanks from the foot to the crown (the profile's middle), else once around the profile. The end caps
    are seen from the front. rings: the vertices per path point; along: how far along each ring is (m); stretch: scale
    along the path, for whole panels or whole repeats (pieces that meet)"""
    uv = bm.loops.layers.uv.verify()
    arc = [0.0]
    for a, b in zip(profile, profile[1:]):
        arc.append(arc[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    where = {v: (i, j) for i, ring in enumerate(rings) for j, v in enumerate(ring)}
    for f in bm.faces:
        spots = [where.get(v) for v in f.verts]
        if None in spots:
            continue
        cap = len({i for i, j in spots}) == 1
        floor = {j for i, j in spots} == {0, len(profile) - 1}
        left = sum(profile[j][0] for i, j in spots) < 0
        for l, (i, j) in zip(f.loops, spots):
            x, up = profile[j]
            if cap:
                l[uv].uv = (u0 + x, v0 + up)
                continue
            u = along[i] if not left else along[-1] - along[i]
            v = x if floor else min(arc[j], arc[-1] - arc[j]) if arch else arc[j]
            l[uv].uv = (u0 + u * stretch, v0 + v)


def axis_x(center):
    """the frame of a lathe with axis='X' (for add_part's around)"""
    return Matrix.Translation(Vector(center)) @ Matrix.Rotation(math.radians(90), 4, 'Y')


def ring_profile(r0, r1, z0, z1, c=0.0):
    """a ring's cross-section for lathe(closed=True), corners chamfered by c"""
    if c <= 0:
        return [(r0, z0), (r1, z0), (r1, z1), (r0, z1)]
    return [(r0, z0), (r1 - c, z0), (r1, z0 + c), (r1, z1 - c), (r1 - c, z1), (r0, z1)]


def sphere_profile(radius, z, steps=12, low=-90, high=90):
    out = []
    for k in range(steps + 1):
        a = math.radians(low + (high - low) * k / steps)
        r = radius * math.cos(a)
        out.append((0.0 if r < 1e-4 else r, z + radius * math.sin(a)))
    return out


def capsule_profile(radius, z0, z1, squash=0.5, steps=5):
    """an upright tank from z0 to z1 with domed ends"""
    h = radius * squash
    low = [(radius * math.sin(math.radians(90 * k / steps)), z0 + h - h * math.cos(math.radians(90 * k / steps))) for k in range(steps + 1)]
    high = [(radius * math.cos(math.radians(90 * k / steps)), z1 - h + h * math.sin(math.radians(90 * k / steps))) for k in range(steps + 1)]
    pts = low + high
    return [(0.0 if r < 1e-4 else r, z) for r, z in pts]


def arc_block(bm, r0, r1, a0, a1, z0, z1, step=4.0, chamfer=0.0):
    """a curved block around the static's center: radii r0..r1, angles a0..a1 (degrees), heights z0..z1"""
    c = chamfer
    section = [(r0, z0), (r1, z0), (r1, z1 - c), (r1 - c, z1), (r0 + c, z1), (r0, z1 - c)] if c > 0 else [(r0, z0), (r1, z0), (r1, z1), (r0, z1)]
    n = max(1, int(round((a1 - a0) / step)))
    rings = []
    for k in range(n + 1):
        a = math.radians(a0 + (a1 - a0) * k / n)
        rings.append([(r * math.cos(a), r * math.sin(a), z) for r, z in section])
    loft(bm, rings)


def tube(bm, points, radius, segments=10, bend=None, caps=True):
    """a pipe through the points, its corners rounded with the radius bend (default three times the pipe's)"""
    pts = [Vector(p) for p in points]
    bend = 3.0 * radius if bend is None else bend
    path = [pts[0]]
    for a, p, b in zip(pts, pts[1:], pts[2:]):
        u, v = (a - p).normalized(), (b - p).normalized()
        angle = u.angle(v)
        if angle > math.radians(178):
            continue
        cut = min(bend / math.tan(angle / 2), (a - p).length * 0.49, (b - p).length * 0.49)
        r = cut * math.tan(angle / 2)
        mid = p + (u + v).normalized() * (r / math.sin(angle / 2))
        s, e = p + u * cut - mid, p + v * cut - mid
        steps = max(2, int(math.degrees(math.pi - angle) / 22.5))
        for k in range(steps + 1):
            f = k / steps
            total = s.angle(e)
            path.append(mid + (s * math.sin((1 - f) * total) + e * math.sin(f * total)) / math.sin(total))
    path.append(pts[-1])
    t = (path[1] - path[0]).normalized()
    side = t.orthogonal().normalized()
    rings = []
    for i, p in enumerate(path):
        before = (path[i] - path[i - 1]).normalized() if i > 0 else t
        after = (path[i + 1] - path[i]).normalized() if i + 1 < len(path) else before
        d = (before + after).normalized()
        side = (side - d * side.dot(d)).normalized()
        up = d.cross(side)
        rings.append([p + (side * math.cos(2 * math.pi * k / segments) + up * math.sin(2 * math.pi * k / segments)) * radius
                      for k in range(segments)])
    loft(bm, rings, caps=caps)


def taper(bm, a, b, size0, size1, side=(1, 0, 0), chamfer=0.18):
    """a beam from a to b: size0 (along side, across) at a, size1 at b; its long edges chamfered (share of the width)"""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    s = Vector(side)
    s = (s - d * s.dot(d)).normalized()
    o = d.cross(s)
    rings = []
    for p, (w, t) in ((a, size0), (b, size1)):
        w, t = w / 2, t / 2
        c = min(w, t) * 2 * chamfer
        corners = [(w - c, -t), (w, -t + c), (w, t - c), (w - c, t), (-w + c, t), (-w, t - c), (-w, -t + c), (-w + c, -t)]
        rings.append([p + s * u + o * v for u, v in corners])
    loft(bm, rings)


def slab(bm, outline, height=0.15, rim=0.5, z0=T):
    """a paved area: the outline (counter-clockwise, x, y) at the ground, its top drawn in by the rim"""
    n = len(outline)
    top = []
    for i in range(n):
        p, a, b = Vector(outline[i]), Vector(outline[i - 1]), Vector(outline[(i + 1) % n])
        u, v = (p - a).normalized(), (b - p).normalized()
        k = Vector((u.y, -u.x)) + Vector((v.y, -v.x))
        k = k / max(0.2, k.dot(Vector((u.y, -u.x))))
        top.append(p - k * rim)
    loft(bm, [[(x, y, z0 - 0.05) for x, y in outline], [(p.x, p.y, z0 + height) for p in top]])


def rect(frame, x0, x1, y0, y1, cut=0.0):
    """a rectangle in the frame as an outline for slab, corners cut off"""
    c = cut
    pts = [(x0 + c, y0), (x1 - c, y0), (x1, y0 + c), (x1, y1 - c), (x1 - c, y1), (x0 + c, y1), (x0, y1 - c), (x0, y0 + c)] if c > 0 \
        else [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]
    return [tuple(frame(x, y))[:2] for x, y in pts]


# ---------------------------------------------------------------- halls

def hall_outline(width, height, waist=0.42, cant=0.10, shoulder=0.24, roof=0.0):
    """cross-section of a hall: walls leaning out up to the waist, long chamfered shoulders, a flat or slightly
    pitched roof. Shares of the height (waist) and the width (cant, shoulder); roof: rise in the middle (m)"""
    w = width / 2
    pts = [(-w + cant * width, 0), (w - cant * width, 0), (w, waist * height), (w - shoulder * width, height)]
    if roof > 0:
        pts.append((0, height + roof))
    pts += [(-w + shoulder * width, height), (-w, waist * height)]
    return pts


class Hall:
    """A long building: the cross-section drawn along the frame's y from -length/2 to length/2. Facets are numbered
    with the outline's edges: 0 the floor, then up the right wall, over the roof and down the left wall."""

    def __init__(self, s, name, frame, outline, length, color=HULL, mat="Hull", chamfer=0.8, collider=True):
        self.s, self.name, self.f, self.outline, self.length = s, name, frame, outline, length
        self.y0, self.y1 = -length / 2, length / 2
        s.add_part(name, color, lambda bm: extrude(bm, frame, outline, self.y0, self.y1, chamfer), mat=mat, collider=collider)
        self.count = 0

    def _name(self, kind):
        self.count += 1
        return "%s_%s%d" % (self.name, kind, self.count)

    def rib(self, y, width=0.8, thick=0.45, color=MECH_DARK, mat="Mech", chamfer=0.2):
        """a frame around the hall"""
        self.s.add_part(self._name("rib"), color, lambda bm: extrude(bm, self.f, offset(self.outline, thick), y - width / 2, y + width / 2, chamfer),
                        mat=mat, collider=False)

    def ribs(self, count, **kw):
        for k in range(count):
            self.rib(self.y0 + self.length * (k + 0.5) / count, **kw)

    def facet(self, k, y, t, out=0.0):
        """a point on facet k: y along the hall, t across it (0..1), out from it (m)"""
        a, b = Vector(self.outline[k]), Vector(self.outline[(k + 1) % len(self.outline)])
        d = (b - a).normalized()
        p = a + (b - a) * t + Vector((d.y, -d.x)) * out
        return self.f(p.x, y, p.y)

    def panel(self, k, y0, y1, t0, t1, thick=0.14, color=BLACK, mat="Glazing", shader="KSP/Diffuse", edge=0.08):
        """a plate on facet k from y0 to y1 and t0 to t1 across it, its rim sloped"""
        a, b = Vector(self.outline[k]), Vector(self.outline[(k + 1) % len(self.outline)])
        e = edge / (b - a).length

        def build(bm):
            loft(bm, [[self.facet(k, y0, t0, -0.05), self.facet(k, y1, t0, -0.05), self.facet(k, y1, t1, -0.05), self.facet(k, y0, t1, -0.05)],
                      [self.facet(k, y0 + edge, t0 + e, thick), self.facet(k, y1 - edge, t0 + e, thick),
                       self.facet(k, y1 - edge, t1 - e, thick), self.facet(k, y0 + edge, t1 - e, thick)]])
        self.s.add_part(self._name("panel"), color, build, mat=mat, shader=shader, collider=False)

    def glazing(self, k, y0, y1, t0, t1):
        """a ribbon of glass in a dark frame"""
        self.panel(k, y0 - 0.25, y1 + 0.25, t0 - 0.03, t1 + 0.03, thick=0.12, color=MECH_DARK, mat="Mech")
        self.panel(k, y0, y1, t0, t1, thick=0.24, color=(1, 1, 1), mat="Glazing")

    def light(self, k, y0, y1, t, width=0.18, color=LED, out=0.14):
        """a strip of light along facet k"""
        a, b = Vector(self.outline[k]), Vector(self.outline[(k + 1) % len(self.outline)])
        w = width / (b - a).length / 2
        self.panel(k, y0, y1, t - w, t + w, thick=out, color=color, mat=None, shader="KSP/Unlit", edge=0.03)

    def end_plate(self, end, outline, out0, out1, color=MECH_DARK, mat="Mech", shader="KSP/Diffuse", collider=False, chamfer=0.0):
        """an outline (x, z) on the front (end = 1) or back (-1), from out0 to out1 in front of it"""
        y = self.y1 if end > 0 else self.y0
        lo, hi = sorted((y + end * out0, y + end * out1))
        self.s.add_part(self._name("end"), color, lambda bm: extrude(bm, self.f, outline, lo, hi, chamfer), mat=mat, shader=shader, collider=collider)


def gate_outline(width, height, cut=0.18):
    """a gate: upright sides, the upper corners cut off"""
    w, c = width / 2, cut * width
    return [(-w, 0), (w, 0), (w, height - c), (w - c, height), (-w + c, height), (-w, height - c)]


def gate_frame(s, name, frame, y, width, height, border=0.9, depth=1.0, accent=YELLOW, light=LED, opened=0.55, inside=WARM, cut=0.18, solid=False):
    """A gate in a wall that faces the frame's +y at y: a heavy dark frame, a strip of light around the opening, a door
    of segments drawn up by `opened`, light from inside below it"""
    def ring(bm, w0, h0, w1, h1, y0, y1):
        inner, outer = gate_outline(w0, h0, cut), gate_outline(w1, h1, cut)
        # an arch: from the right foot over the top to the left foot
        i, o = inner[1:] + inner[:1], outer[1:] + outer[:1]
        sections = [[frame(*p) for p in ((a[0], y0, a[1]), (b[0], y0, b[1]), (b[0], y1, b[1]), (a[0], y1, a[1]))] for a, b in zip(i, o)]
        loft(bm, sections)
    s.add_part(name + "_frame", MECH_DARK, lambda bm: ring(bm, width, height, width + 2 * border, height + border, y - 0.2, y + depth), mat="Mech", collider=False)
    s.add_part(name + "_accent", accent, lambda bm: ring(bm, width + 0.5 * border, height + 0.25 * border, width + 1.5 * border, height + 0.75 * border, y, y + depth + 0.14),
               mat="Hull", collider=False)
    s.add_part(name + "_light", light, lambda bm: ring(bm, width - 0.24, height - 0.12, width + 0.1, height + 0.05, y + depth * 0.4, y + depth * 0.4 + 0.2),
               shader="KSP/Unlit", collider=False)
    if solid:
        s.add_part(name + "_inside", inside, lambda bm: extrude(bm, frame, gate_outline(width, height, cut), y - 0.1, y + 0.12), shader="KSP/Unlit", collider=False)
    else:
        # the view into a lit hall: dark, with arches of light getting smaller towards a point behind the gate
        s.add_part(name + "_inside", MECH_DARK, lambda bm: extrude(bm, frame, gate_outline(width, height, cut), y - 0.1, y + 0.12), mat="Mech", collider=False)
        for k, f in enumerate((0.84, 0.64, 0.49, 0.38)):
            z = 0.12 * height * (1 - f)
            tone = tuple(c * (1.0, 0.8, 0.62, 0.48)[k] for c in inside)
            w = (0.034, 0.028, 0.022, 0.017)[k] * width

            def arch(bm, f=f, z=z, w=w):
                o = [(x * f, h * f + z) for x, h in gate_outline(width, height, cut)]
                i = [(x * f * (1 - w / (f * width / 2)), min(h * f + z, height * f + z - w)) for x, h in gate_outline(width, height, cut)]
                o, i = o[1:] + o[:1], i[1:] + i[:1]
                loft(bm, [[frame(*p) for p in ((a[0], y + 0.05, a[1]), (b[0], y + 0.05, b[1]), (b[0], y + 0.24, b[1]), (a[0], y + 0.24, a[1]))] for a, b in zip(i, o)])
            s.add_part("%s_arch%d" % (name, k), tone, arch, shader="KSP/Unlit", collider=False)
        far = 0.30
        s.add_part(name + "_far", tuple(c * 0.75 for c in inside), lambda bm: extrude(bm, frame, [(x * far, h * far + 0.12 * height * (1 - far)) for x, h in gate_outline(width, height, cut)], y + 0.05, y + 0.24),
                   shader="KSP/Unlit", collider=False)
    if opened < 0.98:
        z = height * opened
        step = (height - z) / 3
        for k in range(3):
            lo, hi = z + step * k + (0.12 if k else 0), z + step * (k + 1)
            c = cut * width
            w0 = width / 2 - max(0.0, lo - (height - c))
            w1 = width / 2 - max(0.0, hi - (height - c))
            knee = [(width / 2, height - c)] if lo < height - c < hi else []
            pts = [(-w0, lo), (w0, lo)] + knee + [(w1, hi), (-w1, hi)] + [(-x, q) for x, q in knee]
            s.add_part("%s_door%d" % (name, k), HULL_GREY, lambda bm, pts=pts, k=k: extrude(bm, frame, pts, y + 0.3, y + 0.5 + 0.1 * k), mat="Hull", collider=False)


# ---------------------------------------------------------------- small things

def mast(s, name, x, y, height=9.0, towards=(0.0, 0.0)):
    """a slim light mast leaning over the area it lights, a bar of light under its arm"""
    d = Vector((towards[0] - x, towards[1] - y, 0)).normalized()
    foot, knee = Vector((x, y, T)), Vector((x, y, T + height)) + d * 0.8
    tip = knee + d * 2.6 + Vector((0, 0, 0.35))
    side = (-d.y, d.x, 0)

    def build(bm):
        taper(bm, foot, knee, (0.55, 0.7), (0.3, 0.35), side)
        taper(bm, knee - d * 0.15, tip, (0.45, 0.3), (0.35, 0.18), side)
    s.add_part(name, HULL_GREY, build, mat="Hull", collider=False)
    s.add_part(name + "_foot", MECH_DARK, lambda bm: lathe(bm, (x, y, T), [(0, 0), (0.8, 0), (0.8, 0.3), (0.55, 0.5), (0, 0.5)], 8), mat="Mech")
    s.add_part(name + "_light", LED, lambda bm: taper(bm, knee + d * 0.5 - Vector((0, 0, 0.16)), tip - Vector((0, 0, 0.2)), (0.26, 0.1), (0.26, 0.1), side),
               shader="KSP/Unlit", collider=False)


def beacon(s, name, x, y, z, height=2.5, color=RED):
    s.add_part(name, STEEL, lambda bm: lathe(bm, (x, y, z), [(0, 0), (0.14, 0), (0.05, height), (0, height)], 6), mat="Metal", collider=False)
    s.add_part(name + "_light", color, lambda bm: lathe(bm, (x, y, z + height), sphere_profile(0.22, 0.1, 4), 8), shader="KSP/Unlit", collider=False)


def dish(s, name, x, y, z, radius=1.8, heading=0.0, lift=40.0):
    """a dish antenna on a short mount, looking up at lift degrees"""
    m = Matrix.Translation((x, y, z + radius * 0.75)) @ Matrix.Rotation(math.radians(heading), 4, 'Z') @ Matrix.Rotation(math.radians(90 - lift), 4, 'Y')
    curve = [(radius * k / 6, 0.32 * radius * (k / 6) ** 2) for k in range(7)]
    back = [(r, h - 0.1) for r, h in reversed(curve)]
    s.add_part(name, HULL, lambda bm: lathe(bm, None, curve + back, 20, matrix=m), mat="Hull", smooth=True, collider=False, around=m)

    def mount(bm):
        lathe(bm, (x, y, z), [(0, 0), (0.6, 0), (0.45, radius * 0.7), (0, radius * 0.7)], 8)
        lathe(bm, None, [(0, 0), (0.05, 0), (0.05, 0.62 * radius), (0.14, 0.62 * radius), (0.14, 0.72 * radius), (0, 0.72 * radius)], 6, matrix=m)
    s.add_part(name + "_mount", MECH, mount, mat="Mech", collider=False)


def crate(s, name, frame, center, accent, size=(2.6, 5.6, 2.6)):
    """a cargo pod: a white chamfered body in its colour's bands, dark corner frames"""
    w, l, h = size
    x, y, z = center
    s.add_part(name, HULL, lambda bm: cbox(bm, frame, (x, y, z + h / 2), (w - 0.3, l - 0.1, h - 0.3), 0.3), mat="Hull")
    for k, e in enumerate((-0.36, 0.36)):
        s.add_part("%s_band%d" % (name, k), accent, lambda bm, e=e: cbox(bm, frame, (x, y + e * l, z + h / 2), (w - 0.06, 0.8, h - 0.06), 0.4), mat="Hull", collider=False)
    for k, e in enumerate((-0.5, 0.5)):
        s.add_part("%s_frame%d" % (name, k), MECH_DARK, lambda bm, e=e: cbox(bm, frame, (x, y + e * (l - 0.35), z + h / 2), (w, 0.35, h), 0.3), mat="Mech", collider=False)


def hauler(s, name, matrix, accent=ORANGE, load=ORE):
    """a driverless hauler with six wheels, a hopper bed and a light bar; matrix: where it stands (y ahead)"""
    f = Frame()
    f.m = matrix
    s.add_part(name + "_chassis", MECH_DARK, lambda bm: cbox(bm, f, (0, 0, 1.0), (2.0, 6.6, 0.6), 0.2), mat="Mech")
    for i, y in enumerate((-2.3, 0.1, 2.4)):
        for side in (-1, 1):
            wm = matrix @ Matrix.Translation((side * 1.3, y, 0.75)) @ Matrix.Rotation(math.radians(90), 4, 'Y')
            s.add_part("%s_wheel%d%+d" % (name, i, side), BLACK, lambda bm, wm=wm: lathe(bm, None, [(0, -0.35), (0.5, -0.35), (0.75, -0.2), (0.75, 0.2), (0.5, 0.35), (0, 0.35)], 14, matrix=wm),
                       gloss=0.2, collider=False)
            s.add_part("%s_hub%d%+d" % (name, i, side), STEEL, lambda bm, wm=wm, side=side: lathe(bm, None, [(0, 0.45 * side), (0.3, 0.4 * side), (0.3, 0)], 8, matrix=wm), mat="Metal", collider=False)

    def bed(bm):
        lo, hi = [(-0.8, -3.0), (0.8, -3.0), (0.8, 0.8), (-0.8, 0.8)], [(-1.45, -3.5), (1.45, -3.5), (1.45, 1.2), (-1.45, 1.2)]
        loft(bm, [[f(x, y, 1.3) for x, y in lo], [f(x, y, 2.7) for x, y in hi]])
    s.add_part(name + "_bed", accent, bed, mat="Hull")
    if load:
        s.add_part(name + "_load", load, lambda bm: loft(bm, [[f(x, y, 2.68) for x, y in ((-1.25, -3.2), (1.25, -3.2), (1.25, 0.95), (-1.25, 0.95))],
                                                               [f(x, y, 3.25) for x, y in ((-0.4, -2.0), (0.4, -2.0), (0.4, -0.2), (-0.4, -0.2))]]), mat="Soil", collider=False)
    s.add_part(name + "_nose", HULL, lambda bm: loft(bm, [[f(x, y, 1.25) for x, y in ((-1.1, 1.5), (1.1, 1.5), (1.1, 3.5), (-1.1, 3.5))],
                                                            [f(x, y, 2.5) for x, y in ((-0.9, 1.6), (0.9, 1.6), (0.9, 2.5), (-0.9, 2.5))]]), mat="Hull")
    s.add_part(name + "_eyes", LED, lambda bm: cbox(bm, f, (0, 3.45, 1.45), (1.7, 0.2, 0.16), 0.03), shader="KSP/Unlit", collider=False)


def belt(s, name, a, b, accent=ORANGE, supports=(0.3, 0.65), width=1.7):
    """a conveyor belt from a up to b: a dark trough between white side rails with a strip of light, ore on the belt,
    on splayed legs"""
    a, b = Vector(a), Vector(b)
    d = (b - a).normalized()
    side = Vector((-d.y, d.x, 0)).normalized()
    up = side.cross(d) * -1 if side.cross(d).z < 0 else side.cross(d)
    s.add_part(name, MECH_DARK, lambda bm: taper(bm, a, b, (width, 0.4), (width, 0.4), side), mat="Mech")
    for k in (-1, 1):
        o = side * (width / 2 + 0.1) * k + up * 0.22
        s.add_part("%s_rail%+d" % (name, k), HULL, lambda bm, o=o: taper(bm, a + o, b + o, (0.22, 0.75), (0.22, 0.75), side), mat="Hull", collider=False)
        l = side * (width / 2 + 0.26) * k + up * 0.22
        s.add_part("%s_light%+d" % (name, k), LED, lambda bm, l=l: taper(bm, a + d * 0.4 + l, b - d * 0.4 + l, (0.12, 0.12), (0.12, 0.12), side), shader="KSP/Unlit", collider=False)
    s.add_part(name + "_ore", ORE, lambda bm: taper(bm, a + up * 0.3, b + up * 0.3, (0.9, 0.3), (0.9, 0.3), side, 0.4), mat="Soil", collider=False)
    for t in supports:
        p = a.lerp(b, t)
        for k in (-1, 1):
            s.add_part("%s_leg%d%+d" % (name, int(t * 100), k), HULL_GREY,
                       lambda bm, p=p, k=k: taper(bm, (p.x + side.x * 1.9 * k, p.y + side.y * 1.9 * k, T), p + side * 0.7 * k - up * 0.1, (0.55, 0.55), (0.35, 0.35), side), mat="Hull", collider=False)
        s.add_part("%s_yoke%d" % (name, int(t * 100)), accent, lambda bm, p=p: taper(bm, p - side * (width / 2 + 0.45) - up * 0.3, p + side * (width / 2 + 0.45) - up * 0.3, (0.6, 0.35), (0.6, 0.35), d), mat="Hull", collider=False)


def heap(bm, center, radius, height, seed=1, segments=28, rings=8):
    """a heap of rock: a cone with an uneven face"""
    import random
    r = random.Random(seed)
    prof = []
    for k in range(rings):
        f = k / rings
        prof.append([(radius * (1 - f) * (1 + 0.10 * (r.random() - 0.5) * (1 if k else 0.6)), height * math.sin(math.radians(90 * f ** 0.9)) * (1 + 0.10 * (r.random() - 0.5))) for _ in range(segments)])
    vr = []
    for k, ring in enumerate(prof):
        vr.append([bm.verts.new((center[0] + q * math.cos(2 * math.pi * i / segments), center[1] + q * math.sin(2 * math.pi * i / segments), center[2] + (z if k else 0)))
                   for i, (q, z) in enumerate(ring)])
    top = bm.verts.new((center[0], center[1], center[2] + height))
    for a, b in zip(vr, vr[1:]):
        for i in range(segments):
            j = (i + 1) % segments
            bm.faces.new((a[i], a[j], b[j], b[i]))
    for i in range(segments):
        bm.faces.new((vr[-1][i], vr[-1][(i + 1) % segments], top))


def yard(s, name, frame, x0, x1, y0, y1, cut=1.5, line=YELLOW, lights=True):
    """a paved yard: concrete with a painted border and small lights at its corners"""
    s.add_part(name + "_border", line, lambda bm: slab(bm, rect(frame, x0, x1, y0, y1, cut), 0.12, 0.35), mat="Hull", collider=False)
    s.add_part(name, PAVING, lambda bm: slab(bm, rect(frame, x0 + 0.65, x1 - 0.65, y0 + 0.65, y1 - 0.65, cut), 0.24, 0.3), mat="Concrete", collider=False)
    if lights:
        for i, (x, y) in enumerate(((x0, y0), (x1, y0), (x1, y1), (x0, y1))):
            p = frame(x + (cut * 0.7 if x == x0 else -cut * 0.7), y + (cut * 0.7 if y == y0 else -cut * 0.7))
            s.add_part("%s_lamp%d" % (name, i), LED, lambda bm, p=p: lathe(bm, (p.x, p.y, T), [(0, 0.05), (0.28, 0.05), (0.18, 0.5), (0, 0.5)], 6), shader="KSP/Unlit", collider=False)
