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
    s.add_part("lawn", (1, 1, 1), lambda bm: domekit.disc(bm, CORE_DOME_RADIUS - 1.0, T + 0.05, inner=11.0), collider=False, mat="Lawn")
    # command tower: two hex tiers, a glass top with lights and an antenna
    s.add_part("tower1", LIGHT, lambda bm: hex_prism(bm, (0, 0), 7, T, 5), mat="Panels")
    s.add_part("tower1_windows", WHITE, lambda bm: hex_prism(bm, (0, 0), 7.05, T + 1.2, 2.2), collider=False, mat="Windows")
    s.add_part("tower2", WHITE, lambda bm: hex_prism(bm, (0, 0), 5, T + 5, 4), mat="Panels")
    s.add_part("tower_glass", GLASS, lambda bm: hex_prism(bm, (0, 0), 4.2, T + 9, 2.2), collider=False)
    s.add_part("tower_roof", GREY, lambda bm: hex_prism(bm, (0, 0), 4.6, T + 11.2, 0.4), mat="Metal")
    s.add_part("tower_band", LIGHTS, lambda bm: hex_prism(bm, (0, 0), 7.05, T + 3.0, 0.5), shader="KSP/Unlit", collider=False)
    s.add_part("mast", GREY, lambda bm: cylinder(bm, (0, 0, T + 13.5), 0.15, 4, segments=8), collider=False)
    s.add_part("mast_light", RED, lambda bm: box(bm, (0, 0, T + 15.6), (0.4, 0.4, 0.4)), shader="KSP/Unlit", collider=False)
    # three low office blocks between the airlocks, with lit windows
    for i in range(3):
        a = math.radians(120 * i + 90)
        c = (15.5 * math.cos(a), 15.5 * math.sin(a))
        s.add_part("office%d" % i, WHITE, lambda bm, c=c, a=a: box(bm, (c[0], c[1], T + 2.0), (9, 5, 4), rot_z=math.degrees(a) + 90), mat="Panels")
        s.add_part("office%d_windows" % i, WHITE, lambda bm, c=c, a=a: box(bm, (c[0], c[1], T + 2.0), (9.05, 5.05, 2.0), rot_z=math.degrees(a) + 90),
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
    s.add_part(name + "_windows", WHITE, lambda bm: box(bm, (c[0], c[1], T + (h - 0.4) / 2), (w + 0.05, d + 0.05, h - 0.4), rot_z=rot),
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
    s.add_part("park", (1, 1, 1), lambda bm: domekit.disc(bm, 9.0, T + 0.05), collider=False, mat="Lawn")
    s.add_part("path", (0.85, 0.85, 0.82), lambda bm: domekit.disc(bm, 10.5, T + 0.04, inner=9.0), collider=False, mat="Concrete")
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


def mine():
    s = start("Foothold_Mine_M", "M")
    hx, hy = -8.0, 0.0
    for dx in (-2.5, 2.5):
        for dy in (-2.5, 2.5):
            s.add_part("leg%+d%+d" % (dx, dy), (0.75, 0.40, 0.15), lambda bm, dx=dx, dy=dy: box(bm, (hx + dx, hy + dy, T + 7), (0.6, 0.6, 14)))
    s.add_part("housing", (0.75, 0.40, 0.15), lambda bm: box(bm, (hx, hy, T + 15.5), (7, 7, 3)))
    s.add_part("wheel", GREY, lambda bm: cylinder(bm, (hx, hy + 3.8, T + 15.5), 2.0, 0.4, segments=20, axis='Y'), smooth=True)
    s.add_part("shaft", DARK, lambda bm: box(bm, (hx, hy, T + 1.5), (3.5, 3.5, 3)), collider=False)
    s.add_part("conveyor", GREY, lambda bm: box(bm, (-1.0, -3.0, T + 11.8), (16, 1.4, 0.6), rot_z=-23.2, tilt=("Y", 18)))
    for dx in (-2, 2):
        for dy in (-2, 2):
            s.add_part("hleg%+d%+d" % (dx, dy), GREY, lambda bm, dx=dx, dy=dy: box(bm, (6 + dx, -6 + dy, T + 3), (0.4, 0.4, 6)))
    s.add_part("hopper", (0.75, 0.40, 0.15), lambda bm: box(bm, (6, -6, T + 7.5), (6, 6, 3)))
    s.add_part("funnel", (0.75, 0.40, 0.15), lambda bm: cylinder(bm, (6, -6, T + 5), 3.0, 2, segments=4, rot_z=45, radius2=0.8))
    s.add_part("ore", (0.42, 0.34, 0.27), lambda bm: cylinder(bm, (8, 9, T + 1.6), 6, 3.2, segments=20, radius2=0.5), smooth=True)
    return s


def refinery():
    s = start("Foothold_Refinery_M", "M")
    for i, y in enumerate((-7.5, 0.0, 7.5)):
        s.add_part("tank%d" % i, WHITE, lambda bm, y=y: cylinder(bm, (-10, y, T + 5), 3, 10, segments=24), smooth=True)
        s.add_part("tanktop%d" % i, WHITE, lambda bm, y=y: dome(bm, (-10, y, T + 10), 3), smooth=True)
        s.add_part("pipe%d" % i, GREY, lambda bm, y=y: cylinder(bm, (-3.5, y * 0.5, T + 4), 0.4, 10, segments=10, axis='X', rot_z=math.degrees(math.atan2(-y * 0.5, 10))), collider=False, smooth=True)
    s.add_part("hall", (0.85, 0.55, 0.20), lambda bm: box(bm, (7, 0, T + 3.5), (14, 11, 7)))
    s.add_part("roof", GREY, lambda bm: box(bm, (7, 0, T + 7.2), (14.4, 11.4, 0.4)))
    s.add_part("door", DARK, lambda bm: box(bm, (14.1, 0, T + 2), (0.3, 4, 4)), collider=False)
    s.add_part("chimney", GREY, lambda bm: cylinder(bm, (10, 3, T + 10), 1.0, 20, segments=16), smooth=True)
    s.add_part("chimney_top", RED, lambda bm: cylinder(bm, (10, 3, T + 19.5), 1.05, 1.0, segments=16), collider=False, smooth=True)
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
REAL = {"Core", "Habitat", "Greenhouse"}

BUILDINGS = [
    ("Core", core, "Colony Core", "The colony's heart: a glass dome over a plaza with the command tower and offices, with an airlock at every spot a tunnel can dock."),
    ("Habitat", habitat, "Habitat", "Homes for colonists: a glass dome over blocks of flats around a small park, with an airlock at every spot a tunnel can dock."),
    ("Greenhouse", greenhouse, "Greenhouse", "Food for the colony: a glass dome over planting beds under grow lights, with a water tank, and an airlock at every spot a tunnel can dock."),
    ("Mine", mine, "Mine", "A placeholder mine: headframe, conveyor, hopper and an ore heap."),
    ("Refinery", refinery, "Refinery", "A placeholder refinery: tanks, a process hall and a chimney."),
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
