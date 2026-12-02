"""
Foothold decoration: small statics that stand anywhere, also in outposts without a colony (requiresColony = false).
They have no platform.

    Foothold_RunwayLight_S   a runway edge light (warm white)
    Foothold_TaxiwayLight_S  a taxiway edge light (blue)
    Foothold_Flag_S          a flag pole with the agency flag (KK's FlagDecal module)

    python tools/models/decoration.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402
import bmesh  # noqa: E402
from foothold_static import box, cylinder  # noqa: E402

args = fs.parse_args()

GREY = (0.45, 0.46, 0.48)
YELLOW = (0.95, 0.75, 0.10)
WHITE = (0.88, 0.88, 0.86)


def edge_light(name, color, title, description):
    s = fs.Static(name, radius=0, folder="Decoration")
    s.add_part("base", GREY, lambda bm: box(bm, (0, 0, 0.1), (0.4, 0.4, 0.2)))
    s.add_part("post", YELLOW, lambda bm: cylinder(bm, (0, 0, 0.375), 0.05, 0.35, segments=8), collider=False, smooth=True)
    s.add_part("lamp", color, lambda bm: cylinder(bm, (0, 0, 0.62), 0.11, 0.16, segments=12, radius2=0.08), shader="KSP/Unlit", collider=False, smooth=True)
    s.finish(title=title, description=description)
    return s


def flag():
    s = fs.Static("Foothold_Flag_S", radius=0, folder="Decoration")
    s.add_part("foot", GREY, lambda bm: cylinder(bm, (0, 0, 0.15), 0.35, 0.3, segments=16))
    s.add_part("pole", WHITE, lambda bm: cylinder(bm, (0, 0, 3.3), 0.06, 6.0, segments=10), smooth=True)
    s.add_part("knob", WHITE, lambda bm: cylinder(bm, (0, 0, 6.35), 0.1, 0.1, segments=10), collider=False, smooth=True)

    # the flag: front and back quads named FlagQuad with 0..1 UVs (KK's FlagDecal puts the agency flag on them).
    # KSP flags are 256 x 160 (1.6 : 1).
    w, h, top = 2.4, 1.5, 6.1
    import bpy
    bm = bmesh.new()
    uv = bm.loops.layers.uv.verify()
    for back in (False, True):
        y = -0.01 if back else 0.01
        vs = [bm.verts.new(p) for p in ((0.07, y, top - h), (0.07 + w, y, top - h), (0.07 + w, y, top), (0.07, y, top))]
        uvs = [(0, 0), (1, 0), (1, 1), (0, 1)]
        if back:
            vs, uvs = list(reversed(vs)), list(reversed(uvs))
        f = bm.faces.new(vs)
        for loop, t in zip(f.loops, uvs):
            loop[uv].uv = t
    bmesh.ops.triangulate(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("FlagQuad")
    bm.to_mesh(mesh)
    bm.free()
    quad = bpy.data.objects.new("FlagQuad", mesh)
    bpy.context.scene.collection.objects.link(quad)
    quad.parent = s.root
    quad.data.materials.append(s.material("flag", "KSP/Diffuse", (1, 1, 1, 1)))
    s.cfg_extra = """
	// the agency flag on FlagQuad
	MODULE
	{
		name = FlagDecal
		namespace = KerbalKonstructs
		textureQuadName = FlagQuad
	}
"""
    s.finish(title="Foothold Flag", description="A flag pole with your agency's flag.")
    return s


# each static starts a new scene: render before making the next
s = edge_light("Foothold_RunwayLight_S", (1.0, 0.9, 0.65), "Foothold Runway Light", "A runway edge light, for dirt runways and landing strips.")
if args.render:
    s.render([("runway_light", (1.6, -1.4, 1.0), (0, 0, 0.3))])
edge_light("Foothold_TaxiwayLight_S", (0.2, 0.45, 1.0), "Foothold Taxiway Light", "A blue taxiway edge light.")
f = flag()
if args.render:
    f.render([("flag", (7, -8, 4.5), (1, 0, 3.5))])
