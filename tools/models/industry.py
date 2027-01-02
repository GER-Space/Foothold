"""
Foothold's industrial buildings (buildings.py makes the statics): white hulls with canted walls over dark machinery,
each with its own accent colour. They are connected by roads and have no domes.

    mine        orange    giant drill screw under three arched legs, closed transfer into canisters, crane, radiators, crew module
    refinery    crimson   the metal refinery: wheel that empties the mine's canisters, spin furnace under a radiator crown, casting line
    fuelrefinery  lime    two arms that empty canisters, roaster, cold tower with cells around it, filling heads for fuel canisters
    workshop    blue      assembly hall, glazed office wing, gantry crane and robot arms over a stage in the yard
    warehouse   teal      hall under solar roofs with three docks, cargo pods
    hangar      yellow    a faceted shell to drive into, control tower, lit apron
    fuel depot  violet    storage tower for the canisters with a lift, docking arm, cryo tanks, monopropellant capsules
"""
import math

import numpy as np
from mathutils import Matrix, Vector

import domekit
import scifi as sf
from scifi import (BLACK, BLUE, CRIMSON, HULL, HULL_GREY, LED, LIME, MECH, MECH_DARK, MOLTEN, ORANGE, ORE, PAVING, RED, STEEL, T, TEAL, VIOLET,
                   WARM, YELLOW, Frame, Hall, arc_block, cbox, extrude, hall_outline, lathe, loft, ring_profile, slab, taper, tube)

WORLD = Frame()


def polar(r, a, z=0.0, c=(0.0, 0.0)):
    return (c[0] + r * math.cos(math.radians(a)), c[1] + r * math.sin(math.radians(a)), z)


# ---------------------------------------------------------------- mine, refineries and fuel depot: what they share
#
# They are made for moons without air and with little gravity. Everything travels in closed canisters: the mine fills them
# with ore, rovers carry them over the road, the refineries empty them; fuel travels to the depot in the same ones. Their
# band has the colour of what is in them, the same on all buildings.
#
# What could turn while a building works is a group of its own with its origin on the axis: "turn_drill" (mine, upright),
# "turn_ring" (metal refinery, upright), "turn_wheel" and "turn_arm" (metal and fuel refinery, along z in KSP); "move_lift" (fuel depot) goes up and down.

CAN_RADIUS, CAN_HEIGHT = 2.35, 5.0
RAIL_TOP = 1.0                                  # the canisters stand this high above the platform on their rail


def ember(f):
    """something hot that cools down: f = 1 molten .. 0 cold"""
    return (min(1.0, 0.10 + 1.0 * f), 0.03 + 0.42 * f ** 2.2, 0.03 + 0.05 * f)


def canister(s, name, matrix, group=None, band=ORANGE):
    """a closed canister standing on the matrix' origin, its lid up: six sides, dark foot and shoulders; the band shows
    what is in it: orange ore, crimson fuel, blue oxidizer, yellow monopropellant"""
    r, h = CAN_RADIUS, CAN_HEIGHT
    s.add_part(name, HULL, lambda bm: lathe(bm, None, [(0, 0.3), (r * 0.94, 0.3), (r * 0.94, h - 0.75), (0, h - 0.75)], 6, matrix=matrix), mat="Hull", group=group)
    s.add_part(name + "_foot", MECH_DARK, lambda bm: lathe(bm, None, [(0, 0), (r * 0.86, 0), (r, 0.3), (r, 0.75), (r * 0.9, 0.75)], 6, matrix=matrix), mat="Mech", collider=False, group=group)
    s.add_part(name + "_band", band, lambda bm: lathe(bm, None, ring_profile(r * 0.9, r + 0.04, 1.7, 2.3, 0.08), 6, closed=True, matrix=matrix), mat="Hull", collider=False, group=group)
    s.add_part(name + "_lid", MECH_DARK, lambda bm: lathe(bm, None, [(r * 0.9, h - 1.1), (r, h - 1.1), (r, h - 0.7), (r * 0.78, h), (0, h)], 6, matrix=matrix), mat="Mech", collider=False, group=group)
    s.add_part(name + "_port", HULL_GREY, lambda bm: lathe(bm, None, [(r * 0.42, h - 0.1), (r * 0.42, h + 0.4), (r * 0.3, h + 0.45), (0, h + 0.45)], 10, matrix=matrix), mat="Hull", collider=False, group=group)


def canister_rail(s, name, frame, x0, x1, stops=(0, 1)):
    """the canisters' rail on the ground along the frame's x: a concrete bed, two rails, a strip of light on both sides, stops at
    the ends (stops: at which ones)"""
    s.add_part(name + "_bed", PAVING, lambda bm: cbox(bm, frame, ((x0 + x1) / 2, 0, 0.2), (x1 - x0, 5.0, 0.5), 0.12), mat="Concrete")
    for side in (-1, 1):
        s.add_part("%s_rail%+d" % (name, side), STEEL, lambda bm, side=side: cbox(bm, frame, ((x0 + x1) / 2, side * 1.75, 0.66), (x1 - x0 - 0.4, 0.5, 0.56), 0.1), mat="Metal", collider=False)
        s.add_part("%s_light%+d" % (name, side), LED, lambda bm, side=side: cbox(bm, frame, ((x0 + x1) / 2, side * 2.68, 0.36), (x1 - x0 - 0.2, 0.16, 0.4), 0.03), shader="KSP/Unlit", collider=False)
    for k in stops:
        x = (x0 + 0.35, x1 - 0.35)[k]
        s.add_part("%s_stop%d" % (name, k), (1, 1, 1), lambda bm, x=x: cbox(bm, frame, (x, 0, 1.0), (0.5, 3.6, 1.1), 0.1), mat="Hazard")


def gantry(s, name, frame, x0, x1, height, accent, trolley, hook, base=3.6, load=True, band=ORANGE):
    """a canister crane: a double beam along the frame's x from x0 to x1 (the middles of its legs) with its underside at
    height, the trolley at `trolley`, its grab holding a canister that stands `hook` above the platform"""
    for k, x in enumerate((x0, x1)):
        for side in (-1, 1):
            s.add_part("%s_leg%d%+d" % (name, k, side), HULL, lambda bm, x=x, side=side: taper(bm, frame(x, side * base, 0.4), frame(x, side * 1.15, height + 0.5), (1.25, 1.1), (0.95, 0.85), frame.m.to_3x3() @ Vector((1, 0, 0))), mat="Hull")
            s.add_part("%s_foot%d%+d" % (name, k, side), accent, lambda bm, x=x, side=side: cbox(bm, frame, (x, side * base, 0.6), (2.2, 2.0, 1.2), 0.3), mat="Hull")
        f = 0.42
        y = base + (1.15 - base) * f
        s.add_part("%s_tie%d" % (name, k), MECH_DARK, lambda bm, x=x, y=y: cbox(bm, frame, (x, 0, 0.4 + (height + 0.1) * f), (0.55, 2 * y, 0.55), 0.12), mat="Mech", collider=False)
        s.add_part("%s_head%d" % (name, k), accent, lambda bm, x=x: cbox(bm, frame, (x + (0.55 if k else -0.55), 0, height + 0.85), (1.1, 3.7, 2.0), 0.3), mat="Hull", collider=False)
    for side in (-1, 1):
        s.add_part("%s_beam%+d" % (name, side), HULL, lambda bm, side=side: cbox(bm, frame, ((x0 + x1) / 2, side * 1.15, height + 0.8), (x1 - x0, 0.8, 1.6), 0.18), mat="Hull")
        s.add_part("%s_track%+d" % (name, side), STEEL, lambda bm, side=side: cbox(bm, frame, ((x0 + x1) / 2, side * 1.15, height + 1.68), (x1 - x0 - 0.2, 0.28, 0.22), 0.03), mat="Metal", collider=False)
        s.add_part("%s_light%+d" % (name, side), LED, lambda bm, side=side: cbox(bm, frame, ((x0 + x1) / 2, side * 1.15, height - 0.06), (x1 - x0 - 3.0, 0.22, 0.14), 0.02), shader="KSP/Unlit", collider=False)
    s.add_part(name + "_trolley", MECH_DARK, lambda bm: cbox(bm, frame, (trolley, 0, height + 2.35), (3.6, 3.6, 1.2), 0.3), mat="Mech", collider=False)
    s.add_part(name + "_trolley_band", accent, lambda bm: cbox(bm, frame, (trolley, 0, height + 2.35), (3.8, 3.8, 0.36), 0.1), mat="Hull", collider=False)
    top = hook + CAN_HEIGHT + 0.45                                      # the grab sits on the canister's port
    for u in (-0.9, 0.9):
        for v in (-0.45, 0.45):
            s.add_part("%s_rope%+d%+d" % (name, u * 2, v * 3), MECH_DARK, lambda bm, u=u, v=v: tube(bm, [frame(trolley + u, v, height + 1.9), frame(trolley + u, v, top + 0.5)], 0.06, 5), mat="Metal", collider=False)
    grab = frame.m @ Matrix.Translation((trolley, 0, top))
    s.add_part(name + "_grab", accent, lambda bm: lathe(bm, None, [(0, 0.02), (2.0, 0.02), (2.15, 0.17), (2.15, 0.5), (1.7, 0.75), (0, 0.75)], 6, matrix=grab), mat="Hull", collider=False)
    for k in range(3):
        m = grab @ Matrix.Rotation(math.radians(120 * k + 30), 4, 'Z')
        s.add_part("%s_claw%d" % (name, k), MECH_DARK, lambda bm, m=m: taper(bm, m @ Vector((1.95, 0, 0.35)), m @ Vector((1.95, 0, -1.25)), (0.7, 0.4), (0.5, 0.3), m.to_3x3() @ Vector((0, 1, 0))), mat="Mech", collider=False)
    if load:
        canister(s, name + "_canister", frame.m @ Matrix.Translation((trolley, 0, hook)), band=band)


def carrier(s, name, frame, load=True, band=ORANGE):
    """a rover with six wheels that carries one canister; drives along the frame's +y, its cab in front"""
    f = frame
    s.add_part(name + "_chassis", MECH_DARK, lambda bm: cbox(bm, f, (0, 0, 1.55), (2.9, 10.4, 0.7), 0.22), mat="Mech")
    for i, y in enumerate((-3.4, 0.1, 3.7)):
        for side in (-1, 1):
            wm = f.m @ Matrix.Translation((side * 1.98, y, 1.1)) @ Matrix.Rotation(math.radians(90), 4, 'Y')
            s.add_part("%s_wheel%d%+d" % (name, i, side), BLACK, lambda bm, wm=wm: lathe(bm, None, [(0, -0.5), (0.8, -0.5), (1.1, -0.28), (1.1, 0.28), (0.8, 0.5), (0, 0.5)], 16, matrix=wm), gloss=0.2, collider=False)
            s.add_part("%s_hub%d%+d" % (name, i, side), ORANGE, lambda bm, wm=wm, side=side: lathe(bm, None, [(0, 0.66 * side), (0.45, 0.6 * side), (0.45, 0)], 8, matrix=wm), mat="Hull", collider=False)
    s.add_part(name + "_bed", STEEL, lambda bm: cbox(bm, f, (0, -2.1, 1.98), (3.3, 4.9, 0.24), 0.06), mat="Metal", collider=False)
    for y in (-4.75, 0.55):
        s.add_part("%s_clamp%d" % (name, y > 0), ORANGE, lambda bm, y=y: cbox(bm, f, (0, y, 2.45), (1.5, 0.45, 1.1), 0.12), mat="Hull", collider=False)
    if load:
        canister(s, name + "_canister", f.m @ Matrix.Translation((0, -2.1, 2.1)), band=band)

    def cab(bm):
        loft(bm, [[f(x * w, y, z) for x, y in ((-1, y0), (1, y0), (1, y1), (-1, y1))] for w, y0, y1, z in ((1.55, 1.9, 5.3, 1.85), (1.6, 1.8, 5.6, 2.7), (1.25, 2.1, 4.5, 4.7))])
    s.add_part(name + "_cab", HULL, cab, mat="Hull")
    # the windscreen follows the sloped front: 1.1 m back over 2 m up
    s.add_part(name + "_glass", WARM, lambda bm: loft(bm, [[f(x * w, y + o, z) for x, z, y, w in ((-1, 3.0, 5.435, 1.3), (1, 3.0, 5.435, 1.3), (1, 4.45, 4.64, 1.1), (-1, 4.45, 4.64, 1.1))] for o in (-0.05, 0.12)]), shader="KSP/Unlit", collider=False)
    for side in (-1, 1):
        s.add_part("%s_eye%+d" % (name, side), LED, lambda bm, side=side: cbox(bm, f, (side * 1.0, 5.52, 2.3), (0.6, 0.22, 0.32), 0.05), shader="KSP/Unlit", collider=False)


# the crew module's tunnel port: of the two ports at the base's corner to the right the one that faces the front side
PORT = Vector((37.5, 7.5 / math.sqrt(3), 0))
PORT_OUT = Vector((math.cos(math.radians(30)), 0.5, 0))


def crew_module(s, accent, length=11.0, gap=6.4, port=PORT, out=PORT_OUT):
    """the crew module: a pressurized hull in line with a tunnel port (default: the one at a 16-cell base's right corner). The passage from its
    door to the port is an airlock like the domes' ("airlock_00"): Foothold shows it only where a tunnel stands there.
    Returns its Hall."""
    c = port - out * (gap + length / 2)
    hall = Hall(s, "crew", Frame(c.x, c.y, math.degrees(math.atan2(out.y, out.x)) - 90), hall_outline(9.4, 5.6, waist=0.45, cant=0.04, shoulder=0.22), length)
    n = 4 if length > 9 else 3
    hall.ribs(n, width=0.6, thick=0.3)
    hall.rib(hall.y1 - 0.6, width=0.9, thick=0.45, color=accent, mat="Hull")
    step = length / n
    for k in range(n - 1):
        y = hall.y0 + step * (k + 1)
        for f in (2, 4):
            hall.glazing(f, y - 0.75, y + 0.75, 0.22, 0.68)
    for f, t in ((1, 0.55), (5, 0.45)):
        hall.light(f, hall.y0 + 1.0, hall.y1 - 1.4, t)
    # the door to the tunnel, as wide as the airlock's tube that grows out of it
    door = domekit.tube_profile(1.16)
    hall.end_plate(1, list(reversed(door)), -0.1, 0.35, accent, "Hull")
    door = domekit.tube_profile(0.96)
    hall.end_plate(1, list(reversed(door)), 0.3, 0.46, MECH_DARK, "Mech")
    hall.end_plate(1, [(-1.5, 1.9), (1.5, 1.9), (1.3, 2.6), (-1.3, 2.6)], 0.4, 0.58, WARM, None, "KSP/Unlit")
    port, out = np.array(port.xy, float), np.array(out.xy, float)
    domekit._airlock(s, 0, port, out, port - out * (gap + 0.4), accent, None)
    return hall


def rows(profile, step=1.2):
    """the profile with its long stretches divided into rows of plates about step high (for turned(style="plate"), which
    fits one plate of the map into each row)"""
    out = [profile[0]]
    for a, b in zip(profile, profile[1:]):
        n = max(1, round(math.hypot(b[0] - a[0], b[1] - a[1]) / step))
        out += [(a[0] + (b[0] - a[0]) * k / n, a[1] + (b[1] - a[1]) * k / n) for k in range(1, n + 1)]
    return out


def control_room(s, name, x, y, z, accent, radius=4.4):
    """a round glazed cab on top of something, z its underside (above the platform): a flared foot, a ribbon of glass, a roof"""
    c = (x, y, T + z)
    r = radius
    s.add_part(name, HULL, lambda bm: sf.turned(bm, c, [(0, 0), (r * 0.5, 0), (r * 0.9, 1.3), (r, 1.9), (r, 2.3), (0, 2.3)], 12, per=2), mat="Hull", own_uv=True)
    s.add_part(name + "_glass", (1, 1, 1), lambda bm: sf.turned(bm, c, [(r - 0.12, 2.25), (r - 0.12, 4.1)], 12, "panes"), mat="Glazing", own_uv=True, collider=False)
    for k in range(12):
        p, q = polar(r - 0.02, 30 * k, T + z + 2.2, (x, y)), polar(r - 0.02, 30 * k, T + z + 4.2, (x, y))
        a = math.radians(30 * k)
        s.add_part("%s_bar%d" % (name, k), MECH_DARK, lambda bm, p=p, q=q, a=a: taper(bm, p, q, (0.26, 0.3), (0.26, 0.3), (-math.sin(a), math.cos(a), 0)), mat="Mech", collider=False)
    s.add_part(name + "_band", accent, lambda bm: lathe(bm, c, ring_profile(r - 0.5, r + 0.4, 4.1, 4.75, 0.12), 12, closed=True), mat="Hull", collider=False)
    s.add_part(name + "_roof", HULL, lambda bm: sf.turned(bm, c, [(0, 4.05), (r - 0.1, 4.05), (r + 0.1, 4.75), (r * 0.64, 5.75), (0, 5.75)], 12, per=2), mat="Hull", own_uv=True)
    s.add_part(name + "_hatch", MECH_DARK, lambda bm: lathe(bm, c, [(r * 0.45, 5.7), (r * 0.45, 6.05), (r * 0.36, 6.25), (0, 6.25)], 12), mat="Mech", collider=False)


def sweep(bm, stations, chamfer=0.22):
    """a beam along a curve: stations (point, width along side, depth, side) get a rectangular section with chamfered
    edges; own_uv"""
    rings, along, profile = [], [0.0], None
    n = len(stations)
    for i, (p, w, d, side) in enumerate(stations):
        t = (stations[min(i + 1, n - 1)][0] - stations[max(i - 1, 0)][0]).normalized()
        o = t.cross(side).normalized()
        c = min(w, d) * chamfer
        w2, d2 = w / 2, d / 2
        section = [(w2 - c, -d2), (w2, -d2 + c), (w2, d2 - c), (w2 - c, d2), (-w2 + c, d2), (-w2, d2 - c), (-w2, -d2 + c), (-w2 + c, -d2)]
        profile = profile or section
        rings.append([bm.verts.new(p + side * u + o * v) for u, v in section])
        if i:
            along.append(along[-1] + (p - stations[i - 1][0]).length)
    for a, b in zip(rings, rings[1:]):
        for k in range(8):
            bm.faces.new((a[k], a[(k + 1) % 8], b[(k + 1) % 8], b[k]))
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    # around the section as one strip: the seam, where it closes, on a corner at the inside
    uv = bm.loops.layers.uv.verify()
    arc = [0.0]
    for a, b in zip(profile, profile[1:] + profile[:1]):
        arc.append(arc[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
    where = {v: (i, j) for i, ring in enumerate(rings) for j, v in enumerate(ring)}
    for f in bm.faces:
        spots = [where[l.vert] for l in f.loops if l.vert in where]
        if len(spots) != len(f.verts):
            continue
        cap = len(spots) == 8
        wrap = {j for _, j in spots} == {0, 7}
        for l, (i, j) in zip(f.loops, spots):
            l[uv].uv = profile[j] if cap else (arc[8 if wrap and j == 0 else j], along[i])


def radiator(s, name, frame, width, z0, z1, accent, strips=5):
    """a standing radiator across the frame's x: a white panel in a dark frame, coolant pipes on both faces, hottest at the foot"""
    w = width / 2
    s.add_part(name, HULL, lambda bm: cbox(bm, frame, (0, 0, (z0 + z1) / 2), (width, 0.34, z1 - z0), 0.05), mat="Louver")
    for k, z in enumerate((z0 - 0.3, z1 + 0.3)):
        s.add_part("%s_rim%d" % (name, k), MECH_DARK, lambda bm, z=z: cbox(bm, frame, (0, 0, z), (width + 0.7, 0.9, 0.7), 0.15), mat="Mech", collider=False)
    for side in (-1, 1):
        s.add_part("%s_post%+d" % (name, side), HULL_GREY, lambda bm, side=side: cbox(bm, frame, (side * (w + 0.1), 0, (z0 + z1) / 2), (0.45, 0.7, z1 - z0), 0.1), mat="Hull", collider=False)
        s.add_part("%s_leg%+d" % (name, side), MECH_DARK, lambda bm, side=side: taper(bm, frame(side * w * 0.68, 0, 0), frame(side * w * 0.68, 0, z0 - 0.3), (0.8, 0.8), (0.6, 0.6)), mat="Mech", collider=False)
    for k in range(strips):
        z = z0 + (z1 - z0) * (k + 0.55) / strips
        hot = 0.75 - 0.9 * k / strips
        for side in (-1, 1):
            build = lambda bm, z=z, side=side: cbox(bm, frame, (0, side * 0.3, z), (width - 0.6, 0.2, 0.32), 0.05)
            if hot > 0.3:
                s.add_part("%s_pipe%d%+d" % (name, k, side), ember(hot), build, shader="KSP/Unlit", collider=False)
            else:
                s.add_part("%s_pipe%d%+d" % (name, k, side), accent if k < strips - 1 else STEEL, build, mat="Hull" if k < strips - 1 else "Metal", collider=False)
    s.add_part(name + "_pump", accent, lambda bm: cbox(bm, frame, (0, 0, 0.55), (2.8, 1.9, 1.1), 0.25), mat="Hull", collider=False)


# ---------------------------------------------------------------- mine

def mine(start):
    """A giant drill screw in its collar. The machine weighs little here, so three arched legs bolted into the rock hold it
    down. The screw lifts the ore into a closed ring; a tube fills canisters, which ride a rail to the crane at the front."""
    s = start("Foothold_Mine_M", "M")
    sx, sy = 7.0, -8.0                              # the shaft
    c = (sx, sy)
    o = (sx, sy, T)
    # the collar around the shaft, lit from inside, with the broken rock in it
    s.add_part("collar", HULL, lambda bm: sf.turned(bm, o, [(12.4, 0), (11.4, 2.4), (9.3, 3.0)], 24, per=2), mat="Hull", own_uv=True, collider="mesh")
    s.add_part("collar_top", MECH_DARK, lambda bm: sf.turned(bm, o, rows([(11.5, 2.3), (11.5, 2.7), (9.5, 3.25), (7.2, 3.25), (7.0, 2.9), (7.0, 0.1)]), 48, "plate"), mat="Mech", own_uv=True, collider="mesh")
    s.add_part("collar_stripe", (1, 1, 1), lambda bm: lathe(bm, o, ring_profile(7.5, 9.1, 3.1, 3.38), 24, closed=True), mat="Hazard", collider=False)
    s.add_part("shaft_glow", MOLTEN, lambda bm: lathe(bm, o, ring_profile(6.75, 7.12, 2.2, 2.75), 24, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("shaft_rock", ORE, lambda bm: sf.heap(bm, (sx, sy, T + 0.1), 7.2, 2.2, seed=11), mat="Soil", collider=False)

    # the drill: a shaft with a screw around it
    drill = s.add_group("turn_drill", o)
    s.add_part("drill_shaft", HULL_GREY, lambda bm: lathe(bm, o, [(0, 0.6), (1.25, 0.6), (1.25, 29.0), (0, 29.0)], 16), mat="Mech", around=c, smooth=True, group=drill)
    per_turn, pitch, z0, z1, r0, r1 = 24, 4.1, 0.8, 26.6, 1.15, 4.3

    def flight(bm, section, short=0):
        """a helical band: section (radius, height) around the axis; short: steps less at both ends"""
        uv = bm.loops.layers.uv.verify()
        n = int((z1 - z0) / pitch * per_turn)
        rings = []
        for i in range(short, n + 1 - short):
            a = 2 * math.pi * i / per_turn
            rings.append([bm.verts.new((sx + r * math.cos(a), sy + r * math.sin(a), T + z0 + pitch * i / per_turn + h)) for r, h in section])
        m = len(section)
        for i in range(len(rings) - 1):
            for k in range(m):
                j = (k + 1) % m
                f = bm.faces.new((rings[i][k], rings[i][j], rings[i + 1][j], rings[i + 1][k]))
                u = [(2 * math.pi * 3.0 / per_turn) * (i + e) for e in (0, 0, 1, 1)]
                q = [section[k], section[j], section[j], section[k]]
                for l, x, (r, h) in zip(f.loops, u, q):
                    l[uv].uv = (x, r + h)
        bm.faces.new(rings[0])
        bm.faces.new(list(reversed(rings[-1])))
    s.add_part("drill_flight", HULL_GREY, lambda bm: flight(bm, [(r0, 0), (r1 - 0.25, -0.12), (r1 - 0.25, 0.22), (r0, 0.5)]), mat="Metal", own_uv=True, smooth=True, collider="mesh", group=drill)
    s.add_part("drill_edge", ORANGE, lambda bm: flight(bm, [(r1 - 0.35, -0.24), (r1 + 0.08, -0.18), (r1 + 0.08, 0.28), (r1 - 0.35, 0.34)], 1), mat="Hull", own_uv=True, smooth=True, collider=False, group=drill)

    # the collector ring, where the screw lets go of the ore
    s.add_part("ring", HULL, lambda bm: sf.turned(bm, o, [(4.9, 8.6), (7.2, 8.2), (8.1, 9.2), (8.1, 11.0), (7.3, 11.9), (4.9, 12.1)], 24, per=2, closed=True), mat="Hull", own_uv=True, collider="mesh")
    s.add_part("ring_band", ORANGE, lambda bm: lathe(bm, o, ring_profile(7.6, 8.3, 9.3, 10.9, 0.12), 24, closed=True), mat="Hull", collider=False)
    s.add_part("ring_inside", MECH_DARK, lambda bm: lathe(bm, o, ring_profile(4.72, 5.3, 8.5, 12.25), 24, closed=True), mat="Mech", around=c, collider=False)
    s.add_part("ring_light", LED, lambda bm: lathe(bm, o, ring_profile(6.9, 7.35, 7.96, 8.3), 24, closed=True), shader="KSP/Unlit", collider=False)

    # three arched legs, each on a foot with four anchors in the rock
    def arch(a, t, inward=0.0):
        pts = ((17.5, 1.2), (21.0, 15.0), (13.5, 30.5), (4.2, 31.0))
        b = ((1 - t) ** 3, 3 * t * (1 - t) ** 2, 3 * t * t * (1 - t), t ** 3)
        r, z = (sum(w * p[k] for w, p in zip(b, pts)) for k in (0, 1))
        return Vector(polar(r - inward, a, T + z, c))
    steps = 18

    def leg_part(name, color, a, t0, t1, grow=0.0, mat="Hull", collider=False):
        side = Vector((-math.sin(math.radians(a)), math.cos(math.radians(a)), 0))
        n = max(1, round((t1 - t0) * steps))
        ts = [t0 + (t1 - t0) * k / n for k in range(n + 1)]
        s.add_part(name, color, lambda bm: sweep(bm, [(arch(a, t), 3.4 - 1.3 * t + grow, 2.7 - 1.0 * t + grow, side) for t in ts]), mat=mat, own_uv=True, collider=collider)
    for i, a in enumerate((90, 210, 330)):
        out = Vector((math.cos(math.radians(a)), math.sin(math.radians(a)), 0))
        side = Vector((-out.y, out.x, 0))
        leg_part("leg%d" % i, HULL, a, 0.0, 1.0, collider="mesh")
        leg_part("leg%d_boot" % i, ORANGE, a, 0.0, 0.115, 0.24)
        for k, t in enumerate((0.30, 0.55, 0.79)):
            leg_part("leg%d_cuff%d" % (i, k), MECH_DARK, a, t, t + 0.045, 0.24, "Mech")
        for q in (-1, 1):
            # a strip of light up both flanks
            s.add_part("leg%d_light%+d" % (i, q), LED, lambda bm, a=a, q=q, side=side: sweep(bm, [(arch(a, t) + side * q * (1.72 - 0.65 * t), 0.14, 0.5, side) for t in [0.15 + 0.012 * k for k in range(11)]]), shader="KSP/Unlit", own_uv=True, collider=False)
        foot = Frame(sx + 17.5 * out.x, sy + 17.5 * out.y, a)
        s.add_part("foot%d" % i, MECH_DARK, lambda bm, foot=foot: loft(bm, [[foot(x * k, y * k, z) for x, y in ((-2.9, -3.6), (3.0, -3.6), (4.4, -2.2), (4.4, 2.2), (3.0, 3.6), (-2.9, 3.6), (-4.2, 2.2), (-4.2, -2.2))] for k, z in ((1.0, 0), (1.0, 0.7), (0.8, 1.6))]), mat="Mech")
        for k, (x, y) in enumerate(((3.1, 2.9), (3.1, -2.9), (-3.0, 2.9), (-3.0, -2.9))):
            top, low = foot(x * 0.9, y * 0.9, 3.9), foot(x * 1.03, y * 1.03, 0)
            d = (top - low).normalized()
            s.add_part("anchor%d_%d" % (i, k), STEEL, lambda bm, low=low, top=top: tube(bm, [low, top], 0.42, 10), mat="Metal", collider=False)
            s.add_part("anchor%d_%d_head" % (i, k), ORANGE, lambda bm, top=top, d=d: tube(bm, [top - d * 1.15, top + d * 0.25], 0.72, 8), mat="Hull")
        # the strut that holds the collector ring
        s.add_part("strut%d" % i, MECH_DARK, lambda bm, a=a, side=side: taper(bm, arch(a, 0.26), polar(7.6, a, T + 10.1, c), (0.95, 0.95), (0.95, 0.95), side), mat="Mech", collider=False)

    # the drive head that turns the drill
    s.add_part("head", HULL, lambda bm: sf.turned(bm, o, [(5.3, 31.6), (5.6, 32.3), (4.4, 33.5), (2.6, 34.3), (0, 34.3)], 16, per=2), mat="Hull", own_uv=True, collider=False)
    s.add_part("head_body", ORANGE, lambda bm: sf.turned(bm, o, [(5.6, 29.4), (5.6, 32.3)], 16, per=2), mat="Hull", own_uv=True, collider=False)
    s.add_part("head_under", MECH_DARK, lambda bm: lathe(bm, o, [(0, 28.3), (4.5, 28.3), (5.6, 29.4)], 16), mat="Mech", around=c, collider=False)
    s.add_part("head_cap", MECH_DARK, lambda bm: lathe(bm, o, [(2.6, 34.1), (2.6, 36.0), (1.8, 36.6), (0, 36.6)], 16), mat="Mech", around=c, collider=False)
    s.add_part("head_hull", MECH_DARK, lambda bm: lathe(bm, o, [(0, 28.3), (5.4, 29.4), (5.4, 32.2), (2.5, 34.2), (2.5, 36.5), (0, 36.5)], 12), mat="Mech")
    for k in range(8):
        a = 45 * k + 22.5
        f = Frame(sx, sy, a)
        s.add_part("motor%d" % k, MECH_DARK, lambda bm, f=f: cbox(bm, f, (5.55, 0, 30.9), (0.8, 1.9, 1.7), 0.2), mat="Mech", collider=False)
    s.add_part("head_light", LED, lambda bm: lathe(bm, o, ring_profile(4.0, 4.62, 28.2, 28.5), 16, closed=True), shader="KSP/Unlit", collider=False)
    sf.beacon(s, "beacon", sx, sy, T + 36.5, 2.2)

    # the ore's closed way: a tube to the filling head, canisters on the rail under it, the crane over the rover pad
    fx, fy, fz = -15.5, sy, 10.1
    s.add_part("transfer", HULL, lambda bm: tube(bm, [(sx - 7.6, fy, T + fz), (fx + 2.4, fy, T + fz)], 1.45, 14), mat="Hull", around=sf.axis_x((0, fy, T + fz)))
    for k, x in enumerate((-4.0, -8.6)):
        s.add_part("transfer_ring%d" % k, ORANGE, lambda bm, x=x: lathe(bm, (x, fy, T + fz), ring_profile(1.2, 1.75, -0.4, 0.4, 0.1), 14, axis='X', closed=True), mat="Hull", collider=False)
    fill = Frame(fx, fy)

    def block(bm, k0, k1, a, b):
        e = ((-3.3, -2.3), (-2.3, -3.3), (2.3, -3.3), (3.3, -2.3), (3.3, 2.3), (2.3, 3.3), (-2.3, 3.3), (-3.3, 2.3))
        loft(bm, [[fill(x * k, y * k, z) for x, y in e] for k, z in ((k0, a), (k1, b))])
    s.add_part("fill", HULL, lambda bm: block(bm, 1.0, 0.8, 7.9, 13.2), mat="Hull")
    s.add_part("fill_band", ORANGE, lambda bm: block(bm, 1.05, 1.03, 8.5, 9.4), mat="Hull", collider=False)
    s.add_part("fill_hatch", MECH_DARK, lambda bm: lathe(bm, (fx, fy, T), [(1.5, 13.1), (1.5, 13.6), (1.2, 13.85), (0, 13.85)], 12), mat="Mech", collider=False)
    s.add_part("fill_spout", MECH_DARK, lambda bm: lathe(bm, (fx, fy, T), [(0, 8.0), (2.1, 8.0), (1.35, 6.9), (1.35, RAIL_TOP + CAN_HEIGHT + 0.5), (0, RAIL_TOP + CAN_HEIGHT + 0.5)], 12), mat="Mech", collider=False)
    s.add_part("fill_light", LED, lambda bm: lathe(bm, (fx, fy, T), ring_profile(2.2, 2.55, 7.76, 8.0), 12, closed=True), shader="KSP/Unlit", collider=False)
    for u in (-1, 1):
        for v in (-1, 1):
            s.add_part("fill_leg%+d%+d" % (u, v), HULL_GREY, lambda bm, u=u, v=v: taper(bm, fill(3.9 * u, 3.4 * v, 0), fill(2.9 * u, 2.6 * v, 8.2), (0.9, 0.9), (0.7, 0.7)), mat="Hull")
            s.add_part("fill_boot%+d%+d" % (u, v), ORANGE, lambda bm, u=u, v=v: taper(bm, fill(3.9 * u, 3.4 * v, 0), fill(3.72 * u, 3.25 * v, 1.5), (1.2, 1.2), (1.1, 1.1)), mat="Hull", collider=False)
    rail = Frame(fx, 0, 90)                          # its x runs to the front
    canister_rail(s, "rail", rail, -12.4, 27.2)
    for k, y in enumerate((fy, -0.6, 6.2)):
        canister(s, "can%d" % k, Matrix.Translation((fx, y, T + RAIL_TOP)))
    crane = Frame(0, 20.5)
    gantry(s, "crane", crane, -20.6, 5.5, 12.4, ORANGE, trolley=-9.0, hook=3.9)
    px = -1.0
    sf.yard(s, "pad", Frame(px - 2.9, 21.0), -7.2, 7.2, -7.4, 7.4, cut=2.4)
    carrier(s, "rover", Frame(px, 21.0, 0, T + 0.24))

    # radiators on the back left: no air to cool the drill
    for k, y in enumerate((-3.2, -10.2, -17.2)):
        radiator(s, "radiator%d" % k, Frame(-25.4, y), 9.2, 2.3, 13.2, ORANGE)
    for k, d in enumerate((0.0, 0.8)):
        s.add_part("coolant%d" % k, (STEEL, ORANGE)[k], lambda bm, d=d: tube(bm, [(-25.4 + d, -3.2, T + 0.55), (-25.4 + d, -21.5 + d, T + 0.55), (sx - 6 + d, -21.5 + d, T + 0.55), (sx - 6 + d, -16.5, T + 0.55)], 0.25, 8), mat="Hull", collider=False)

    # the crew module at the tunnel port, the control cab on its lift column beside the leg
    crew_module(s, ORANGE)
    a = 330
    cab = arch(a, 0.40) + Vector((math.cos(math.radians(60)), math.sin(math.radians(60)), 0)) * 6.4
    s.add_part("lift", HULL, lambda bm: lathe(bm, (cab.x, cab.y, T), [(0, 0), (1.9, 0), (1.9, 0.9), (1.4, 1.4), (1.4, 13.0), (0, 13.0)], 12), mat="Hull", around=(cab.x, cab.y), smooth=True)
    for k, z in enumerate((4.5, 7.5, 10.5)):
        s.add_part("lift_light%d" % k, LED, lambda bm, z=z: lathe(bm, (cab.x, cab.y, T), ring_profile(1.2, 1.54, z, z + 0.35), 12, closed=True), shader="KSP/Unlit", collider=False)
    control_room(s, "cab", cab.x, cab.y, 12.6, ORANGE)
    s.add_part("cab_bridge", MECH_DARK, lambda bm: taper(bm, arch(a, 0.40), (cab.x, cab.y, arch(a, 0.40).z), (1.3, 1.5), (1.3, 1.5), (0, 0, 1)), mat="Mech", collider=False)
    sf.dish(s, "dish", cab.x - 1.2, cab.y - 1.4, T + 18.4, 1.5, heading=250)
    sf.mast(s, "mast1", 27.5, 13.0, towards=(12, 22))
    sf.mast(s, "mast2", -9.0, -28.0, towards=(0, -16))
    sf.mast(s, "mast3", 8.6, 30.5, towards=(4, 20))
    return s


# ---------------------------------------------------------------- metal refinery

def refinery(start):
    """Takes the mine's canisters: a crane sets them on the rail, a big wheel turns them upside down and the ore falls into its
    hub. A spinning furnace separates metal and slag, which little gravity doesn't; a crown of radiators gives off the heat.
    The metal is cast into bars. (Fuel has a refinery of its own.)"""
    s = start("Foothold_Refinery_M", "M")
    # ---- the spin furnace
    sx, sy = 4.5, -12.5
    c, o = (sx, sy), (sx, sy, T)
    s.add_part("base", HULL, lambda bm: sf.turned(bm, o, [(10.6, 0), (10.1, 1.4), (8.6, 2.3)], 24, per=2), mat="Hull", own_uv=True, collider=False)
    s.add_part("base_top", MECH_DARK, lambda bm: sf.turned(bm, o, rows([(8.8, 2.1), (8.8, 2.5), (6.4, 2.5)]), 40, "plate"), mat="Mech", own_uv=True, collider=False)
    s.add_part("base_band", CRIMSON, lambda bm: lathe(bm, o, ring_profile(9.6, 10.55, 0.55, 1.05), 24, closed=True), mat="Hull", collider=False)
    s.add_part("base_hull", MECH_DARK, lambda bm: lathe(bm, o, [(0, 0.05), (10.3, 0.05), (8.5, 2.25), (0, 2.25)], 16), mat="Mech")
    s.add_part("core", MECH_DARK, lambda bm: sf.turned(bm, o, rows([(6.6, 2.3), (6.6, 6.9), (5.5, 8.0), (5.5, 16.9), (6.5, 18.0)]), 24, "plate", details=(1, 2)), mat="Mech", own_uv=True)
    s.add_part("core_band", CRIMSON, lambda bm: sf.turned(bm, o, [(6.5, 17.95), (6.5, 20.3)], 16, per=2), mat="Hull", own_uv=True, collider=False)
    s.add_part("core_roof", HULL, lambda bm: sf.turned(bm, o, [(0, 17.9), (6.4, 18.0), (6.6, 20.2), (5.2, 21.8), (3.3, 22.4), (0, 22.4)], 16, per=2), mat="Hull", own_uv=True)
    s.add_part("core_neck", MECH_DARK, lambda bm: lathe(bm, o, [(3.3, 22.2), (3.3, 24.0), (0, 24.0)], 16), mat="Mech", around=c)
    s.add_part("core_glow", MOLTEN, lambda bm: lathe(bm, o, ring_profile(5.2, 5.68, 8.3, 8.7), 16, closed=True), shader="KSP/Unlit", collider=False)
    # the spinning ring: a closed channel, the melt behind its windows
    ring = s.add_group("turn_ring", o)
    s.add_part("ring_low", MECH_DARK, lambda bm: lathe(bm, o, [(8.6, 9.4), (11.4, 9.0), (12.6, 10.0), (12.6, 10.95), (12.2, 10.95), (8.6, 10.95)], 36, closed=True), mat="Mech", around=c, collider=False, group=ring)
    s.add_part("ring_top", HULL, lambda bm: sf.turned(bm, o, [(12.2, 13.0), (12.6, 13.0), (12.6, 13.9), (11.4, 14.9), (8.6, 14.6), (8.6, 13.0)], 36, per=3, closed=True), mat="Hull", own_uv=True, collider=False, group=ring)
    s.add_part("ring_inside", MECH_DARK, lambda bm: lathe(bm, o, ring_profile(8.45, 9.1, 9.5, 14.5), 36, closed=True), mat="Mech", around=c, collider="mesh", group=ring)
    s.add_part("ring_melt", MOLTEN, lambda bm: lathe(bm, o, ring_profile(11.6, 12.32, 10.8, 13.1), 36, closed=True), shader="KSP/Unlit", collider="mesh", group=ring)
    s.add_part("ring_band", CRIMSON, lambda bm: lathe(bm, o, ring_profile(12.2, 12.78, 12.85, 13.5, 0.1), 36, closed=True), mat="Hull", collider=False, group=ring)
    for k in range(18):
        f = Frame(sx, sy, 20 * k)
        s.add_part("ring_bar%d" % k, MECH_DARK, lambda bm, f=f: cbox(bm, f, (12.38, 0, 11.97), (0.5, 0.8, 2.3), 0.08), mat="Mech", collider=False, group=ring)
    for k in range(6):
        p, q = polar(5.4, 60 * k + 12, T + 11.9, c), polar(8.8, 60 * k + 12, T + 11.9, c)
        s.add_part("ring_arm%d" % k, HULL_GREY, lambda bm, p=p, q=q: taper(bm, p, q, (1.9, 1.5), (2.4, 1.9), (0, 0, 1)), mat="Hull", collider=False, group=ring)
    # the frame that holds the bearing over the ring
    for k, a in enumerate((30, 120, 210, 300)):
        f = Frame(sx, sy, a)
        side = Vector((-math.sin(math.radians(a)), math.cos(math.radians(a)), 0))
        pts = [(14.6, 0.3, 2.1, 1.6), (14.5, 8.0, 1.9, 1.5), (14.0, 14.0, 1.8, 1.4), (12.9, 16.6, 1.75, 1.35), (11.0, 18.3, 1.7, 1.3), (6.1, 19.2, 1.6, 1.3)]
        s.add_part("frame%d" % k, HULL, lambda bm, f=f, side=side: sweep(bm, [(f(r, 0, z), w, d, side) for r, z, w, d in pts]), mat="Hull", own_uv=True, collider="mesh")
        s.add_part("frame%d_boot" % k, CRIMSON, lambda bm, f=f, side=side: sweep(bm, [(f(14.6, 0, 0.3), 2.35, 1.85, side), (f(14.56, 0, 4.0), 2.25, 1.8, side)]), mat="Hull", own_uv=True, collider=False)
        s.add_part("frame%d_foot" % k, MECH_DARK, lambda bm, f=f: cbox(bm, f, (14.6, 0, 0.5), (3.2, 3.6, 1.0), 0.3), mat="Mech")
        s.add_part("frame%d_light" % k, LED, lambda bm, f=f, side=side: sweep(bm, [(f(15.42, 0, 4.6), 0.3, 0.3, side), (f(15.28, 0, 9.0), 0.3, 0.3, side)]), shader="KSP/Unlit", own_uv=True, collider=False)
    # the radiator crown: eight panels, glowing at the root
    for k in range(8):
        a = math.radians(45 * k + 22.5)
        d, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        u = (d * 0.62 + Vector((0, 0, 0.785))).normalized()
        nrm = u.cross(side)
        root = Vector(o) + d * 3.3 + Vector((0, 0, 23.3))
        wide = lambda t: 1.15 + 0.19 * t

        def panel(bm, t0, t1, o0, o1, grow=0.0):
            loft(bm, [[root + side * q * (wide(t) + grow) + u * t + nrm * z for q, t in ((-1, t0), (1, t0), (1, t1), (-1, t1))] for z in (o0, o1)])
        s.add_part("crown%d" % k, HULL, lambda bm, panel=panel: panel(bm, 0, 11.0, -0.14, 0.14), mat="Louver", collider="mesh")
        s.add_part("crown%d_rim" % k, MECH_DARK, lambda bm, panel=panel: panel(bm, 10.9, 11.5, -0.3, 0.3, 0.12), mat="Mech", collider=False)
        for j in range(6):
            t = 0.9 + 1.65 * j
            hot = (1.0, 0.8, 0.6, 0.42, 0, 0)[j]
            for z in (-0.26, 0.26):
                build = lambda bm, panel=panel, t=t, z=z: panel(bm, t, t + 0.5, z - 0.12, z + 0.12, -0.15)
                if hot:
                    s.add_part("crown%d_pipe%d%+d" % (k, j, z * 10), ember(hot), build, shader="KSP/Unlit", collider=False)
                else:
                    s.add_part("crown%d_pipe%d%+d" % (k, j, z * 10), STEEL, build, mat="Metal", collider=False)
        s.add_part("crown%d_arm" % k, MECH_DARK, lambda bm, d=d, side=side, root=root, u=u: taper(bm, Vector(o) + d * 2.6 + Vector((0, 0, 22.8)), root + u * 0.5, (1.0, 0.7), (1.4, 0.5), side), mat="Mech", collider=False)
    s.add_part("crown_core", MOLTEN, lambda bm: lathe(bm, o, [(0, 24.05), (2.4, 24.05), (2.0, 24.4), (0, 24.4)], 16), shader="KSP/Unlit", collider=False)
    sf.beacon(s, "beacon", sx, sy, T + 24.3, 9.4)

    # ---- the canister wheel: takes a canister at the rail and turns it over; its lid always points to the hub
    w = Vector((-18.6, 6.0, T + 11.75))
    reach = w.z - T - RAIL_TOP - 0.3                 # from the hub to the canisters' feet: turning, their corners just clear the rail
    wheel = s.add_group("turn_wheel", w)
    axis = Matrix.Translation(w) @ Matrix.Rotation(math.radians(-90), 4, 'X')        # a lathe's height runs to the front
    for k, y in enumerate((-2.6, 2.6)):
        at = lambda r0, r1, h=0.3, e=0.0, y=y: ring_profile(r0, r1, y - h, y + h, e)
        s.add_part("rim%d" % k, CRIMSON, lambda bm, at=at: lathe(bm, None, at(reach - 0.55, reach + 0.12, 0.3, 0.1), 48, closed=True, matrix=axis), mat="Hull", collider=False, group=wheel)
        s.add_part("rim%d_in" % k, MECH_DARK, lambda bm, at=at: lathe(bm, None, at(reach - 0.8, reach - 0.5, 0.2), 48, closed=True, matrix=axis), mat="Mech", collider=False, group=wheel)
        s.add_part("hub%d" % k, MECH_DARK, lambda bm, at=at: lathe(bm, None, at(3.5, 4.7, 0.34, 0.15), 24, closed=True, matrix=axis), mat="Mech", collider=False, group=wheel)
        for j in range(6):
            b = math.radians(60 * j)
            d = Vector((math.cos(b), 0, math.sin(b)))
            p = w + Vector((0, y, 0))
            s.add_part("spoke%d_%d" % (k, j), HULL, lambda bm, p=p, d=d: taper(bm, p + d * 4.5, p + d * (reach - 0.6), (0.42, 0.55), (0.2, 0.42), (0, 1, 0)), mat="Hull", collider=False, group=wheel)
    s.add_part("hub", HULL, lambda bm: lathe(bm, None, [(0, -2.2), (3.9, -2.2), (3.9, 2.2), (0, 2.2)], 24, matrix=axis), mat="Hull", around=axis, group=wheel)
    for j in range(6):
        b = math.radians(-90 + 60 * j)
        d = Vector((math.cos(b), 0, math.sin(b)))
        m = Matrix.Translation(w + d * reach) @ Matrix((Vector((0, 1, 0)), (-d).cross(Vector((0, 1, 0))), -d)).transposed().to_4x4()
        canister(s, "wheel_can%d" % j, m, wheel)
        s.add_part("wheel_port%d" % j, HULL_GREY, lambda bm, m=m: lathe(bm, None, [(1.2, CAN_HEIGHT + 0.4), (1.45, CAN_HEIGHT + 0.6), (1.45, reach - 3.7), (0, reach - 3.7)], 10, matrix=m), mat="Hull", collider=False, group=wheel)
        for y in (-2.6, 2.6):
            # clamps on the rims
            p = w + d * (reach - 1.9) + Vector((0, y, 0))
            s.add_part("wheel_clamp%d%+d" % (j, y > 0), MECH_DARK, lambda bm, p=p, d=d: taper(bm, p - d * 0.9, p + d * 1.3, (1.3, 0.5), (1.9, 0.5), d.cross(Vector((0, 1, 0)))), mat="Mech", collider=False, group=wheel)
    # its stand and bearings (they don't turn)
    for k, v in enumerate((-1, 1)):
        y = w.y + v * 4.15
        s.add_part("bearing%d" % k, MECH_DARK, lambda bm, v=v: lathe(bm, None, [(0, v * 2.3), (2.7, v * 2.3), (2.7, v * 3.4), (2.1, v * 4.3), (2.1, v * 4.75), (0, v * 4.75)], 16, matrix=axis), mat="Mech")
        for u in (-1, 1):
            foot = Vector((w.x + 7.2 * u, w.y + v * 5.3, T))
            s.add_part("stand%d%+d" % (k, u), HULL, lambda bm, foot=foot, u=u, y=y: taper(bm, foot + Vector((0, 0, 0.4)), (w.x + 1.1 * u, y, w.z), (1.3, 1.1), (1.1, 0.9), (1, 0, 0)), mat="Hull")
            s.add_part("stand%d%+d_foot" % (k, u), CRIMSON, lambda bm, foot=foot: cbox(bm, WORLD, (foot.x, foot.y, 0.55), (2.5, 2.0, 1.1), 0.3), mat="Hull")
    s.add_part("bearing_cap", CRIMSON, lambda bm: lathe(bm, None, [(0, 4.7), (1.6, 4.7), (1.6, 5.0), (1.2, 5.2), (0, 5.2)], 16, matrix=axis), mat="Hull", collider=False)
    # the ore's closed way from the hub to the furnace
    knee = Vector((w.x, w.y - 9.2, w.z))
    end = Vector((sx - 5.6, sy + 1.0, T + 6.2))
    s.add_part("feed", HULL, lambda bm: tube(bm, [w - Vector((0, 4.6, 0)), knee, end], 1.4, 14, 3.0), mat="Hull")
    d = (end - knee).normalized()
    for k, t in enumerate((5.0, 10.0)):
        s.add_part("feed_ring%d" % k, CRIMSON, lambda bm, t=t: tube(bm, [knee + d * t, knee + d * (t + 0.8)], 1.68, 14), mat="Hull", collider=False)
    s.add_part("feed_post", HULL_GREY, lambda bm: taper(bm, (knee.x, knee.y + 0.6, T), (knee.x, knee.y + 0.6, knee.z - 1.0), (1.3, 1.3), (0.8, 0.8)), mat="Hull")

    # ---- the canister rail across under the wheel, and the crane along the rover pad and over the rail's end
    canister_rail(s, "rail", Frame(0, w.y), -31.6, 4.4)
    for k, x in enumerate((-29.4, -5.4)):
        canister(s, "can%d" % k, Matrix.Translation((x, w.y, T + RAIL_TOP)))
    gantry(s, "crane", Frame(0, 0, 90), 0.0, 28.4, 12.8, CRIMSON, trolley=11.2, hook=5.8, base=6.4)
    sf.yard(s, "pad", Frame(0, 20.9), -7.4 + 2.2, 7.4 - 2.2, -7.6, 7.6, cut=2.0)
    carrier(s, "rover", Frame(0, 20.6, 0, T + 0.24))

    # ---- metal: the casting line, bars that cool down on their way, stacks at its end
    lx = 11.6
    cast = Frame(lx, 0)
    s.add_part("caster", HULL, lambda bm: loft(bm, [[cast(x * k, 0.4 + y * k, z) for x, y in ((-2.5, -2.1), (-1.8, -2.8), (1.8, -2.8), (2.5, -2.1), (2.5, 2.1), (1.8, 2.8), (-1.8, 2.8), (-2.5, 2.1))] for k, z in ((1.0, 0), (1.0, 3.6), (0.82, 6.2))]), mat="Hull")
    s.add_part("caster_band", CRIMSON, lambda bm: cbox(bm, cast, (0, 0.4, 3.9), (5.1, 5.7, 0.8), 0.6), mat="Hull", collider=False)
    s.add_part("caster_vent", MECH_DARK, lambda bm: lathe(bm, (lx, 0.4, T), [(1.2, 6.1), (1.2, 6.5), (0.9, 6.75), (0, 6.75)], 12), mat="Mech", collider=False)
    s.add_part("caster_mouth", MOLTEN, lambda bm: cbox(bm, cast, (0, 3.2, 2.15), (3.0, 0.3, 1.1), 0.08), shader="KSP/Unlit", collider=False)
    s.add_part("tap", MECH_DARK, lambda bm: tube(bm, [(lx, 0.2, T + 4.9), (sx + 3.2, sy + 4.8, T + 4.9)], 0.95, 12), mat="Mech", collider=False)
    s.add_part("line", MECH_DARK, lambda bm: cbox(bm, cast, (0, 12.4, 1.3), (3.1, 18.4, 0.5), 0.1), mat="Mech")
    for v in (-1, 1):
        s.add_part("line_rail%+d" % v, HULL, lambda bm, v=v: cbox(bm, cast, (v * 1.75, 12.4, 1.55), (0.35, 18.6, 0.75), 0.1), mat="Hull", collider=False)
    for k, y in enumerate((5.0, 10.0, 15.0, 20.4)):
        s.add_part("line_leg%d" % k, HULL_GREY, lambda bm, y=y: cbox(bm, cast, (0, y, 0.52), (2.6, 0.6, 1.04), 0.1), mat="Hull", collider=False)

    def bar(bm, f, x, y, z, along=True, length=2.5):
        """a cast bar: wider at its foot"""
        r0, r1 = (length / 2, 0.55), (length / 2 - 0.18, 0.38)
        loft(bm, [[f(x + (a if along else b), y + (b if along else a), z + h) for a, b in ((-r[0], -r[1]), (r[0], -r[1]), (r[0], r[1]), (-r[0], r[1]))] for r, h in ((r0, 0), (r1, 0.82))])
    for k in range(8):
        y = 4.9 + 2.15 * k
        hot = (1.0, 0.9, 0.78, 0.64, 0.5, 0.36, 0, 0)[k]
        if hot:
            s.add_part("bar%d" % k, ember(hot), lambda bm, y=y: bar(bm, cast, 0, y, 1.56), shader="KSP/Unlit", collider=False)
        else:
            s.add_part("bar%d" % k, STEEL, lambda bm, y=y: bar(bm, cast, 0, y, 1.56), mat="Metal", collider=False)
    for j, (x, y, layers) in enumerate(((11.6, 25.2, 3), (16.4, 24.6, 4), (16.4, 20.2, 2))):
        f = Frame(x, y)

        def stack(bm, f=f, layers=layers):
            for l in range(layers):
                for q in (-1, 0, 1):
                    bar(bm, f, *((0, q * 1.22) if l % 2 == 0 else (q * 1.22, 0)), 0.22 + 0.84 * l, l % 2 == 0, 3.6)
        s.add_part("stack%d" % j, STEEL, stack, mat="Metal")
        s.add_part("stack%d_pallet" % j, MECH_DARK, lambda bm, f=f: cbox(bm, f, (0, 0, 0.12), (4.0, 4.0, 0.24), 0.04), mat="Mech", collider=False)

    # ---- front left: canisters wait, a rover brings another one from the road's port
    sf.yard(s, "wait", Frame(-22.4, 19.0), -3.2, 3.2, -6.0, 6.0, cut=1.5, line=CRIMSON)
    for k, y in enumerate((16.2, 21.8)):
        canister(s, "wait_can%d" % k, Matrix.Translation((-22.4, y, T + 0.24)))
    carrier(s, "rover2", Frame(-13.4, 21.5, 180, T))
    # ---- back left: power for the furnace (capacitors, transformer) and the slag, cast into blocks
    cap = Frame(-15.5, -20.5, 30)
    s.add_part("bank", PAVING, lambda bm: cbox(bm, cap, (0, 0, 0.2), (13.0, 8.0, 0.5), 0.15), mat="Concrete")
    for k in range(4):
        for q in (-1, 1):
            f = cap(-4.6 + 3.05 * k, 2.0 * q, 0)
            x, y = f.x, f.y
            s.add_part("cap%d%+d" % (k, q), MECH_DARK, lambda bm, x=x, y=y: lathe(bm, (x, y, T), [(1.25, 0.4), (1.25, 5.2), (0.9, 5.7), (0, 5.7)], 12), mat="Mech", around=(x, y))
            s.add_part("cap%d%+d_light" % (k, q), LED, lambda bm, x=x, y=y: lathe(bm, (x, y, T), ring_profile(1.0, 1.38, 3.9, 4.2), 12, closed=True), shader="KSP/Unlit", collider=False)
            s.add_part("cap%d%+d_band" % (k, q), CRIMSON, lambda bm, x=x, y=y: lathe(bm, (x, y, T), ring_profile(1.0, 1.4, 1.0, 1.7, 0.08), 12, closed=True), mat="Hull", collider=False)
            s.add_part("cap%d%+d_pole" % (k, q), STEEL, lambda bm, x=x, y=y: lathe(bm, (x, y, T), [(0.25, 5.6), (0.25, 6.3), (0, 6.35)], 8), mat="Metal", collider=False)
    for q in (-1, 1):
        s.add_part("cap_bus%+d" % q, ORANGE, lambda bm, q=q: cbox(bm, cap, (0.2, 2.0 * q, 6.42), (11.6, 0.7, 0.24), 0.05), mat="Hull", collider=False)
        a = cap(6.0, 2.0 * q, 6.42)
        s.add_part("cap_cable%+d" % q, MECH_DARK, lambda bm, a=a, q=q: tube(bm, [a - Vector((0.6, 0, 0)), a + Vector((1.8, 0.8, 1.2)), Vector((sx - 5.0, sy - 2.0 + 1.4 * q, T + 10.0 - 3.0))], 0.24, 8, 1.2), mat="Metal", collider=False)
    slag = Frame(-27.0, -7.6, 30)
    for k, (x, y) in enumerate(((-1.9, 0.0), (1.9, 0.3), (-0.2, 3.7))):
        for l in range(2 if k != 1 else 1):
            s.add_part("slag%d_%d" % (k, l), ember(0.35) if l and k == 0 else (0.34, 0.27, 0.24), lambda bm, x=x, y=y, l=l: loft(bm, [[slag(x + 0.25 * l + u * w, y + v * w, z + 1.55 * l) for u, v in ((-1.5, -1.5), (1.5, -1.5), (1.5, 1.5), (-1.5, 1.5))] for w, z in ((1.0, 0.0), (0.86, 1.5))]), mat="Soil" if not (l and k == 0) else None, shader="KSP/Unlit" if l and k == 0 else "KSP/Diffuse")

    # ---- the crew module at the tunnel port, the control room on top of it
    hall = crew_module(s, CRIMSON)
    p = hall.f(0, hall.y0 + 4.4, 0)
    s.add_part("cab_stem", MECH_DARK, lambda bm: lathe(bm, (p.x, p.y, T), [(0, 5.3), (2.3, 5.3), (2.1, 6.0), (2.1, 7.2), (0, 7.2)], 12), mat="Mech", collider=False)
    control_room(s, "cab", p.x, p.y, 7.0, CRIMSON, 4.0)
    sf.beacon(s, "cab_mast", p.x + 1.0, p.y, T + 13.1, 2.4)
    sf.mast(s, "mast1", 26.5, 15.5, towards=(14, 20))
    sf.mast(s, "mast2", -28.6, 13.6, towards=(-20, 20))
    sf.mast(s, "mast3", 19.5, -25.0, towards=(8, -18))
    return s


# ---------------------------------------------------------------- fuel refinery

def fuelrefinery(start):
    """Takes the mine's canisters too: two arms swing one over the hub and the ore falls into the roaster, which drives its gases
    out. Twelve cells around the cold tower split them, the tower makes them liquid: fins without air to cool them give the
    heat off. Three heads fill canisters with fuel (crimson), oxidizer (blue) and monopropellant (yellow)."""
    s = start("Foothold_FuelRefinery_M", "M")
    liquids = (CRIMSON, BLUE, YELLOW)
    # ---- the cold tower
    sx, sy = 7.0, -11.0
    c, o = (sx, sy), (sx, sy, T)
    s.add_part("base", HULL_GREY, lambda bm: lathe(bm, o, [(11.4, 0), (11.0, 0.7), (0, 0.7)], 24), mat="Hull")
    s.add_part("base_band", LIME, lambda bm: lathe(bm, o, ring_profile(10.6, 11.42, 0.2, 0.5), 24, closed=True), mat="Hull", collider=False)
    s.add_part("tower", HULL, lambda bm: lathe(bm, o, [(4.3, 0.6), (4.3, 2.4), (3.2, 3.8), (3.2, 14.6), (2.5, 16.0), (2.5, 29.4), (1.5, 31.0), (0, 31.3)], 24), mat="Hull", around=c, smooth=True)
    for k, (z, rr) in enumerate(((5.2, 3.2), (8.2, 3.2), (12.8, 3.2))):
        s.add_part("tower_band%d" % k, LIME if k != 1 else MECH_DARK, lambda bm, z=z, rr=rr: lathe(bm, o, ring_profile(rr - 0.3, rr + 0.3, z, z + 1.0, 0.12), 24, closed=True), mat="Hull" if k != 1 else "Mech", collider=False)
        s.add_part("tower_light%d" % k, LED, lambda bm, z=z, rr=rr: lathe(bm, o, ring_profile(rr - 0.3, rr + 0.18, z + 1.2, z + 1.5), 24, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("tower_head", MECH_DARK, lambda bm: lathe(bm, o, [(1.1, 30.8), (1.1, 31.9), (0.7, 32.3), (0, 32.3)], 12), mat="Mech", collider=False)
    sf.beacon(s, "beacon", sx, sy, T + 32.2, 1.8)
    for k in range(6):
        # cooling fins up the tower
        f = Frame(sx, sy, 60 * k + 30)
        s.add_part("fin%d" % k, HULL, lambda bm, f=f: loft(bm, [[f(x, y, z) for x, z in ((2.3, 16.4), (4.6, 17.6), (6.4, 20.4), (6.4, 27.6), (4.8, 29.2), (2.3, 29.2))] for y in (-0.16, 0.16)]), mat="Louver", collider="mesh")
        s.add_part("fin%d_edge" % k, MECH_DARK, lambda bm, f=f: loft(bm, [[f(x, y, z) for y, z in ((-0.35, z0), (0.35, z0), (0.35, z1), (-0.35, z1))] for x, z0, z1 in ((6.3, 20.2, 27.8), (6.75, 20.5, 27.5))]), mat="Mech", collider=False)
        for j in range(4):
            z = 20.9 + 1.75 * j
            for v in (-1, 1):
                s.add_part("fin%d_pipe%d%+d" % (k, j, v), LED if j % 2 == 0 else LIME, lambda bm, f=f, z=z, v=v: cbox(bm, f, (4.35, 0.27 * v, z), (3.7, 0.2, 0.34), 0.05), shader="KSP/Unlit" if j % 2 == 0 else "KSP/Diffuse", mat=None if j % 2 == 0 else "Hull", collider=False)
    for k in range(12):
        # the cells stand around it; the roaster's pipe comes in where one is left out
        if k == 4:
            continue
        cell = Frame(sx, sy, 30 * k)
        s.add_part("cell%d" % k, HULL, lambda bm, cell=cell: loft(bm, [[cell(8.5 + u * w, v * w, z) for u, v in ((-1.7, -1.0), (-1.4, -1.3), (1.4, -1.3), (1.7, -1.0), (1.7, 1.0), (1.4, 1.3), (-1.4, 1.3), (-1.7, 1.0))] for w, z in ((1.0, 0.6), (1.0, 6.6), (0.78, 7.4))]), mat="Hull")
        s.add_part("cell%d_foot" % k, MECH_DARK, lambda bm, cell=cell: cbox(bm, cell, (8.5, 0, 0.98), (3.7, 2.9, 0.6), 0.12), mat="Mech", collider=False)
        s.add_part("cell%d_band" % k, LIME, lambda bm, cell=cell: cbox(bm, cell, (8.5, 0, 6.35), (3.68, 2.88, 0.4), 0.08), mat="Hull", collider=False)
        for j in range(3):
            s.add_part("cell%d_light%d" % (k, j), LED, lambda bm, cell=cell, j=j: cbox(bm, cell, (10.24, -0.6 + 0.6 * j, 3.7), (0.2, 0.28, 4.2), 0.04), shader="KSP/Unlit", collider=False)
        s.add_part("cell%d_pipe" % k, STEEL, lambda bm, cell=cell: tube(bm, [cell(7.0, 0, 4.9), cell(3.0, 0, 4.9)], 0.3, 8), mat="Metal", collider=False)
        for x in (7.9, 9.1):
            s.add_part("cell%d_pole%d" % (k, x), STEEL, lambda bm, cell=cell, x=x: lathe(bm, (*cell(x, 0, 0).xy, T), [(0.2, 7.3), (0.2, 7.9)], 6), mat="Metal", collider=False)
    for k, x in enumerate((7.9, 9.1)):
        s.add_part("cell_bus%d" % k, ORANGE, lambda bm, x=x: lathe(bm, o, ring_profile(x - 0.2, x + 0.2, 7.85, 8.15), 36, closed=True), mat="Hull", collider=False)

    # ---- the two arms: take a canister at the rail and swing it over; its lid always points to the hub
    w = Vector((-1.0, 6.0, T + 9.5))
    reach = w.z - T - RAIL_TOP - 0.3
    arm = s.add_group("turn_arm", w)
    axis = Matrix.Translation(w) @ Matrix.Rotation(math.radians(-90), 4, 'X')
    s.add_part("hub", HULL, lambda bm: lathe(bm, None, [(0, -2.3), (2.6, -2.3), (2.6, 2.3), (0, 2.3)], 16, matrix=axis), mat="Hull", around=axis, group=arm)
    s.add_part("hub_band", LIME, lambda bm: lathe(bm, None, ring_profile(2.4, 2.78, -0.6, 0.6, 0.08), 16, closed=True, matrix=axis), mat="Hull", collider=False, group=arm)
    for j, u in enumerate((-1, 1)):
        d = Vector((0, 0, u))
        m = Matrix.Translation(w + d * reach) @ Matrix((Vector((0, 1, 0)), (-d).cross(Vector((0, 1, 0))), -d)).transposed().to_4x4()
        canister(s, "arm_can%d" % j, m, arm)
        for v in (-1, 1):
            y = 2.75 * v
            s.add_part("arm%d%+d" % (j, v), HULL, lambda bm, d=d, y=y: taper(bm, w + Vector((0, y, 0)) + d * 1.0, w + Vector((0, y, 0)) + d * (reach - 0.7), (3.6, 0.66), (2.0, 0.6), (1, 0, 0)), mat="Hull", group=arm)
            s.add_part("arm%d%+d_tip" % (j, v), LIME, lambda bm, d=d, y=y: taper(bm, w + Vector((0, y, 0)) + d * (reach - 2.9), w + Vector((0, y, 0)) + d * (reach - 0.5), (2.62, 0.9), (2.3, 0.86), (1, 0, 0)), mat="Hull", collider=False, group=arm)
    for v in (-1, 1):
        s.add_part("arm_plate%+d" % v, MECH_DARK, lambda bm, v=v: lathe(bm, None, [(0, 2.35 * v), (3.1, 2.35 * v), (3.1, 3.25 * v), (0, 3.25 * v)], 16, matrix=axis), mat="Mech", collider=False, group=arm)
    for k, v in enumerate((-1, 1)):
        y = w.y + v * 4.1
        s.add_part("bearing%d" % k, MECH_DARK, lambda bm, v=v: lathe(bm, None, [(0, v * 3.2), (1.8, v * 3.2), (1.8, v * 4.7), (0, v * 4.7)], 16, matrix=axis), mat="Mech")
        for u in (-1, 1):
            foot = Vector((w.x + 5.6 * u, w.y + v * 5.2, T))
            s.add_part("stand%d%+d" % (k, u), HULL, lambda bm, foot=foot, u=u, y=y: taper(bm, foot + Vector((0, 0, 0.4)), (w.x + 0.9 * u, y, w.z), (1.2, 1.0), (1.0, 0.8), (1, 0, 0)), mat="Hull")
            s.add_part("stand%d%+d_foot" % (k, u), LIME, lambda bm, foot=foot: cbox(bm, WORLD, (foot.x, foot.y, 0.55), (2.3, 1.9, 1.1), 0.3), mat="Hull")
    s.add_part("bearing_cap", LIME, lambda bm: lathe(bm, None, [(0, 4.65), (1.3, 4.65), (1.3, 4.95), (1.0, 5.15), (0, 5.15)], 16, matrix=axis), mat="Hull", collider=False)
    # the roaster behind it, and its pipe into the tower
    rx, ry = -1.6, -1.9
    s.add_part("roaster", MECH_DARK, lambda bm: lathe(bm, (rx, ry, T), [(0, 0), (2.5, 0), (2.5, 1.2), (2.1, 1.8), (2.1, 11.0), (1.5, 12.0), (0, 12.0)], 16), mat="Mech", around=(rx, ry))
    for k, z in enumerate((2.6, 3.5, 4.4)):
        s.add_part("roaster_glow%d" % k, ember(1.0 - 0.15 * k), lambda bm, z=z: lathe(bm, (rx, ry, T), ring_profile(1.8, 2.24, z, z + 0.45), 16, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("roaster_band", LIME, lambda bm: lathe(bm, (rx, ry, T), ring_profile(1.9, 2.36, 10.0, 10.8, 0.1), 16, closed=True), mat="Hull", collider=False)
    s.add_part("feed", HULL, lambda bm: tube(bm, [w - Vector((0, 4.5, 0)), (w.x, ry + 0.4, w.z)], 1.2, 14), mat="Hull")
    s.add_part("gas", HULL_GREY, lambda bm: tube(bm, [(rx, ry, T + 6.4), (sx - 1.6, sy + 2.6, T + 6.4)], 0.85, 12), mat="Hull")

    # ---- the rail, the crane over its end and over the rover pad, which is in line with the road's port
    canister_rail(s, "rail", Frame(0, w.y), -18.6, 2.6)
    canister(s, "can", Matrix.Translation((-8.0, w.y, T + RAIL_TOP)))
    gantry(s, "crane", Frame(-15.0, 0, 90), 0.0, 27.6, 12.8, LIME, trolley=11.4, hook=5.8, base=6.2)
    sf.yard(s, "pad", Frame(-15.0, 20.6), -4.9, 4.9, -7.4, 7.4, cut=2.0)
    carrier(s, "rover", Frame(-15.0, 20.4, 0, T + 0.24))

    # ---- three spheres at the back keep what is made
    for k, (x, y) in enumerate(((-29.4, -5.6), (-21.6, -15.8), (-10.6, -25.6))):
        color, c2, r, z = liquids[k], (x, y), 4.5, 6.4
        s.add_part("tank%d" % k, HULL, lambda bm, c2=c2: lathe(bm, (c2[0], c2[1], T), sf.sphere_profile(r, z, 14), 28), mat="Hull", smooth=True, around=c2)
        s.add_part("tank%d_band" % k, color, lambda bm, c2=c2: lathe(bm, (c2[0], c2[1], T), [(p + 0.12 if p > 1 else p, h) for p, h in sf.sphere_profile(r, z, 4, 20, 40)], 28), mat="Hull", smooth=True, collider=False, around=c2)
        s.add_part("tank%d_walk" % k, MECH_DARK, lambda bm, c2=c2: lathe(bm, (c2[0], c2[1], T), ring_profile(r - 0.3, r + 0.8, z - 0.2, z), 28, closed=True), mat="Grating", collider=False)
        s.add_part("tank%d_cradle" % k, MECH_DARK, lambda bm, c2=c2: lathe(bm, (c2[0], c2[1], T), [(0, 0), (r, 0), (r - 0.3, 0.7), (r - 1.6, 0.9), (r - 2.0, 2.6), (0, 2.6)], 12), mat="Mech")
        for j in range(6):
            a = 60 * j + 30
            s.add_part("tank%d_leg%d" % (k, j), HULL_GREY, lambda bm, a=a, c2=c2: taper(bm, polar(r - 0.4, a, T + 0.3, c2), polar(r + 0.05, a, T + z - 0.25, c2), (0.55, 0.7), (0.4, 0.5), (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Hull", collider=False)
        s.add_part("tank%d_valve" % k, MECH, lambda bm, c2=c2: lathe(bm, (c2[0], c2[1], T), [(0.9, z + r - 0.25), (0.9, z + r + 0.45), (0.45, z + r + 0.65), (0.45, z + r + 1.0), (0, z + r + 1.0)], 10), mat="Mech", collider=False)
        d = (Vector((sx, sy)) - Vector(c2)).normalized()
        side = Vector((-d.y, d.x)) * (0.7 * (k - 1))
        s.add_part("tank%d_line" % k, color, lambda bm, c2=c2, side=side: tube(bm, [(c2[0], c2[1], T + 1.1), (sx - 9.0 * d.x + side.x, sy - 9.0 * d.y + side.y, T + 1.1)], 0.32, 10), mat="Hull", collider=False)

    # ---- the filling heads over three bays at the front right, fed from the tower; a rover stands in the middle one, in line
    # with the road's port
    fy, fz, bed = 22.6, 9.1, 2.34                    # the beam, and how high the canisters stand: as on a rover
    for k, x in enumerate((5.7, 11.9, 18.1, 24.4)):
        s.add_part("fill_leg%d" % k, HULL, lambda bm, x=x: taper(bm, (x, fy, T + 0.3), (x, fy, T + fz + 0.3), (0.62, 2.6), (0.62, 1.5), (1, 0, 0)), mat="Hull")
        s.add_part("fill_foot%d" % k, LIME, lambda bm, x=x: cbox(bm, WORLD, (x, fy, 0.5), (0.86, 3.4, 1.0), 0.2), mat="Hull", collider=False)
    s.add_part("fill_beam", HULL, lambda bm: cbox(bm, WORLD, (15.05, fy, fz + 0.75), (19.9, 1.9, 1.5), 0.3), mat="Hull")
    s.add_part("fill_beam_light", LED, lambda bm: cbox(bm, WORLD, (15.05, fy + 1.0, fz + 0.3), (18.6, 0.16, 0.16), 0.02), shader="KSP/Unlit", collider=False)
    for k, (x, color) in enumerate(((8.8, YELLOW), (15.0, CRIMSON), (21.2, BLUE))):
        s.add_part("fill_band%d" % k, color, lambda bm, x=x: cbox(bm, WORLD, (x, fy, fz + 0.75), (2.2, 2.2, 1.8), 0.3), mat="Hull", collider=False)
        s.add_part("fill_head%d" % k, MECH_DARK, lambda bm, x=x: lathe(bm, (x, fy, T), [(0, 7.9), (1.5, 7.9), (1.5, 8.4), (0.9, 8.8), (0.9, fz + 0.2), (0, fz + 0.2)], 12), mat="Mech", collider=False)
        s.add_part("fill_light%d" % k, LED, lambda bm, x=x: lathe(bm, (x, fy, T), ring_profile(1.3, 1.64, 8.02, 8.24), 12, closed=True), shader="KSP/Unlit", collider=False)
        lane = 9.6 + 1.1 * k                         # three pipes side by side over the cells to the front
        s.add_part("fill_pipe%d" % k, color, lambda bm, x=x, lane=lane: tube(bm, [(sx + 0.4, sy + 1.0, T + fz + 1.0), (lane, sy + 7.5, T + fz + 1.0), (lane, 14.0, T + fz + 1.0), (x, 18.6, T + fz + 1.0), (x, fy - 0.8, T + fz + 1.0)], 0.36, 10, 1.2), mat="Hull", collider=False)
        if k != 1:
            s.add_part("fill_stand%d" % k, MECH_DARK, lambda bm, x=x: lathe(bm, (x, fy, T), [(0, 0), (2.5, 0), (2.5, 0.5), (1.5, 1.1), (1.5, 1.7), (2.3, bed), (0, bed)], 6), mat="Mech")
            canister(s, "fill_can%d" % k, Matrix.Translation((x, fy, T + bed)), band=color)
    for y in (3.0, 12.4):
        for x in (8.6, 12.8):
            s.add_part("pipe_post%d%d" % (x, y), HULL_GREY, lambda bm, x=x, y=y: taper(bm, (x, y, T), (x, y, T + fz + 0.5), (0.8, 0.8), (0.55, 0.55)), mat="Hull", collider=False)
        s.add_part("pipe_rack%d" % y, LIME, lambda bm, y=y: cbox(bm, WORLD, (10.7, y, fz + 0.3), (5.2, 0.8, 0.56), 0.12), mat="Hull", collider=False)
    sf.yard(s, "fill_lane", Frame(15.0, 24.6), -2.95, 2.95, -5.6, 6.0, cut=1.0, lights=False)
    carrier(s, "rover_fuel", Frame(15.0, fy + 2.1, 0, T + 0.24), band=CRIMSON)

    # ---- the crew module at the tunnel port, the control room on top of it
    hall = crew_module(s, LIME)
    p = hall.f(0, hall.y0 + 4.4, 0)
    s.add_part("cab_stem", MECH_DARK, lambda bm: lathe(bm, (p.x, p.y, T), [(0, 5.3), (2.3, 5.3), (2.1, 6.0), (2.1, 7.2), (0, 7.2)], 12), mat="Mech", collider=False)
    control_room(s, "cab", p.x, p.y, 7.0, LIME, 4.0)
    sf.beacon(s, "cab_mast", p.x + 1.0, p.y, T + 13.1, 2.4)
    sf.mast(s, "mast1", 27.5, 14.0, towards=(18, 20))
    sf.mast(s, "mast2", -25.6, 19.4, towards=(-16, 22))
    sf.mast(s, "mast3", 20.5, -24.0, towards=(8, -18))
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
        loft(bm, [[(ox + x * k + (grow if x > 0 else -grow), oy + y * k + (grow if y > 0 else -grow), T + z) for x, y in deck] for z in (z0, z1)])
    s.add_part("office_base", MECH_DARK, lambda bm: level(bm, 0.86, 0, 1.0), mat="Mech")
    s.add_part("office1_glass", (1, 1, 1), lambda bm: level(bm, 0.86, 1.0, 3.6), mat="Glazing")
    s.add_part("office1", HULL, lambda bm: level(bm, 1.0, 3.6, 4.8), mat="Hull")
    s.add_part("office2_glass", (1, 1, 1), lambda bm: level(bm, 0.95, 4.8, 7.4), mat="Glazing")
    s.add_part("office2", HULL, lambda bm: loft(bm, [[(ox + x * k, oy + y * k, T + z) for x, y in deck] for k, z in ((1.0, 7.4), (1.03, 7.9), (0.9, 8.7))]), mat="Hull")
    s.add_part("office_band", BLUE, lambda bm: level(bm, 1.0, 4.0, 4.4, 0.14), mat="Hull", collider=False)
    s.add_part("office_light", LED, lambda bm: level(bm, 0.98, 3.42, 3.58), shader="KSP/Unlit", collider=False)
    s.add_part("office_solar", (1, 1, 1), lambda bm: cbox(bm, WORLD, (ox - 0.5, oy, 9.0), (8.0, 15.0, 0.3), 0.05), mat="Solar", collider=False)

    # the crew lock beside the office, in line with the tunnel port in the middle of the side, and the passage to the office
    lock = crew_module(s, BLUE, length=7.6, gap=6.4, port=Vector((37.5, -12.5 * math.sqrt(3), 0)), out=Vector((PORT_OUT.x, -PORT_OUT.y, 0)))
    s.add_part("lock_passage", MECH_DARK, lambda bm: cbox(bm, lock.f, (0, lock.y0 - 1.6, 1.75), (4.2, 4.4, 3.3), 0.4), mat="Mech")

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
    """Fuel comes in the same canisters as the ore, their band in the colour of what is in them: crimson fuel, blue oxidizer, yellow
    monopropellant (as at the fuel refinery). A crane sets them on the rail, a lift in the middle of the storage tower puts
    them into its six bays on three floors; a docking arm over the rail empties them into the tanks."""
    s = start("Foothold_FuelDepot_M", "M")
    fuel, oxidizer, mono = CRIMSON, BLUE, YELLOW
    # ---- the storage tower: six sides, a bay in the middle of each, the lift's shaft in the middle
    tx, ty = -9.0, -8.0
    c, o = (tx, ty), (tx, ty, T)
    floors, storey = (RAIL_TOP, RAIL_TOP + 6.6, RAIL_TOP + 13.2), 6.6
    top = floors[-1] + storey
    bay = 7.8                                        # from the middle of the tower to the middle of a canister
    s.add_part("tower_base", HULL_GREY, lambda bm: lathe(bm, o, [(0, 0), (12.9, 0), (12.3, floors[0]), (0, floors[0])], 6), mat="Hull")
    s.add_part("tower_base_band", VIOLET, lambda bm: lathe(bm, o, ring_profile(12.0, 12.82, 0.3, 0.7), 6, closed=True), mat="Hull", collider=False)
    for k in (-1, 1):
        # the rail goes on over the base up to the lift
        s.add_part("tower_rail%+d" % k, STEEL, lambda bm, k=k: cbox(bm, WORLD, (tx + 1.75 * k, ty + 5.3, floors[0]), (0.5, 10.6, 0.26), 0.03), mat="Metal", collider=False)
    for i, z in enumerate(floors[1:]):
        s.add_part("floor%d" % i, MECH_DARK, lambda bm, z=z: lathe(bm, o, ring_profile(5.4, 12.0, z - 0.5, z), 6, closed=True), mat="Mech", collider="mesh")
        s.add_part("floor%d_edge" % i, HULL, lambda bm, z=z: lathe(bm, o, ring_profile(11.8, 12.5, z - 0.7, z + 0.22, 0.12), 6, closed=True), mat="Hull", collider="mesh")
        s.add_part("floor%d_band" % i, VIOLET, lambda bm, z=z: lathe(bm, o, ring_profile(12.2, 12.64, z - 0.42, z - 0.08), 6, closed=True), mat="Hull", collider=False)
        s.add_part("floor%d_light" % i, LED, lambda bm, z=z: lathe(bm, o, ring_profile(11.0, 11.4, z - 0.66, z - 0.4), 6, closed=True), shader="KSP/Unlit", collider=False)
    for k in range(6):
        a = 60 * k
        side = (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)
        s.add_part("tower_post%d" % k, HULL, lambda bm, a=a, side=side: taper(bm, polar(12.5, a, T + 0.4, c), polar(11.9, a, T + top + 0.3, c), (1.3, 1.5), (1.0, 1.1), side), mat="Hull")
        s.add_part("tower_boot%d" % k, VIOLET, lambda bm, a=a, side=side: taper(bm, polar(12.55, a, T, c), polar(12.42, a, T + 3.0, c), (1.7, 1.9), (1.55, 1.75), side), mat="Hull", collider=False)
        s.add_part("shaft_post%d" % k, MECH_DARK, lambda bm, a=a, side=side: taper(bm, polar(5.5, a, T + 0.9, c), polar(5.5, a, T + top + 0.2, c), (0.6, 0.6), (0.6, 0.6), side), mat="Mech", collider=False)
        s.add_part("shaft_light%d" % k, LED, lambda bm, a=a, side=side: taper(bm, polar(5.12, a, T + 1.2, c), polar(5.12, a, T + top - 0.3, c), (0.16, 0.16), (0.16, 0.16), side), shader="KSP/Unlit", collider=False)
    # the roof with the lift's machine on it
    s.add_part("roof", HULL, lambda bm: lathe(bm, o, [(0, top - 0.3), (12.2, top - 0.3), (12.7, top + 0.2), (12.7, top + 0.8), (7.0, top + 2.4), (0, top + 2.4)], 6), mat="Hull")
    s.add_part("roof_band", VIOLET, lambda bm: lathe(bm, o, ring_profile(12.3, 12.86, top + 0.25, top + 0.7, 0.08), 6, closed=True), mat="Hull", collider=False)
    s.add_part("roof_light", LED, lambda bm: lathe(bm, o, ring_profile(11.3, 11.7, top - 0.45, top - 0.2), 6, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("machine", MECH_DARK, lambda bm: lathe(bm, o, [(5.0, top + 2.2), (4.6, top + 3.9), (3.6, top + 4.4), (0, top + 4.4)], 6), mat="Mech")
    s.add_part("machine_cap", VIOLET, lambda bm: lathe(bm, o, [(2.6, top + 4.3), (2.4, top + 4.9), (0, top + 4.9)], 6), mat="Hull", collider=False)
    sf.beacon(s, "beacon", tx, ty, T + top + 4.8, 2.0)
    # the lift: a platform on its way between the floors, with a canister; a group of its own, it could move
    lift_z = floors[1] + 2.4
    lift = s.add_group("move_lift", (tx, ty, T + lift_z))
    s.add_part("lift", VIOLET, lambda bm: lathe(bm, (tx, ty, T + lift_z), [(0, -0.7), (3.6, -0.7), (4.5, -0.3), (4.5, 0), (0, 0)], 6), mat="Hull", group=lift)
    for k in range(3):
        a = 120 * k
        s.add_part("lift_arm%d" % k, MECH_DARK, lambda bm, a=a: taper(bm, polar(3.0, a, T + lift_z - 0.52, c), polar(5.3, a, T + lift_z - 0.52, c), (0.9, 0.5), (1.1, 0.5), (-math.sin(math.radians(a)), math.cos(math.radians(a)), 0)), mat="Mech", collider=False, group=lift)
    canister(s, "lift_can", Matrix.Translation((tx, ty, T + lift_z)), lift, band=oxidizer)
    # what stands in the bays; the rail comes in through the one at the front (90 degrees) of the lowest floor
    stock = ({30: fuel, 150: oxidizer, 210: mono, 270: fuel, 330: fuel},
             {30: fuel, 90: fuel, 150: oxidizer, 210: oxidizer, 330: fuel},
             {30: oxidizer, 90: oxidizer, 150: mono, 270: oxidizer, 330: mono})
    for i, (z, bays) in enumerate(zip(floors, stock)):
        for k in range(6):
            a = 30 + 60 * k
            f = Frame(tx, ty, a)
            if (i, a) != (0, 90):
                for q in (-1, 1):
                    s.add_part("stop%d_%d%+d" % (i, k, q), MECH_DARK, lambda bm, f=f, z=z, q=q: cbox(bm, f, (bay + 1.7, 1.75 * q, z + 0.45), (1.3, 0.5, 0.9), 0.12), mat="Mech", collider=False)
            if a in bays:
                canister(s, "can%d_%d" % (i, k), Matrix.Translation(polar(bay, a, T + z, c)) @ Matrix.Rotation(math.radians(a), 4, 'Z'), band=bays[a])

    # ---- the rail to the crane over the rover pad; the docking arm that empties canisters on the way
    canister_rail(s, "rail", Frame(tx, 0, 90), 2.9, 27.4, stops=(1,))
    dy = 8.0
    canister(s, "can_dock", Matrix.Translation((tx, dy, T + RAIL_TOP)), band=fuel)
    px = tx + 5.6
    s.add_part("dock", HULL, lambda bm: taper(bm, (px, dy, T), (px, dy, T + 8.6), (2.2, 2.4), (1.5, 1.7)), mat="Hull")
    s.add_part("dock_boot", VIOLET, lambda bm: cbox(bm, WORLD, (px, dy, 0.6), (2.8, 3.0, 1.2), 0.3), mat="Hull", collider=False)
    s.add_part("dock_arm", HULL, lambda bm: taper(bm, (px + 0.9, dy, T + 8.9), (tx - 1.3, dy, T + 8.9), (1.9, 1.3), (1.5, 1.0), (0, 1, 0)), mat="Hull")
    s.add_part("dock_band", VIOLET, lambda bm: cbox(bm, WORLD, (px, dy, 8.9), (1.0, 2.2, 1.6), 0.2), mat="Hull", collider=False)
    s.add_part("dock_bell", MECH_DARK, lambda bm: lathe(bm, (tx, dy, T), [(0, 6.2), (1.5, 6.2), (1.5, 6.9), (0.8, 7.5), (0.8, 8.6), (0, 8.6)], 12), mat="Mech", collider=False)
    s.add_part("dock_light", LED, lambda bm: lathe(bm, (tx, dy, T), ring_profile(1.3, 1.64, 6.45, 6.7), 12, closed=True), shader="KSP/Unlit", collider=False)
    gantry(s, "crane", Frame(0, 20.5), -15.6, 10.2, 12.4, VIOLET, trolley=-2.6, hook=3.9, band=mono)
    sf.yard(s, "pad", Frame(3.4, 21.0), -4.6, 4.6, -7.4, 7.4, cut=2.0)
    carrier(s, "rover", Frame(3.4, 21.0, 0, T + 0.24), band=fuel)

    # ---- the pump house between the docking arm and the tanks
    pump = Hall(s, "pumps", Frame(12.6, -1.6, -90), hall_outline(7.0, 4.6, cant=0.07), 11.0, chamfer=0.5)
    pump.ribs(3, width=0.6, thick=0.3)
    for y in (-1.8, 1.8):
        pump.panel(2, y - 1.2, y + 1.2, 0.15, 0.85, 0.2, MECH, "Louver")
        pump.panel(4, y - 1.2, y + 1.2, 0.15, 0.85, 0.2, MECH, "Louver")
    pump.light(5, -4.8, 4.8, 0.14, 0.15, out=0.4)
    for k, color in enumerate((fuel, oxidizer, mono)):
        x, y = 9.4 + 1.1 * k, dy + 0.9 - 0.9 * k
        s.add_part("main%d" % k, color, lambda bm, x=x, y=y: tube(bm, [(px + 0.5, y, T + 0.8), (x, y, T + 0.8), (x, 0.8, T + 0.8)], 0.28, 10, 0.8), mat="Hull", collider=False)
        # to the pads, into the ground
        s.add_part("supply%d" % k, color, lambda bm, k=k: tube(bm, [(14.4 + k * 0.9, 1.0, T + 0.8), (14.4 + k * 0.9, 9.0 + 0.6 * k, T + 0.8), (14.4 + k * 0.9, 9.0 + 0.6 * k, T)], 0.24, 10, 0.7), mat="Hull", collider=False)
    for k, x in enumerate((0.0, 6.0)):
        s.add_part("main_rack%d" % k, MECH_DARK, lambda bm, x=x: cbox(bm, WORLD, (x, dy, 0.3), (0.6, 3.0, 0.6), 0.1), mat="Mech", collider=False)

    # ---- the cryo tanks: fuel and oxidizer upright in a basin, monopropellant in two lying capsules
    for k, (x, y, color) in enumerate(((13.6, -17.0, fuel), (25.0, -11.0, oxidizer))):
        t, r = (x, y), 4.0
        s.add_part("basin%d" % k, PAVING, lambda bm, t=t: lathe(bm, (t[0], t[1], T), [(0, 0.12), (5.6, 0.12)], 8, start=22.5), mat="Concrete", collider=False)
        s.add_part("basin%d_wall" % k, HULL_GREY, lambda bm, t=t: lathe(bm, (t[0], t[1], T), [(6.5, -0.1), (6.1, 1.0), (5.6, 1.0), (5.5, -0.1)], 8, start=22.5, closed=True), mat="Hull", collider="mesh")
        s.add_part("tank%d" % k, HULL, lambda bm, t=t: lathe(bm, (t[0], t[1], T), sf.capsule_profile(r, 2.4, 17.2, 0.62, 6), 28), mat="Hull", smooth=True, around=t)
        s.add_part("tank%d_stand" % k, MECH_DARK, lambda bm, t=t: lathe(bm, (t[0], t[1], T), [(0, 0.1), (4.0, 0.1), (4.0, 0.8), (3.1, 1.3), (3.1, 3.6), (0, 3.6)], 12), mat="Mech")
        for j in range(6):
            b = 60 * j + 30
            s.add_part("tank%d_strut%d" % (k, j), HULL_GREY, lambda bm, b=b, t=t: taper(bm, polar(4.7, b, T + 0.1, t), polar(4.1, b, T + 6.6, t), (0.6, 0.9), (0.4, 0.45), (-math.sin(math.radians(b)), math.cos(math.radians(b)), 0)), mat="Hull", collider=False)
        for j, z in enumerate((6.4, 13.2)):
            s.add_part("tank%d_ring%d" % (k, j), MECH_DARK, lambda bm, z=z, t=t: lathe(bm, (t[0], t[1], T), ring_profile(3.8, 4.3, z, z + 0.5, 0.1), 28, closed=True), mat="Mech", collider=False)
        s.add_part("tank%d_band" % k, color, lambda bm, t=t: lathe(bm, (t[0], t[1], T), ring_profile(3.8, 4.14, 9.0, 11.4), 28, closed=True), mat="Hull", smooth=False, collider=False, around=t)
        s.add_part("tank%d_vent" % k, MECH, lambda bm, t=t: lathe(bm, (t[0], t[1], T), [(0.9, 16.9), (0.9, 17.8), (0.45, 18.0), (0.45, 18.8), (0, 18.8)], 10), mat="Mech", collider=False)
    s.add_part("feed0", fuel, lambda bm: tube(bm, [(13.6, -12.8, T + 1.5), (13.6, -4.6, T + 1.5)], 0.35, 10), mat="Hull", collider=False)
    s.add_part("feed1", oxidizer, lambda bm: tube(bm, [(21.2, -9.6, T + 1.5), (17.0, -9.6, T + 1.5), (17.0, -4.6, T + 1.5)], 0.35, 10, 1.0), mat="Hull", collider=False)
    for k, y in enumerate((3.6, 10.2)):
        s.add_part("mono%d" % k, HULL, lambda bm, y=y: lathe(bm, (25.0, y, T + 3.2), sf.capsule_profile(2.4, -5.8, 5.8, 0.7, 5), 24, axis='X'), mat="Hull", smooth=True, around=sf.axis_x((25.0, y, T + 3.2)))
        s.add_part("mono%d_band" % k, mono, lambda bm, y=y: lathe(bm, (25.0, y, T + 3.2), ring_profile(2.2, 2.54, -1.3, 1.3), 24, axis='X', closed=True), mat="Hull", collider=False, around=sf.axis_x((25.0, y, T + 3.2)))
        for x in (21.4, 28.6):
            s.add_part("mono%d_cradle%d" % (k, int(x)), MECH_DARK, lambda bm, x=x, y=y: loft(bm, [[(x + q, y + u, T + z) for u, z in ((-2.7, 0), (2.7, 0), (2.5, 2.9), (1.7, 1.45), (0, 0.75), (-1.7, 1.45), (-2.5, 2.9))] for q in (-0.5, 0.5)]), mat="Mech")

    # ---- empty canisters wait on the left, an empty rover fills up at the front right
    sf.yard(s, "spare", Frame(-27.2, 1.5), -3.6, 3.6, -10.0, 10.0, cut=1.5, line=VIOLET)
    for k, (y, color) in enumerate(((-6.0, mono), (0.4, oxidizer), (7.4, fuel))):
        canister(s, "spare%d" % k, Matrix.Translation((-27.2, y, T + 0.24)), band=color)
    st = Frame(18.4, 21.2)
    sf.yard(s, "lane", st, -4.2, 4.2, -6.6, 6.6, 1.5, VIOLET)
    carrier(s, "rover2", Frame(17.9, 21.0, 0, T + 0.24), load=False)
    for q in (-1, 1):
        d = (3.0, 1.9 * q)
        s.add_part("pump%+d" % q, MECH_DARK, lambda bm, d=d: cbox(bm, st, (d[0], d[1], 1.35), (1.1, 1.3, 2.3), 0.25), mat="Mech")
        s.add_part("pump%+d_screen" % q, LED, lambda bm, d=d: cbox(bm, st, (d[0] - 0.58, d[1], 1.95), (0.12, 0.8, 0.5), 0.02), shader="KSP/Unlit", collider=False)
        s.add_part("pump%+d_cap" % q, VIOLET, lambda bm, d=d: cbox(bm, st, (d[0], d[1], 2.6), (1.3, 1.5, 0.4), 0.12), mat="Hull", collider=False)
        s.add_part("hose%+d" % q, BLACK, lambda bm, d=d, q=q: tube(bm, [st(d[0], d[1], 2.7), st(d[0], d[1], 3.4), st(d[0], d[1] + 1.2 * q, 3.4), st(d[0], d[1] + 1.2 * q, 1.0)], 0.09, 6, 0.4), collider=False, gloss=0.3)
    sf.mast(s, "mast1", -24.0, 18.5, towards=(-9, 12))
    sf.mast(s, "mast2", 24.5, -23.0, towards=(14, -12))
    sf.mast(s, "mast3", 25.0, 17.0, towards=(16, 22))
    return s
