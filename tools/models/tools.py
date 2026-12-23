"""
Foothold construction tools: small inventory parts (stock cargo system) an engineer on EVA carries and holds in the
hand (FootholdHandTool, src/Core/ToolHand.cs).

    Foothold_Hammer, Foothold_Drill    building (both needed, see buildTools in Settings.cfg)
    Foothold_Pickaxe, Foothold_Shovel  terrain work

White composite and orange over dark rubber and worn steel, like Foothold's buildings. How a model has to stand for
the hand: the handle along z, the working end up, the side it works with (hammer face, drill bit, the shovel's back)
towards +x; GRIP is the height where the hand holds it. Materials are KSP's stock shaders (for the editor icons), two
small textures are made here. Every tool has convex colliders. Writes the .mu files and part configs into
GameData/Foothold/Parts/Tools/.

    python tools/models/tools.py --mu-addon <folder that contains io_object_mu> [--render]
"""
import math
import os
import sys

import bpy  # noqa: E402 (before bmesh)
import bmesh
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402
from scifi import Frame, cbox, lathe, loft, ring_profile, taper, tube  # noqa: E402

args = fs.parse_args()
from io_object_mu.export_mu import export_object  # noqa: E402

PARTS = os.path.join(fs.REPO, "GameData", "Foothold", "Parts", "Tools")
SHELL = (0.90, 0.91, 0.92)
ORANGE = (0.90, 0.30, 0.04)
RUBBER = (0.10, 0.10, 0.11)
STEEL = (0.36, 0.38, 0.41)
EDGE = (0.68, 0.70, 0.73)
LIGHT = (0.55, 0.88, 1.0)
F = Frame(0, 0, 0, z=0.0)   # heights from the model's origin, not from a platform's top
TILE = 0.25                 # the textures repeat every 25 cm


# ---------------------------------------------------------------- textures

def noise(rng, size, cells):
    """smooth tileable noise, 0..1"""
    grid = rng.random((cells, cells))
    t = np.arange(size) * cells / size
    i, f = np.floor(t).astype(int), t - np.floor(t)
    f = f * f * (3 - 2 * f)
    rows = grid[i] * (1 - f)[:, None] + grid[(i + 1) % cells] * f[:, None]
    return rows[:, i] * (1 - f) + rows[:, (i + 1) % cells] * f


def textures(folder):
    rng = np.random.default_rng(11)
    size = 256
    # scuffs: used paint and steel, brightness only (the material's colour tints it)
    v = 0.93 + 0.07 * noise(rng, size, 5) - 0.05 * noise(rng, size, 20) ** 2
    x, y = np.meshgrid(np.arange(size), np.arange(size))
    for _ in range(70):
        px, py, a, length = rng.uniform(0, size), rng.uniform(0, size), rng.uniform(0, math.pi), rng.integers(4, 18)
        depth = rng.uniform(0.86, 0.96)
        for k in range(length):
            v[int(py + k * math.cos(a)) % size, int(px + k * math.sin(a)) % size] *= depth
    worn = fs._save_image("Foothold_ToolWorn", folder, np.repeat(np.clip(v, 0, 1)[..., None], 3, -1))
    # rubber grip: rows of small diamonds
    v = 0.80 + 0.20 * np.sin(2 * np.pi * (x + y) * 32 / size) * np.sin(2 * np.pi * (x - y) * 32 / size)
    grip = fs._save_image("Foothold_ToolGrip", folder, np.repeat(v[..., None], 3, -1))
    return worn, grip


# ---------------------------------------------------------------- parts

class Tool:
    """one tool's model: parts by material, merged on export except the ones with a name of their own"""

    def __init__(self, name):
        self.static = fs.Static(name, side=1, folder=os.path.join("..", "Parts", "Tools"))
        self.root = self.static.root
        self.worn, self.grip = textures(PARTS)
        self.materials = {}
        self.merged = {}

    def material(self, color, kind):
        key = (color, kind)
        if key in self.materials:
            return self.materials[key]
        mat = bpy.data.materials.new("%s_%d" % (kind, len(self.materials)))
        props = mat.mumatprop
        props.shaderName = {"light": "KSP/Unlit", "rubber": "KSP/Diffuse"}.get(kind, "KSP/Specular")
        c = props.color.properties.add()
        c.name = "_Color"
        c.value = tuple(color) + (1,)
        if props.shaderName == "KSP/Specular":
            c = props.color.properties.add()
            c.name = "_SpecColor"
            c.value = (0.55, 0.56, 0.58, 1) if kind == "steel" else (0.22, 0.22, 0.22, 1)
            f = props.float3.properties.add()
            f.name = "_Shininess"
            f.value = 0.35 if kind == "steel" else 0.2
        image = {"light": self.static.white, "rubber": self.grip}.get(kind, self.worn)
        t = props.texture.properties.add()
        t.name = "_MainTex"
        t.tex = image.name
        # the preview
        mat.use_nodes = True
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        bsdf = nodes.get("Principled BSDF")
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = image
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = 1.0
        mix.inputs["B"].default_value = tuple(color) + (1,)
        links.new(tex.outputs["Color"], mix.inputs["A"])
        links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = {"steel": 0.35, "paint": 0.5}.get(kind, 0.9)
        if kind == "light":
            links.new(mix.outputs["Result"], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = 1.0
        self.materials[key] = mat
        return mat

    def part(self, color, build, kind="paint", smooth=True, own=None, origin=(0, 0, 0), around=True):
        """own: a transform of this name with its origin there (it can turn in KSP). around: a round upright part"""
        bm = bmesh.new()
        build(bm)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.00005)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if smooth:
            for f in bm.faces:
                f.smooth = True
            bmesh.ops.split_edges(bm, edges=[e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(38)])
        bm.normal_update()
        uv = bm.loops.layers.uv.verify()
        fs._box_uvs(bm, uv, TILE)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        mat = self.material(color, kind)
        if own:
            bm.transform(Matrix.Translation(-Vector(origin)))
            obj = fs._mesh_object(own, bm, self.root)
            obj.location = origin
            obj.data.materials.append(mat)
            return
        mesh = bpy.data.meshes.new("part")
        bm.to_mesh(mesh)
        bm.free()
        self.merged.setdefault(mat.name, bmesh.new()).from_mesh(mesh)
        bpy.data.meshes.remove(mesh)

    def solid(self, name, build):
        """a convex collider around the shape"""
        shape = bmesh.new()
        build(shape)
        bm = bmesh.new()
        for v in shape.verts:
            bm.verts.new(v.co)
        shape.free()
        bmesh.ops.convex_hull(bm, input=bm.verts, use_existing_faces=False)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context='VERTS')
        bmesh.ops.triangulate(bm, faces=bm.faces)
        assert len(bm.faces) <= 255, name
        col = fs._mesh_object("col_" + name, bm, self.root)
        col.muproperties.collider = 'MU_COL_MESH'
        col.muproperties.isConvex = True
        col.hide_render = True

    def finish(self):
        triangles = 0
        for name, bm in self.merged.items():
            triangles += len(bm.faces)
            fs._mesh_object(name, bm, self.root).data.materials.append(bpy.data.materials[name])
        return triangles


def rod(bm, profile, segments=16, squash=0.78):
    """a turned handle, a little oval so it lies in the hand: wider along x"""
    known = set(bm.verts)
    lathe(bm, (0, 0, 0), profile, segments)
    for v in bm.verts:
        if v not in known:
            v.co.y *= squash


def grip_profile(z0, z1, r, rings=5):
    """a rubber grip with finger grooves and a thicker end"""
    points = [(0, z0), (r * 1.18, z0), (r * 1.28, z0 + 0.008), (r * 1.05, z0 + 0.02)]
    n = 6 * rings
    for k in range(n + 1):
        points.append((r * (1.02 + 0.08 * abs(math.sin(math.pi * k / 6))), z0 + 0.022 + (z1 - z0 - 0.028) * k / n))
    return points + [(r * 0.9, z1), (0, z1)]


def blade(bm, stations, axis_y=True):
    """a forged piece through cross-sections (center, half height, half thickness): flat hexagons, side by side"""
    rings = []
    for (x, y, z), direction, h, t in stations:
        d = Vector(direction).normalized()
        up = Vector((0, 1, 0))
        side = d.cross(up).normalized()          # in the x-z plane, across the piece
        c = Vector((x, y, z))
        rings.append([c + side * h, c + side * h * 0.55 + up * t, c - side * h * 0.55 + up * t, c - side * h, c - side * h * 0.55 - up * t, c + side * h * 0.55 - up * t])
    loft(bm, rings)


# ---------------------------------------------------------------- the tools (the height of the grip comes back)

def hammer(t):
    top = 0.325
    t.part(RUBBER, lambda bm: rod(bm, grip_profile(0.0, 0.15, 0.0165)), "rubber")
    t.part(SHELL, lambda bm: rod(bm, [(0, 0.148), (0.0155, 0.148), (0.0135, 0.20), (0.0135, 0.262), (0.0185, 0.285), (0.0185, 0.312), (0, 0.312)]))
    t.part(ORANGE, lambda bm: rod(bm, [(0, 0.158), (0.0172, 0.158), (0.0166, 0.178), (0, 0.178)]))
    # the head: a waisted steel block, a big face forward, a wedge behind

    def head(bm):
        def ring(x, h, w, z=top):
            c = 0.3
            return [(x, y * w, z + v * h) for y, v in ((-1, -1 + c), (-1 + c, -1), (1 - c, -1), (1, -1 + c), (1, 1 - c), (1 - c, 1), (-1 + c, 1), (-1, 1 - c))]
        loft(bm, [ring(-0.028, 0.021, 0.019), ring(-0.022, 0.024, 0.021), ring(0.022, 0.024, 0.021), ring(0.030, 0.018, 0.017), ring(0.045, 0.018, 0.017)])
        loft(bm, [ring(-0.026, 0.020, 0.018), ring(-0.055, 0.016, 0.014), ring(-0.088, 0.004, 0.019, top - 0.006)])
    t.part(STEEL, head, "steel")
    t.part(EDGE, lambda bm: lathe(bm, (0, 0, top), [(0, 0.043), (0.021, 0.043), (0.0235, 0.048), (0.0235, 0.062), (0.021, 0.067), (0, 0.068)], 20, axis='X'), "steel")
    t.part(ORANGE, lambda bm: cbox(bm, F, (-0.001, 0, top + 0.001), (0.026, 0.0465, 0.034), 0.005))
    t.part(LIGHT, lambda bm: cbox(bm, F, (-0.001, 0, top + 0.001), (0.012, 0.0495, 0.006), 0.001), "light", smooth=False)
    t.solid("handle", lambda bm: rod(bm, [(0, 0), (0.021, 0), (0.021, 0.30), (0, 0.30)], 8))
    t.solid("head", lambda bm: fs.box(bm, (-0.01, 0, top), (0.156, 0.047, 0.048)))
    return 0.075


def drill(t):
    axis = 0.175                                       # height of the bit
    # housing: a turned motor body along x
    body = [(0, -0.088), (0.020, -0.088), (0.029, -0.078), (0.031, -0.05), (0.031, 0.028), (0.028, 0.045), (0.026, 0.05), (0, 0.05)]
    t.part(SHELL, lambda bm: lathe(bm, (0, 0, axis), body, 24, axis='X'))
    t.part(ORANGE, lambda bm: lathe(bm, (0, 0, axis), [(0.0318, 0.0), (0.0326, 0.003), (0.0326, 0.017), (0.0318, 0.02)], 24, axis='X'))
    t.part(RUBBER, lambda bm: lathe(bm, (0, 0, axis), [(0, -0.094), (0.017, -0.094), (0.0245, -0.086), (0.0302, -0.079), (0.0322, -0.066), (0.0312, -0.062)], 24, axis='X'), "rubber")
    # chuck
    t.part(RUBBER, lambda bm: lathe(bm, (0, 0, axis), [(0, 0.05), (0.022, 0.05), (0.0235, 0.056), (0.0235, 0.074), (0.019, 0.084), (0.010, 0.094), (0, 0.094)], 18, axis='X'))
    # grip, a little slanted, and trigger
    f = Vector
    t.part(SHELL, lambda bm: taper(bm, f((-0.022, 0, 0.032)), f((-0.012, 0, axis - 0.018)), (0.040, 0.030), (0.046, 0.034), side=(1, 0, 0), chamfer=0.3))
    t.part(RUBBER, lambda bm: taper(bm, f((-0.0262, 0, 0.045)), f((-0.0195, 0, 0.128)), (0.040, 0.0345), (0.042, 0.0365), side=(1, 0, 0), chamfer=0.3), "rubber")
    t.part(ORANGE, lambda bm: cbox(bm, F, (0.013, 0, 0.128), (0.014, 0.015, 0.030), 0.004))
    # battery with its charge light, the lamp under the chuck
    t.part(RUBBER, lambda bm: cbox(bm, F, (-0.018, 0, 0.018), (0.092, 0.056, 0.030), 0.007))
    t.part(ORANGE, lambda bm: cbox(bm, F, (-0.018, 0, 0.036), (0.078, 0.048, 0.010), 0.003))
    t.part(LIGHT, lambda bm: [cbox(bm, F, (-0.036 + 0.011 * k, 0, 0.020), (0.007, 0.0585, 0.006), 0.001) for k in range(4)], "light", smooth=False)
    t.part(LIGHT, lambda bm: cbox(bm, F, (0.050, 0, axis - 0.030), (0.008, 0.018, 0.007), 0.0015), "light", smooth=False)
    t.part(SHELL, lambda bm: cbox(bm, F, (0.034, 0, axis - 0.0295), (0.030, 0.022, 0.011), 0.003))

    # vents on the sides of the motor
    t.part(RUBBER, lambda bm: [cbox(bm, F, (-0.050 + 0.011 * k, 0, axis), (0.005, 0.0635, 0.022), 0.001) for k in range(4)])

    def bit(bm):                                       # a twisted bit with a point
        rings = []
        for k in range(25):
            x = 0.088 + 0.085 * k / 24
            r = 0.0062 if k < 23 else (0.004 if k == 23 else 0.0004)
            a = math.radians(38 * k)
            rings.append([(x, r * m * math.cos(a + q), axis + r * m * math.sin(a + q)) for q, m in ((0, 1), (0.8, 0.95), (1.5, 0.45), (math.pi, 1), (math.pi + 0.8, 0.95), (math.pi + 1.5, 0.45))])
        loft(bm, rings)
    t.part(EDGE, bit, "steel", own="bit", origin=(0, 0, axis))
    t.solid("body", lambda bm: fs.box(bm, (0.0, 0, axis), (0.19, 0.063, 0.063)))
    t.solid("grip", lambda bm: fs.box(bm, (-0.017, 0, 0.085), (0.05, 0.036, 0.13)))
    t.solid("battery", lambda bm: fs.box(bm, (-0.018, 0, 0.02), (0.092, 0.056, 0.04)))
    return 0.092


def pickaxe(t):
    top = 0.525
    t.part(RUBBER, lambda bm: rod(bm, grip_profile(0.0, 0.20, 0.0165, 7)), "rubber")
    t.part(SHELL, lambda bm: rod(bm, [(0, 0.198), (0.0158, 0.198), (0.0140, 0.26), (0.0140, 0.44), (0.0175, 0.50), (0, 0.50)]))
    t.part(ORANGE, lambda bm: (rod(bm, [(0, 0.212), (0.0172, 0.212), (0.0168, 0.234), (0, 0.234)]), rod(bm, [(0, 0.415), (0.0158, 0.415), (0.0165, 0.430), (0, 0.430)])))

    def curve(x):                                      # the head's arc: its ends hang down
        return top - 1.35 * x * x

    def stations(xs):
        return [((x, 0, curve(x)), (1, 0, -2.7 * x), h, w) for x, h, w in xs]
    # the point forward, the chisel behind
    t.part(STEEL, lambda bm: blade(bm, stations([(-0.150, 0.0105, 0.0125), (-0.10, 0.0125, 0.0115), (-0.05, 0.0165, 0.012), (-0.02, 0.020, 0.0135), (0.02, 0.020, 0.0135), (0.05, 0.0165, 0.012),
                                                (0.10, 0.0125, 0.0100), (0.155, 0.0085, 0.0075)])), "steel")
    t.part(EDGE, lambda bm: blade(bm, stations([(0.154, 0.0086, 0.0076), (0.185, 0.0055, 0.0050), (0.215, 0.0006, 0.0006)])), "steel")
    t.part(EDGE, lambda bm: blade(bm, stations([(-0.190, 0.0010, 0.0250), (-0.175, 0.0050, 0.0190), (-0.149, 0.0106, 0.0126)])), "steel")
    t.part(ORANGE, lambda bm: cbox(bm, F, (0, 0, top - 0.004), (0.044, 0.036, 0.056), 0.007))
    t.part(LIGHT, lambda bm: cbox(bm, F, (0, 0, top - 0.004), (0.020, 0.0385, 0.006), 0.001), "light", smooth=False)
    t.solid("handle", lambda bm: rod(bm, [(0, 0), (0.021, 0), (0.021, 0.52), (0, 0.52)], 8))
    t.solid("front", lambda bm: blade(bm, stations([(0, 0.022, 0.014), (0.10, 0.013, 0.010), (0.215, 0.001, 0.001)])))
    t.solid("back", lambda bm: blade(bm, stations([(-0.190, 0.001, 0.025), (-0.10, 0.013, 0.0115), (0, 0.022, 0.014)])))
    return 0.125


def shovel(t):
    neck = 0.50
    # D handle at the lower end, away from the ground when the blade digs
    t.part(ORANGE, lambda bm: (tube(bm, [(0, -0.046, 0.012), (0, -0.046, 0.040), (0, -0.014, 0.090), (0, 0, 0.100)], 0.0085, 10),
                               tube(bm, [(0, 0.046, 0.012), (0, 0.046, 0.040), (0, 0.014, 0.090), (0, 0, 0.100)], 0.0085, 10)))
    t.part(RUBBER, lambda bm: lathe(bm, (0, 0, 0.012), [(0, -0.056), (0.0115, -0.056), (0.0125, -0.050), (0.0125, 0.050), (0.0115, 0.056), (0, 0.056)], 14, axis='Y'), "rubber")
    t.part(SHELL, lambda bm: rod(bm, [(0, 0.085), (0.0150, 0.085), (0.0150, 0.115), (0.0132, 0.13), (0.0132, neck - 0.02), (0, neck - 0.02)]))
    t.part(RUBBER, lambda bm: rod(bm, [(0.0128, 0.198), (0.0158, 0.203)] + [(0.0158 + 0.0012 * abs(math.sin(math.pi * k / 6)), 0.205 + 0.13 * k / 36) for k in range(37)] + [(0.0158, 0.337), (0.0128, 0.342)]),
           "rubber")
    t.part(ORANGE, lambda bm: rod(bm, [(0.0128, 0.352), (0.0145, 0.354), (0.0145, 0.370), (0.0128, 0.372)]))
    # socket and blade: hollow towards -x (up, when the shovel is held forward), its edge a rounded point
    t.part(STEEL, lambda bm: rod(bm, [(0, neck - 0.075), (0.0165, neck - 0.075), (0.0180, neck - 0.065), (0.0180, neck), (0.010, neck + 0.055), (0, neck + 0.075)]), "steel")

    def half_width(q):
        return 0.082 * (0.86 + 0.14 * min(1.0, q / 0.25)) * (1.0 if q < 0.62 else math.sqrt(max(0.0, 1 - ((q - 0.62) / 0.385) ** 2)))

    def plate_(z0, z1, thickness, rows=14, across=12):
        def build(bm):
            sides = []
            for side in (0.0, thickness):
                grid = []
                for i in range(rows + 1):
                    q = z0 + (z1 - z0) * i / rows
                    w = half_width(q)
                    row = []
                    for k in range(across + 1):
                        u = 2.0 * k / across - 1
                        hollow = 0.030 * (1 - (u * w / 0.082) ** 2) * (0.35 + 0.65 * math.sin(math.pi * min(1.0, 0.15 + 0.75 * (1 - q))))
                        back = -0.020 * (q - 0.35) ** 2 * 2.2
                        row.append(bm.verts.new((hollow - 0.006 + back + side, u * w, neck - 0.012 + 0.235 * q)))
                    grid.append(row)
                sides.append(grid)
            a, b = sides
            for i in range(rows):
                for k in range(across):
                    bm.faces.new((a[i][k], a[i + 1][k], a[i + 1][k + 1], a[i][k + 1]))
                    bm.faces.new((b[i][k], b[i][k + 1], b[i + 1][k + 1], b[i + 1][k]))
            for i in range(rows):
                for k in (0, across):
                    bm.faces.new((a[i][k], b[i][k], b[i + 1][k], a[i + 1][k]))
            for i in (0, rows):
                for k in range(across):
                    bm.faces.new((a[i][k], a[i][k + 1], b[i][k + 1], b[i][k]))
        return build
    t.part(STEEL, plate_(0.0, 0.80, 0.0030), "steel")
    t.part(EDGE, plate_(0.80, 0.998, 0.0030), "steel")
    # treads for the foot on the shoulders
    t.part(ORANGE, lambda bm: [cbox(bm, F, (0.004, k * 0.049, neck - 0.013), (0.020, 0.044, 0.007), 0.002) for k in (-1, 1)])
    t.solid("handle", lambda bm: rod(bm, [(0, 0.03), (0.018, 0.03), (0.018, neck), (0, neck)], 8))
    t.solid("grip", lambda bm: fs.box(bm, (0, 0, 0.03), (0.025, 0.112, 0.06)))
    t.solid("blade", plate_(0.0, 0.99, 0.003, 7, 4))
    return 0.27


# name, model, title, description, packed volume, module values
TOOLS = [
    ("Foothold_Hammer", hammer, "Construction Hammer", "Persuades panels, brackets and the odd airlock into place. Builds colony buildings, together with a drill. Carried by engineers on EVA.", 2,
     "motion = Swing"),
    ("Foothold_Drill", drill, "Construction Drill", "Cordless, with a lamp and a battery that has never been seen empty. Builds colony buildings, together with a hammer. Carried by engineers on EVA.", 3,
     "motion = Drill\n\t\tspinTransform = bit"),
    ("Foothold_Pickaxe", pickaxe, "Pickaxe", "A point for rock, a chisel for everything softer. Breaks up ground for terrain work around colonies and outposts, together with a shovel. Carried by engineers on EVA.", 4,
     "motion = Swing"),
    ("Foothold_Shovel", shovel, "Shovel", "Moves a planet, one load at a time. Levels ground for terrain work around colonies and outposts, together with a pickaxe. Carried by engineers on EVA.", 4,
     "motion = Dig"),
]


def config(name, title, description, volume, values, grip):
    return """// Generated by tools/models/tools.py
PART
{
	name = %(name)s
	module = Part
	author = Foothold
	MODEL
	{
		model = Foothold/Parts/Tools/%(name)s
	}
	rescaleFactor = 1
	node_attach = 0.0, 0.0, 0.0, 0.0, -1.0, 0.0, 0
	TechRequired = generalConstruction
	entryCost = 0
	cost = 60
	category = Cargo
	subcategory = 0
	title = %(title)s
	manufacturer = Foothold
	description = %(description)s
	attachRules = 0,1,0,1,1
	mass = 0.005
	dragModelType = default
	maximum_drag = 0.2
	minimum_drag = 0.2
	angularDrag = 1
	crashTolerance = 20
	maxTemp = 1200
	bulkheadProfiles = srf
	tags = foothold construction tool cargo eva
	MODULE
	{
		name = ModuleCargoPart
		packedVolume = %(volume)d
		stackableQuantity = 1
	}
	// in the hand of a kerbal on EVA: where the hand grips the model
	MODULE
	{
		name = FootholdHandTool
		gripPosition = 0, %(grip)s, 0
		%(values)s
	}
}
""" % {"name": name, "title": title, "description": description, "volume": volume, "values": values, "grip": "%g" % grip}


def picture(t, name, grip, height):
    """the tool in front of a grey wall, with a band where the hand holds it"""
    scene = bpy.context.scene
    world = bpy.data.worlds.new("w")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.45, 0.50, 0.58, 1)
    world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.7
    scene.world = world
    scene.view_settings.view_transform = 'Standard'
    light = bpy.data.lights.new("sun", 'SUN')
    light.energy, light.angle = 3.0, 0.05
    sun = bpy.data.objects.new("sun", light)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(52), 0, math.radians(38))
    lens = bpy.data.cameras.new("cam")
    lens.type = 'ORTHO'
    lens.ortho_scale = height * 1.35
    cam = bpy.data.objects.new("cam", lens)
    scene.collection.objects.link(cam)
    target = Vector((0.0, 0, height / 2))
    cam.location = target + Vector((0.55, -1.0, 0.35))
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 700, 900
    scene.render.filepath = os.path.join(fs.RENDERS, "tool_%s.png" % name.split("_")[1].lower())
    bpy.ops.render.render(write_still=True)


for name, make, title, description, volume, values in TOOLS:
    t = Tool(name)
    grip = make(t)
    triangles = t.finish()
    bpy.context.view_layer.update()
    mu = export_object(t.root, os.path.join(PARTS, name + ".mu"))
    for message in mu.messages:
        print("mu:", message)
    with open(os.path.join(PARTS, name + ".cfg"), "w", newline="\n") as cfg:
        cfg.write(config(name, title, description, volume, values, grip))
    height = max((o.matrix_world @ v.co).z for o in t.root.children for v in o.data.vertices)
    print("written: %s, %.2f m, %d triangles" % (name, height, triangles))
    if args.render:
        picture(t, name, grip, max(height, 0.3))
