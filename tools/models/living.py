"""
Foothold's living buildings (buildings.py makes the statics): glass domes (domekit) with curved buildings inside, joined
by tunnels. Each dome has its own accent colour on ring wall, pods and airlocks.

    core        blue     command tower on a plaza, three curved office wings with planted roofs, gardens
    habitat     orange   six terraced apartment houses around a park with a pond
    greenhouse  green    rings of planting beds under grow lights, a vertical farm in the middle
"""
import math

from mathutils import Matrix

import domekit
import scifi as sf
from scifi import GREEN, HULL, HULL_GREY, LED, MECH, MECH_DARK, ORANGE, PAVING, STEEL, T, WARM, arc_block, lathe, ring_profile

BLUE = sf.BLUE
O = (0.0, 0.0)
RADIUS = 26.0             # on an M base (apothem 34.6 m, tunnel ports at 37.7 m)
HEIGHT = 17.0
GRASS = (1.0, 1.0, 1.0)
LEAVES = ((0.85, 1.0, 0.75), (1.0, 1.0, 0.6), (0.7, 0.95, 0.8))
GROW = (1.0, 0.35, 0.95)
WATER = (0.10, 0.30, 0.42)


def flat(s, name, color, r0, r1, z, mat, segments=48):
    """a paved or planted ring on the dome's floor"""
    prof = [(r1, 0), (r1, z), (r0, z), (r0, 0)] if r0 > 0 else [(r1, 0), (r1, z), (0, z)]
    s.add_part(name, color, lambda bm: lathe(bm, (0, 0, T), prof, segments), mat=mat, collider=False)


def tree(s, name, r, a, height, crown, tone=0):
    x, y = r * math.cos(math.radians(a)), r * math.sin(math.radians(a))
    s.add_part(name + "_trunk", (0.30, 0.22, 0.16), lambda bm: lathe(bm, (x, y, T), [(0.24, 0), (0.13, height), (0, height)], 6), collider=False)

    def leaves(bm):
        lathe(bm, (x, y, T + height), [(0, -crown * 0.5), (crown * 0.8, -crown * 0.35), (crown, crown * 0.15), (crown * 0.72, crown * 0.75), (0, crown * 1.05)], 8, start=20 * (a % 3))
        lathe(bm, (x + crown * 0.55, y + crown * 0.3, T + height - crown * 0.25), [(0, -crown * 0.4), (crown * 0.55, -crown * 0.2), (crown * 0.6, crown * 0.2), (0, crown * 0.6)], 7)
    s.add_part(name + "_crown", LEAVES[tone % 3], leaves, collider=False, mat="Lawn")


def lamp(s, name, r, a):
    x, y = r * math.cos(math.radians(a)), r * math.sin(math.radians(a))
    s.add_part(name, HULL_GREY, lambda bm: lathe(bm, (x, y, T), [(0.22, 0), (0.09, 0.5), (0.07, 3.4), (0, 3.4)], 6), collider=False, gloss=0.5)
    s.add_part(name + "_light", WARM, lambda bm: lathe(bm, (x, y, T + 3.4), [(0, 0), (0.42, 0.1), (0.42, 0.24), (0, 0.32)], 10), shader="KSP/Unlit", collider=False)


def curved_house(s, name, a0, a1, floors, accent, planted=True):
    """a house along a circle: floors is a list of (inner radius, outer radius); each has a ribbon of glass under a
    white slab that reaches out; what a floor leaves free of the one below is a planted terrace"""
    h, slab = 2.6, 0.55
    s.add_part(name + "_base", MECH_DARK, lambda bm: arc_block(bm, floors[0][0] + 0.2, floors[0][1] - 0.2, a0 + 0.5, a1 - 0.5, T, T + 0.45), mat="Mech")
    for k, (r0, r1) in enumerate(floors):
        z = T + 0.45 + k * h
        s.add_part("%s_glass%d" % (name, k), (1, 1, 1), lambda bm, r0=r0, r1=r1, z=z: arc_block(bm, r0 + 0.55, r1 - 0.45, a0 + 1.4, a1 - 1.4, z - 0.02, z + h - slab), mat="Glazing", around=O)
        s.add_part("%s_slab%d" % (name, k), HULL, lambda bm, r0=r0, r1=r1, z=z: arc_block(bm, r0, r1, a0, a1, z + h - slab, z + h, chamfer=0.18), mat="Hull", around=O)
        s.add_part("%s_edge%d" % (name, k), accent, lambda bm, r0=r0, z=z: arc_block(bm, r0 - 0.12, r0 + 0.3, a0 + 0.6, a1 - 0.6, z + h - 0.42, z + h - 0.2), mat="Hull", collider=False)
        s.add_part("%s_glow%d" % (name, k), WARM, lambda bm, r0=r0, z=z: arc_block(bm, r0 + 0.25, r0 + 0.45, a0 + 1.0, a1 - 1.0, z + h - slab - 0.12, z + h - slab + 0.02), shader="KSP/Unlit", collider=False)
        if planted:
            q0, q1 = r0 + 0.35, (floors[k + 1][0] - 0.35 if k + 1 < len(floors) else r1 - 0.4)
            if q1 - q0 > 0.5:
                s.add_part("%s_garden%d" % (name, k), LEAVES[k % 3], lambda bm, q0=q0, q1=q1, z=z: arc_block(bm, q0, q1, a0 + 1.5, a1 - 1.5, z + h - 0.05, z + h + 0.3, chamfer=0.12), mat="Lawn", collider=False)


def core(start):
    s = start("Foothold_Core_M", "M")
    domekit.add_dome(s, RADIUS, HEIGHT, BLUE)
    flat(s, "plaza", PAVING, 0, 11.5, 0.12, "Concrete")
    flat(s, "lawn", GRASS, 11.5, RADIUS - 0.6, 0.2, "Lawn")
    flat(s, "plaza_line", LED, 10.6, 10.8, 0.24, None)
    for k in range(6):
        # walks from the airlocks to the plaza
        a = 60 * k
        w = domekit.TUBE_HALF_WIDTH - 0.6
        f = sf.Frame(0, 0, a)
        s.add_part("walk%d" % k, PAVING, lambda bm, f=f: sf.slab(bm, sf.rect(f, 10.8, RADIUS - 0.7, -w, w), 0.32, 0.1), mat="Concrete", collider=False)

    # the command tower: glazed floors between white decks, a flared cab on a stem, the mast under the crown
    def turned(name, color, profile, closed=False, details=(), **kw):
        style, per = {"Hull": ("hull", 3), "Mech": ("plate", 1), "Glazing": ("panes", 1)}.get(kw.get("mat"), (None, 1))
        if style:
            s.add_part(name, color, lambda bm: sf.turned(bm, (0, 0, T), profile, 24, style, per, closed, details), own_uv=True, **kw)
        else:
            s.add_part(name, color, lambda bm: lathe(bm, (0, 0, T), profile, 24, closed=closed), **kw)
    turned("plinth", MECH_DARK, [(7.4, 0), (7.0, 0.6), (0, 0.6)], mat="Mech")
    turned("lobby", (1, 1, 1), [(6.2, 0.6), (6.2, 3.2), (0, 3.2)], mat="Glazing")
    turned("deck1", HULL, [(0, 3.2), (7.2, 3.2), (7.6, 3.6), (7.4, 4.3), (6.6, 4.6), (0, 4.6)], mat="Hull")
    turned("deck1_band", BLUE, ring_profile(7.0, 7.72, 3.68, 4.0), True, mat="Hull", collider=False)
    turned("deck1_light", LED, ring_profile(6.5, 7.0, 3.05, 3.24), True, shader="KSP/Unlit", collider=False)
    turned("floor2", (1, 1, 1), [(5.2, 4.6), (5.2, 6.9), (0, 6.9)], mat="Glazing")
    turned("deck2", HULL, [(0, 6.9), (6.0, 6.9), (6.3, 7.2), (5.6, 7.9), (3.0, 8.6), (2.5, 10.0), (0, 10.0)], mat="Hull", details=(3,))
    turned("deck2_light", LED, ring_profile(5.3, 5.8, 6.76, 6.94), True, shader="KSP/Unlit", collider=False)
    turned("cab_floor", MECH_DARK, [(0, 9.6), (2.6, 9.6), (4.0, 10.6), (4.0, 11.0), (0, 11.0)], mat="Mech", collider=False, details=(1,))
    turned("cab", (1, 1, 1), [(3.8, 11.0), (4.9, 13.2), (0, 13.2)], mat="Glazing")
    turned("cab_roof", HULL, [(0, 13.2), (5.3, 13.2), (5.4, 13.6), (3.6, 14.3), (0, 14.3)], mat="Hull", details=(2,))
    turned("cab_band", BLUE, ring_profile(4.9, 5.5, 13.3, 13.55), True, mat="Hull", collider=False)
    sf.beacon(s, "mast", 0, 0, T + 14.3, 2.6)
    sf.dish(s, "dish", 1.6, -1.2, T + 14.2, 0.9, heading=-40)
    for k in range(3):
        a = 30 + 120 * k
        curved_house(s, "offices%d" % k, a - 21, a + 21, [(15.0, 21.0), (16.6, 21.0)], BLUE)
        for j, (r, b) in enumerate(((15.0, -14), (19.5, -8), (14.5, 2), (20.0, 6), (16.5, 13), (21.0, 17))):
            tree(s, "tree%d_%d" % (k, j), r, a + 60 + b, 2.4 + 0.5 * (j % 3), 1.3 + 0.25 * (j % 2), j + k)
    for k in range(6):
        lamp(s, "lamp%d" % k, 9.4, 60 * k + 30)
    return s


def habitat(start):
    s = start("Foothold_Habitat_M", "M")
    domekit.add_dome(s, RADIUS, HEIGHT, ORANGE)
    flat(s, "floor", PAVING, 9.5, RADIUS - 0.6, 0.12, "Concrete")
    flat(s, "park", GRASS, 3.8, 9.5, 0.22, "Lawn")
    s.add_part("pond_rim", HULL, lambda bm: lathe(bm, (0, 0, T), ring_profile(3.4, 4.0, 0, 0.55, 0.12), 32, closed=True), mat="Hull", collider=False)
    s.add_part("pond", WATER, lambda bm: lathe(bm, (0, 0, T), [(3.5, 0.36), (0, 0.36)], 32), collider=False, gloss=0.97)
    s.add_part("pond_light", LED, lambda bm: lathe(bm, (0, 0, T), ring_profile(3.3, 3.45, 0.3, 0.46), 32, closed=True), shader="KSP/Unlit", collider=False)
    # a sculpture: three rings around a light
    for k, r in enumerate((1.7, 1.3, 0.9)):
        m = Matrix.Translation((0, 0, T + 2.3)) @ Matrix.Rotation(math.radians(60 * k), 4, 'Z') @ Matrix.Rotation(math.radians(62), 4, 'X')
        s.add_part("ring%d" % k, STEEL, lambda bm, r=r, m=m: lathe(bm, None, ring_profile(r - 0.1, r + 0.1, -0.08, 0.08), 28, matrix=m, closed=True), mat="Metal", collider=False)
    s.add_part("ring_light", WARM, lambda bm: lathe(bm, (0, 0, T + 2.3), sf.sphere_profile(0.4, 0, 6), 12), shader="KSP/Unlit", collider=False)
    s.add_part("ring_stem", MECH, lambda bm: lathe(bm, (0, 0, T), [(0.5, 0.3), (0.12, 0.9), (0, 0.9)], 8), collider=False, mat="Mech")
    for k in range(6):
        a = 60 * k + 30
        floors = [(13.4, 21.6), (15.4, 21.6), (17.4, 21.4)] if k % 2 else [(13.4, 21.6), (15.8, 21.6)]
        curved_house(s, "house%d" % k, a - 21.5, a + 21.5, floors, ORANGE)
        tree(s, "tree%d" % k, 6.8, a, 2.6 + 0.6 * (k % 2), 1.5, k)
        tree(s, "bush%d" % k, 5.2 + (k % 2), a + 28, 0.9, 0.8, k + 1)
        lamp(s, "lamp%d" % k, 10.6, 60 * k + 12)
    return s


def greenhouse(start):
    s = start("Foothold_Greenhouse_M", "M")
    domekit.add_dome(s, RADIUS, HEIGHT, GREEN, glass=(0.66, 0.92, 0.80, 0.20))
    flat(s, "floor", PAVING, 0, RADIUS - 0.6, 0.12, "Concrete")
    crops = [(0.75, 1.0, 0.45), (1.0, 0.95, 0.40), (0.55, 0.95, 0.60), (1.0, 0.75, 0.45)]
    for k, r in enumerate((9.6, 13.2, 16.8, 20.4)):
        gap = math.degrees(1.9 / r)
        for j in range(6):
            a0, a1 = 60 * j + gap, 60 * j + 60 - gap
            s.add_part("bed%d_%d" % (k, j), HULL, lambda bm, r=r, a0=a0, a1=a1: arc_block(bm, r - 1.15, r + 1.15, a0, a1, T, T + 0.85, chamfer=0.15), mat="Hull", around=O)
            s.add_part("crop%d_%d" % (k, j), crops[(k + j) % 4], lambda bm, r=r, a0=a0, a1=a1, k=k: arc_block(bm, r - 0.9, r + 0.9, a0 + 0.8, a1 - 0.8, T + 0.8, T + 1.35 + 0.3 * (k % 2), chamfer=0.35), mat="Lawn", collider=False)
            s.add_part("grow%d_%d" % (k, j), GROW, lambda bm, r=r, a0=a0, a1=a1: arc_block(bm, r - 0.16, r + 0.16, a0 + 1.5, a1 - 1.5, T + 3.0, T + 3.14), shader="KSP/Unlit", collider=False)
            s.add_part("hood%d_%d" % (k, j), HULL_GREY, lambda bm, r=r, a0=a0, a1=a1: arc_block(bm, r - 0.4, r + 0.4, a0 + 1.2, a1 - 1.2, T + 3.12, T + 3.3), collider=False, gloss=0.5)
            for a in (a0 + 2.0, a1 - 2.0):
                x, y = r * math.cos(math.radians(a)), r * math.sin(math.radians(a))
                s.add_part("post%d_%d_%d" % (k, j, a), MECH, lambda bm, x=x, y=y: lathe(bm, (x, y, T + 0.8), [(0.09, 0), (0.09, 2.35)], 5), collider=False, gloss=0.4)
    # the vertical farm: trays around a column, water rising in it
    s.add_part("farm_foot", MECH_DARK, lambda bm: sf.turned(bm, (0, 0, T), [(5.4, 0), (5.0, 0.8), (0, 0.8)], 24, "plate"), mat="Mech", own_uv=True)
    s.add_part("farm_column", HULL, lambda bm: sf.turned(bm, (0, 0, T), [(1.5, 0.6), (1.2, 14.0), (0, 14.6)], 16, per=4), mat="Hull", own_uv=True)
    for k in range(6):
        z, r = 1.4 + 2.05 * k, 4.6 - 0.42 * k
        s.add_part("tray%d" % k, HULL, lambda bm, z=z, r=r: sf.turned(bm, (0, 0, T), [(1.2, z), (r - 0.3, z), (r, z + 0.5), (1.2, z + 0.5)], 24, per=3), mat="Hull", own_uv=True, collider=False)
        s.add_part("tray%d_crop" % k, crops[k % 4], lambda bm, z=z, r=r: lathe(bm, (0, 0, T), [(1.2, z + 0.5), (r - 0.15, z + 0.5), (r - 0.35, z + 1.0), (1.2, z + 1.05)], 24), mat="Lawn", collider=False)
        s.add_part("tray%d_light" % k, GROW, lambda bm, z=z, r=r: lathe(bm, (0, 0, T), ring_profile(r - 0.8, r - 0.5, z - 0.12, z + 0.02), 24, closed=True), shader="KSP/Unlit", collider=False)
    for k in range(6):
        # water columns at the inner ends of the walks
        a = math.radians(60 * k + 30)
        x, y = 6.7 * math.cos(a), 6.7 * math.sin(a)
        s.add_part("water%d" % k, WATER, lambda bm, x=x, y=y: lathe(bm, (x, y, T), [(0.55, 0.5), (0.55, 3.2), (0, 3.2)], 12), collider=False, gloss=0.95)
        s.add_part("water%d_ends" % k, HULL, lambda bm, x=x, y=y: [sf.turned(bm, (x, y, T), p, 12, per=3) for p in ([(0.75, 0), (0.75, 0.6), (0, 0.6)], [(0, 3.1), (0.75, 3.1), (0.6, 3.7), (0, 3.7)])], mat="Hull", own_uv=True, collider=False)
    return s
