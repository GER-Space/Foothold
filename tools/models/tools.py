"""
Foothold construction tools: small inventory parts (stock cargo system) an engineer on EVA carries and holds in the
hand (FootholdHandTool, src/Core/ToolHand.cs).

    Foothold_Hammer, Foothold_Drill    building (both needed, see buildTools in Settings.cfg)
    Foothold_Pickaxe, Foothold_Shovel  terrain work

White composite and orange over dark rubber and worn steel, like Foothold's buildings. How a model has to stand for
the hand: the handle along z, the working end up, the side it works with (hammer face, drill bit, the shovel's back)
towards +x; each function returns the height where the hand grips it.

Every tool is built twice: detailed (part) and as a light shell around it (low). Cycles bakes the detailed one into the
light one's textures: <name>.png (colour with ambient occlusion, gloss in alpha) and <name>_NRM.png (KSP takes a PNG
whose name ends in NRM as a normal map). Only the light one is exported: one material (KSP/Bumped Specular), its lamps
apart (KSP/Unlit), and convex colliders. Parts are baked group by group, so neighbours don't show up on each other.
Writes the .mu files, textures and part configs into GameData/Foothold/Parts/Tools/.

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
from scifi import lathe, loft, taper, tube  # noqa: E402

args = fs.parse_args()
from io_object_mu.export_mu import export_object  # noqa: E402

PARTS = os.path.join(fs.REPO, "GameData", "Foothold", "Parts", "Tools")
# as they come out in the textures (sRGB)
SHELL = (0.92, 0.93, 0.94)
ORANGE = (0.94, 0.52, 0.14)
RUBBER = (0.20, 0.20, 0.21)
STEEL = (0.47, 0.49, 0.52)
EDGE = (0.76, 0.78, 0.80)
LIGHT = (0.55, 0.88, 1.0)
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

SIZE = 512                  # pixels of a tool's textures
BAKE = 2 * SIZE              # baked larger and scaled down: smooth edges
REACH = 0.005               # the bake looks this far from the light shell for the detailed surface (m)
GLOSS = {"steel": 1.0, "paint": 0.45, "rubber": 0.12}


class Tool:
    """one tool: detailed parts, the light shell they are baked onto, lamps and colliders"""

    def __init__(self, name):
        self.name = name
        self.static = fs.Static(name, side=1, folder=os.path.join("..", "Parts", "Tools"))
        self.root = self.static.root
        self.worn, self.grip = textures(os.path.join(fs.RENDERS, "bake"))
        self.group = "handle"          # parts and shells made from now on belong to it
        self.materials = {}
        self.detailed = {}             # group: objects
        self.shells = []               # (group, object, own transform or None)
        self.lamps = None

    def material(self, color, kind):
        """a detailed part's material: its colour, or for the second bake its gloss, comes out as emission"""
        key = (color, kind)
        if key in self.materials:
            return self.materials[key]
        mat = bpy.data.materials.new("%s_%d" % (kind, len(self.materials)))
        mat.use_nodes = True
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        bsdf = nodes.get("Principled BSDF")
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = self.grip if kind == "rubber" else self.worn
        tex.image.colorspace_settings.is_data = True      # the colours are baked as the numbers they are
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = 1.0
        mix.inputs["B"].default_value = tuple(color) + (1,)
        links.new(tex.outputs["Color"], mix.inputs["A"])
        screen = nodes.new("ShaderNodeGamma")             # for the pictures: the numbers are screen colours
        screen.inputs["Gamma"].default_value = 2.2
        links.new(mix.outputs["Result"], screen.inputs["Color"])
        links.new(screen.outputs["Color"], bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = {"steel": 0.35, "paint": 0.5}.get(kind, 0.9)
        # the grip's diamonds, scratches and dents are relief too
        bump = nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 1.0
        bump.inputs["Distance"].default_value = 0.0012 if kind == "rubber" else 0.0006
        links.new(tex.outputs["Color"], bump.inputs["Height"])
        links.new(bump.outputs["Normal"], bsdf.inputs["Normal"])
        glow = nodes.new("ShaderNodeEmission")
        glow.name = "bake"
        links.new(mix.outputs["Result"], glow.inputs["Color"])
        self.materials[key] = mat
        return mat

    def part(self, color, build, kind="paint", smooth=True):
        """a detailed part, or a lamp (kind "light"), which is exported as it is"""
        bm = bmesh.new()
        build(bm)
        if kind == "light":
            uv = bm.loops.layers.uv.verify()
            for f in bm.faces:
                for l in f.loops:
                    l[uv].uv = (0.5, 0.5)
            mesh = bpy.data.meshes.new("lamp")
            bm.to_mesh(mesh)
            bm.free()
            self.lamps = self.lamps or bmesh.new()
            self.lamps.from_mesh(mesh)
            self.lamp_color = color
            return
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.00005)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if smooth:
            for f in bm.faces:
                f.smooth = True
            bmesh.ops.split_edges(bm, edges=[e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(38)])
        bm.normal_update()
        fs._box_uvs(bm, bm.loops.layers.uv.verify(), TILE)
        obj = fs._mesh_object("detail", bm, None)
        obj.data.materials.append(self.material(color, kind))
        self.detailed.setdefault(self.group, []).append(obj)

    def low(self, build, seam=None, hard=50, own=None, origin=(0, 0, 0), straight=None, facing=None):
        """the light shell of the current group. seam(co): a texture seam runs along the edges between such corners;
        edges sharper than hard degrees are hard and seams. own: a transform of this name with its origin there.
        straight: (axis, center, from, to): between these heights the bake looks square to the axis. Along the averaged
        normals of a few corners it would look aslant, and straight details come out wavy. facing: an open sheet that
        looks this way, baked from there"""
        bm = bmesh.new()
        build(bm)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.00005)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        if facing:
            if sum(f.calc_area() * f.normal.dot(Vector(facing)) for f in bm.faces) < 0:
                bmesh.ops.reverse_faces(bm, faces=bm.faces)
        else:
            outwards(bm)
        for f in bm.faces:
            f.smooth = True
        for e in bm.edges:
            sharp = len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(hard)
            e.smooth = not sharp
            e.seam = sharp or (seam is not None and seam(e.verts[0].co) and seam(e.verts[1].co))
        # now, not on export: the bake has to see the same diagonals, or straight details come out in zigzag
        bmesh.ops.triangulate(bm, faces=bm.faces)
        bm.loops.layers.uv.verify()
        bm.normal_update()
        cage = bm.copy()
        for v in cage.verts:
            d = Vector(facing) if facing else v.normal.copy()
            if straight:
                axis, center, z0, z1 = straight
                i = "xyz".index(axis)
                if z0 < v.co[i] < z1:
                    d = v.co - Vector(center)
                    d[i] = 0.0
                    d.normalize()
            v.co += d * REACH
        cage = fs._mesh_object("cage", cage, None)
        cage.hide_render = True
        obj = fs._mesh_object("shell", bm, None)
        obj["cage"] = cage.name
        self.shells.append((self.group, obj, own, origin))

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

    # --- baking

    def unwrap(self):
        """all shells share one texture"""
        bpy.ops.object.select_all(action='DESELECT')
        for _, obj, _, _ in self.shells:
            obj.select_set(True)
        bpy.context.view_layer.objects.active = self.shells[0][1]
        bpy.ops.object.mode_set(mode='EDIT')
        bpy.ops.mesh.select_all(action='SELECT')
        bpy.ops.uv.select_all(action='SELECT')
        bpy.ops.uv.unwrap(method='ANGLE_BASED', margin=0.0)
        bpy.ops.uv.select_all(action='SELECT')
        bpy.ops.uv.average_islands_scale()
        bpy.ops.uv.pack_islands(rotate=True, margin_method='FRACTION', margin=8.0 / SIZE)
        bpy.ops.object.mode_set(mode='OBJECT')

    def bake(self, kind, samples):
        """one map of all groups: BAKE x BAKE x 3 (row 0 at the bottom), and where it was hit"""
        img = bpy.data.images.new("bake_" + kind, BAKE, BAKE, alpha=True, float_buffer=True)
        img.colorspace_settings.name = 'Non-Color'
        img.generated_color = (0, 0, 0, 0)
        mat = bpy.data.materials.new("target_" + kind)
        mat.use_nodes = True
        node = mat.node_tree.nodes.new("ShaderNodeTexImage")
        node.image = img
        mat.node_tree.nodes.active = node
        scene = bpy.context.scene
        scene.render.engine = 'CYCLES'
        scene.cycles.device = 'CPU'
        scene.cycles.samples = samples
        scene.render.bake.margin = 0
        for group, obj, _, _ in self.shells:
            obj.data.materials.clear()
            obj.data.materials.append(mat)
            obj.hide_render = False
            bpy.ops.object.select_all(action='DESELECT')
            for o in self.detailed[group]:
                o.select_set(True)
            obj.select_set(True)
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.bake(type=kind, use_selected_to_active=True, use_cage=True, cage_object=obj["cage"], max_ray_distance=2.2 * REACH,
                                margin=0, use_clear=False, normal_space='TANGENT')
            obj.hide_render = True
        data = np.empty(BAKE * BAKE * 4, np.float32)
        img.pixels.foreach_get(data)
        data = data.reshape(BAKE, BAKE, 4)
        return data[..., :3].copy(), data[..., 3] > 0.5

    def emit(self, gloss):
        """what the detailed materials give off in the next bake: their colour, their gloss, or nothing (None)"""
        for (_, kind), mat in self.materials.items():
            nodes, links = mat.node_tree.nodes, mat.node_tree.links
            out = nodes.get("Material Output")
            if gloss is None:
                links.new(nodes.get("Principled BSDF").outputs[0], out.inputs["Surface"])
                continue
            glow = nodes.get("bake")
            if gloss:
                for l in list(glow.inputs["Color"].links):
                    links.remove(l)
                glow.inputs["Color"].default_value = (GLOSS[kind],) * 3 + (1,)
            links.new(glow.outputs[0], out.inputs["Surface"])

    def make_textures(self):
        world = bpy.data.worlds.new("ao")
        world.light_settings.distance = 0.03
        bpy.context.scene.world = world
        self.unwrap()
        for _, obj, _, _ in self.shells:
            obj.hide_render = True
        self.emit(False)
        color, hit = self.bake('EMIT', 1)
        self.emit(None)
        normal, _ = self.bake('NORMAL', 1)
        shade, _ = self.bake('AO', 64)
        self.emit(True)
        gloss, _ = self.bake('EMIT', 1)
        color = color * (0.45 + 0.55 * shade[..., :1])
        # a miss leaves black: not a normal of length 1
        found = np.abs(np.linalg.norm(normal * 2 - 1, axis=-1) - 1.0) < 0.3
        maps = [spread(m, hit & found) for m in (color, normal, gloss)]
        maps = [m.reshape(SIZE, BAKE // SIZE, SIZE, BAKE // SIZE, 3).mean(axis=(1, 3)) for m in maps]
        relief = maps[1] * 2 - 1
        maps[1] = relief / np.maximum(np.linalg.norm(relief, axis=-1, keepdims=True), 1e-4) * 0.5 + 0.5
        color = np.concatenate([maps[0], maps[2][..., :1]], axis=-1)
        self.color = save(self.name, color)
        self.normal = save(self.name + "_NRM", np.concatenate([maps[1], np.ones((SIZE, SIZE, 1))], axis=-1))
        self.normal.colorspace_settings.is_data = True

    def finish(self):
        """bakes, throws the detailed parts away and puts the light tool under the root; vertices in KSP come from
        the exported file"""
        self.make_textures()
        self.detail_count = sum(len(o.data.vertices) for g in self.detailed.values() for o in g)
        mat = self.baked_material()
        whole = bmesh.new()
        for _, obj, _, _ in self.shells:
            bpy.data.objects.remove(bpy.data.objects[obj["cage"]])
        for _, obj, own, origin in self.shells:
            obj.data.materials.clear()
            obj.hide_render = False
            if own:
                obj.name = own
                obj.data.transform(Matrix.Translation(-Vector(origin)))
                obj.location = origin
                obj.parent = self.root
                obj.data.materials.append(mat)
                triangulate(obj.data)
                continue
            whole.from_mesh(obj.data)
            bpy.data.objects.remove(obj)
        body = fs._mesh_object("body", whole, self.root)
        body.data.materials.append(mat)
        triangulate(body.data)
        if self.lamps:
            lamp = bpy.data.materials.new("lamp")
            lamp.mumatprop.shaderName = "KSP/Unlit"
            c = lamp.mumatprop.color.properties.add()
            c.name = "_Color"
            c.value = tuple(self.lamp_color) + (1,)
            t = lamp.mumatprop.texture.properties.add()
            t.name = "_MainTex"
            t.tex = self.static.white.name
            lamp.use_nodes = True
            bsdf = lamp.node_tree.nodes.get("Principled BSDF")
            bsdf.inputs["Emission Color"].default_value = tuple(self.lamp_color) + (1,)
            bsdf.inputs["Emission Strength"].default_value = 1.0
            obj = fs._mesh_object("lamps", self.lamps, self.root)
            obj.data.materials.append(lamp)
            triangulate(obj.data)
        for group in self.detailed.values():
            for o in group:
                if args.render:
                    o.location.x += 100.0          # out of the picture, for the comparison
                else:
                    bpy.data.objects.remove(o)

    def baked_material(self):
        mat = bpy.data.materials.new(self.name)
        props = mat.mumatprop
        props.shaderName = "KSP/Bumped Specular"
        for name, value in (("_Color", (1, 1, 1, 1)), ("_SpecColor", (0.55, 0.56, 0.58, 1))):
            c = props.color.properties.add()
            c.name = name
            c.value = value
        f = props.float3.properties.add()
        f.name = "_Shininess"
        f.value = 0.3
        for name, image, is_normal in (("_MainTex", self.color, False), ("_BumpMap", self.normal, True)):
            t = props.texture.properties.add()
            t.name = name
            t.tex = image.name
            t.type = is_normal
        mat.use_nodes = True                       # the preview
        nodes, links = mat.node_tree.nodes, mat.node_tree.links
        bsdf = nodes.get("Principled BSDF")
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = self.color
        links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
        rough = nodes.new("ShaderNodeMapRange")
        rough.inputs["To Min"].default_value = 0.9
        rough.inputs["To Max"].default_value = 0.35
        links.new(tex.outputs["Alpha"], rough.inputs["Value"])
        links.new(rough.outputs["Result"], bsdf.inputs["Roughness"])
        relief = nodes.new("ShaderNodeTexImage")
        relief.image = self.normal
        nmap = nodes.new("ShaderNodeNormalMap")
        links.new(relief.outputs["Color"], nmap.inputs["Color"])
        links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
        return mat


def outwards(bm):
    """recalc_face_normals only guesses for open shells: turns every piece that looks inwards"""
    bm.normal_update()
    left = set(bm.faces)
    while left:
        piece, todo = set(), [left.pop()]
        while todo:
            f = todo.pop()
            piece.add(f)
            for e in f.edges:
                for g in e.link_faces:
                    if g in left:
                        left.remove(g)
                        todo.append(g)
        corners = {v for f in piece for v in f.verts}
        middle = sum((v.co for v in corners), Vector()) / len(corners)
        if sum(f.calc_area() * f.normal.dot(f.calc_center_median() - middle) for f in piece) < 0:
            bmesh.ops.reverse_faces(bm, faces=list(piece))
    bm.normal_update()


def triangulate(mesh):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()


def spread(values, known):
    """fills the gaps between the islands from their borders, or mipmaps would bleed the background in"""
    values, known = values.copy(), known.copy()
    for _ in range(40):
        total, count = np.zeros_like(values), np.zeros(known.shape, np.float32)
        for axis in (0, 1):
            for step in (-1, 1):
                k = np.roll(known, step, axis)
                total += np.roll(values, step, axis) * k[..., None]
                count += k
        new = ~known & (count > 0)
        values[new] = total[new] / count[new][:, None]
        known |= new
    values[~known] = values[known].mean(axis=0)
    return values


def save(name, rgba):
    img = bpy.data.images.new(name, SIZE, SIZE, alpha=True)
    img.alpha_mode = 'CHANNEL_PACKED'
    img.pixels.foreach_set(np.clip(rgba, 0, 1).astype(np.float32).ravel())
    img.filepath_raw = os.path.join(PARTS, name + ".png")
    img.file_format = 'PNG'
    img.save()
    return img


def cbox(bm, center, size, round_):
    """a detailed box with rounded edges (scifi's chamfers start at 1 cm, for buildings)"""
    new = bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(Vector(center)) @ Matrix.Diagonal(Vector(size).to_4d()))
    edges = list({e for v in new["verts"] for e in v.link_edges})
    bmesh.ops.bevel(bm, geom=edges, offset=min(round_, min(size) * 0.45), segments=3, affect='EDGES', profile=0.5)


def back(co):
    """where the seam of an upright round part runs: its back"""
    return co.x < 0 and abs(co.y) < 1e-4


def ring12(x, half_height, half_width, z, corner=0.7):
    """a cross-section of 12 corners in the y-z plane: a square with cut corners, or a circle (corner None)"""
    if corner is None:
        return [(x, half_width * math.cos(math.radians(30 * k)), z + half_height * math.sin(math.radians(30 * k))) for k in range(12)]
    q = corner
    return [(x, half_width * a, z + half_height * b) for a, b in ((1, 0), (1, q), (q, 1), (0, 1), (-q, 1), (-1, q), (-1, 0), (-1, -q), (-q, -1), (0, -1), (q, -1), (1, -q))]


def open_box(bm, center, size, without):
    """a plain box without some sides ("+z", "-x", ...): the ones inside another part"""
    fs.box(bm, center, size)
    bm.normal_update()
    for side in without:
        d = Vector([(1 if side[0] == "+" else -1) * (axis == side[1]) for axis in "xyz"])
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.dot(d) > 0.99 and (f.calc_center_median() - Vector(center)).dot(d) > 0
                                   and (f.calc_center_median() - Vector(center)).length < max(size)], context='FACES')


def skin(bm, a, b, size0, size1):
    """an open sleeve of eight corners from a to b (the drill's grip); sizes along x and y"""
    rings = []
    for p, (sx, sy) in ((a, size0), (b, size1)):
        c = 0.3 * min(sx, sy)
        rings.append([(p.x + x, p.y + y, p.z) for x, y in octagon(sx / 2, sy / 2, c)])
    loft(bm, rings, caps=False)


def pipe(bm, points, radius):
    """an open six-sided pipe through points in the y-z plane, its first corner towards -x"""
    pts = [Vector(p) for p in points]
    rings = []
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        n = d.cross(Vector((1, 0, 0)))
        rings.append([p + (Vector((-1, 0, 0)) * math.cos(math.radians(60 * k)) + n * math.sin(math.radians(60 * k))) * radius for k in range(6)])
    loft(bm, rings, caps=False)


def blade_surface(q, u, w):
    """how far the shovel's blade lies back at q (0 neck, 1 tip) and u (-1..1 across)"""
    hollow = 0.030 * (1 - (u * w / 0.082) ** 2) * (0.35 + 0.65 * math.sin(math.pi * min(1.0, 0.15 + 0.75 * (1 - q))))
    return hollow - 0.006 - 0.044 * (q - 0.35) ** 2


def sheet(bm, half_width, neck, back):
    """one side of the light blade, lying back that far except at its edge"""
    rows, across = [0.0, 0.18, 0.40, 0.62, 0.78, 0.90, 0.97, 0.998], 6
    grid = []
    for i, q in enumerate(rows):
        w = half_width(q)
        row = []
        for k in range(across + 1):
            u = 2.0 * k / across - 1
            rim = k in (0, across) or i in (0, len(rows) - 1)
            row.append(bm.verts.new((blade_surface(q, u, w) + (0.0015 if rim else back), u * w, neck - 0.012 + 0.235 * q)))
        grid.append(row)
    for i in range(len(rows) - 1):
        for k in range(across):
            bm.faces.new((grid[i][k], grid[i + 1][k], grid[i + 1][k + 1], grid[i][k + 1]))


def octagon(hx, hy, c):
    return [(hx, -hy + c), (hx, hy - c), (hx - c, hy), (-hx + c, hy), (-hx, hy - c), (-hx, -hy + c), (-hx + c, -hy), (hx - c, -hy)]


def prism8(bm, center, hx, hy, c, z0, z1, hx1=None, hy1=None, c1=None, top=True):
    """an upright block with cut corners; with hx1, hy1 it steps in at z0 to that size"""
    x, y = center
    outer = octagon(hx, hy, c)
    inner = octagon(hx1 or hx, hy1 or hy, c1 or c)
    rings = [[bm.verts.new((x + a, y + b, z0)) for a, b in outer]]
    if hx1:
        rings.append([bm.verts.new((x + a, y + b, z0)) for a, b in inner])
    rings.append([bm.verts.new((x + a, y + b, z1)) for a, b in inner])
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(8):
            j = (i + 1) % 8
            bm.faces.new((r0[i], r0[j], r1[j], r1[i]))
    if top:
        bm.faces.new(rings[-1])
    if not hx1:
        bm.faces.new(rings[0][::-1])


def rod(bm, profile, segments=40, squash=0.78):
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
    t.low(lambda bm: rod(bm, [(0, 0), (0.0198, 0), (0.0208, 0.008), (0.0180, 0.028), (0.0180, 0.146), (0.0170, 0.158), (0.0142, 0.205), (0.0140, 0.262), (0.0188, 0.285), (0.0188, 0.305)], 10), back, hard=60, straight=("z", (0, 0, 0), 0.02, 1))
    t.group = "head"
    # the head: a waisted steel block, a big face forward, a wedge behind

    def head(bm):
        def ring(x, h, w, z=top):
            c = 0.3
            return [(x, y * w, z + v * h) for y, v in ((-1, -1 + c), (-1 + c, -1), (1 - c, -1), (1, -1 + c), (1, 1 - c), (1 - c, 1), (-1 + c, 1), (-1, 1 - c))]
        loft(bm, [ring(-0.028, 0.021, 0.019), ring(-0.022, 0.024, 0.021), ring(0.022, 0.024, 0.021), ring(0.030, 0.018, 0.017), ring(0.045, 0.018, 0.017)])
        loft(bm, [ring(-0.026, 0.020, 0.018), ring(-0.055, 0.016, 0.014), ring(-0.088, 0.004, 0.019, top - 0.006)])
    t.part(STEEL, head, "steel")
    t.part(EDGE, lambda bm: lathe(bm, (0, 0, top), [(0, 0.043), (0.021, 0.043), (0.0235, 0.048), (0.0235, 0.062), (0.021, 0.067), (0, 0.068)], 40, axis='X'), "steel")
    t.part(ORANGE, lambda bm: cbox(bm, (-0.001, 0, top + 0.001), (0.026, 0.0465, 0.034), 0.005))
    t.low(lambda bm: loft(bm, [ring12(-0.0882, 0.004, 0.019, top - 0.006), ring12(-0.055, 0.016, 0.014, top), ring12(-0.027, 0.0215, 0.020, top), ring12(-0.013, 0.0240, 0.0225, top),
                               ring12(0.022, 0.0240, 0.0218, top), ring12(0.030, 0.018, 0.017, top), ring12(0.043, 0.018, 0.017, top), ring12(0.0432, 0.0225, 0.0225, top, None),
                               ring12(0.0485, 0.0238, 0.0238, top, None), ring12(0.062, 0.0238, 0.0238, top, None), ring12(0.0678, 0.0205, 0.0205, top, None)]),
          lambda co: co.z < top and abs(co.y) < 1e-4, hard=60, straight=("x", (0, 0, top), -0.05, 0.0425))
    t.part(LIGHT, lambda bm: open_box(bm, (-0.001, 0, top + 0.001), (0.012, 0.0500, 0.006), ("+x", "-x", "+z", "-z")), "light")
    t.solid("handle", lambda bm: rod(bm, [(0, 0), (0.021, 0), (0.021, 0.30), (0, 0.30)], 8))
    t.solid("head", lambda bm: fs.box(bm, (-0.01, 0, top), (0.156, 0.047, 0.048)))
    return 0.075


def drill(t):
    axis = 0.175                                       # height of the bit
    t.group = "body"
    # housing: a turned motor body along x
    body = [(0, -0.088), (0.020, -0.088), (0.029, -0.078), (0.031, -0.05), (0.031, 0.028), (0.028, 0.045), (0.026, 0.05), (0, 0.05)]
    t.part(SHELL, lambda bm: lathe(bm, (0, 0, axis), body, 48, axis='X'))
    t.part(ORANGE, lambda bm: lathe(bm, (0, 0, axis), [(0.0318, 0.0), (0.0326, 0.003), (0.0326, 0.017), (0.0318, 0.02)], 48, axis='X'))
    t.part(RUBBER, lambda bm: lathe(bm, (0, 0, axis), [(0, -0.094), (0.017, -0.094), (0.0245, -0.086), (0.0302, -0.079), (0.0322, -0.066), (0.0312, -0.062)], 48, axis='X'), "rubber")
    # chuck
    t.part(RUBBER, lambda bm: lathe(bm, (0, 0, axis), [(0, 0.05), (0.022, 0.05), (0.0235, 0.056), (0.0235, 0.074), (0.019, 0.084), (0.010, 0.094), (0, 0.094)], 36, axis='X'))
    # vents on the sides of the motor
    t.part(RUBBER, lambda bm: [cbox(bm, (-0.050 + 0.011 * k, 0, axis), (0.005, 0.0635, 0.022), 0.001) for k in range(4)])
    # a seam between the housing's halves, screws beside it
    t.part(RUBBER, lambda bm: cbox(bm, (-0.018, 0, axis), (0.090, 0.0012, 0.0636), 0.0004))
    t.part(STEEL, lambda bm: [lathe(bm, (x, 0, axis - 0.015), [(0, -0.0290), (0.0028, -0.0290), (0.0032, -0.0282), (0.0032, 0.0282), (0.0028, 0.0290), (0, 0.0290)], 16, axis='Y') for x in (-0.056, 0.030)], "steel")
    t.low(lambda bm: lathe(bm, (0, 0, axis), [(0, -0.094), (0.017, -0.094), (0.0305, -0.079), (0.0322, -0.064), (0.0316, 0.0), (0.0322, 0.026), (0.0268, 0.050), (0.0238, 0.056), (0.0238, 0.074),
                                              (0.0100, 0.094), (0, 0.094)], 14, axis='X'), lambda co: co.z < axis and abs(co.y) < 1e-4, hard=62, straight=("x", (0, 0, axis), -0.085, 0.08))
    t.group = "grip"
    # grip, a little slanted, and trigger
    f = Vector
    t.part(SHELL, lambda bm: taper(bm, f((-0.022, 0, 0.032)), f((-0.012, 0, axis - 0.018)), (0.040, 0.030), (0.046, 0.034), side=(1, 0, 0), chamfer=0.3))
    t.part(RUBBER, lambda bm: taper(bm, f((-0.0262, 0, 0.045)), f((-0.0195, 0, 0.128)), (0.040, 0.0345), (0.042, 0.0365), side=(1, 0, 0), chamfer=0.3), "rubber")
    t.low(lambda bm: skin(bm, f((-0.0250, 0, 0.032)), f((-0.0135, 0, axis - 0.018)), (0.0425, 0.0342), (0.0455, 0.0362)), lambda co: co.x < -0.02 and co.y > 0 and co.y < 0.0125, hard=70)
    t.group = "trigger"
    t.part(ORANGE, lambda bm: cbox(bm, (0.013, 0, 0.128), (0.014, 0.015, 0.030), 0.004))
    t.low(lambda bm: open_box(bm, (0.013, 0, 0.128), (0.014, 0.015, 0.030), ("-x",)))
    t.group = "battery"
    # battery with its charge light, the lamp under the chuck
    t.part(RUBBER, lambda bm: cbox(bm, (-0.018, 0, 0.018), (0.092, 0.056, 0.030), 0.007))
    t.part(ORANGE, lambda bm: cbox(bm, (-0.018, 0, 0.036), (0.078, 0.048, 0.010), 0.003))
    t.part(ORANGE, lambda bm: [cbox(bm, (0.0275, k * 0.017, 0.018), (0.0022, 0.008, 0.014), 0.0005) for k in (-1, 1)])
    t.low(lambda bm: (prism8(bm, (-0.018, 0), 0.0463, 0.0283, 0.007, 0.003, 0.033, top=False), prism8(bm, (-0.018, 0), 0.0463, 0.0283, 0.007, 0.033, 0.041, 0.0392, 0.0242, 0.0025)), hard=40)
    for k in range(4):
        t.part(LIGHT, lambda bm: open_box(bm, (-0.036 + 0.011 * k, 0, 0.020), (0.007, 0.0590, 0.006), ("+x", "-x", "+z", "-z")), "light")
    t.group = "lamp"
    t.part(SHELL, lambda bm: cbox(bm, (0.034, 0, axis - 0.0295), (0.030, 0.022, 0.011), 0.003))
    t.low(lambda bm: open_box(bm, (0.034, 0, axis - 0.0295), (0.030, 0.022, 0.011), ("+z",)))
    t.part(LIGHT, lambda bm: open_box(bm, (0.0465, 0, axis - 0.030), (0.0060, 0.016, 0.006), ("-x", "+y", "-y", "+z", "-z")), "light")
    t.group = "bit"

    def bit(bm):                                       # a twisted bit with a point
        rings = []
        for k in range(25):
            x = 0.088 + 0.085 * k / 24
            r = 0.0062 if k < 23 else (0.004 if k == 23 else 0.0004)
            a = math.radians(38 * k)
            rings.append([(x, r * m * math.cos(a + q), axis + r * m * math.sin(a + q)) for q, m in ((0, 1), (0.8, 0.95), (1.5, 0.45), (math.pi, 1), (math.pi + 0.8, 0.95), (math.pi + 1.5, 0.45))])
        loft(bm, rings)
    t.part(EDGE, bit, "steel")
    t.low(lambda bm: lathe(bm, (0, 0, axis), [(0.0062, 0.090), (0.0062, 0.163), (0, 0.174)], 6, axis='X'), lambda co: co.z < axis and abs(co.y) < 1e-4, own="bit", origin=(0, 0, axis))
    t.solid("body", lambda bm: fs.box(bm, (0.0, 0, axis), (0.19, 0.063, 0.063)))
    t.solid("grip", lambda bm: fs.box(bm, (-0.017, 0, 0.085), (0.05, 0.036, 0.13)))
    t.solid("battery", lambda bm: fs.box(bm, (-0.018, 0, 0.02), (0.092, 0.056, 0.04)))
    return 0.092


def pickaxe(t):
    top = 0.525
    t.part(RUBBER, lambda bm: rod(bm, grip_profile(0.0, 0.20, 0.0165, 7)), "rubber")
    t.part(SHELL, lambda bm: rod(bm, [(0, 0.198), (0.0158, 0.198), (0.0140, 0.26), (0.0140, 0.44), (0.0175, 0.50), (0, 0.50)]))
    t.part(ORANGE, lambda bm: (rod(bm, [(0, 0.212), (0.0172, 0.212), (0.0168, 0.234), (0, 0.234)]), rod(bm, [(0, 0.415), (0.0158, 0.415), (0.0165, 0.430), (0, 0.430)])))
    t.low(lambda bm: rod(bm, [(0, 0), (0.0198, 0), (0.0208, 0.008), (0.0180, 0.028), (0.0180, 0.196), (0.0170, 0.212), (0.0144, 0.262), (0.0144, 0.425), (0.0178, 0.500)], 10),
          back, hard=60, straight=("z", (0, 0, 0), 0.02, 1))
    t.group = "head"

    def curve(x):                                      # the head's arc: its ends hang down
        return top - 1.35 * x * x

    def stations(xs):
        return [((x, 0, curve(x)), (1, 0, -2.7 * x), h, w) for x, h, w in xs]
    # the point forward, the chisel behind
    t.part(STEEL, lambda bm: blade(bm, stations([(-0.150, 0.0105, 0.0125), (-0.10, 0.0125, 0.0115), (-0.05, 0.0165, 0.012), (-0.02, 0.020, 0.0135), (0.02, 0.020, 0.0135), (0.05, 0.0165, 0.012),
                                                (0.10, 0.0125, 0.0100), (0.155, 0.0085, 0.0075)])), "steel")
    t.part(EDGE, lambda bm: blade(bm, stations([(0.154, 0.0086, 0.0076), (0.185, 0.0055, 0.0050), (0.215, 0.0006, 0.0006)])), "steel")
    t.part(EDGE, lambda bm: blade(bm, stations([(-0.190, 0.0010, 0.0250), (-0.175, 0.0050, 0.0190), (-0.149, 0.0106, 0.0126)])), "steel")
    t.low(lambda bm: (blade(bm, stations([(0.020, 0.020, 0.0135), (0.085, 0.0135, 0.0106), (0.150, 0.0088, 0.0078), (0.215, 0.0006, 0.0006)])),
                      blade(bm, stations([(-0.190, 0.0010, 0.0250), (-0.150, 0.0105, 0.0126), (-0.085, 0.0134, 0.0117), (-0.020, 0.020, 0.0135)]))),
          lambda co: abs(co.y) < 1e-4 and co.z < curve(co.x), hard=75)
    t.group = "block"
    t.part(ORANGE, lambda bm: cbox(bm, (0, 0, top - 0.004), (0.044, 0.036, 0.056), 0.007))
    t.part(STEEL, lambda bm: [lathe(bm, (x, 0, top + 0.012), [(0, -0.0188), (0.0036, -0.0188), (0.0040, -0.0178), (0.0040, 0.0178), (0.0036, 0.0188), (0, 0.0188)], 6, axis='Y') for x in (-0.012, 0.012)], "steel")
    t.low(lambda bm: prism8(bm, (0, 0), 0.0222, 0.0182, 0.005, top - 0.032, top + 0.024), hard=40)
    t.part(LIGHT, lambda bm: open_box(bm, (0, 0, top - 0.004), (0.020, 0.0390, 0.006), ("+x", "-x", "+z", "-z")), "light")
    t.solid("handle", lambda bm: rod(bm, [(0, 0), (0.021, 0), (0.021, 0.52), (0, 0.52)], 8))
    t.solid("front", lambda bm: blade(bm, stations([(0, 0.022, 0.014), (0.10, 0.013, 0.010), (0.215, 0.001, 0.001)])))
    t.solid("back", lambda bm: blade(bm, stations([(-0.190, 0.001, 0.025), (-0.10, 0.013, 0.0115), (0, 0.022, 0.014)])))
    return 0.125


def shovel(t):
    neck = 0.50
    t.group = "loop"
    # D handle at the lower end, away from the ground when the blade digs
    t.part(ORANGE, lambda bm: (tube(bm, [(0, -0.046, 0.012), (0, -0.046, 0.040), (0, -0.014, 0.090), (0, 0, 0.100)], 0.0085, 20),
                               tube(bm, [(0, 0.046, 0.012), (0, 0.046, 0.040), (0, 0.014, 0.090), (0, 0, 0.100)], 0.0085, 20)))
    t.part(RUBBER, lambda bm: lathe(bm, (0, 0, 0.012), [(0, -0.056), (0.0115, -0.056), (0.0125, -0.050), (0.0125, 0.050), (0.0115, 0.056), (0, 0.056)], 32, axis='Y'), "rubber")
    for k in (-1, 1):
        t.low(lambda bm: pipe(bm, [(0, k * 0.046, 0.012), (0, k * 0.0465, 0.036), (0, k * 0.036, 0.057), (0, k * 0.014, 0.090), (0, 0, 0.100)], 0.0088), hard=80,
              seam=lambda co: co.x < -0.0085)
    t.group = "bar"
    t.detailed["bar"] = [t.detailed["loop"].pop()]
    t.low(lambda bm: lathe(bm, (0, 0, 0.012), [(0, -0.056), (0.0122, -0.0545), (0.0122, 0.0545), (0, 0.056)], 8, axis='Y'), lambda co: co.x < 0 and abs(co.z - 0.012) < 1e-4)
    t.group = "handle"
    t.part(SHELL, lambda bm: rod(bm, [(0, 0.085), (0.0150, 0.085), (0.0150, 0.115), (0.0132, 0.13), (0.0132, neck - 0.02), (0, neck - 0.02)]))
    t.part(RUBBER, lambda bm: rod(bm, [(0.0128, 0.198), (0.0158, 0.203)] + [(0.0158 + 0.0012 * abs(math.sin(math.pi * k / 6)), 0.205 + 0.13 * k / 36) for k in range(37)] + [(0.0158, 0.337), (0.0128, 0.342)]),
           "rubber")
    t.part(ORANGE, lambda bm: rod(bm, [(0.0128, 0.352), (0.0145, 0.354), (0.0145, 0.370), (0.0128, 0.372)]))
    # socket and blade: hollow towards -x (up, when the shovel is held forward), its edge a rounded point
    t.part(STEEL, lambda bm: rod(bm, [(0, neck - 0.075), (0.0165, neck - 0.075), (0.0180, neck - 0.065), (0.0180, neck), (0.010, neck + 0.055), (0, neck + 0.075)]), "steel")
    t.low(lambda bm: rod(bm, [(0.0150, 0.085), (0.0150, 0.115), (0.0140, 0.190), (0.0166, 0.205), (0.0166, 0.338), (0.0142, 0.375), (0.0135, neck - 0.078), (0.0178, neck - 0.070), (0.0180, neck),
                              (0.0100, neck + 0.055), (0, neck + 0.075)], 10), back, hard=60, straight=("z", (0, 0, 0), 0, neck + 0.01))
    t.group = "blade"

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
                        row.append(bm.verts.new((blade_surface(q, u, w) + side, u * w, neck - 0.012 + 0.235 * q)))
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
    # the light blade: a front and a back that meet along the edge
    t.low(lambda bm: sheet(bm, half_width, neck, -0.0002), hard=90, facing=(-1, 0, 0))
    t.low(lambda bm: sheet(bm, half_width, neck, 0.0032), hard=90, facing=(1, 0, 0))
    t.group = "treads"
    # treads for the foot on the shoulders
    t.part(ORANGE, lambda bm: [cbox(bm, (0.004, k * 0.049, neck - 0.013), (0.020, 0.044, 0.007), 0.002) for k in (-1, 1)])
    t.low(lambda bm: [fs.box(bm, (0.004, k * 0.049, neck - 0.013), (0.020, 0.044, 0.007)) for k in (-1, 1)])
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


def picture(t, name, height):
    """the light tool, and the detailed one it was baked from"""
    t.emit(None)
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
    lens_ = bpy.data.cameras.new("cam")
    lens_.type = 'ORTHO'
    lens_.ortho_scale = height * 1.35
    cam = bpy.data.objects.new("cam", lens_)
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 700, 900
    for x, suffix in ((0.0, ""), (100.0, "_detailed")):
        target = Vector((x, 0, height / 2))
        cam.location = target + Vector((0.55, -1.0, 0.35))
        cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(fs.RENDERS, "tool_%s%s.png" % (name.split("_")[1].lower(), suffix))
        bpy.ops.render.render(write_still=True)


for name, make, title, description, volume, values in TOOLS:
    t = Tool(name)
    grip = make(t)
    t.finish()
    bpy.context.view_layer.update()
    mu = export_object(t.root, os.path.join(PARTS, name + ".mu"))
    for message in mu.messages:
        print("mu:", message)
    with open(os.path.join(PARTS, name + ".cfg"), "w", newline="\n") as cfg:
        cfg.write(config(name, title, description, volume, values, grip))
    height = max((o.matrix_world @ v.co).z for o in t.root.children for v in o.data.vertices)
    print("written: %s, %.2f m, %d triangles" % (name, height, sum(len(o.data.polygons) for o in t.root.children if not o.name.startswith("col_"))))
    if args.render:
        picture(t, name, max(height, 0.3))
