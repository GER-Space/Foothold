"""
Foothold building placeholders: simple shapes on Foothold platforms, one per building in Buildings.cfg, so colonies
can be laid out and tested before the real models exist.

    Foothold_Core_M        hex tower with a glass dome and an antenna (16 cells)
    Foothold_Habitat_M     a large dome and three small ones, joined by tubes (16 cells)
    Foothold_Greenhouse_M  two green vaulted halls and a pump house (16 cells)
    Foothold_Mine_M        headframe, conveyor, hopper and an ore heap (16 cells)
    Foothold_Refinery_M    three tanks, a process hall, pipes and a chimney (16 cells)
    Foothold_Workshop_L    a large hangar with a door facing forward (+z in KK), offices and a gantry crane (25 cells)
    Foothold_Warehouse_M   a long hall with roller doors and stacked containers (16 cells)
    Foothold_Hangar_M      a vaulted hall with a large door to the front, a KK hangar (16 cells)
    Foothold_FuelDepot_M   four upright tanks, two monopropellant tanks and a pump house (16 cells)

The ground is the same as the platforms' (asphalt top, concrete edge, terrain skirt, snap points); each part of a
building has a convex mesh collider.

    python tools/models/buildings.py --mu-addon <folder that contains io_object_mu> [--render] [--only Core,Mine]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402
from foothold_static import box, cylinder, dome, hex_prism, vault  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Matrix, Vector  # noqa: E402
import domekit  # noqa: E402

only = None
if "--only" in sys.argv:
    only = sys.argv[sys.argv.index("--only") + 1].split(",")
    i = sys.argv.index("--only")
    del sys.argv[i:i + 2]
args = fs.parse_args()
fs.shared_textures()

T = fs.TOP
CONCRETE_BAND = 1.0

# colours
WHITE = (0.88, 0.88, 0.86)
LIGHT = (0.75, 0.76, 0.78)
GREY = (0.45, 0.46, 0.48)
DARK = (0.12, 0.12, 0.13)
GLASS = (0.30, 0.50, 0.75)
LIGHTS = (0.65, 0.9, 1.0)          # unlit window bands
WARM = (1.0, 0.82, 0.5)
RED = (0.9, 0.15, 0.1)
LAWN = (0.30, 0.52, 0.22)
GROW = (0.95, 0.45, 0.95)           # grow lights

# domes of the living buildings (domekit): on an M base (apothem 34.6 m, tunnel ports at 37.7 m)
CORE_DOME_RADIUS = 26.0
CORE_DOME_HEIGHT = 17.0


def start(name, size):
    s = fs.Static(name, side=fs.SIZES[size], folder="Buildings")
    s.build_ground()
    s.build_collider()
    s.add_snap_points()
    X, Y = s.mask_grid()
    edge = s.edge_distance(X, Y)
    red = fs.cover(edge, s.px)
    blue = red * fs.cover(CONCRETE_BAND - edge, s.px)
    # the platform of the same size has this mask already (platforms.py): share it, KK loads each texture once
    s.mask_url = "Foothold/Statics/Foothold_Platform_%s_Mask" % size
    s.preview = fs.preview_colors(red, red * 0, blue)
    return s


def core():
    """the colony's heart: a glass dome (domekit) over a plaza with the command tower, offices and a lawn"""
    s = start("Foothold_Core_M", "M")
    floor = domekit.add_dome(s, CORE_DOME_RADIUS, CORE_DOME_HEIGHT)
    s.add_part("lawn", (1, 1, 1), lambda bm: domekit.disc(bm, CORE_DOME_RADIUS - 1.0, T + 0.1, inner=11.0), collider=False, mat="Lawn")
    # command tower: two hex tiers, a glass top with lights and an antenna
    s.add_part("tower1", LIGHT, lambda bm: hex_prism(bm, (0, 0), 7, T, 5), mat="Panels")
    s.add_part("tower1_windows", WHITE, lambda bm: hex_prism(bm, (0, 0), 7.12, T + 1.2, 2.2), collider=False, mat="Windows")
    s.add_part("tower2", WHITE, lambda bm: hex_prism(bm, (0, 0), 5, T + 5, 4), mat="Panels")
    s.add_part("tower_glass", GLASS, lambda bm: hex_prism(bm, (0, 0), 4.2, T + 9, 2.2), collider=False)
    s.add_part("tower_roof", GREY, lambda bm: hex_prism(bm, (0, 0), 4.6, T + 11.2, 0.4), mat="Metal")
    s.add_part("tower_band", LIGHTS, lambda bm: hex_prism(bm, (0, 0), 7.2, T + 3.9, 0.4), shader="KSP/Unlit", collider=False)
    s.add_part("mast", GREY, lambda bm: cylinder(bm, (0, 0, T + 13.5), 0.15, 4, segments=8), collider=False)
    s.add_part("mast_light", RED, lambda bm: box(bm, (0, 0, T + 15.6), (0.4, 0.4, 0.4)), shader="KSP/Unlit", collider=False)
    # three low office blocks between the airlocks, with lit windows
    for i in range(3):
        a = math.radians(120 * i + 90)
        c = (15.5 * math.cos(a), 15.5 * math.sin(a))
        s.add_part("office%d" % i, WHITE, lambda bm, c=c, a=a: box(bm, (c[0], c[1], T + 2.0), (9, 5, 4), rot_z=math.degrees(a) + 90), mat="Panels")
        s.add_part("office%d_windows" % i, WHITE, lambda bm, c=c, a=a: box(bm, (c[0], c[1], T + 2.0), (9.2, 5.2, 2.0), rot_z=math.degrees(a) + 90),
                   collider=False, mat="Windows")
    # lamp posts around the plaza
    for i in range(6):
        a = math.radians(60 * i + 30)
        c = (10.5 * math.cos(a), 10.5 * math.sin(a))
        s.add_part("lamp%d" % i, GREY, lambda bm, c=c: cylinder(bm, (c[0], c[1], T + 2), 0.08, 4, segments=6), collider=False)
        s.add_part("lamp%d_light" % i, WARM, lambda bm, c=c: box(bm, (c[0], c[1], T + 4.1), (0.35, 0.35, 0.2)), shader="KSP/Unlit", collider=False)
    return s


def apartment(s, name, c, angle, size, floors):
    """a block of flats: panel walls, a window band over its floors, a metal roof edge"""
    w, d = size
    h = floors * 2.0 + 0.4
    rot = math.degrees(angle)
    s.add_part(name, WHITE, lambda bm: box(bm, (c[0], c[1], T + h / 2), (w, d, h), rot_z=rot), mat="Panels")
    s.add_part(name + "_windows", WHITE, lambda bm: box(bm, (c[0], c[1], T + (h - 0.4) / 2), (w + 0.2, d + 0.2, h - 0.4), rot_z=rot),
               collider=False, mat="Windows")
    s.add_part(name + "_roof", GREY, lambda bm: box(bm, (c[0], c[1], T + h + 0.15), (w + 0.3, d + 0.3, 0.3), rot_z=rot), collider=False, mat="Metal")


def tree(s, name, c, height, crown):
    s.add_part(name + "_trunk", (0.45, 0.32, 0.2), lambda bm: cylinder(bm, (c[0], c[1], T + height / 2), 0.15, height, segments=6), collider=False)
    s.add_part(name + "_crown", (0.75, 0.95, 0.7), lambda bm: dome(bm, (c[0], c[1], T + height - crown * 0.3), crown, segments=10),
               collider=False, smooth=True, mat="Lawn")


def habitat():
    """homes for 8 colonists: a glass dome over a ring of blocks of flats around a small park"""
    s = start("Foothold_Habitat_M", "M")
    domekit.add_dome(s, CORE_DOME_RADIUS, CORE_DOME_HEIGHT)
    # six blocks of flats, every other one a floor higher, facing the park
    for i in range(6):
        a = math.radians(60 * i + 30)
        c = (15.0 * math.cos(a), 15.0 * math.sin(a))
        apartment(s, "flats%d" % i, c, a + math.pi / 2, (8.0, 5.0), 3 if i % 2 else 2)
    # the park: lawn, paths and trees, lamp posts
    s.add_part("park", (1, 1, 1), lambda bm: domekit.disc(bm, 9.0, T + 0.12), collider=False, mat="Lawn")
    s.add_part("path", (0.85, 0.85, 0.82), lambda bm: domekit.disc(bm, 10.5, T + 0.1, inner=9.0), collider=False, mat="Concrete")
    s.add_part("fountain", (0.9, 0.9, 0.88), lambda bm: cylinder(bm, (0, 0, T + 0.35), 2.2, 0.7, segments=24), mat="Concrete")
    s.add_part("water", (0.25, 0.45, 0.65), lambda bm: domekit.disc(bm, 1.9, T + 0.72, segments=24), collider=False, gloss=0.95)
    for i in range(5):
        a = math.radians(72 * i + 10)
        tree(s, "tree%d" % i, (5.5 * math.cos(a), 5.5 * math.sin(a)), 4.5 + (i % 2), 1.8)
    for i in range(6):
        a = math.radians(60 * i)
        c = (10.0 * math.cos(a), 10.0 * math.sin(a))
        s.add_part("lamp%d" % i, GREY, lambda bm, c=c: cylinder(bm, (c[0], c[1], T + 2), 0.08, 4, segments=6), collider=False)
        s.add_part("lamp%d_light" % i, WARM, lambda bm, c=c: box(bm, (c[0], c[1], T + 4.1), (0.35, 0.35, 0.2)), shader="KSP/Unlit", collider=False)
    return s


def greenhouse():
    """food for 16 colonists: a glass dome over rows of planting beds under grow lights, with a water tank"""
    s = start("Foothold_Greenhouse_M", "M")
    domekit.add_dome(s, CORE_DOME_RADIUS, CORE_DOME_HEIGHT)
    inner = CORE_DOME_RADIUS - 3.0
    crops = [(0.55, 0.85, 0.35), (0.75, 0.85, 0.30), (0.40, 0.75, 0.35), (0.85, 0.80, 0.35)]
    row = 0
    for k in range(-6, 7):
        y = k * 3.4
        if abs(y) < 4.0:
            continue                 # the walk through the middle
        half = math.sqrt(max(0.0, inner ** 2 - y ** 2)) - 1.0
        if half < 3.0:
            continue
        crop = crops[row % len(crops)]
        row += 1
        s.add_part("bed%02d" % row, (0.85, 0.85, 0.85), lambda bm, y=y, half=half: box(bm, (0, y, T + 0.45), (2 * half, 2.0, 0.9)), mat="Concrete")
        s.add_part("crop%02d" % row, crop, lambda bm, y=y, half=half: box(bm, (0, y, T + 1.15), (2 * half - 0.4, 1.6, 0.5)), collider=False, mat="Lawn")
        # grow lights above the bed, on two posts
        s.add_part("light%02d" % row, GROW, lambda bm, y=y, half=half: box(bm, (0, y, T + 3.2), (2 * half - 1.0, 0.3, 0.12)), shader="KSP/Unlit", collider=False)
        for x in (-half + 1.0, half - 1.0):
            s.add_part("post%02d_%d" % (row, x > 0), GREY, lambda bm, x=x, y=y: cylinder(bm, (x, y, T + 1.7), 0.06, 3.0, segments=6), collider=False)
    # the walk, the water tank and the pump house in the middle
    s.add_part("walk", (0.9, 0.9, 0.88), lambda bm: box(bm, (0, 0, T + 0.05), (2 * inner, 4.0, 0.1)), collider=False, mat="Grating")
    s.add_part("tank", WHITE, lambda bm: cylinder(bm, (-4.5, 0, T + 3.0), 1.8, 6.0, segments=20), smooth=True, mat="Metal")
    s.add_part("tank_top", WHITE, lambda bm: dome(bm, (-4.5, 0, T + 6.0), 1.8, segments=20), smooth=True, mat="Metal")
    s.add_part("pumps", LIGHT, lambda bm: box(bm, (3.5, 0, T + 1.5), (4.0, 3.0, 3.0)), mat="Panels")
    s.add_part("pipe", GREY, lambda bm: cylinder(bm, (-0.5, 0, T + 2.2), 0.3, 6.0, segments=10, axis='X'), collider=False, smooth=True, mat="Metal")
    return s


# ---------------------------------------------------------------- industry: steel, sheet metal, concrete

RUST = (0.70, 0.32, 0.14)          # painted steel of the headframe
STEEL = (0.62, 0.64, 0.66)
SHEET = (0.80, 0.78, 0.72)         # corrugated walls
SHEET_BLUE = (0.42, 0.55, 0.70)
ROOF = (0.50, 0.52, 0.55)
GLOW = (1.0, 0.55, 0.15)           # furnace glow


def beam(bm, a, b, width, depth=None):
    """a square beam from a to b (x, y, z)"""
    a, b = Vector(a), Vector(b)
    d = b - a
    m = Matrix.Translation((a + b) / 2) @ Vector((0, 0, 1)).rotation_difference(d.normalized()).to_matrix().to_4x4()
    m = m @ Matrix.Diagonal(Vector((width, depth or width, d.length, 1.0)))
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def gable_roof(bm, center, length, width, z0, rise, rot_z=0.0, overhang=0.4):
    """a pitched roof with its ridge along x (before rot_z), eaves at z0, closed gable ends"""
    cx, cy = center
    c, s_ = math.cos(math.radians(rot_z)), math.sin(math.radians(rot_z))
    L, W = length / 2 + overhang, width / 2 + overhang

    def v(x, y, z):
        return bm.verts.new((cx + x * c - y * s_, cy + x * s_ + y * c, z))
    e1, e2, e3, e4 = v(-L, -W, z0), v(L, -W, z0), v(L, W, z0), v(-L, W, z0)
    r1, r2 = v(-L, 0, z0 + rise), v(L, 0, z0 + rise)
    bm.faces.new((e1, e2, r2, r1))
    bm.faces.new((e3, e4, r1, r2))
    bm.faces.new((e2, e3, r2))
    bm.faces.new((e4, e1, r1))
    bm.faces.new((e1, e4, e3, e2))


def shed(s, name, c, size, rot=0.0, wall=SHEET, roof_rise=2.0, door=None, door_open=0.0):
    """an industrial shed: corrugated walls, a pitched metal roof, a concrete plinth; door: (width, height) on its +x end,
    a roller door raised by door_open (0..1) of its height"""
    w, d, h = size
    s.add_part(name + "_plinth", (0.85, 0.85, 0.82), lambda bm: box(bm, (c[0], c[1], T + 0.25), (w + 0.6, d + 0.6, 0.5), rot_z=rot), mat="Concrete")
    s.add_part(name, wall, lambda bm: box(bm, (c[0], c[1], T + 0.5 + h / 2), (w, d, h), rot_z=rot), mat="Corrugated")
    s.add_part(name + "_roof", ROOF, lambda bm: gable_roof(bm, c, w, d, T + 0.5 + h, roof_rise, rot_z=rot), mat="Metal")
    if door:
        dw, dh = door
        cr, sr = math.cos(math.radians(rot)), math.sin(math.radians(rot))
        x = w / 2 + 0.08
        dc = (c[0] + x * cr, c[1] + x * sr)
        shut = dh * (1.0 - door_open)
        s.add_part(name + "_door", (0.35, 0.36, 0.38), lambda bm: box(bm, (dc[0], dc[1], T + 0.5 + dh - shut / 2), (0.15, dw, shut), rot_z=rot), collider=False, mat="Corrugated")
        x2 = w / 2 + 0.2
        for side in (-1, 1):
            pc = (c[0] + x2 * cr - side * (dw / 2 + 0.35) * sr, c[1] + x2 * sr + side * (dw / 2 + 0.35) * cr)
            s.add_part(name + "_jamb%+d" % side, (1, 1, 1), lambda bm, pc=pc: box(bm, (pc[0], pc[1], T + 0.5 + dh / 2), (0.4, 0.7, dh), rot_z=rot), collider=False, mat="Hazard")
        lc = (c[0] + x2 * cr, c[1] + x2 * sr)
        s.add_part(name + "_lintel", (1, 1, 1), lambda bm: box(bm, (lc[0], lc[1], T + 0.5 + dh + 0.35), (0.4, dw + 1.4, 0.7), rot_z=rot), collider=False, mat="Hazard")


def gallery(s, name, a, b, trestles=(0.35, 0.7)):
    """a covered conveyor: a sheet-metal gallery from a to b on steel trestles"""
    s.add_part(name, SHEET, lambda bm: beam(bm, a, b, 2.0, 2.2), mat="Corrugated")
    s.add_part(name + "_roof", ROOF, lambda bm: beam(bm, (a[0], a[1], a[2] + 1.2), (b[0], b[1], b[2] + 1.2), 2.4, 0.2), collider=False, mat="Metal")
    for t in trestles:
        p = tuple(a[j] + (b[j] - a[j]) * t for j in range(3))
        for u in (-0.8, 0.8):
            d = Vector(b[:2]) - Vector(a[:2])
            n = Vector((-d.y, d.x)).normalized() * u
            s.add_part("%s_trestle%d%+d" % (name, int(t * 100), int(u * 10)), RUST,
                       lambda bm, p=p, n=n: beam(bm, (p[0] + n.x, p[1] + n.y, T), (p[0] + n.x, p[1] + n.y, p[2] - 1.1), 0.35), collider=False, mat="Metal")


def open_belt(s, name, a, b, trestles=(0.3, 0.62)):
    """an open belt conveyor from a up to b: a steel frame, the dark belt with ore on it, trestles to the ground"""
    up = 0.3
    s.add_part(name + "_frame", RUST, lambda bm: beam(bm, a, b, 1.6, 0.45), mat="Metal")
    s.add_part(name, DARK, lambda bm: beam(bm, (a[0], a[1], a[2] + up), (b[0], b[1], b[2] + up), 1.2, 0.08), collider=False)
    s.add_part(name + "_ore", (0.62, 0.52, 0.44), lambda bm: beam(bm, (a[0], a[1], a[2] + up + 0.1), (b[0], b[1], b[2] + up + 0.1), 0.7, 0.12), collider=False, mat="Soil")
    d = Vector(b[:2]) - Vector(a[:2])
    n = Vector((-d.y, d.x)).normalized()
    for t in trestles:
        p = tuple(a[j] + (b[j] - a[j]) * t for j in range(3))
        if p[2] - T < 1.2:
            continue
        for side in (-0.7, 0.7):
            q = (p[0] + n.x * side, p[1] + n.y * side)
            s.add_part("%s_trestle%d%+d" % (name, int(t * 100), int(side * 10)), RUST,
                       lambda bm, q=q, p=p: beam(bm, (q[0], q[1], T), (q[0], q[1], p[2] - 0.2), 0.3), collider=False, mat="Metal")


def ramp(bm, x0, x1, y, width, height):
    """a wedge along x: on the ground at x0, height at x1 (a truck ramp)"""
    w = width / 2
    v = [bm.verts.new(p) for p in ((x0, y - w, T), (x1, y - w, T), (x1, y + w, T), (x0, y + w, T),
                                    (x1, y - w, T + height), (x1, y + w, T + height))]
    bm.faces.new((v[0], v[3], v[2], v[1]))          # bottom
    bm.faces.new((v[0], v[1], v[4]))                 # sides
    bm.faces.new((v[3], v[5], v[2]))
    bm.faces.new((v[1], v[2], v[5], v[4]))           # the high end
    bm.faces.new((v[0], v[4], v[5], v[3]))           # the slope


def floodlight(s, name, c, height=9.0):
    s.add_part(name, STEEL, lambda bm: cylinder(bm, (c[0], c[1], T + height / 2), 0.15, height, segments=8), collider=False, mat="Metal")
    s.add_part(name + "_lamp", WARM, lambda bm: box(bm, (c[0], c[1], T + height + 0.2), (1.0, 0.5, 0.4)), shader="KSP/Unlit", collider=False)


def mine():
    """ore from below: a steel headframe over the shaft with its winder house, a conveyor up to the ore bin over the
    truck bay, the spoil heap and a site office"""
    s = start("Foothold_Mine_M", "M")
    # the shaft collar: a concrete block with a hazard rim around the dark opening
    sx, sy = -8.0, 4.0
    s.add_part("collar", (0.85, 0.85, 0.82), lambda bm: box(bm, (sx, sy, T + 0.4), (9, 9, 0.8)), mat="Concrete")
    s.add_part("collar_rim", (1, 1, 1), lambda bm: box(bm, (sx, sy, T + 0.85), (9.2, 9.2, 0.12)), collider=False, mat="Hazard")
    s.add_part("shaft", DARK, lambda bm: box(bm, (sx, sy, T + 0.86), (4.2, 4.2, 0.14)), collider=False)
    # headframe: four legs leaning in, cross bracing, a platform and two sheave wheels
    top = 22.0
    base, head = 3.6, 1.6
    corners = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    legs = [((sx + base * u, sy + base * v, T + 0.8), (sx + head * u, sy + head * v, T + top)) for u, v in corners]
    for i, (a, b) in enumerate(legs):
        s.add_part("leg%d" % i, RUST, lambda bm, a=a, b=b: beam(bm, a, b, 0.6), mat="Metal")
    levels = [0.8 + (top - 0.8) * k / 5 for k in range(6)]

    def at(i, z):
        (a, b) = legs[i]
        t = (T + z - a[2]) / (b[2] - a[2])
        return tuple(a[j] + (b[j] - a[j]) * t for j in range(3))
    for k in range(1, 6):
        for i in range(4):
            j = (i + 1) % 4
            s.add_part("ring%d_%d" % (k, i), RUST, lambda bm, i=i, j=j, k=k: beam(bm, at(i, levels[k]), at(j, levels[k]), 0.3), collider=False, mat="Metal")
            s.add_part("brace%d_%d" % (k, i), RUST, lambda bm, i=i, j=j, k=k: beam(bm, at(i, levels[k - 1]), at(j, levels[k]), 0.22), collider=False, mat="Metal")
    s.add_part("deck", STEEL, lambda bm: box(bm, (sx, sy, T + top + 0.15), (head * 2 + 2.0, head * 2 + 2.0, 0.3)), mat="Grating")
    # two sheave wheels side by side, turned towards the winder house (their ropes run along y): each rope comes up
    # from the winder's drum, over its wheel and straight down the shaft to the cage
    wx, wy = -8.0, -19.0
    wheel, wz = 2.0, T + top + 2.4
    for k, u in enumerate((-1.0, 1.0)):
        cx, cy = sx + u, sy - wheel + 0.6         # the wheel's front edge is over the middle of the shaft
        s.add_part("sheave%d" % k, STEEL, lambda bm, cx=cx, cy=cy: cylinder(bm, (cx, cy, wz), wheel, 0.3, segments=24, axis='X'), collider=False, smooth=True, mat="Metal")
        s.add_part("sheave%d_hub" % k, DARK, lambda bm, cx=cx, cy=cy: cylinder(bm, (cx, cy, wz), 0.4, 0.5, segments=10, axis='X'), collider=False)
        s.add_part("hoist%d" % k, DARK, lambda bm, cx=cx, cy=cy: beam(bm, (cx, cy + wheel, wz), (cx, cy + wheel, T + 9.0), 0.08), collider=False)
        s.add_part("rope%d" % k, DARK, lambda bm, cx=cx, cy=cy: beam(bm, (cx, cy - 0.9, wz + 1.78), (wx + 0.6 * (cx - sx), wy + 4.3, T + 4.6), 0.08), collider=False)
    s.add_part("cage", (0.55, 0.57, 0.6), lambda bm: box(bm, (sx, sy + 0.6, T + 7.5), (3.0, 1.6, 3.0)), collider=False, mat="Grating")
    # the winder house behind the headframe, its rope drum showing at the wall facing the wheels
    shed(s, "winder", (wx, wy), (11, 8, 6), rot=90, wall=SHEET_BLUE, roof_rise=1.5)
    s.add_part("winder_drum", DARK, lambda bm: cylinder(bm, (wx, wy + 4.3, T + 4.6), 0.9, 2.6, segments=16, axis='X'), collider=False)
    for u in (-1, 1):
        s.add_part("strut%+d" % u, RUST, lambda bm, u=u: beam(bm, (sx + 3.0 * u, sy - 12.0, T + 0.5), (sx + head * u, sy - head, T + top * 0.8), 0.5), mat="Metal")
    # the ore bunker: an open steel box on four legs, ore heaped in it, a hopper below it over the truck bay
    bx, by = 13.0, 9.0
    floor, wall, half = 9.0, 4.0, 4.0
    for u, v in corners:
        s.add_part("binleg%+d%+d" % (u, v), RUST, lambda bm, u=u, v=v: beam(bm, (bx + 3.6 * u, by + 3.6 * v, T), (bx + 3.6 * u, by + 3.6 * v, T + floor + 0.5), 0.45), mat="Metal")
    for k, (dx, dy, w, d) in enumerate(((half, 0, 0.3, 2 * half), (-half, 0, 0.3, 2 * half), (0, half, 2 * half, 0.3), (0, -half, 2 * half, 0.3))):
        s.add_part("binwall%d" % k, SHEET, lambda bm, dx=dx, dy=dy, w=w, d=d: box(bm, (bx + dx, by + dy, T + floor + wall / 2), (w, d, wall)), mat="Corrugated")
        s.add_part("binrim%d" % k, RUST, lambda bm, dx=dx, dy=dy, w=w, d=d: box(bm, (bx + dx, by + dy, T + floor + wall + 0.1), (w + 0.2 if w < 1 else w + 0.5, d + 0.2 if d < 1 else d + 0.5, 0.2)), collider=False, mat="Metal")
    s.add_part("binfloor", STEEL, lambda bm: box(bm, (bx, by, T + floor), (2 * half, 2 * half, 0.3)), mat="Metal")
    s.add_part("ore_fill", (0.62, 0.52, 0.44), lambda bm: box(bm, (bx, by, T + floor + 1.4), (2 * half - 0.4, 2 * half - 0.4, 2.6)), collider=False, mat="Soil")
    s.add_part("ore_mound", (0.62, 0.52, 0.44), lambda bm: cylinder(bm, (bx - 0.8, by - 0.4, T + floor + 3.3), 3.2, 1.4, segments=16, radius2=0.4), collider=False, smooth=True, mat="Soil")
    s.add_part("funnel", STEEL, lambda bm: cylinder(bm, (bx, by, T + floor - 1.25), 0.7, 2.5, segments=4, rot_z=45, radius2=half * 1.41), mat="Metal")
    # the belt: open, climbing from the tipple at the headframe to the bunker's rim, on trestles; ore on the belt
    a, b = (sx + 3.6, sy + 1.0, T + 6.0), (bx - half + 1.2, by - 0.6, T + floor + wall + 1.0)
    s.add_part("belt_frame", RUST, lambda bm: beam(bm, a, b, 1.6, 0.45), mat="Metal")
    up = (0.0, 0.0, 0.3)
    s.add_part("belt", DARK, lambda bm: beam(bm, tuple(a[j] + up[j] for j in range(3)), tuple(b[j] + up[j] for j in range(3)), 1.2, 0.08), collider=False)
    s.add_part("belt_ore", (0.62, 0.52, 0.44), lambda bm: beam(bm, tuple(a[j] + up[j] + (0.1 if j == 2 else 0) for j in range(3)), tuple(b[j] + up[j] + (0.1 if j == 2 else 0) for j in range(3)), 0.7, 0.12), collider=False, mat="Soil")
    for t in (0.3, 0.62):
        p = tuple(a[j] + (b[j] - a[j]) * t for j in range(3))
        for side in (-0.7, 0.7):
            s.add_part("trestle%d%+d" % (int(t * 100), int(side * 10)), RUST, lambda bm, p=p, side=side: beam(bm, (p[0] - side * 0.1, p[1] + side, T), (p[0], p[1] + side, p[2] - 0.2), 0.3), collider=False, mat="Metal")
    s.add_part("drive", SHEET_BLUE, lambda bm: box(bm, (b[0] + 0.6, b[1], b[2] + 0.2), (1.6, 2.2, 1.4)), collider=False, mat="Corrugated")
    s.add_part("tipple", STEEL, lambda bm: beam(bm, (sx + 1.2, sy + 1.0, T + 8.0), (a[0] + 0.4, a[1], a[2] + 0.8), 1.4, 0.5), collider=False, mat="Metal")
    s.add_part("bay", (1, 1, 1), lambda bm: box(bm, (bx, by, T + 0.03), (8.0, 8.0, 0.06)), collider=False, mat="Hazard")
    s.add_part("bay_inner", (0.3, 0.3, 0.32), lambda bm: box(bm, (bx, by, T + 0.05), (6.4, 6.4, 0.06)), collider=False, mat="Concrete")
    # the spoil heap and the site office with its windows
    s.add_part("heap", (0.75, 0.62, 0.50), lambda bm: cylinder(bm, (12.0, -12.0, T + 2.2), 8.0, 4.4, segments=20, radius2=1.0), smooth=True, mat="Soil")
    s.add_part("office", WHITE, lambda bm: box(bm, (-21.0, 12.0, T + 1.6), (7.0, 4.5, 3.2)), mat="Panels")
    s.add_part("office_windows", WHITE, lambda bm: box(bm, (-21.0, 12.0, T + 1.9), (7.2, 4.7, 1.2)), collider=False, mat="Windows")
    s.add_part("office_roof", ROOF, lambda bm: box(bm, (-21.0, 12.0, T + 3.35), (7.4, 4.9, 0.3)), collider=False, mat="Metal")
    floodlight(s, "mast1", (2.0, 16.0))
    floodlight(s, "mast2", (-20.0, -6.0))
    return s


def refinery():
    """ore into metal and fuel: the smelting hall with its furnace stack, the product tank farm with a catwalk, a
    pipe rack between them, and the ore bunker that trucks fill from a ramp, with a belt up into the hall"""
    s = start("Foothold_Refinery_M", "M")
    # the smelting hall, its door glowing from the furnace
    hx, hy = 6.0, 4.0
    shed(s, "hall", (hx, hy), (24, 13, 9), wall=SHEET, roof_rise=3.0, door=(6.0, 6.0), door_open=0.6)
    s.add_part("furnace_glow", GLOW, lambda bm: box(bm, (hx + 12.04, hy, T + 0.5 + 1.8), (0.06, 6.0, 3.6)), shader="KSP/Unlit", collider=False)
    for k, x in enumerate((-6.0, 0.0, 6.0)):
        s.add_part("vent%d" % k, ROOF, lambda bm, x=x: box(bm, (hx + x, hy, T + 13.0), (2.5, 2.0, 1.2)), collider=False, mat="Metal")
    s.add_part("windows", WHITE, lambda bm: box(bm, (hx, hy, T + 7.5), (22.0, 13.1, 1.0)), collider=False, mat="Windows")
    # the furnace stack beside the hall
    cx, cy = 12.0, 15.5
    s.add_part("stack_base", (0.85, 0.85, 0.82), lambda bm: box(bm, (cx, cy, T + 1.5), (4.0, 4.0, 3.0)), mat="Concrete")
    s.add_part("stack", STEEL, lambda bm: cylinder(bm, (cx, cy, T + 15.0), 1.3, 24.0, segments=20, radius2=1.0), smooth=True, mat="Metal")
    for k, z in enumerate((20.0, 24.0)):
        s.add_part("stack_band%d" % k, (1, 1, 1), lambda bm, z=z: cylinder(bm, (cx, cy, T + z), 1.25, 1.2, segments=20, caps=False), collider=False, smooth=True, mat="Hazard")
    s.add_part("stack_light", RED, lambda bm: box(bm, (cx, cy, T + 27.3), (0.5, 0.5, 0.4)), shader="KSP/Unlit", collider=False)
    # the flue from the hall into the stack: level, from inside the hall's wall to the stack's middle, a collar at the stack
    s.add_part("duct", STEEL, lambda bm: beam(bm, (cx, hy + 5.5, T + 8.0), (cx, cy, T + 8.0), 1.4), mat="Metal")
    s.add_part("duct_collar", STEEL, lambda bm: beam(bm, (cx, cy - 1.6, T + 8.0), (cx, cy - 1.0, T + 8.0), 1.9), collider=False, mat="Metal")
    s.add_part("duct_flange", STEEL, lambda bm: beam(bm, (cx, hy + 6.5, T + 8.0), (cx, hy + 7.0, T + 8.0), 1.9), collider=False, mat="Metal")
    # the tank farm: metals, fuel, oxidizer, with a catwalk over the tops
    tanks = [(-17.0, -12.0), (-17.0, -2.0), (-17.0, 8.0)]
    for k, (x, y) in enumerate(tanks):
        s.add_part("tank%d" % k, WHITE, lambda bm, x=x, y=y: cylinder(bm, (x, y, T + 5.5), 4.0, 11.0, segments=28), smooth=True, mat="Metal")
        s.add_part("tank%d_top" % k, WHITE, lambda bm, x=x, y=y: dome(bm, (x, y, T + 11.0), 4.0, segments=28), smooth=True, mat="Metal")
        s.add_part("tank%d_band" % k, (1, 1, 1), lambda bm, x=x, y=y: cylinder(bm, (x, y, T + 1.0), 4.05, 0.8, segments=28, caps=False), collider=False, smooth=True, mat="Hazard")
    s.add_part("catwalk", STEEL, lambda bm: box(bm, (-17.0, -2.0, T + 14.6), (1.4, 22.0, 0.2)), collider=False, mat="Grating")
    for side in (-0.7, 0.7):
        s.add_part("rail%+.1f" % side, STEEL, lambda bm, side=side: box(bm, (-17.0 + side, -2.0, T + 15.6), (0.08, 22.0, 0.08)), collider=False, mat="Metal")
    s.add_part("ladder_cage", STEEL, lambda bm: box(bm, (-12.6, -12.0, T + 7.3), (0.8, 0.8, 14.6)), collider=False, mat="Grating")
    # the pipe rack from the tanks to the hall, on the north side (the belt comes in from the south): portal frames
    # and three pipes from the last tank into the hall's west wall
    for k, x in enumerate((-12.0, -8.5)):
        for y in (5.6, 9.4):
            s.add_part("rackpost%d%+d" % (k, int(y)), RUST, lambda bm, x=x, y=y: beam(bm, (x, y, T), (x, y, T + 5.0), 0.35), collider=False, mat="Metal")
        s.add_part("rackbeam%d" % k, RUST, lambda bm, x=x: beam(bm, (x, 5.6, T + 5.0), (x, 9.4, T + 5.0), 0.35), collider=False, mat="Metal")
    for k, y in enumerate((6.4, 7.5, 8.6)):
        s.add_part("pipe%d" % k, (STEEL, WHITE, (0.85, 0.75, 0.25))[k], lambda bm, y=y: cylinder(bm, (-9.5, y, T + 5.5), 0.35, 8.0, segments=12, axis='X'), collider=False, smooth=True, mat="Metal")
    # the ore bunker: open concrete walls with ore in it, filled by trucks from a ramp at its east end
    bx, by, bl, bw, bh = 5.0, -19.0, 14.0, 9.0, 3.5
    for k, (dx, dy, w, d) in enumerate(((bl / 2, 0, 0.6, bw), (-bl / 2, 0, 0.6, bw), (0, bw / 2, bl, 0.6), (0, -bw / 2, bl, 0.6))):
        s.add_part("bunkerwall%d" % k, (0.85, 0.85, 0.82), lambda bm, dx=dx, dy=dy, w=w, d=d: box(bm, (bx + dx, by + dy, T + bh / 2), (w, d, bh)), mat="Concrete")
    s.add_part("bunker_ore", (0.62, 0.52, 0.44), lambda bm: box(bm, (bx, by, T + 1.25), (bl - 0.6, bw - 0.6, 2.5)), collider=False, mat="Soil")
    for k, (x, y, r) in enumerate(((bx + 3.0, by + 0.5, 3.4), (bx - 2.5, by - 1.0, 2.8))):
        s.add_part("bunker_mound%d" % k, (0.62, 0.52, 0.44), lambda bm, x=x, y=y, r=r: cylinder(bm, (x, y, T + 2.5 + r * 0.22), r, r * 0.44, segments=14, radius2=0.5), collider=False, smooth=True, mat="Soil")
    rx0, rx1, rw = bx + bl / 2 + 15.0, bx + bl / 2 + 0.3, 6.0
    s.add_part("ramp", (0.85, 0.85, 0.82), lambda bm: ramp(bm, rx0, rx1, by, rw, bh), mat="Concrete")
    for side in (-1, 1):
        s.add_part("ramp_curb%+d" % side, (1, 1, 1), lambda bm, side=side: beam(bm, (rx0, by + side * (rw / 2 - 0.2), T + 0.2), (rx1, by + side * (rw / 2 - 0.2), T + bh + 0.2), 0.4, 0.4), collider=False, mat="Hazard")
    s.add_part("ramp_stop", (1, 1, 1), lambda bm: box(bm, (rx1 + 0.8, by, T + bh + 0.3), (0.5, rw - 0.8, 0.6)), mat="Hazard")
    # the belt from a feeder at the bunker's north wall up into the hall's south wall, under an intake hood
    fx = 2.0
    s.add_part("feeder", SHEET_BLUE, lambda bm: box(bm, (fx, by + bw / 2 + 0.9, T + 1.0), (2.4, 1.8, 2.0)), mat="Corrugated")
    open_belt(s, "belt", (fx, by + bw / 2 + 1.6, T + 1.6), (fx, hy - 6.2, T + 8.0), trestles=(0.4, 0.75))
    s.add_part("intake", SHEET_BLUE, lambda bm: box(bm, (fx, hy - 7.0, T + 8.6), (2.6, 1.4, 2.4)), collider=False, mat="Corrugated")
    s.add_part("apron", (1, 1, 1), lambda bm: box(bm, (hx + 15.0, hy, T + 0.03), (5.0, 9.0, 0.06)), collider=False, mat="Hazard")
    s.add_part("apron_inner", (0.5, 0.5, 0.52), lambda bm: box(bm, (hx + 15.0, hy, T + 0.05), (4.0, 7.6, 0.06)), collider=False, mat="Concrete")
    floodlight(s, "mast1", (-8.0, 16.0))
    floodlight(s, "mast2", (20.0, -10.0))
    return s


def workshop():
    s = start("Foothold_Workshop_L", "L")
    s.add_part("hangar", LIGHT, lambda bm: vault(bm, (0, -8, T), 13, 40, axis='Y', segments=24), smooth=True)
    s.add_part("door", (0.95, 0.75, 0.10), lambda bm: box(bm, (0, 12.1, T + 6), (14, 0.4, 12)), collider=False)
    s.add_part("door_frame", GREY, lambda bm: box(bm, (0, 12.0, T + 12.6), (16, 0.6, 1.2)), collider=False)
    s.add_part("offices", GREY, lambda bm: box(bm, (19, -6, T + 3), (9, 18, 6)))
    s.add_part("windows", LIGHTS, lambda bm: box(bm, (14.45, -6, T + 4), (0.1, 15, 0.8)), shader="KSP/Unlit", collider=False)
    for x in (-11, 11):
        s.add_part("post%+d" % x, (0.95, 0.75, 0.10), lambda bm, x=x: box(bm, (x, 28, T + 8), (1, 1, 16)))
    s.add_part("beam", (0.95, 0.75, 0.10), lambda bm: box(bm, (0, 28, T + 16.5), (24, 1.4, 1.4)))
    s.add_part("hoist", GREY, lambda bm: box(bm, (3, 28, T + 15.3), (2, 2, 1)), collider=False)
    return s


def warehouse():
    s = start("Foothold_Warehouse_M", "M")
    s.add_part("hall", (0.45, 0.55, 0.70), lambda bm: box(bm, (0, -4, T + 4), (28, 14, 8)))
    s.add_part("roof", GREY, lambda bm: box(bm, (0, -4, T + 8.2), (28.6, 14.6, 0.4)))
    for i, x in enumerate((-9, 0, 9)):
        s.add_part("door%d" % i, DARK, lambda bm, x=x: box(bm, (x, 3.1, T + 2.5), (5, 0.3, 5)), collider=False)
    containers = [((0.2, 0.35, 0.7), (-8, 11, 1.3)), ((0.75, 0.2, 0.15), (-1.5, 11, 1.3)), ((0.3, 0.55, 0.3), (5, 11, 1.3)),
                  ((0.75, 0.2, 0.15), (-4.75, 11, 3.9)), ((0.2, 0.35, 0.7), (1.75, 11, 3.9))]
    for i, (color, (x, y, z)) in enumerate(containers):
        s.add_part("container%d" % i, color, lambda bm, x=x, y=y, z=z: box(bm, (x, y, T + z), (6.1, 2.5, 2.6)))
    return s


def hangar():
    # a vaulted hall open to the front (+y): vessels roll in; the KK hangar facility stores them
    s = start("Foothold_Hangar_M", "M")
    s.add_part("hall", LIGHT, lambda bm: vault(bm, (0, -2, T), 10, 22, axis='Y', segments=24), smooth=True)
    s.add_part("door", (0.95, 0.75, 0.10), lambda bm: box(bm, (0, 9.1, T + 4.5), (12, 0.4, 9)), collider=False)
    s.add_part("door_frame", GREY, lambda bm: box(bm, (0, 9.0, T + 9.6), (14, 0.6, 1.0)), collider=False)
    s.add_part("apron_light", LIGHTS, lambda bm: box(bm, (0, 9.3, T + 10.4), (6, 0.2, 0.3)), shader="KSP/Unlit", collider=False)
    return s


def fueldepot():
    s = start("Foothold_FuelDepot_M", "M")
    # four upright tanks (liquid fuel, oxidizer) and two lying ones (monopropellant), a pump house and pipes
    for i, (x, y) in enumerate(((-8, -7), (-8, 7), (1, -7), (1, 7))):
        s.add_part("tank%d" % i, WHITE, lambda bm, x=x, y=y: cylinder(bm, (x, y, T + 6), 3.6, 12, segments=24), smooth=True)
        s.add_part("tanktop%d" % i, WHITE, lambda bm, x=x, y=y: dome(bm, (x, y, T + 12), 3.6), smooth=True)
        s.add_part("band%d" % i, (0.85, 0.2, 0.15) if i % 2 else (0.2, 0.35, 0.75), lambda bm, x=x, y=y: cylinder(bm, (x, y, T + 9), 3.65, 1.2, segments=24), collider=False, smooth=True)
    for i, y in enumerate((-4, 4)):
        s.add_part("mono%d" % i, (0.95, 0.75, 0.10), lambda bm, y=y: cylinder(bm, (11, y, T + 2.4), 1.8, 8, segments=20, axis='X'), smooth=True)
    s.add_part("pumps", GREY, lambda bm: box(bm, (-3.5, 0, T + 2), (5, 4, 4)))
    s.add_part("pipe", GREY, lambda bm: cylinder(bm, (-3.5, 0, T + 0.6), 0.4, 18, segments=10, axis='Y'), collider=False, smooth=True)
    return s


# the buildings with their real model (the others are still placeholders)
REAL = {"Core", "Habitat", "Greenhouse", "Mine", "Refinery"}

BUILDINGS = [
    ("Core", core, "Colony Core", "The colony's heart: a glass dome over a plaza with the command tower and offices, with an airlock at every spot a tunnel can dock."),
    ("Habitat", habitat, "Habitat", "Homes for colonists: a glass dome over blocks of flats around a small park, with an airlock at every spot a tunnel can dock."),
    ("Greenhouse", greenhouse, "Greenhouse", "Food for the colony: a glass dome over planting beds under grow lights, with a water tank, and an airlock at every spot a tunnel can dock."),
    ("Mine", mine, "Mine", "Ore from below: a steel headframe over the shaft with its winder house, an open belt up to the open ore bunker over the truck bay, the spoil heap and a site office."),
    ("Refinery", refinery, "Refinery", "Ore into metal and fuel: the smelting hall with its glowing furnace door and stack, a tank farm with a catwalk, a pipe rack, and an ore bunker filled from a truck ramp with a belt up into the hall."),
    ("Workshop", workshop, "Construction Workshop", "A placeholder construction workshop: a large hangar, offices and a gantry crane."),
    ("Warehouse", warehouse, "Warehouse", "A placeholder warehouse: a long hall with roller doors and stacked containers."),
    ("Hangar", hangar, "Hangar", "A placeholder hangar: a vaulted hall with a large door; a KK hangar that stores vessels."),
    ("FuelDepot", fueldepot, "Fuel Depot", "A placeholder fuel depot: four upright tanks, two monopropellant tanks and a pump house."),
]

for key, make, title, description in BUILDINGS:
    if only and key not in only:
        continue
    s = make()
    real = key in REAL
    s.finish(title="Foothold %s%s" % (title, "" if real else " (placeholder)"), description=description + " On a six-sided platform with a sloped skirt.")
    if args.render:
        d = s.half
        shots = [("building_%s" % key.lower(), (d * 1.25, -d * 1.15, d * 0.8), (0, 0, 3))]
        if real:
            shots.append(("building_%s_close" % key.lower(), (d * 0.75, -d * 0.55, d * 0.22), (0, 0, 5)))
        s.render(shots)
