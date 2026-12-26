"""
Foothold's industrial buildings (buildings.py makes the statics): white hulls with canted walls over dark machinery,
each with its own accent colour. They are connected by roads and have no domes.

    mine        orange    pylon headframe with rope wheels and winder house, belt into an open ore bunker, control module
    refinery    crimson   smelting hall with the arc smelter in its roof, exhaust tower, sphere tanks, ore bunker with ramp
    workshop    blue      assembly hall, glazed office wing, gantry crane and robot arms over a stage in the yard
    warehouse   teal      hall under solar roofs with three docks, cargo pods
    hangar      yellow    a faceted shell to drive into, control tower, lit apron
    fuel depot  violet    cryo tanks around a service tower, monopropellant capsules, filling station
"""
import math

from mathutils import Matrix, Vector

import scifi as sf
from scifi import (BLACK, BLUE, CRIMSON, HULL, HULL_GREY, LED, MECH, MECH_DARK, MOLTEN, ORANGE, ORE, PAVING, RED, STEEL, T, TEAL, VIOLET,
                   WARM, YELLOW, Frame, Hall, arc_block, cbox, extrude, hall_outline, lathe, loft, ring_profile, slab, taper, tube)

WORLD = Frame()


def polar(r, a, z=0.0, c=(0.0, 0.0)):
    return (c[0] + r * math.cos(math.radians(a)), c[1] + r * math.sin(math.radians(a)), z)


def ore_bunker(s, name, c, half, z0, height, accent, sides=8):
    """an open bunker: a flared funnel of plates with a rim, ore in it"""
    x, y = c
    start = 180.0 / sides
    s.add_part(name, HULL, lambda bm: lathe(bm, (x, y, z0), [(half * 0.86, 0), (half, height), (half - 0.35, height), (half * 0.86 - 0.35, 0.2)], sides, closed=True, start=start),
               mat="Hull", collider="mesh")
    s.add_part(name + "_rim", accent, lambda bm: lathe(bm, (x, y, z0 + height), ring_profile(half - 0.5, half + 0.25, -0.45, 0.2, 0.12), sides, closed=True, start=start), mat="Hull", collider=False)
    for k in range(sides):
        a = start + 360.0 / sides * k
        s.add_part("%s_post%d" % (name, k), MECH_DARK, lambda bm, a=a: taper(bm, polar(half * 0.88, a, z0 - 0.1, c), polar(half + 0.08, a, z0 + height - 0.35, c), (0.5, 0.45), (0.5, 0.45),
                                                                       (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Mech", collider=False)
    s.add_part(name + "_ore", ORE, lambda bm: sf.heap(bm, (x, y, z0 + height * 0.62), half * 0.80, height * 0.60, seed=4), mat="Soil", collider=False)


# ---------------------------------------------------------------- mine

def mine(start):
    s = start("Foothold_Mine_M", "M")
    sx, sy = -8.0, 5.0                              # the shaft
    # the collar: an eight-sided dark ring with a glowing rim around the open shaft
    s.add_part("collar", MECH, lambda bm: lathe(bm, (sx, sy, T), [(8.2, 0), (7.6, 1.0), (3.6, 1.0), (3.6, 0.1)], 8, start=22.5), mat="Mech")
    s.add_part("collar_stripe", (1, 1, 1), lambda bm: lathe(bm, (sx, sy, T), ring_profile(5.6, 6.6, 0.9, 1.12), 8, closed=True, start=22.5), mat="Hazard", collider=False)
    s.add_part("shaft_glow", MOLTEN, lambda bm: lathe(bm, (sx, sy, T), ring_profile(3.35, 3.75, 0.7, 1.15), 24, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("shaft", BLACK, lambda bm: lathe(bm, (sx, sy, T), [(0, 0.15), (3.5, 0.15)], 24), collider=False, gloss=0.1)

    # the headframe: four pylons leaning in, bound by three collars, a machine deck with the rope wheels
    top = 21.0
    base, head = 5.2, 2.3

    def leg(u, v, z):
        f = (z - 0.9) / (top - 0.9)
        r = base + (head - base) * f
        return (sx + r * u, sy + r * v, T + z)
    for i, (u, v) in enumerate(((-1, -1), (1, -1), (1, 1), (-1, 1))):
        s.add_part("pylon%d" % i, HULL, lambda bm, u=u, v=v: taper(bm, leg(u, v, 0.9), leg(u, v, top), (1.7, 1.5), (0.95, 0.9), (1, 0, 0), 0.2), mat="Hull")
        s.add_part("pylon%d_boot" % i, ORANGE, lambda bm, u=u, v=v: taper(bm, leg(u, v, 0.9), leg(u, v, 3.6), (2.05, 1.85), (1.75, 1.6), (1, 0, 0), 0.2), mat="Hull", collider=False)
        for k, side in enumerate(((1, 0, 0), (0, 1, 0))):
            # a strip of light down the outside of every pylon
            o = Vector((0.62 * u * (k == 1), 0.60 * v * (k == 0), 0))
            s.add_part("pylon%d_light%d" % (i, k), LED, lambda bm, u=u, v=v, o=o, side=side: taper(bm, Vector(leg(u, v, 11.6)) + o, Vector(leg(u, v, 16.2)) + o * 0.93, (0.2, 0.3), (0.2, 0.3), side),
                       shader="KSP/Unlit", collider=False)
    for k, (z, h) in enumerate(((5.6, 0.9), (11.0, 0.9), (16.8, 0.9))):
        r = abs(leg(1, 1, z)[0] - sx)
        for j in range(4):
            a, b = [(-1, -1), (1, -1), (1, 1), (-1, 1)][j], [(1, -1), (1, 1), (-1, 1), (-1, -1)][j]
            s.add_part("collar%d_%d" % (k, j), MECH_DARK, lambda bm, a=a, b=b, r=r, z=z: taper(bm, (sx + r * a[0], sy + r * a[1], T + z), (sx + r * b[0], sy + r * b[1], T + z), (h, 0.7), (h, 0.7), (0, 0, 1)),
                       mat="Mech", collider=False)
    levels = [0.9, 5.6, 11.0, 16.8]
    for k in range(3):
        for j, (a, b) in enumerate((((-1, -1), (1, -1)), ((1, -1), (1, 1)), ((1, 1), (-1, 1)), ((-1, 1), (-1, -1)))):
            for p, q in ((a, b), (b, a)):
                s.add_part("brace%d_%d%s" % (k, j, p), MECH, lambda bm, p=p, q=q, k=k: tube(bm, [leg(p[0], p[1], levels[k] + 0.3), leg(q[0], q[1], levels[k + 1])], 0.11, 6), mat="Metal", collider=False)
    s.add_part("deck", MECH_DARK, lambda bm: cbox(bm, WORLD, (sx, sy - 0.8, top + 0.3), (7.0, 8.4, 1.3), 0.45), mat="Mech")
    s.add_part("deck_band", ORANGE, lambda bm: cbox(bm, WORLD, (sx, sy - 0.8, top + 0.35), (7.3, 8.7, 0.5), 0.2), mat="Hull", collider=False)
    # two wheels side by side, turned towards the winder house; ropes from its drum over them and straight down
    wheel, wz = 2.3, T + top + 3.5
    wy = sy - wheel + 0.6
    for side in (-1, 0, 1):
        x = sx + side * 2.15
        s.add_part("cheek%+d" % side, HULL, lambda bm, x=x: loft(bm, [[(x + q, y, T + z) for y, z in ((wy - 2.6, top + 0.9), (wy + 2.6, top + 0.9), (wy + 0.7, top + 4.3), (wy - 0.7, top + 4.3))] for q in (-0.2, 0.2)]),
                   mat="Hull", collider=False)
    s.add_part("axle", MECH_DARK, lambda bm: lathe(bm, (sx, wy, wz), [(0, -2.7), (0.45, -2.7), (0.45, 2.7), (0, 2.7)], 10, axis='X'), mat="Mech", collider=False)
    for k, u in enumerate((-1.08, 1.08)):
        cx = sx + u
        s.add_part("wheel%d" % k, ORANGE, lambda bm, cx=cx: lathe(bm, (cx, wy, wz), [(1.9, -0.26), (wheel + 0.12, -0.26), (wheel - 0.05, 0), (wheel + 0.12, 0.26), (1.9, 0.26)], 28, axis='X', closed=True), mat="Hull", collider=False)
        for j in range(6):
            a = math.radians(60 * j)
            s.add_part("spoke%d_%d" % (k, j), STEEL, lambda bm, cx=cx, a=a: taper(bm, (cx, wy, wz), (cx, wy + 2.0 * math.cos(a), wz + 2.0 * math.sin(a)), (0.2, 0.34), (0.2, 0.24)), mat="Metal", collider=False)
        s.add_part("hoist%d" % k, MECH_DARK, lambda bm, cx=cx: tube(bm, [(cx, wy + wheel, wz), (cx, wy + wheel, T + 10.6)], 0.06, 5), mat="Metal", collider=False)
        s.add_part("rope%d" % k, MECH_DARK, lambda bm, cx=cx: tube(bm, [(cx, wy - 1.0, wz + wheel * 0.9), (cx * 0.6 + sx * 0.4, -12.7, T + 4.7)], 0.06, 5), mat="Metal", collider=False)
    sf.beacon(s, "beacon", sx, sy + 2.4, T + top + 0.9, 3.4)
    # the cage in the tower
    s.add_part("cage", HULL, lambda bm: cbox(bm, WORLD, (sx, sy + 0.6, 9.0), (3.4, 2.4, 3.3), 0.4), mat="Hull", collider=False)
    s.add_part("cage_glass", (1, 1, 1), lambda bm: cbox(bm, WORLD, (sx, sy + 0.6, 9.3), (3.65, 2.65, 1.1), 0.3), mat="Glazing", collider=False)

    # the winder house: its open front with the drum looks at the wheels; two struts hold the headframe against the pull
    house = Hall(s, "winder", Frame(sx, -19.0), hall_outline(11.0, 7.0, cant=0.08), 12.0)
    house.ribs(3, color=MECH_DARK)
    house.rib(house.y1 - 0.7, width=1.0, thick=0.6, color=ORANGE, mat="Hull")
    for k in (2, 4):
        house.glazing(k, -4.6, 3.6, 0.25, 0.7)
    house.panel(3, -3.6, 2.6, 0.15, 0.85, 0.3, MECH, "Louver")
    house.end_plate(1, [(-2.6, 2.2), (2.6, 2.2), (2.6, 5.4), (1.8, 6.2), (-1.8, 6.2), (-2.6, 5.4)], -0.1, 0.14, BLACK, None)
    s.add_part("drum", ORANGE, lambda bm: lathe(bm, (sx, -12.9, T + 4.0), [(0, -2.3), (1.35, -2.3), (1.35, -2.0), (0.95, -2.0), (0.95, 2.0), (1.35, 2.0), (1.35, 2.3), (0, 2.3)], 20, axis='X'), mat="Hull", collider=False)
    house.light(1, -5, 4.6, 0.86)
    house.light(5, -5, 4.6, 0.14)
    for u in (-1, 1):
        s.add_part("strut%+d" % u, HULL, lambda bm, u=u: taper(bm, (sx + 7.2 * u, sy - 14.5, T), (sx + 2.6 * u, sy - 2.9, T + 17.0), (1.3, 1.5), (0.8, 0.9)), mat="Hull")
        s.add_part("strut%+d_foot" % u, ORANGE, lambda bm, u=u: cbox(bm, WORLD, (sx + 7.2 * u, sy - 14.6, 0.5), (2.2, 2.6, 1.0), 0.3), mat="Hull")

    # the ore: a tipple at the tower, an open belt up into the open bunker over the truck bay
    bx, by, z0 = 14.0, 10.0, 7.0
    ore_bunker(s, "bunker", (bx, by), 5.4, T + z0, 4.6, ORANGE)
    s.add_part("funnel", MECH_DARK, lambda bm: lathe(bm, (bx, by, T), [(0, z0 - 2.6), (1.2, z0 - 2.6), (1.3, z0 - 2.0), (4.65, z0 + 0.15), (0, z0 + 0.15)], 8, start=22.5), mat="Mech")
    s.add_part("spout_light", LED, lambda bm: lathe(bm, (bx, by, T), ring_profile(1.1, 1.5, z0 - 2.75, z0 - 2.5), 8, closed=True, start=22.5), shader="KSP/Unlit", collider=False)
    for k in range(4):
        a = 45 + 90 * k
        s.add_part("bunker_leg%d" % k, HULL, lambda bm, a=a: taper(bm, polar(6.6, a, T, (bx, by)), polar(4.5, a, T + z0 + 0.4, (bx, by)), (1.2, 1.0), (0.8, 0.8), (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Hull")
        s.add_part("bunker_boot%d" % k, ORANGE, lambda bm, a=a: taper(bm, polar(6.6, a, T, (bx, by)), polar(6.05, a, T + 1.9, (bx, by)), (1.5, 1.3), (1.35, 1.2), (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Hull", collider=False)
    sf.belt(s, "belt", (sx + 3.4, sy + 1.2, T + 5.6), (bx - 3.6, by - 0.4, T + z0 + 6.6), ORANGE, supports=(0.55,))
    s.add_part("belt_head", MECH_DARK, lambda bm: cbox(bm, WORLD, (bx - 3.4, by - 0.4, z0 + 6.7), (1.8, 2.9, 1.7), 0.4), mat="Mech", collider=False)
    s.add_part("tipple", MECH_DARK, lambda bm: loft(bm, [[(sx + x, sy + 1.2 + y, T + z) for y in (-1.5, 1.5)] + [(sx + x, sy + 1.2 + y, T + z + h) for y in (1.5, -1.5)] for x, z, h in ((1.2, 7.6, 2.0), (3.8, 6.0, 1.7))]), mat="Mech", collider=False)
    sf.yard(s, "bay", Frame(bx, by), -5.0, 5.0, -8.0, 8.0)
    sf.hauler(s, "hauler", Frame(bx, by - 0.5, 0, T + 0.24).m)

    # waste rock, and the control module on its legs with a view over the site
    s.add_part("heap", (0.85, 0.72, 0.62), lambda bm: sf.heap(bm, (12.0, -14.0, T - 0.1), 9.0, 4.6, seed=2), mat="Soil")
    cx, cy = -24.0, 8.0
    module = Frame(cx, cy, -25)
    for u in (-1, 1):
        for v in (-1, 1):
            p, q = module(2.6 * u, 3.2 * v, 0), module(1.7 * u, 2.2 * v, 2.8)
            s.add_part("module_leg%+d%+d" % (u, v), MECH_DARK, lambda bm, p=p, q=q: taper(bm, p, q, (0.7, 0.7), (0.5, 0.5)), mat="Mech", collider=False)
    s.add_part("module", HULL, lambda bm: loft(bm, [[module(x * k, y * k, z) for x, y in ((-3.2, -4.4), (3.2, -4.4), (4.0, -3.4), (4.0, 3.4), (3.2, 4.4), (-3.2, 4.4), (-4.0, 3.4), (-4.0, -3.4))] for k, z in ((0.72, 2.4), (0.95, 3.6), (1.0, 5.6), (0.86, 6.4))]), mat="Hull")
    s.add_part("module_glass", (1, 1, 1), lambda bm: loft(bm, [[module(x * k, y * k, z) for x, y in ((-3.3, -4.55), (3.3, -4.55), (4.15, -3.5), (4.15, 3.5), (3.3, 4.55), (-3.3, 4.55), (-4.15, 3.5), (-4.15, -3.5))] for k, z in ((0.99, 4.1), (1.0, 5.3))]), mat="Glazing", collider=False)
    s.add_part("module_band", ORANGE, lambda bm: loft(bm, [[module(x * k, y * k, z) for x, y in ((-3.35, -4.6), (3.35, -4.6), (4.2, -3.55), (4.2, 3.55), (3.35, 4.6), (-3.35, 4.6), (-4.2, 3.55), (-4.2, -3.55))] for k, z in ((0.97, 3.6), (0.985, 3.95))]), mat="Hull", collider=False)
    s.add_part("module_stairs", MECH, lambda bm: taper(bm, module(6.6, 0, 0), module(3.2, 0, 3.4), (1.5, 0.25), (1.5, 0.25), module(0, 1, 0) - module(0, 0, 0), 0.05), mat="Grating", collider=False)
    sf.dish(s, "dish", *module(-1.5, 1.8, 6.4), 1.6, heading=150)
    sf.mast(s, "mast1", 1.5, 22.0, towards=(14, 10))
    sf.mast(s, "mast2", -21.5, -8.0, towards=(-8, 4))
    sf.mast(s, "mast3", 24.5, -4.0, towards=(12, -10))
    return s


# ---------------------------------------------------------------- refinery

def refinery(start):
    s = start("Foothold_Refinery_M", "M")
    hx, hy = 5.0, 4.0
    hall = Hall(s, "hall", Frame(hx, hy, -90), hall_outline(15.0, 10.5, waist=0.45, cant=0.08, shoulder=0.26), 27.0, color=HULL)
    # molten light in the slits between the ribs, on both sides
    hall.ribs(5, width=1.0)
    hall.rib(hall.y1 - 0.75, width=1.1, thick=0.6, color=CRIMSON, mat="Hull")
    hall.rib(hall.y0 + 0.75, width=1.1, thick=0.6, color=CRIMSON, mat="Hull")
    step = 27.0 / 5
    for k in range(4):
        y = hall.y0 + step * (k + 1)
        for f, t0, t1 in ((1, 0.25, 0.8), (5, 0.2, 0.75)):
            if f == 1 and k == 1:
                continue                                                 # the belt comes in here
            hall.panel(f, y - 1.7, y + 1.7, t0, t1, 0.16, MECH_DARK, "Mech")
            for q in (-0.95, 0, 0.95):
                hall.panel(f, y + q - 0.22, y + q + 0.22, t0 + 0.08, t1 - 0.08, 0.28, MOLTEN, None, "KSP/Unlit", 0.03)
        for f, t0, t1 in ((2, 0.2, 0.75), (4, 0.25, 0.8)):
            hall.panel(f, y - 1.6, y + 1.6, t0, t1, 0.3, MECH, "Louver")
    sf.gate_frame(s, "gate", hall.f, hall.y1, 6.4, 6.2, accent=CRIMSON, light=MOLTEN, inside=MOLTEN, opened=0.55, solid=True)
    sf.yard(s, "apron", Frame(hx + 13.5, hy, -90), -4.8, 4.8, 1.6, 9.6)
    # the arc smelter, standing in the hall and through its roof: a drum with glowing slots, electrodes on top
    ax = hx - 4.5
    s.add_part("smelter", MECH, lambda bm: sf.turned(bm, (ax, hy, T), [(0, 8.0), (5.0, 8.0), (5.0, 11.4), (4.4, 12.0), (4.4, 15.2), (3.4, 16.6), (0, 16.6)], 16, "plate", details=(4,)), mat="Mech", own_uv=True)
    s.add_part("smelter_skirt", HULL, lambda bm: sf.turned(bm, (ax, hy, T), ring_profile(4.0, 5.5, 9.6, 11.0, 0.35), 16, per=2, closed=True), mat="Hull", own_uv=True, collider=False)
    for k, z in enumerate((12.4, 13.5, 14.6)):
        s.add_part("smelter_glow%d" % k, MOLTEN, lambda bm, z=z: lathe(bm, (ax, hy, T), ring_profile(4.0, 4.55, z, z + 0.5), 16, closed=True), shader="KSP/Unlit", collider=False)
    for k in range(8):
        a = 45 * k + 22.5
        s.add_part("smelter_fin%d" % k, HULL, lambda bm, a=a: taper(bm, polar(5.1, a, T + 11.0, (ax, hy)), polar(4.2, a, T + 16.3, (ax, hy)), (0.4, 0.9), (0.35, 0.6), (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Hull", collider=False)
    for k in range(3):
        px, py, _ = polar(1.6, 120 * k + 30, 0, (ax, hy))
        s.add_part("electrode%d" % k, HULL_GREY, lambda bm, px=px, py=py: lathe(bm, (px, py, T), [(0.5, 16.4), (0.5, 19.2), (0.75, 19.4), (0.75, 20.4), (0, 20.6)], 10), mat="Hull", collider=False)
        s.add_part("electrode%d_ring" % k, CRIMSON, lambda bm, px=px, py=py: lathe(bm, (px, py, T), ring_profile(0.4, 0.72, 17.6, 18.2), 10, closed=True), mat="Hull", collider=False)
        s.add_part("electrode%d_cable" % k, MECH_DARK, lambda bm, px=px, py=py, k=k: tube(bm, [(px, py, T + 20.2), (px, py, T + 21.4), (hx + 3.5, hy + 1.6 * (k - 1), T + 21.4), (hx + 3.5, hy + 1.6 * (k - 1), T + 10.4)], 0.16, 6, 1.2), mat="Metal", collider=False)
    s.add_part("transformer", MECH_DARK, lambda bm: cbox(bm, WORLD, (hx + 3.5, hy, 11.4), (3.0, 5.2, 2.2), 0.4), mat="Mech")

    # the exhaust tower with its flue from the hall's north side (into the tower's middle: no gap)
    ex, ey = 13.0, 18.0
    s.add_part("tower", HULL, lambda bm: lathe(bm, (ex, ey, T), [(0, 0), (3.2, 0), (3.2, 1.2), (2.2, 5.0), (1.7, 14.0), (1.5, 24.0), (1.9, 26.5), (1.5, 26.5), (1.2, 24.5), (0, 24.5)], 16), mat="Hull", around=(ex, ey), smooth=True)
    for k in range(4):
        a = 90 * k + 45
        s.add_part("tower_fin%d" % k, MECH_DARK, lambda bm, a=a: loft(bm, [[Vector(polar(r, a, T + z, (ex, ey))) + Vector((-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)) * q for r, z in ((1.4, 0.2), (4.6, 0.2), (4.6, 1.0), (1.4, 12.0))] for q in (-0.2, 0.2)]), mat="Mech")
    for k, z in enumerate((14.0, 18.0, 22.0)):
        s.add_part("tower_ring%d" % k, CRIMSON, lambda bm, z=z: lathe(bm, (ex, ey, T), ring_profile(1.3, 2.0, z, z + 0.7, 0.15), 16, closed=True), mat="Hull", collider=False)
        s.add_part("tower_light%d" % k, LED, lambda bm, z=z: lathe(bm, (ex, ey, T), ring_profile(1.3, 1.88, z + 0.85, z + 1.05), 16, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("tower_glow", MOLTEN, lambda bm: lathe(bm, (ex, ey, T), [(0, 25.6), (1.5, 25.6)], 16), shader="KSP/Unlit", collider=False)
    sf.beacon(s, "beacon", ex + 1.75, ey, T + 26.3, 1.6)
    s.add_part("flue", HULL_GREY, lambda bm: tube(bm, [(ex, hy + 5.0, T + 7.0), (ex, ey, T + 7.0)], 1.15, 14), mat="Hull", collider=False)
    for k, y in enumerate((hy + 7.0, ey - 2.6)):
        s.add_part("flue_ring%d" % k, MECH_DARK, lambda bm, y=y: lathe(bm, (ex, y, T + 7.0), ring_profile(0.9, 1.45, -0.35, 0.35, 0.1), 14, axis='Y', closed=True), mat="Mech", collider=False)

    # the tank farm: three spheres in cradles, joined by a walk at their equators
    for k, y in enumerate((-11.0, 0.0, 11.0)):
        c = (-20.0, y)
        r, z = 4.7, 6.6
        s.add_part("tank%d" % k, HULL, lambda bm, c=c: lathe(bm, (c[0], c[1], T), sf.sphere_profile(r, z, 14), 28), mat="Hull", smooth=True, around=c)
        s.add_part("tank%d_band" % k, (CRIMSON, YELLOW, BLUE)[k], lambda bm, c=c: lathe(bm, (c[0], c[1], T), [(p + 0.12 if p > 1 else p, h) for p, h in sf.sphere_profile(r, z, 4, 22, 40)], 28), mat="Hull", smooth=True, collider=False, around=c)
        s.add_part("tank%d_walk" % k, MECH_DARK, lambda bm, c=c: lathe(bm, (c[0], c[1], T), ring_profile(r - 0.3, r + 1.0, z - 0.2, z), 28, closed=True), mat="Grating", collider=False)
        s.add_part("tank%d_rail" % k, STEEL, lambda bm, c=c: lathe(bm, (c[0], c[1], T), ring_profile(r + 0.9, r + 0.98, z + 1.0, z + 1.08), 28, closed=True), mat="Metal", collider=False)
        s.add_part("tank%d_cradle" % k, MECH_DARK, lambda bm, c=c: lathe(bm, (c[0], c[1], T), [(0, 0), (4.6, 0), (4.3, 0.8), (3.0, 1.0), (2.6, 2.9), (0, 2.9)], 12), mat="Mech")
        for j in range(6):
            a = 60 * j + 30
            s.add_part("tank%d_leg%d" % (k, j), HULL_GREY, lambda bm, a=a, c=c: taper(bm, polar(4.2, a, T + 0.3, c), polar(r + 0.05, a, T + z - 0.3, c), (0.55, 0.7), (0.4, 0.5), (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Hull", collider=False)
        s.add_part("tank%d_valve" % k, MECH, lambda bm, c=c: lathe(bm, (c[0], c[1], T), [(1.0, z + r - 0.3), (1.0, z + r + 0.5), (0.5, z + r + 0.7), (0.5, z + r + 1.1), (0, z + r + 1.1)], 10), mat="Mech", collider=False)
    for y in (-5.5, 5.5):
        s.add_part("walk%+d" % int(y), MECH_DARK, lambda bm, y=y: cbox(bm, WORLD, (-20.0, y, 6.5), (1.4, 2.4, 0.2), 0.02), mat="Grating", collider=False)
    # three lines from the last tank into the hall's west end, round the north, on two frames
    for k, (q, color) in enumerate(((0.0, STEEL), (0.9, YELLOW), (1.8, CRIMSON))):
        s.add_part("line%d" % k, color, lambda bm, q=q: tube(bm, [(-16.6, 9.6 + q * 0.6, T + 1.6), (-13.4 + q * 0.3, 9.6 + q * 0.6, T + 1.6), (-13.4 + q * 0.3, 9.6 + q * 0.6, T + 4.6), (-13.4 + q * 0.3, 5.2 + q, T + 4.6), (hx - 13.0, 5.2 + q, T + 4.6)], 0.3, 10, 0.8), mat="Hull", collider=False)
    s.add_part("line_flange", MECH_DARK, lambda bm: cbox(bm, WORLD, (hx - 13.6, 6.1, 4.6), (0.6, 3.4, 1.6), 0.2), mat="Mech", collider=False)

    # the ore bunker: a trough between sloped buttresses, filled from the ramp at its east end
    bx, by, bl, bw, bh = 2.0, -20.0, 15.0, 9.0, 3.6
    for side in (-1, 1):
        s.add_part("trough_side%+d" % side, HULL, lambda bm, side=side: loft(bm, [[(bx + x, by + side * y, T + z) for y, z in ((bw / 2 + 1.0, 0), (bw / 2 + 0.3, bh), (bw / 2 - 0.3, bh), (bw / 2 - 0.3, 0))] for x in (-bl / 2, bl / 2)]), mat="Hull")
        s.add_part("trough_rim%+d" % side, CRIMSON, lambda bm, side=side: cbox(bm, WORLD, (bx, by + side * bw / 2, bh + 0.1), (bl + 0.3, 1.0, 0.45), 0.12), mat="Hull", collider=False)
        for k in range(4):
            x = bx - bl / 2 + bl * (k + 0.5) / 4
            s.add_part("trough_rib%d%+d" % (k, side), MECH_DARK, lambda bm, x=x, side=side: loft(bm, [[(x + q, by + side * y, T + z) for y, z in ((bw / 2 + 1.7, 0), (bw / 2 + 0.55, bh - 0.2), (bw / 2, bh - 0.2), (bw / 2, 0))] for q in (-0.35, 0.35)]), mat="Mech", collider=False)
    for x in (-bl / 2, bl / 2):
        s.add_part("trough_end%+d" % int(x), HULL, lambda bm, x=x: cbox(bm, WORLD, (bx + x, by, bh / 2), (0.7, bw + 1.0, bh), 0.15), mat="Hull")
    s.add_part("trough_ore", ORE, lambda bm: cbox(bm, WORLD, (bx, by, 1.2), (bl - 0.7, bw - 0.7, 2.4), 0.02), mat="Soil", collider=False)
    s.add_part("trough_heap1", ORE, lambda bm: sf.heap(bm, (bx + 3.2, by + 0.2, T + 2.3), 4.0, 1.9, seed=7), mat="Soil", collider=False)
    s.add_part("trough_heap2", ORE, lambda bm: sf.heap(bm, (bx - 3.0, by - 0.3, T + 2.3), 3.7, 1.3, seed=8), mat="Soil", collider=False)
    rx1, rx0, rw = bx + bl / 2 + 0.3, bx + bl / 2 + 16.0, 6.4
    s.add_part("ramp", PAVING, lambda bm: loft(bm, [[(rx0, by - rw / 2, T - 0.02), (rx0, by + rw / 2, T - 0.02), (rx0, by + rw / 2, T), (rx0, by - rw / 2, T)],
                                                    [(rx1, by - rw / 2, T - 0.02), (rx1, by + rw / 2, T - 0.02), (rx1, by + rw / 2, T + bh), (rx1, by - rw / 2, T + bh)]]), mat="Concrete")
    slope = math.degrees(math.atan2(bh, rx0 - rx1))
    for side in (-1, 1):
        y = by + side * (rw / 2 + 0.15)
        s.add_part("ramp_wall%+d" % side, HULL, lambda bm, y=y: loft(bm, [[(x, y - 0.3, T - 0.05), (x, y + 0.3, T - 0.05), (x, y + 0.3, T + z), (x, y - 0.3, T + z)] for x, z in ((rx0, 0.45), (rx1, bh + 0.45))]), mat="Hull", collider=False)
        s.add_part("ramp_light%+d" % side, LED, lambda bm, y=y, side=side: taper(bm, (rx0 - 0.5, y, T + 0.55), (rx1 + 0.3, y, T + bh + 0.5), (0.2, 0.2), (0.2, 0.2), (0, 1, 0)), shader="KSP/Unlit", collider=False)
    s.add_part("ramp_stop", (1, 1, 1), lambda bm: cbox(bm, WORLD, (rx1 + 0.5, by, bh + 0.25), (0.5, rw - 0.4, 0.7), 0.1), mat="Hazard")
    m = Matrix.Translation((rx1 + 7.4, by, T + bh * (rx0 - rx1 - 7.4) / (rx0 - rx1))) @ Matrix.Rotation(math.radians(slope), 4, 'Y') @ Matrix.Rotation(math.radians(-90), 4, 'Z')
    sf.hauler(s, "hauler", m, CRIMSON, load=ORE)
    # the belt from the feeder at the trough's north wall up into the hall's south side
    fx = hx - 13.5 + step * 2
    s.add_part("feeder", MECH_DARK, lambda bm: cbox(bm, WORLD, (fx, by + bw / 2 + 1.7, 1.3), (3.2, 2.6, 2.6), 0.4), mat="Mech")
    sf.belt(s, "belt", (fx, by + bw / 2 + 2.2, T + 2.4), (fx, hy - 7.0, T + 7.0), CRIMSON, supports=(0.5,))
    s.add_part("intake", HULL, lambda bm: loft(bm, [[(fx + x * w, y, T + z) for x, z in ((-1, z0), (1, z0), (1, z1), (-1, z1))] for y, w, z0, z1 in ((hy - 8.6, 1.5, 5.4, 9.0), (hy - 4.6, 1.9, 5.0, 9.6))]), mat="Hull", collider=False)
    s.add_part("intake_rim", CRIMSON, lambda bm: loft(bm, [[(fx + x * 1.7, y, T + z) for x, z in ((-1, 8.6), (1, 8.6), (1, 9.25), (-1, 9.25))] for y in (hy - 8.8, hy - 8.1)]), mat="Hull", collider=False)
    sf.mast(s, "mast1", 24.5, -8.5, towards=(18, -18))
    sf.mast(s, "mast2", 25.0, 14.5, towards=(20, 4))
    sf.mast(s, "mast3", -8.5, -9.5, towards=(0, -18))
    return s


# ---------------------------------------------------------------- workshop

def robot_arm(s, name, x, y, reach, z=0.0, accent=BLUE):
    """an assembly robot: base, two arms, a tool with a light; reach: where its tool is (x, y, z above the ground)"""
    foot = Vector((x, y, T + z))
    tip = Vector((reach[0], reach[1], T + reach[2]))
    shoulder = foot + Vector((0, 0, 2.2))
    flat = Vector((tip.x - x, tip.y - y, 0)).normalized()
    elbow = shoulder + flat * ((tip - foot).to_2d().length * 0.22) + Vector((0, 0, 4.6))
    side = (-flat.y, flat.x, 0)
    s.add_part(name + "_base", MECH_DARK, lambda bm: lathe(bm, foot, [(0, 0), (1.5, 0), (1.5, 0.5), (1.0, 0.9), (0.9, 1.9), (0, 1.9)], 12), mat="Mech")
    s.add_part(name + "_arm1", accent, lambda bm: taper(bm, shoulder, elbow, (1.0, 1.2), (0.7, 0.8), side), mat="Hull", collider=False)
    s.add_part(name + "_arm2", HULL, lambda bm: taper(bm, elbow, tip + Vector((0, 0, 0.9)), (0.7, 0.85), (0.35, 0.4), side), mat="Hull", collider=False)
    for k, (p, r, w) in enumerate(((shoulder, 0.85, 1.5), (elbow, 0.62, 1.15), (tip + Vector((0, 0, 0.9)), 0.38, 0.7))):
        turn = Matrix.Translation(p) @ Vector((0, 0, 1)).rotation_difference(Vector(side)).to_matrix().to_4x4()
        s.add_part("%s_joint%d" % (name, k), MECH_DARK, lambda bm, turn=turn, r=r, w=w: lathe(bm, None, [(0, -w / 2), (r, -w / 2), (r, w / 2), (0, w / 2)], 14, matrix=turn), mat="Mech", collider=False)
    s.add_part(name + "_tool", STEEL, lambda bm: taper(bm, tip + Vector((0, 0, 0.9)), tip, (0.3, 0.3), (0.12, 0.12)), mat="Metal", collider=False)
    s.add_part(name + "_spark", (0.8, 0.95, 1.0), lambda bm: lathe(bm, tip, sf.sphere_profile(0.16, 0, 4), 8), shader="KSP/Unlit", collider=False)


def workshop(start):
    s = start("Foothold_Workshop_L", "L")
    hx, hy = -5.0, -10.0
    hall = Hall(s, "hall", Frame(hx, hy), hall_outline(29.0, 16.5, waist=0.40, cant=0.06, shoulder=0.22), 38.0, chamfer=1.2)
    hall.ribs(5, width=1.2, thick=0.6)
    hall.rib(hall.y1 - 0.9, width=1.4, thick=0.8, color=BLUE, mat="Hull")
    step = 38.0 / 5
    for k in range(4):
        y = hall.y0 + step * (k + 1)
        for f in (2, 4):
            hall.glazing(f, y - 2.6, y + 2.6, 0.30, 0.72)
        for f, t in ((1, 0.55), (5, 0.45)):
            hall.panel(f, y - 2.4, y + 2.4, t - 0.24, t + 0.24, 0.2, MECH, "Louver" if k % 2 else "Mech")
        hall.panel(3, y - 2.5, y + 2.5, 0.12, 0.40, 0.45, MECH, "Louver")
        hall.panel(3, y - 2.5, y + 2.5, 0.60, 0.88, 0.45, MECH, "Louver")
    hall.panel(3, hall.y0 + 2, hall.y1 - 2.2, 0.46, 0.54, 0.7, BLUE, "Hull")
    for f, t in ((1, 0.93), (5, 0.07)):
        hall.light(f, hall.y0 + 1.5, hall.y1 - 2.0, t, 0.22, out=0.75)
    sf.gate_frame(s, "gate", hall.f, hall.y1, 17.0, 12.0, border=1.3, depth=1.6, accent=BLUE, opened=0.62, inside=(1.0, 0.88, 0.70))
    hall.end_plate(-1, [(-8, 3), (8, 3), (8, 9), (5, 12), (-5, 12), (-8, 9)], -0.1, 0.4, MECH_DARK, "Mech", chamfer=0.15)
    hall.end_plate(-1, [(-6.5, 4.5), (6.5, 4.5), (6.5, 7.5), (-6.5, 7.5)], 0.3, 0.55, (1, 1, 1), "Glazing")
    sf.dish(s, "dish", hx - 4.0, hy - 12.0, T + 17.0, 2.4, heading=200)
    sf.beacon(s, "beacon", hx + 5.0, hy - 15.0, T + 16.9, 3.5)

    # the design office: two glazed decks, the upper one reaching out, joined to the hall
    ox, oy = 17.5, -14.0
    deck = [(-6.0, -10.0), (4.2, -10.0), (6.0, -8.2), (6.0, 8.2), (4.2, 10.0), (-6.0, 10.0)]

    def level(bm, k, z0, z1, grow=0.0):
        loft(bm, [[(ox + x * k + (grow if x > 0 else 0), oy + y * k + (grow if y > 0 else -grow), T + z) for x, y in deck] for z in (z0, z1)])
    s.add_part("office_base", MECH_DARK, lambda bm: level(bm, 0.86, 0, 1.0), mat="Mech")
    s.add_part("office1_glass", (1, 1, 1), lambda bm: level(bm, 0.86, 1.0, 3.6), mat="Glazing")
    s.add_part("office1", HULL, lambda bm: level(bm, 1.0, 3.6, 4.8), mat="Hull")
    s.add_part("office2_glass", (1, 1, 1), lambda bm: level(bm, 0.95, 4.8, 7.4), mat="Glazing")
    s.add_part("office2", HULL, lambda bm: loft(bm, [[(ox + x * k, oy + y * k, T + z) for x, y in deck] for k, z in ((1.0, 7.4), (1.03, 7.9), (0.9, 8.7))]), mat="Hull")
    s.add_part("office_band", BLUE, lambda bm: level(bm, 1.0, 4.0, 4.4, 0.14), mat="Hull", collider=False)
    s.add_part("office_light", LED, lambda bm: level(bm, 0.98, 3.42, 3.58), shader="KSP/Unlit", collider=False)
    s.add_part("office_solar", (1, 1, 1), lambda bm: cbox(bm, WORLD, (ox - 0.5, oy, 9.0), (8.0, 15.0, 0.3), 0.05), mat="Solar", collider=False)

    # the yard: a gantry crane over a rocket stage in its cradles, two robots at work on it
    y0, y1, gx = hy + 19 + 4.5, hy + 19 + 27.5, 12.0
    sf.yard(s, "yard", Frame(hx, 0), -gx - 2.2, gx + 2.2, y0 - 1.5, y1 + 1.5, 2.0)
    for side in (-1, 1):
        x = hx + side * gx
        for k, y in enumerate((y0 + 1.0, y1 - 1.0)):
            for q in (-1, 1):
                s.add_part("gantry_leg%+d%d%+d" % (side, k, q), HULL, lambda bm, x=x, y=y, q=q, side=side: taper(bm, (x + 0.8 * side, y + 2.2 * q, T), (x, y + 0.5 * q, T + 12.6), (1.0, 1.1), (0.7, 0.8), (1, 0, 0)), mat="Hull")
            s.add_part("gantry_foot%+d%d" % (side, k), BLUE, lambda bm, x=x, y=y, side=side: cbox(bm, WORLD, (x + 0.8 * side, y, 0.6), (1.9, 6.2, 1.2), 0.35), mat="Hull")
        s.add_part("runway%+d" % side, MECH_DARK, lambda bm, x=x: cbox(bm, WORLD, (x, (y0 + y1) / 2, 13.2), (1.3, y1 - y0 + 1.5, 1.4), 0.3), mat="Mech")
        s.add_part("runway_light%+d" % side, LED, lambda bm, x=x, side=side: cbox(bm, WORLD, (x + 0.72 * side, (y0 + y1) / 2, 13.2), (0.2, y1 - y0 - 1.0, 0.22), 0.03), shader="KSP/Unlit", collider=False)
    gy = (y0 + y1) / 2 - 3.5
    for q in (-1.1, 1.1):
        s.add_part("bridge%+.0f" % q, HULL, lambda bm, q=q: cbox(bm, WORLD, (hx, gy + q, 14.9), (2 * gx + 2.6, 0.9, 1.7), 0.25), mat="Hull", collider=False)
    for side in (-1, 1):
        s.add_part("bridge_end%+d" % side, BLUE, lambda bm, side=side: cbox(bm, WORLD, (hx + side * gx, gy, 14.6), (2.0, 4.6, 1.8), 0.35), mat="Hull", collider=False)
    s.add_part("trolley", MECH_DARK, lambda bm: cbox(bm, WORLD, (hx - 1.0, gy, 15.9), (3.2, 3.6, 1.3), 0.3), mat="Mech", collider=False)
    # the stage: tank, bands, engine; on the hook its nose section
    sx, sz = hx, 3.3
    ys = (y0 + y1) / 2 + 1.0
    s.add_part("stage", HULL, lambda bm: lathe(bm, (sx, ys, T + sz), [(0, -7.4), (1.6, -7.4), (2.1, -6.6), (2.1, 5.6), (1.7, 6.0), (0, 6.0)], 24, axis='Y'), mat="Hull", smooth=True)
    for k, y in enumerate((-5.6, -0.6, 4.6)):
        s.add_part("stage_band%d" % k, (BLACK, BLUE, BLACK)[k], lambda bm, y=y: lathe(bm, (sx, ys + y, T + sz), ring_profile(1.9, 2.2, -0.45, 0.45), 24, axis='Y', closed=True), mat=None if k != 1 else "Hull", collider=False)
    s.add_part("stage_engine", MECH, lambda bm: lathe(bm, (sx, ys, T + sz), [(0, 6.0), (0.55, 6.0), (0.5, 6.7), (0.75, 7.4), (1.25, 8.6), (1.15, 8.6), (0.6, 7.3), (0, 6.9)], 20, axis='Y'), mat="Metal", smooth=True, collider=False)
    for y in (-4.0, 2.6):
        s.add_part("cradle%+d" % int(y), YELLOW, lambda bm, y=y: loft(bm, [[(sx + x, ys + y + q, T + z) for x, z in ((-2.6, 0.2), (2.6, 0.2), (2.1, 2.6), (1.4, 1.75), (0, 1.35), (-1.4, 1.75), (-2.1, 2.6))] for q in (-0.5, 0.5)]), mat="Hull")
    hook = (hx - 1.0, gy)
    s.add_part("nose", HULL, lambda bm: lathe(bm, (hook[0], hook[1], T + 6.4), [(0, 0), (2.0, 0), (2.0, 1.2), (1.5, 3.0), (0.7, 4.3), (0, 4.7)], 24), mat="Hull", smooth=True, around=hook, collider=False)
    s.add_part("nose_band", BLUE, lambda bm: lathe(bm, (hook[0], hook[1], T + 6.4), ring_profile(1.8, 2.12, 0.2, 0.7), 24, closed=True), mat="Hull", collider=False)
    for q in (-0.5, 0.5):
        s.add_part("cable%+.0f" % (q * 2), MECH_DARK, lambda bm, q=q: tube(bm, [(hook[0] + q, hook[1], T + 15.4), (hook[0] + q * 0.2, hook[1], T + 11.0)], 0.06, 5), mat="Metal", collider=False)
    robot_arm(s, "robot1", hx + 7.4, ys - 2.0, (sx + 2.0, ys - 1.4, 4.3))
    robot_arm(s, "robot2", hx - 7.4, ys + 3.2, (sx - 1.9, ys + 3.6, 4.6))
    # parts waiting beside the yard
    pods = Frame(22.0, 12.0)
    for k, (x, y, z, c) in enumerate(((-3.0, 0, 0, BLUE), (0.4, 0, 0, YELLOW), (-3.0, 0, 2.6, YELLOW), (3.8, 0.4, 0, BLUE))):
        sf.crate(s, "pod%d" % k, pods, (x, y, z), c)
    sf.mast(s, "mast1", 14.5, 26.0, 11.0, towards=(hx, 24))
    sf.mast(s, "mast2", -26.5, 14.0, 11.0, towards=(hx, 20))
    return s


# ---------------------------------------------------------------- warehouse

def warehouse(start):
    s = start("Foothold_Warehouse_M", "M")
    hx, hy = 0.0, -8.0
    hall = Hall(s, "hall", Frame(hx, hy, -90), hall_outline(18.0, 9.5, waist=0.46, cant=0.05, shoulder=0.30), 40.0)
    hall.ribs(5, width=1.0)
    for y in (hall.y0 + 0.8, hall.y1 - 0.8):
        hall.rib(y, width=1.2, thick=0.6, color=TEAL, mat="Hull")
    step = 40.0 / 5
    for k in range(4):
        y = hall.y0 + step * (k + 1)
        for f in (2, 4):
            hall.panel(f, y - 3.1, y + 3.1, 0.1, 0.9, 0.35, (1, 1, 1), "Solar")
        hall.panel(1, y - 2.8, y + 2.8, 0.25, 0.75, 0.2, MECH, "Louver" if k in (0, 3) else "Mech")
        hall.panel(3, y - 1.6, y + 1.6, 0.2, 0.8, 0.5, MECH, "Louver")
    hall.light(1, hall.y0 + 1.6, hall.y1 - 1.6, 0.93, 0.2, out=0.62)
    for end in (-1, 1):
        hall.end_plate(end, [(-5.5, 3.0), (5.5, 3.0), (5.5, 5.4), (4.2, 6.6), (-4.2, 6.6), (-5.5, 5.4)], -0.1, 0.3, MECH_DARK, "Mech", chamfer=0.1)
        hall.end_plate(end, [(-4.8, 3.6), (4.8, 3.6), (4.8, 5.2), (-4.8, 5.2)], 0.2, 0.45, (1, 1, 1), "Glazing")
    # three docks: portals pushed out of the front, their gates at truck height
    front = hy + 9.0
    for k, x in enumerate((-12.0, 0.0, 12.0)):
        dock = Frame(hx + x, front)
        s.add_part("dock%d" % k, HULL, lambda bm, dock=dock: loft(bm, [[dock(u, y, z) for u, z in ((-4.4, 0), (4.4, 0), (4.4, 5.6), (3.0, 7.4), (-3.0, 7.4), (-4.4, 5.6))] for y in (-4.0, 3.6)]), mat="Hull")
        sf.gate_frame(s, "gate%d" % k, dock, 3.6, 5.6, 5.0, border=0.7, depth=0.8, accent=TEAL, opened=(0.25, 0.9, 0.5)[k], inside=(1.0, 0.86, 0.66))
        s.add_part("dock%d_sign" % k, LED, lambda bm, dock=dock: cbox(bm, dock, (0, 3.75, 6.55), (2.4, 0.25, 0.3), 0.04), shader="KSP/Unlit", collider=False)
        sf.yard(s, "bay%d" % k, dock, -3.6, 3.6, 4.6, 14.6, 1.0, TEAL)
    # one bay has a hauler backing in; pods stand in the yard, a loader carries one
    sf.hauler(s, "hauler", Frame(hx - 12.0, front + 10.4, 0, T + 0.24).m, TEAL, load=None)
    for k, (x, y, z, c) in enumerate(((0, 0, 0, TEAL), (3.0, 0, 0, ORANGE), (0, 0, 2.6, YELLOW), (3.0, 0, 2.6, TEAL), (6.0, 0.3, 0, BLUE))):
        sf.crate(s, "pod%d" % k, Frame(-5.0, 21.5, 0), (x * 1.0, y, z), c)
    for k, (x, z, c) in enumerate(((0, 0, ORANGE), (3.0, 0, BLUE), (1.5, 2.6, TEAL))):
        sf.crate(s, "podb%d" % k, Frame(8.0, 21.5, 0), (x, 0, z), c)
    sf.crate(s, "pod_in", Frame(hx, front + 9.6, 0), (0, 0, 0.24), YELLOW)
    # the hub on the roof: stock-keeping antenna
    sf.dish(s, "dish", 15.5, hy, T + 9.9, 1.6, heading=30)
    sf.beacon(s, "beacon", -16.0, hy, T + 9.9, 3.0)
    sf.mast(s, "mast1", -20.5, 12.5, towards=(-8, 14))
    sf.mast(s, "mast2", 20.5, 12.5, towards=(8, 14))
    return s


# ---------------------------------------------------------------- hangar

def hangar(start):
    """the shell is really open: vessels up to about 20 m wide and 8 m high drive in (mesh colliders)"""
    s = start("Foothold_Hangar_M", "M")
    hx, hy, length = -3.0, -6.0, 34.0
    f = Frame(hx, hy)
    outer = [(12.6, 0), (13.4, 4.2), (10.8, 9.2), (5.6, 12.2), (-5.6, 12.2), (-10.8, 9.2), (-13.4, 4.2), (-12.6, 0)]
    inner = [(x * 0.925, z * 0.94) for x, z in outer]

    def shell(bm, o, i, y0, y1):
        loft(bm, [[f(a[0], y0, a[1]), f(b[0], y0, b[1]), f(b[0], y1, b[1]), f(a[0], y1, a[1])] for a, b in zip(i, o)])

    def grown(d):
        return [(x + d * (1 if x > 0 else -1) * (0.9 if z < 9 else 0.45), z + (d * 0.75 if z > 8 else 0)) for x, z in outer]
    half = length / 2
    s.add_part("shell", HULL, lambda bm: shell(bm, outer, inner, -half, half), mat="Hull", collider="mesh")
    s.add_part("back", HULL, lambda bm: extrude(bm, f, list(reversed(outer)), -half - 0.5, -half), mat="Hull")
    s.add_part("back_plate", MECH_DARK, lambda bm: extrude(bm, f, [(-7.5, 2.5), (7.5, 2.5), (7.5, 7.0), (5.0, 9.2), (-5.0, 9.2), (-7.5, 7.0)], -half - 0.85, -half + 0.75, 0.15), mat="Mech", collider=False)
    s.add_part("back_glass", (1, 1, 1), lambda bm: extrude(bm, f, [(-6.3, 4.6), (6.3, 4.6), (6.3, 6.8), (-6.3, 6.8)], -half - 1.05, -half + 0.95), mat="Glazing", collider=False)
    for k in range(5):
        y = -half + length * (k + 0.5) / 5
        s.add_part("rib%d" % k, MECH_DARK, lambda bm, y=y: shell(bm, grown(0.55), inner, y - 0.6, y + 0.6), mat="Mech", collider=False)
        if k < 4:
            c = y + length / 10
            for a, b in (((13.4, 4.2), (10.8, 9.2)), ((-10.8, 9.2), (-13.4, 4.2))):
                a, b = Vector(a), Vector(b)
                d = (b - a).normalized()
                n = Vector((d.y, -d.x))
                for t0, t1, out, color, mat in ((0.2, 0.8, 0.14, MECH_DARK, "Mech"), (0.28, 0.72, 0.28, (1, 1, 1), "Glazing")):
                    pts = [a + (b - a) * t0, a + (b - a) * t1]
                    s.add_part("side%d_%d_%.2f" % (k, a.x > 0, t0), color, lambda bm, pts=pts, n=n, out=out, c=c, t0=t0: loft(bm, [[f(p.x + n.x * q, c + v, p.y + n.y * q) for p, v in ((pts[0], -2.2 + t0), (pts[1], -2.2 + t0), (pts[1], 2.2 - t0), (pts[0], 2.2 - t0))] for q in (-0.05, out)]), mat=mat, collider=False)
            s.add_part("roof%d" % k, MECH, lambda bm, c=c: cbox(bm, f, (0, c, 12.35), (7.0, 3.6, 0.7), 0.2), mat="Louver", collider=False)
            # inside: light bars under the roof
            for x in (-3.2, 3.2):
                s.add_part("bar%d%+d" % (k, int(x)), (0.95, 0.97, 1.0), lambda bm, c=c, x=x: cbox(bm, f, (x, c, 11.25), (0.7, 4.2, 0.16), 0.03), shader="KSP/Unlit", collider=False)
    # the portal: a thick frame with the accent and lights, the door drawn up into it
    s.add_part("portal", MECH_DARK, lambda bm: shell(bm, grown(1.2), [(x * 0.90, z * 0.90) for x, z in outer], half - 0.6, half + 1.6), mat="Mech", collider="mesh")
    s.add_part("portal_accent", YELLOW, lambda bm: shell(bm, grown(0.95), [(x * 0.965, z * 0.965) for x, z in outer], half + 1.5, half + 1.8), mat="Hull", collider=False)
    s.add_part("portal_light", LED, lambda bm: shell(bm, [(x * 0.915, z * 0.915) for x, z in outer], [(x * 0.89, z * 0.89) for x, z in outer], half + 1.4, half + 1.7), shader="KSP/Unlit", collider=False)
    s.add_part("door", HULL_GREY, lambda bm: extrude(bm, f, [(-7.6, 9.3), (7.6, 9.3), (4.9, 11.0), (-4.9, 11.0)], half + 0.2, half + 0.7), mat="Hull", collider=False)
    s.add_part("door_edge", (1, 1, 1), lambda bm: extrude(bm, f, [(-8.4, 8.85), (8.4, 8.85), (7.6, 9.35), (-7.6, 9.35)], half + 0.1, half + 0.85), mat="Hazard", collider=False)
    # the floor and the apron with guide lights running in
    s.add_part("floor", PAVING, lambda bm: slab(bm, sf.rect(f, -11.8, 11.8, -half + 0.3, half + 1.0), 0.12, 0.2), mat="Concrete", collider=False)
    s.add_part("apron_border", YELLOW, lambda bm: slab(bm, sf.rect(f, -10.0, 10.0, half + 1.9, half + 17.0, 2.0), 0.12, 0.3), mat="Hull", collider=False)
    s.add_part("apron", PAVING, lambda bm: slab(bm, sf.rect(f, -9.3, 9.3, half + 2.6, half + 16.3, 2.0), 0.24, 0.25), mat="Concrete", collider=False)
    for k in range(9):
        y = -half + 4.0 + k * 5.2
        z = 0.12 if y < half + 1 else 0.24
        s.add_part("guide%d" % k, YELLOW if k % 2 else (1.0, 0.9, 0.5), lambda bm, y=y, z=z: cbox(bm, f, (0, y, z + 0.06), (0.3, 2.4, 0.12), 0.03), shader="KSP/Unlit", collider=False)
    # the control tower: a stem with a glazed cab looking over the apron, a low annex at its foot
    cx, cy = 17.8, 2.0
    s.add_part("annex", HULL, lambda bm: loft(bm, [[(cx + x * k, cy - 6.5 + y * k, T + z) for x, y in ((-5.0, -7.5), (3.6, -7.5), (5.0, -6.0), (5.0, 5.2), (-5.0, 5.2))] for k, z in ((0.93, 0), (1.0, 2.2), (0.9, 4.4))]), mat="Hull")
    s.add_part("annex_glass", (1, 1, 1), lambda bm: loft(bm, [[(cx + x * k, cy - 6.5 + y * k, T + z) for x, y in ((-5.0, -7.5), (3.6, -7.5), (5.0, -6.0), (5.0, 5.2), (-5.0, 5.2))] for k, z in ((1.025, 2.0), (0.985, 3.3))]), mat="Glazing", collider=False)
    s.add_part("stem", HULL, lambda bm: lathe(bm, (cx, cy, T), [(0, 0), (3.0, 0), (2.2, 2.4), (1.9, 11.0), (3.4, 12.6), (0, 12.6)], 8, start=22.5), mat="Hull")
    s.add_part("stem_band", YELLOW, lambda bm: lathe(bm, (cx, cy, T), ring_profile(1.6, 2.2, 8.6, 9.8, 0.12), 8, closed=True, start=22.5), mat="Hull", collider=False)
    s.add_part("cab", (1, 1, 1), lambda bm: lathe(bm, (cx, cy, T), [(0, 12.6), (3.4, 12.6), (4.3, 15.4), (0, 15.4)], 8, start=22.5), mat="Glazing")
    s.add_part("cab_sill", MECH_DARK, lambda bm: lathe(bm, (cx, cy, T), ring_profile(3.0, 3.75, 12.3, 12.9, 0.12), 8, closed=True, start=22.5), mat="Mech", collider=False)
    s.add_part("cab_roof", HULL, lambda bm: lathe(bm, (cx, cy, T), [(0, 15.4), (4.8, 15.4), (4.8, 15.8), (3.4, 16.5), (0, 16.5)], 8, start=22.5), mat="Hull")
    s.add_part("cab_light", LED, lambda bm: lathe(bm, (cx, cy, T), ring_profile(4.3, 4.95, 15.48, 15.68), 8, closed=True, start=22.5), shader="KSP/Unlit", collider=False)
    sf.dish(s, "dish", cx - 0.8, cy - 0.6, T + 16.5, 1.4, heading=120)
    sf.beacon(s, "beacon", cx + 1.6, cy + 1.2, T + 16.5, 4.0)
    sf.mast(s, "mast1", hx - 13.5, hy + half + 8.0, towards=(hx, 18))
    sf.mast(s, "mast2", hx + 14.5, hy + half + 8.0, towards=(hx, 18))
    return s


# ---------------------------------------------------------------- fuel depot

def fueldepot(start):
    s = start("Foothold_FuelDepot_M", "M")
    c = (-7.0, -4.0)
    # the basin: a low eight-sided wall around the cryo tanks
    s.add_part("basin", PAVING, lambda bm: lathe(bm, (c[0], c[1], T), [(0, 0.12), (15.8, 0.12)], 8, start=22.5), mat="Concrete", collider=False)
    s.add_part("basin_wall", HULL_GREY, lambda bm: lathe(bm, (c[0], c[1], T), [(17.2, -0.1), (16.5, 1.3), (15.9, 1.3), (15.6, -0.1)], 8, start=22.5, closed=True), mat="Hull", collider="mesh")
    s.add_part("basin_light", LED, lambda bm: lathe(bm, (c[0], c[1], T), ring_profile(16.05, 16.35, 1.25, 1.42), 8, start=22.5, closed=True), shader="KSP/Unlit", collider=False)
    # the service tower in the middle: decks, umbilical arms to the four tanks
    s.add_part("tower", MECH_DARK, lambda bm: lathe(bm, (c[0], c[1], T), [(0, 0), (2.6, 0), (2.0, 1.4), (1.7, 19.0), (0, 19.0)], 8, start=22.5), mat="Mech")
    for k, z in enumerate((6.0, 12.2, 17.6)):
        s.add_part("deck%d" % k, HULL, lambda bm, z=z: lathe(bm, (c[0], c[1], T), ring_profile(1.5, 3.2, z, z + 0.7, 0.2), 8, start=22.5, closed=True), mat="Hull", collider=False)
        s.add_part("deck%d_light" % k, LED, lambda bm, z=z: lathe(bm, (c[0], c[1], T), ring_profile(1.5, 2.6, z - 0.2, z - 0.02), 8, start=22.5, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("tower_cap", VIOLET, lambda bm: lathe(bm, (c[0], c[1], T), [(0, 19.0), (2.2, 19.0), (1.6, 20.4), (0, 20.4)], 8, start=22.5), mat="Hull", collider=False)
    sf.beacon(s, "beacon", c[0], c[1], T + 20.4, 3.0)
    for k in range(4):
        a = 45 + 90 * k
        t = polar(9.6, a, 0, c)[:2]
        color = (BLUE, (0.85, 0.87, 0.9), BLUE, (0.85, 0.87, 0.9))[k]
        r = 4.0
        s.add_part("tank%d" % k, HULL, lambda bm, t=t: lathe(bm, (t[0], t[1], T), sf.capsule_profile(r, 2.4, 17.2, 0.62, 6), 28), mat="Hull", smooth=True, around=t)
        s.add_part("tank%d_stand" % k, MECH_DARK, lambda bm, t=t: lathe(bm, (t[0], t[1], T), [(0, 0.1), (4.0, 0.1), (4.0, 0.8), (3.1, 1.3), (3.1, 3.6), (0, 3.6)], 12), mat="Mech")
        for j in range(6):
            b = 60 * j + a
            s.add_part("tank%d_strut%d" % (k, j), HULL_GREY, lambda bm, b=b, t=t: taper(bm, polar(4.7, b, T + 0.1, t), polar(4.1, b, T + 6.6, t), (0.6, 0.9), (0.4, 0.45), (-math.sin(math.radians(b)), math.cos(math.radians(b)), 0)), mat="Hull", collider=False)
        for j, z in enumerate((6.4, 13.2)):
            s.add_part("tank%d_ring%d" % (k, j), MECH_DARK, lambda bm, z=z, t=t: lathe(bm, (t[0], t[1], T), ring_profile(3.8, 4.3, z, z + 0.5, 0.1), 28, closed=True), mat="Mech", collider=False)
        s.add_part("tank%d_band" % k, VIOLET if k % 2 else BLUE, lambda bm, t=t: lathe(bm, (t[0], t[1], T), ring_profile(3.8, 4.14, 9.0, 11.4), 28, closed=True), mat="Hull", smooth=False, collider=False, around=t)
        s.add_part("tank%d_vent" % k, MECH, lambda bm, t=t: lathe(bm, (t[0], t[1], T), [(0.9, 16.9), (0.9, 17.8), (0.45, 18.0), (0.45, 18.8), (0, 18.8)], 10), mat="Mech", collider=False)
        # arm at the upper deck, feed line at the foot
        s.add_part("arm%d" % k, HULL, lambda bm, a=a: taper(bm, polar(2.2, a, T + 12.55, c), polar(5.9, a, T + 12.55, c), (0.9, 0.7), (0.6, 0.6), (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Hull", collider=False)
        s.add_part("feed%d" % k, STEEL, lambda bm, a=a: tube(bm, [polar(6.8, a, T + 1.0, c), polar(1.6, a, T + 1.0, c)], 0.35, 10), mat="Metal", collider=False)
    # monopropellant: two lying capsules in cradles
    for k, y in enumerate((-14.0, -7.4)):
        s.add_part("mono%d" % k, HULL, lambda bm, y=y: lathe(bm, (17.0, y, T + 3.2), sf.capsule_profile(2.4, -6.4, 6.4, 0.7, 5), 24, axis='X'), mat="Hull", smooth=True, around=sf.axis_x((17.0, y, T + 3.2)))
        s.add_part("mono%d_band" % k, YELLOW, lambda bm, y=y: lathe(bm, (17.0, y, T + 3.2), ring_profile(2.2, 2.54, -1.3, 1.3), 24, axis='X', closed=True), mat="Hull", collider=False, around=sf.axis_x((17.0, y, T + 3.2)))
        for x in (12.8, 21.2):
            s.add_part("mono%d_cradle%d" % (k, int(x)), MECH_DARK, lambda bm, x=x, y=y: loft(bm, [[(x + q, y + u, T + z) for u, z in ((-2.7, 0), (2.7, 0), (2.5, 2.9), (1.7, 1.45), (0, 0.75), (-1.7, 1.45), (-2.5, 2.9))] for q in (-0.5, 0.5)]), mat="Mech")
    # the pump house: a small hull between tanks and station
    pump = Hall(s, "pumps", Frame(16.0, 2.6, -90), hall_outline(7.0, 4.6, cant=0.07), 11.0, chamfer=0.5)
    pump.ribs(3, width=0.6, thick=0.3)
    for y in (-1.8, 1.8):
        pump.panel(2, y - 1.2, y + 1.2, 0.15, 0.85, 0.2, MECH, "Louver")
        pump.panel(4, y - 1.2, y + 1.2, 0.15, 0.85, 0.2, MECH, "Louver")
    pump.light(5, -4.8, 4.8, 0.14, 0.15, out=0.4)
    for k, (z, color) in enumerate(((0.7, BLUE), (1.6, STEEL), (2.5, YELLOW))):
        s.add_part("main%d" % k, color, lambda bm, z=z, k=k: tube(bm, [(c[0] + 14.6, 1.2 + k * 0.9, T + z), (12.0, 1.2 + k * 0.9, T + z)], 0.28, 10), mat="Hull", collider=False)
        s.add_part("supply%d" % k, color, lambda bm, k=k: tube(bm, [(13.0 + k * 0.8, 5.4, T + 0.9), (13.0 + k * 0.8, 15.0, T + 0.9), (13.0 + k * 0.8, 15.0, T)], 0.24, 10, 0.7), mat="Hull", collider=False)
    for y in (8.4, 12.4):
        s.add_part("supply_rack%d" % int(y), MECH_DARK, lambda bm, y=y: cbox(bm, WORLD, (13.8, y, 0.4), (2.8, 0.6, 0.8), 0.12), mat="Mech", collider=False)
    # the filling station: a wing of a roof on two blades over the lane, dispensers with hoses
    st = Frame(8.0, 21.0)
    sf.yard(s, "lane", st, -9.0, 9.0, -5.5, 5.5, 1.5, VIOLET)
    wing = [(-8.4, 7.4), (-7.4, 6.8), (0, 6.2), (7.4, 6.8), (8.4, 7.4), (7.0, 7.9), (0, 7.0), (-7.0, 7.9)]
    s.add_part("wing", HULL, lambda bm: loft(bm, [[st(x * k, y, z) for x, z in wing] for k, y in ((0.86, -4.8), (1.0, -3.4), (1.0, 3.4), (0.86, 4.8))]), mat="Hull", collider="mesh")
    for x in (-3.6, 3.6):
        s.add_part("blade%+d" % int(x), VIOLET, lambda bm, x=x: taper(bm, st(x * 0.8, 0, 0), st(x, 0, 6.7), (0.7, 2.6), (0.5, 3.8), (1, 0, 0)), mat="Hull")
        s.add_part("wing_light%+d" % int(x), LED, lambda bm, x=x: cbox(bm, st, (x * 1.5, 0, 6.35 + abs(x) * 0.02), (0.35, 6.0, 0.12), 0.02), shader="KSP/Unlit", collider=False)
        for q in (-1, 1):
            d = (x * 0.78, 2.6 * q)
            s.add_part("pump%+d%+d" % (int(x), q), MECH_DARK, lambda bm, d=d: cbox(bm, st, (d[0], d[1], 1.35), (1.1, 1.3, 2.3), 0.25), mat="Mech")
            s.add_part("pump_screen%+d%+d" % (int(x), q), LED, lambda bm, d=d, x=x: cbox(bm, st, (d[0] - 0.58 * (1 if x > 0 else -1), d[1], 1.95), (0.12, 0.8, 0.5), 0.02), shader="KSP/Unlit", collider=False)
            s.add_part("hose%+d%+d" % (int(x), q), BLACK, lambda bm, d=d: tube(bm, [st(d[0], d[1], 2.4), st(d[0], d[1] + 0.1, 3.1), st(d[0], d[1] * 1.45, 3.1), st(d[0], d[1] * 1.45, 1.0)], 0.09, 6, 0.4), collider=False, gloss=0.3)
    sf.mast(s, "mast1", -22.5, 15.0, towards=(-7, 2))
    sf.mast(s, "mast2", 24.0, 13.5, towards=(10, 18))
    return s
