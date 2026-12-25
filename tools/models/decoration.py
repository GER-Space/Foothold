"""
Foothold decoration: small statics that stand anywhere, also in outposts without a colony (requiresColony = false).
They have no platform; their feet go into the ground, so they stand on a slope without a gap.

    Foothold_RunwayLight_S   an elevated runway edge light as on real airfields: a base plate on a concrete pad, a thin
                             yellow breakaway post, a yellow lamp holder with a clamp ring, a ribbed clear glass dome;
                             twice the real size (0.8 m), to be seen from a cockpit
    Foothold_TaxiwayLight_S  the taxiway edge light: the same fixture with blue glass
    Foothold_Flag_S          the agency flag (KK's FlagDecal module) on a boom, as on airless worlds, lit from its foot, 8.5 m

    python tools/models/decoration.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import bmesh  # noqa: E402
from mathutils import Vector  # noqa: E402
import foothold_static as fs  # noqa: E402

args = fs.parse_args()
fs.shared_textures()

import scifi as sf  # noqa: E402
from scifi import BLUE, HULL, LED, MECH_DARK, STEEL, WARM, YELLOW, lathe, ring_profile, taper  # noqa: E402

O = (0, 0, 0)
DEEP = 0.15                     # how far the lights' feet go into the ground (no more: KK's preview pictures show it)
DEEP_FLAG = 0.3


def edge_light(name, lamp, glass, title, description):
    s = fs.Static(name, side=1, folder="Decoration")
    s.preview_ground = 0.0
    paint = YELLOW
    # the pad in the ground, the base plate with its bolts
    s.add_part("pad", sf.PAVING, lambda bm: lathe(bm, O, [(0, -DEEP), (0.44, -DEEP), (0.44, 0.03), (0.42, 0.05), (0, 0.05)], 20), gloss=0.15)
    s.add_part("plate", MECH_DARK, lambda bm: lathe(bm, O, [(0.25, 0.03), (0.25, 0.075), (0.235, 0.09), (0, 0.09)], 20), gloss=0.35, collider=False)
    for k in range(6):
        a = math.radians(60 * k + 30)
        s.add_part("bolt%d" % k, STEEL, lambda bm, a=a: lathe(bm, (0.2 * math.cos(a), 0.2 * math.sin(a), 0), [(0.02, 0.08), (0.02, 0.108), (0, 0.108)], 6), gloss=0.5, metal=0.4, collider=False)
    # the breakaway coupling: a nut, the groove where it snaps when a wheel hits it, the thin post
    s.add_part("nut", paint, lambda bm: lathe(bm, O, [(0.085, 0.08), (0.085, 0.145), (0.07, 0.16), (0.045, 0.16)], 6), gloss=0.45, collider=False)
    s.add_part("groove", MECH_DARK, lambda bm: lathe(bm, O, [(0.036, 0.15), (0.036, 0.2)], 12), gloss=0.35, collider=False)
    s.add_part("post", paint, lambda bm: lathe(bm, O, [(0.036, 0.185), (0.052, 0.195), (0.052, 0.43)], 14), gloss=0.45, smooth=True, collider=False)
    # the lamp holder: a cup that opens upwards, the clamp ring that holds the glass, its screw
    s.add_part("cup", paint, lambda bm: lathe(bm, O, [(0.05, 0.4), (0.078, 0.415), (0.09, 0.45), (0.165, 0.525), (0.172, 0.56), (0, 0.56)], 20), gloss=0.45, smooth=True, collider=False)
    s.add_part("clamp", STEEL, lambda bm: lathe(bm, O, ring_profile(0.12, 0.184, 0.548, 0.585, 0.008), 20, closed=True), gloss=0.5, metal=0.4, collider=False)
    s.add_part("screw", STEEL, lambda bm: fs.box(bm, (0.2, 0, 0.566), (0.05, 0.04, 0.03)), gloss=0.5, metal=0.4, collider=False)
    # the glass: a straight drum with horizontal prisms and a round top, the lit lamp inside
    top = [(0.145 * math.cos(a), 0.705 + 0.1 * math.sin(a)) for a in (0.0, 0.35, 0.7, 1.05, 1.35)] + [(0, 0.805)]
    drum = []
    for k in range(5):
        z = 0.58 + 0.025 * k
        drum += [(0.143, z), (0.158, z + 0.008), (0.146, z + 0.024)]
    s.add_part("glass", glass, lambda bm: lathe(bm, O, drum + top, 20), shader="KSP/Alpha/Translucent Specular", collider=False)
    core = [(0.118 * math.cos(a), 0.69 + 0.085 * math.sin(a)) for a in (0.0, 0.4, 0.8, 1.2)] + [(0, 0.775)]
    s.add_part("lamp", lamp, lambda bm: lathe(bm, O, [(0.118, 0.57)] + core, 16), shader="KSP/Unlit", collider=False, smooth=True)
    # the cable from the plate into the ground
    s.add_part("cable", MECH_DARK, lambda bm: sf.tube(bm, [(0.07, 0, 0.12), (0.19, 0, 0.17), (0.31, 0, 0.1), (0.35, 0, 0.02)], 0.016, 6), gloss=0.35, collider=False, smooth=True)
    s.finish(title=title, description=description)
    return s


def runway_light():
    return edge_light("Foothold_RunwayLight_S", (1.0, 0.9, 0.66), (1.0, 0.97, 0.9, 0.3), "Foothold Runway Light", "A runway edge light, for dirt runways and landing strips.")


def taxiway_light():
    return edge_light("Foothold_TaxiwayLight_S", (0.10, 0.34, 1.0), (0.25, 0.45, 1.0, 0.35), "Foothold Taxiway Light", "A blue taxiway edge light.")


# the flag: 1.6 : 1 like KSP's flags (256 x 160), below the boom, between the mast and the boom's end
FLAG_W, FLAG_H = 3.36, 2.1
FLAG_X, FLAG_TOP = 0.24, 7.92


def cloth(u, v):
    """a point of the cloth (u from the mast, v up, both 0..1): hung from the boom, folds that open downwards"""
    down = 1.0 - v
    x = u * FLAG_W
    swing = (0.25 + 0.75 * down) * min(1.0, 0.3 + 2.2 * u)
    y = swing * (0.105 * math.sin(3.7 * x + 0.9 * down) + 0.035 * math.sin(8.3 * x - 1.7 * down + 0.8))
    drop = 0.05 * down * math.sin(math.pi * u)                    # the lower edge sags a little
    return Vector((FLAG_X + x * (1.0 - 0.012 * down), y, FLAG_TOP - down * FLAG_H - drop))


def flag():
    s = fs.Static("Foothold_Flag_S", side=1, folder="Decoration")
    s.preview_ground = 0.0
    s.add_part("foot", MECH_DARK, lambda bm: sf.octagon(bm, O, [(0, -DEEP_FLAG), (1.15, -DEEP_FLAG), (1.15, 0.12), (0.98, 0.26), (0, 0.26)], style="plate"), mat="Mech", own_uv=True)
    s.add_part("foot_light", LED, lambda bm: lathe(bm, O, ring_profile(0.84, 0.93, 0.22, 0.33), 8, start=22.5, closed=True), shader="KSP/Unlit", collider=False)
    s.add_part("socket", HULL, lambda bm: lathe(bm, O, [(0.52, 0.2), (0.52, 0.42), (0.36, 0.62), (0.22, 1.25), (0, 1.25)], 8, start=22.5), gloss=0.55)
    s.add_part("socket_band", BLUE, lambda bm: lathe(bm, O, ring_profile(0.4, 0.56, 0.3, 0.42, 0.03), 8, start=22.5, closed=True), gloss=0.5, collider=False)
    for k in range(4):
        # fins that hold the mast
        a = math.radians(45 + 90 * k)
        d = Vector((math.cos(a), math.sin(a), 0))
        s.add_part("fin%d" % k, HULL, lambda bm, d=d: taper(bm, d * 0.74 + Vector((0, 0, 0.2)), d * 0.2 + Vector((0, 0, 1.55)), (0.12, 0.26), (0.08, 0.12), (-d.y, d.x, 0), 0.02), gloss=0.55, collider=False)
    s.add_part("mast", HULL, lambda bm: lathe(bm, O, [(0.15, 1.2), (0.085, 8.25), (0, 8.25)], 12), gloss=0.6, smooth=True)
    for k, (z, r) in enumerate(((1.45, 0.19), (4.6, 0.155), (FLAG_TOP + 0.13, 0.15))):
        s.add_part("collar%d" % k, MECH_DARK, lambda bm, z=z, r=r: lathe(bm, O, ring_profile(0.05, r, z - 0.12, z + 0.12, 0.03), 12, closed=True), gloss=0.35, collider=False)
    s.add_part("mast_band", BLUE, lambda bm: lathe(bm, O, ring_profile(0.05, 0.15, 4.85, 5.0, 0.015), 12, closed=True), gloss=0.5, collider=False)
    s.add_part("tip", MECH_DARK, lambda bm: lathe(bm, O, [(0.11, 8.2), (0.11, 8.28), (0.06, 8.34), (0, 8.34)], 8), gloss=0.35, collider=False)
    s.add_part("tip_light", LED, lambda bm: lathe(bm, O, sf.sphere_profile(0.09, 8.42, 6), 10), shader="KSP/Unlit", collider=False, smooth=True)
    # the boom, its brace, and the cloth's rings
    z, end = FLAG_TOP + 0.1, FLAG_X + FLAG_W + 0.12
    s.add_part("boom", STEEL, lambda bm: sf.tube(bm, [(0, 0, z), (end, 0, z)], 0.035, 8), gloss=0.55, metal=0.4, collider=False, smooth=True)
    s.add_part("boom_end", BLUE, lambda bm: sf.tube(bm, [(end - 0.02, 0, z), (end + 0.09, 0, z)], 0.055, 8), gloss=0.5, collider=False)
    for k in range(7):
        x = cloth(k / 6 * 0.97 + 0.015, 1.0).x
        s.add_part("ring%d" % k, MECH_DARK, lambda bm, x=x: lathe(bm, (x, 0, z), ring_profile(0.03, 0.052, -0.03, 0.03), 8, axis='X', closed=True), gloss=0.35, collider=False)
        s.add_part("tab%d" % k, MECH_DARK, lambda bm, x=x: fs.box(bm, (x, cloth((x - FLAG_X) / FLAG_W, 1.0).y / 2, z - 0.075), (0.05, 0.03 + abs(cloth((x - FLAG_X) / FLAG_W, 1.0).y), 0.09)), gloss=0.35, collider=False)
    low = cloth(0.0, 0.03)
    s.add_part("tie", MECH_DARK, lambda bm: sf.tube(bm, [(0, 0, low.z), (low.x + 0.03, low.y, low.z)], 0.022, 6), gloss=0.35, collider=False)
    # two spots at the foot, on both sides of the cloth, looking up at it
    for k, side in enumerate((-1, 1)):
        at = Vector((0.62, 0.52 * side, 0.26))
        look = (Vector((FLAG_X + FLAG_W * 0.5, 0, FLAG_TOP - FLAG_H * 0.5)) - at).normalized()
        head = at + Vector((0, 0, 0.2))
        across = look.cross(Vector((0, 0, 1))).normalized()
        s.add_part("spot%d_yoke" % k, MECH_DARK, lambda bm, at=at, head=head: sf.tube(bm, [at - Vector((0, 0, 0.05)), head], 0.045, 6), gloss=0.35, collider=False)
        s.add_part("spot%d" % k, HULL, lambda bm, head=head, look=look, across=across: taper(bm, head - look * 0.12, head + look * 0.14, (0.2, 0.2), (0.3, 0.24), across, 0.03), gloss=0.55, collider=False)
        s.add_part("spot%d_light" % k, WARM, lambda bm, head=head, look=look, across=across: taper(bm, head + look * 0.13, head + look * 0.155, (0.24, 0.18), (0.24, 0.18), across, 0.0),
                   shader="KSP/Unlit", collider=False)

    # the cloth: front and back, named FlagQuad with 0..1 UVs (KK's FlagDecal puts the agency flag on it)
    nu, nv = 28, 8
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    for back in (False, True):
        grid = [[bm.verts.new(cloth(i / nu, j / nv)) for j in range(nv + 1)] for i in range(nu + 1)]
        for i in range(nu):
            for j in range(nv):
                # the front faces -y: from there the flag reads from the mast (left) to the right
                quad = [(i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)]
                if back:
                    quad.reverse()
                f = bm.faces.new([grid[a][b] for a, b in quad])
                f.smooth = True
                for loop, (a, b) in zip(f.loops, quad):
                    loop[uv].uv = ((1 - a / nu) if back else a / nu, b / nv)
    # a hair's breadth between the two sides, against the shadow of one on the other
    bm.normal_update()
    for v in bm.verts:
        v.co += v.normal * 0.006
    bmesh.ops.triangulate(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("FlagQuad")
    bm.to_mesh(mesh)
    bm.free()
    quad = bpy.data.objects.new("FlagQuad", mesh)
    bpy.context.scene.collection.objects.link(quad)
    quad.parent = s.root
    quad.data.materials.append(s.material("flag", "KSP/Diffuse", (1, 1, 1, 1), smooth=0.1))
    s.cfg_extra = """
	// the agency flag on FlagQuad
	MODULE
	{
		name = FlagDecal
		namespace = KerbalKonstructs
		textureQuadName = FlagQuad
	}
"""
    s.finish(title="Foothold Flag", description="Your agency's flag on a lit mast.")
    return s


# each static starts a new scene: render before making the next
for make, name, shots in ((runway_light, "runwaylight", (1.05, -1.2, 0.8)), (taxiway_light, "taxiwaylight", (1.05, -1.2, 0.8)), (flag, "flag", (5.0, -15, 3.2))):
    s = make()
    if args.render:
        s.render([(name, shots, {"flag": (1.2, 0, 4.4)}.get(name, (0, 0, 0.36)))] + ([("flag_foot", (2.6, -2.8, 1.9), (0.1, 0, 0.7))] if name == "flag" else []))
