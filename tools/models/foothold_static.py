"""
Shared code of the Foothold model scripts: Kerbal Konstructs statics on the Foothold hex grid, made headless with
Blender as a Python module (bpy) and taniwha's io_object_mu.

A Foothold static has
  - "ground": one mesh for the top (a six-sided base of whole and half hex cells, see footprint_polygons) and a
    sloped skirt that runs into the ground. It is drawn by KK's terrain shader (KKTerrain module, KK/Terrain), and
    its blend mask (UV2) chooses the layers, each drawn over the one before:
        black  the planet's own terrain
        red    tarmac (mesh UV1 with the tarmac tiling), KSC asphalt
        green  third texture (planet frame, tiling per meter), yellow paint
        blue   fourth texture (planet frame, tiling per meter), concrete
    UV1 and UV2 are the same projection from above, 0..1 over the whole static with its skirt.
  - a mesh collider (top and skirt)
  - snap_NN transforms at the middle of each outer cell edge, facing outwards, for Foothold's connections
  - whatever the script adds on top (edge markers, launchPos, ...)

Usage in a model script:
    import foothold_static as fs
    s = fs.Static("Foothold_Platform_M", side=fs.SIZES["M"], folder="Platforms")
    s.build_ground(); s.build_collider(); s.add_snap_points()
    r, g, b = ...  (numpy arrays from s.mask_grid(), s.edge_distance(), fs.cover(), fs.band())
    s.save_mask(r, g, b)
    s.finish(title=..., description=...)
"""
import argparse
import heapq
import math
import os
import sys

import bpy
import bmesh
import numpy as np
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import materials  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
STATICS = os.path.join(REPO, "GameData", "Foothold", "Statics")
TEXTURES = os.path.join(REPO, "GameData", "Foothold", "Textures")
TEXTURES_URL = "Foothold/Textures"   # GameDatabase path of TEXTURES
RENDERS = os.path.join(HERE, "renders")

CELL_EDGE = 10.0          # Foothold grid: edge length of a hex cell (m)
TOP = 0.6                 # top of every static above its origin (m): platforms and roads meet flush
SKIRT_OUT = 6.0           # the skirt runs this far outwards ...
SKIRT_DOWN = 3.6          # ... and this far down (about 31 degrees)
FOUNDATION = 0.0          # then straight down into the ground (0: none; it looked odd where it showed)
MASK_RESOLUTION = 0.125   # blend mask: at most this many meters per pixel (512 to 2048 px; KSP keeps them uncompressed)
ASPHALT_TILE = 8.0        # the tarmac (asphalt) texture repeats every 8 m
CONCRETE_TILE = 20.0      # the concrete texture repeats every 20 m
PAINT_COLOR = (0.95, 0.75, 0.1)

# stand-in colours of the mask layers for the previews (KSP draws them with KK/Terrain)
PREVIEW_GROUND = (0.25, 0.25, 0.26)
PREVIEW_ASPHALT = (0.16, 0.16, 0.17)
PREVIEW_CONCRETE = (0.45, 0.44, 0.42)


# ---------------------------------------------------------------- command line and the mu exporter

def parse_args():
    parser = argparse.ArgumentParser()
    parser.add_argument("--mu-addon", required=True, help="folder that contains io_object_mu")
    parser.add_argument("--render", action="store_true", help="render preview images")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:])
    sys.path.insert(0, args.mu_addon)
    import io_object_mu
    io_object_mu.register()
    return args


# ---------------------------------------------------------------- hex grid (same as Foothold's HexCoord)

def disk(radius):
    for dq in range(-radius, radius + 1):
        for dr in range(max(-radius, -dq - radius), min(radius, -dq + radius) + 1):
            yield (dq, dr)


def cell_center(q, r):
    # flat-top hexagons; Blender x = KK x (right), Blender y = KK z (forward)
    return Vector((CELL_EDGE * 1.5 * q, CELL_EDGE * math.sqrt(3) * (r + q / 2.0), 0.0))


def hex_corners(center):
    return [center + Vector((CELL_EDGE * math.cos(math.radians(60 * i)), CELL_EDGE * math.sin(math.radians(60 * i)), 0.0))
            for i in range(6)]


def _key(v):
    return (round(v.x, 3), round(v.y, 3))


# the sizes of the six-sided bases: cells on each side (1, 4, 16, 25, 49 cells; see Foothold's Footprint)
SIZES = {"S": 1, "M": 4, "L": 5, "XL": 7}


def footprint_polygons(side):
    """The top faces of a six-sided base with this many cells on each side: a regular flat-top hexagon around the
    center cell, its edges along the lines through cell centers and corners. Cells inside are whole; the cells its
    edges run through are cut through two corners, and their inner half (a trapezoid) is kept."""
    apothem = side * CELL_EDGE * math.sqrt(3) / 2
    normals = [Vector((math.cos(math.radians(30 + 60 * i)), math.sin(math.radians(30 + 60 * i)), 0)) for i in range(6)]
    polygons = []
    for q, r in disk(side):
        c = cell_center(q, r)
        corners = hex_corners(c)
        reach = [c.dot(n) for n in normals]
        far = max(reach)
        if far < apothem - 0.01:
            polygons.append(corners)
        elif far < apothem + 0.01:
            hits = [i for i, d in enumerate(reach) if abs(d - apothem) < 0.01]
            assert len(hits) == 1, "a side of %d cells would cut a corner cell in thirds" % side
            facing = 30 + 60 * hits[0] + 180          # the kept half faces the center
            polygons.append([c + Vector((CELL_EDGE * math.cos(math.radians(facing - 90 + 60 * i)),
                                         CELL_EDGE * math.sin(math.radians(facing - 90 + 60 * i)), 0)) for i in range(4)])
    return polygons


def footprint_loop(polygons):
    """The outer edge of the footprint as one counter-clockwise loop of corners"""
    edge_count = {}
    edges = []
    for corners in polygons:
        for i in range(len(corners)):
            a, b = corners[i], corners[(i + 1) % len(corners)]
            k = tuple(sorted((_key(a), _key(b))))
            edge_count[k] = edge_count.get(k, 0) + 1
            edges.append((a, b, k))
    boundary = [(a, b) for a, b, k in edges if edge_count[k] == 1]
    by_start = {_key(a): (a, b) for a, b in boundary}
    loop = [boundary[0][0]]
    current = boundary[0]
    while True:
        nxt = by_start[_key(current[1])]
        if _key(nxt[0]) == _key(loop[0]):
            break
        loop.append(nxt[0])
        current = nxt
    return loop


def outward(a, b):
    d = (b - a).normalized()
    return Vector((d.y, -d.x, 0.0))   # the loop runs counter-clockwise: the right-hand side is outside


def mitred_offsets(loop):
    offsets = []
    n = len(loop)
    for i in range(n):
        prev_n = outward(loop[i - 1], loop[i])
        next_n = outward(loop[i], loop[(i + 1) % n])
        m = (prev_n + next_n).normalized()
        offsets.append(m / max(0.3, m.dot(next_n)))
    return offsets


# ---------------------------------------------------------------- blend mask drawing

def cover(d, px):
    """1 where d > 0, with a one pixel soft edge"""
    return np.clip(0.5 + d / px, 0, 1)


def band(d, a, b, px):
    """1 where a < d < b"""
    return cover(d - a, px) * cover(b - d, px)


def segment_distance(X, Y, a, b):
    ax, ay = a
    bx, by = b
    ex, ey = bx - ax, by - ay
    t = np.clip(((X - ax) * ex + (Y - ay) * ey) / (ex * ex + ey * ey), 0, 1)
    return np.hypot(X - ax - t * ex, Y - ay - t * ey)


def polygon_signed_distance(X, Y, points):
    """Distance to the polygon's edges, positive inside"""
    dist = np.full(X.shape, np.inf)
    inside = np.zeros(X.shape, dtype=bool)
    for i in range(len(points)):
        ax, ay = points[i]
        bx, by = points[(i + 1) % len(points)]
        dist = np.minimum(dist, segment_distance(X, Y, (ax, ay), (bx, by)))
        inside ^= ((ay > Y) != (by > Y)) & (X < (bx - ax) * (Y - ay) / (by - ay + 1e-12) + ax)
    return np.where(inside, dist, -dist)


# ---------------------------------------------------------------- the static

def _link(obj, parent=None):
    bpy.context.scene.collection.objects.link(obj)
    if parent:
        obj.parent = parent
    return obj


def _mesh_object(name, bm, parent):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return _link(bpy.data.objects.new(name, mesh), parent)


def _save_image(name, folder, rgb):
    """rgb: H x W x 3 floats, row 0 at the bottom (v = 0)"""
    h, w = rgb.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=False)
    img.pixels.foreach_set(np.concatenate([rgb, np.ones((h, w, 1))], axis=-1).astype(np.float32).ravel())
    os.makedirs(folder, exist_ok=True)
    img.filepath_raw = os.path.join(folder, name + ".png")
    img.file_format = 'PNG'
    img.save()
    return img


def shared_textures():
    """The textures of the terrain shader layers in GameData/Foothold/Textures: Foothold_Concrete (fourth texture) and
    Foothold_White (third texture, coloured by its texture colour: the paint)"""
    rng = np.random.default_rng(7)
    size = 256
    noise = rng.random((size, size))
    yy, xx = np.mgrid[0:size, 0:size]
    v = 0.42 + 0.08 * noise + 0.04 * noise[(yy * 7) % size, (xx * 3) % size]
    joints = (xx % (size // 4) < 2) | (yy % (size // 4) < 2)    # panel joints every 5 m (4 per 20 m tile)
    v = np.where(joints, v * 0.7, v)
    _save_image("Foothold_Concrete", TEXTURES, np.stack([v, v * 0.98, v * 0.95], axis=-1))
    _save_image("Foothold_White", TEXTURES, np.ones((8, 8, 3)))


# the ground's blend mask follows the model variant (src/Core/GroundShape.cs); after KKTerrain, whose mask it sets
GROUND_SHAPE = """
	MODULE
	{
		name = GroundShape
		namespace = Foothold
	}
"""


class Static:
    def __init__(self, name, side, folder):
        self.name = name
        self.side = side
        # statics use KK's PBR shaders (KK/PBR/Metallic, KK/PBR/Transparent); vessel parts (Parts folder) keep KSP's
        # stock shaders, which their editor icons need
        self.pbr = "Parts" not in folder
        # all statics in one folder with the material library's textures (KSP finds a model's textures only in its
        # own folder); the folder argument only sorts the vessel parts
        self.out = STATICS if self.pbr else os.path.join(STATICS, folder)
        os.makedirs(self.out, exist_ok=True)

        self.cells = footprint_polygons(side)
        self.loop = footprint_loop(self.cells)
        self.offsets = mitred_offsets(self.loop)
        n = len(self.loop)
        self.half = max(max(abs(v.x), abs(v.y)) for v in self.loop) + SKIRT_OUT + 0.5   # half side of the mask square
        size = 2 * self.half / MASK_RESOLUTION
        self.mask_size = 1 << min(11, max(9, math.ceil(math.log2(size))))
        self.px = 2 * self.half / self.mask_size
        self.module_extra = ""
        self.cfg_extra = ""
        self.preview = None
        self.preview_ground = -0.5      # the planet in the preview renders, below the platform's skirt

        bpy.ops.wm.read_factory_settings(use_empty=True)
        self.scene = bpy.context.scene
        self.root = _link(bpy.data.objects.new(name, None))
        # a white texture next to the .mu: KSP finds the textures of a model's materials in its folder
        self.white = _save_image("Foothold_White", self.out, np.ones((8, 8, 3)))
        print("%s: %d cells, %d outer edges, mask %d px (%.1f cm/px)" % (name, len(self.cells), n, self.mask_size, self.px * 100))

    def set_square(self, half):
        """A square footprint of 2 * half instead of hex cells (the ground slab)"""
        self.cells = []
        self.loop = [Vector((-half, -half, 0)), Vector((half, -half, 0)), Vector((half, half, 0)), Vector((-half, half, 0))]
        self.offsets = mitred_offsets(self.loop)
        self.half = half + SKIRT_OUT + 0.5
        self.mask_size = 64
        self.px = 2 * self.half / self.mask_size

    def cell_count(self):
        """Cells of the footprint as text: a half cell counts one half"""
        n = sum(1.0 if len(c) == 6 else 0.5 for c in self.cells)
        return ("%g" % n) if n != 0.5 else "half a"

    # --- meshes

    def build_ground(self):
        bm = bmesh.new()
        for corners in self.cells:
            bm.faces.new([bm.verts.new(c + Vector((0, 0, TOP))) for c in corners])
        n = len(self.loop)
        top = [bm.verts.new(v + Vector((0, 0, TOP))) for v in self.loop]
        foot = [bm.verts.new(v + self.offsets[i] * SKIRT_OUT + Vector((0, 0, TOP - SKIRT_DOWN))) for i, v in enumerate(self.loop)]
        if not self.cells:
            bm.faces.new(top)      # a footprint without hex cells (set_square): one top face
        base = [bm.verts.new(v + self.offsets[i] * SKIRT_OUT + Vector((0, 0, TOP - SKIRT_DOWN - FOUNDATION))) for i, v in enumerate(self.loop)] if FOUNDATION > 0 else None
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((top[i], foot[i], foot[j], top[j]))
            if base:
                bm.faces.new((foot[i], base[i], base[j], foot[j]))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.01)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        uv1 = bm.loops.layers.uv.new("tarmac")
        uv2 = bm.loops.layers.uv.new("blendmask")
        for face in bm.faces:
            for loop_ in face.loops:
                co = loop_.vert.co
                p = (co.x / (2 * self.half) + 0.5, co.y / (2 * self.half) + 0.5)
                loop_[uv1].uv = p
                loop_[uv2].uv = p
        bmesh.ops.triangulate(bm, faces=bm.faces)    # KSP wants triangles (the exporter skips tangents for N-gons)
        self.ground = _mesh_object("ground", bm, self.root)
        for poly in self.ground.data.polygons:
            poly.use_smooth = False
        return self.ground

    def build_collider(self):
        bm = bmesh.new()
        for corners in self.cells:
            bm.faces.new([bm.verts.new(c + Vector((0, 0, TOP))) for c in corners])
        n = len(self.loop)
        top = [bm.verts.new(v + Vector((0, 0, TOP))) for v in self.loop]
        foot = [bm.verts.new(v + self.offsets[i] * SKIRT_OUT + Vector((0, 0, TOP - SKIRT_DOWN))) for i, v in enumerate(self.loop)]
        if not self.cells:
            bm.faces.new(top)      # a footprint without hex cells (set_square): one top face
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((top[i], foot[i], foot[j], top[j]))
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.01)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        collider = _mesh_object("collider", bm, self.root)
        collider.muproperties.collider = 'MU_COL_MESH'
        collider.muproperties.isConvex = False
        collider.hide_render = True
        return collider

    def add_snap_points(self):
        n = len(self.loop)
        for i in range(n):
            j = (i + 1) % n
            snap = _link(bpy.data.objects.new("snap_%02d" % i, None), self.root)
            snap.location = (self.loop[i] + self.loop[j]) / 2 + Vector((0, 0, TOP))
            o = outward(self.loop[i], self.loop[j])
            snap.rotation_euler = (0, 0, math.atan2(o.y, o.x))

    def add_edge_markers(self, color=(1.0, 0.45, 0.1, 1)):
        """small glowing blocks at the outer corners"""
        bm = bmesh.new()
        for i, v in enumerate(self.loop):
            p = v - self.offsets[i] * 0.8 + Vector((0, 0, TOP + 0.3))
            bmesh.ops.create_cube(bm, size=0.6, matrix=Matrix.Translation(p))
        uv = bm.loops.layers.uv.verify()
        for f in bm.faces:
            for l in f.loops:
                l[uv].uv = (0.5, 0.5)
        bmesh.ops.triangulate(bm, faces=bm.faces)
        markers = _mesh_object("edge_markers", bm, self.root)
        markers.data.materials.append(self.material("lights", "KSP/Unlit", color))
        return markers

    def add_transform(self, name, location):
        t = _link(bpy.data.objects.new(name, None), self.root)
        t.location = location
        return t

    def add_group(self, name, location, parent=None):
        """An empty that carries parts of its own (add_part(group=...)), so the game can switch them on and off
        together; location in model coordinates. parent: a group it belongs to."""
        g = _link(bpy.data.objects.new(name, None), parent or self.root)
        g.location = Vector(location) - (Vector(parent["at"]) if parent else Vector((0, 0, 0)))
        g["at"] = tuple(location)
        return g

    def _into_group(self, obj, group):
        """Parts are built in model coordinates: their mesh moves back by the place of their group. (The mesh, not the
        object: the exporter puts a single collider on its parent and drops the object's own offset.)"""
        if group is not None:
            obj.parent = group
            obj.data.transform(Matrix.Translation(-Vector(group["at"])))

    # --- the blend mask

    def mask_grid(self):
        """X, Y of the mask pixels in meters (Blender x, y), row 0 at the bottom"""
        coords = (np.arange(self.mask_size) + 0.5) * self.px - self.half
        return np.meshgrid(coords, coords)

    def edge_distance(self, X, Y):
        """signed distance to the outer edge of the top, positive on the top"""
        return polygon_signed_distance(X, Y, [(v.x, v.y) for v in self.loop])

    def mask_image(self, name, red, green, blue):
        """Writes a blend mask png next to the model and returns its GameDatabase path"""
        _save_image(name, self.out, np.stack([red, green, blue], axis=-1))
        return self.url(name)

    def save_mask(self, red, green, blue):
        """The model's default blend mask (also used for the previews)"""
        self.mask_url = self.mask_image(self.name + "_Mask", red, green, blue)
        self.preview = preview_colors(red, green, blue)

    def url(self, name):
        return os.path.relpath(os.path.join(self.out, name), os.path.join(REPO, "GameData")).replace(os.sep, "/")

    # --- materials

    def library_image(self, file, normal=False):
        """an image of the material library (materials.py, made by make_materials.py), loaded once per static"""
        if not hasattr(self, "_library"):
            self._library = {}
        if file not in self._library:
            img = bpy.data.images.load(os.path.join(STATICS, file + ".png"))
            if normal:
                img.colorspace_settings.is_data = True
            self._library[file] = img
        return self._library[file]

    def material(self, name, shader, color, image=None, metal=0.0, smooth=None, family=None):
        """A material: in KSP the given stock shader, or for statics (pbr) KK's PBR shaders: KSP/Diffuse becomes
        KK/PBR/Metallic with metal and smoothness, KSP/Unlit KK/PBR/Metallic glowing in its colour, the translucent
        shaders KK/PBR/Transparent. The preview renders use the same values (Principled BSDF)."""
        mat = bpy.data.materials.new(name)
        props = mat.mumatprop                # what KSP gets (io_object_mu's material properties)
        glow = shader == "KSP/Unlit"
        glass = "Translucent" in shader or "Transparent" in shader
        if smooth is None:
            smooth = 0.95 if glass else 0.3
        lib = materials.MATERIALS.get(family) if family else None
        if lib is not None and self.pbr:
            # a material of the library: its maps carry metal and smoothness, the colour tints its colour map
            props.shaderName = "KK/PBR/Metallic"
            glow_color = tuple(lib["glow"]) + (1.0,) if lib["glow"] else (0, 0, 0, 1)
            for prop, value in (("_Color", color), ("_EmissionColor", glow_color)):
                c = props.color.properties.add()
                c.name = prop
                c.value = value
            for prop in ("_Metallic", "_Smoothness"):
                f = props.float3.properties.add()
                f.name = prop
                f.value = 1.0
            maps = [("_MainTex", "", False), ("_MetallicGlossMap", "_MG", False), ("_BumpMap", "_NRM", True)]
            if lib["glow"]:
                maps.append(("_EmissionMap", "_Glow", False))
            for prop, suffix, normal in maps:
                t = props.texture.properties.add()
                t.name = prop
                t.tex = self.library_image(materials.file_name(family, suffix), normal).name
                t.type = normal
            return self._library_preview(mat, color, lib, family)
        if self.pbr and image is None:
            props.shaderName = "KK/PBR/Transparent" if glass else "KK/PBR/Metallic"
            albedo = (0.05, 0.05, 0.05, 1.0) if glow else color
            for prop, value in (("_Color", albedo), ("_EmissionColor", color if glow else (0, 0, 0, 1))):
                c = props.color.properties.add()
                c.name = prop
                c.value = value
            for prop, value in (("_Metallic", metal), ("_Smoothness", smooth)):
                f = props.float3.properties.add()      # Range properties
                f.name = prop
                f.value = value
        else:
            props.shaderName = shader
            col = props.color.properties.add()
            col.name = "_Color"
            col.value = color
        tex = props.texture.properties.add()
        tex.name = "_MainTex"
        tex.tex = self.white.name
        mat.use_nodes = True                 # what the preview renders show
        nodes = mat.node_tree.nodes
        bsdf = nodes.get("Principled BSDF")
        teximg = nodes.new("ShaderNodeTexImage")
        teximg.image = image or self.white
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = 1.0
        mix.inputs["B"].default_value = color
        mat.node_tree.links.new(teximg.outputs["Color"], mix.inputs["A"])
        mat.node_tree.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
        bsdf.inputs["Roughness"].default_value = 1.0 - smooth if self.pbr else 0.9
        bsdf.inputs["Metallic"].default_value = metal if self.pbr else 0.0
        if len(color) == 4 and color[3] < 1.0:
            # glass: see-through in the previews too
            bsdf.inputs["Alpha"].default_value = color[3]
            bsdf.inputs["Roughness"].default_value = 0.05
        if glow:
            bsdf.inputs["Emission Color"].default_value = color
            bsdf.inputs["Emission Strength"].default_value = 1.0
        return mat

    def _library_preview(self, mat, color, lib, family):
        """the preview nodes of a library material: colour map times tint, normal map, metal and smoothness"""
        mat.use_nodes = True
        nodes = mat.node_tree.nodes
        links = mat.node_tree.links
        bsdf = nodes.get("Principled BSDF")
        teximg = nodes.new("ShaderNodeTexImage")
        teximg.image = self.library_image(materials.file_name(family))
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = 1.0
        mix.inputs["B"].default_value = color
        links.new(teximg.outputs["Color"], mix.inputs["A"])
        links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
        nrm = nodes.new("ShaderNodeTexImage")
        nrm.image = self.library_image(materials.file_name(family, "_NRM"), True)
        nmap = nodes.new("ShaderNodeNormalMap")
        links.new(nrm.outputs["Color"], nmap.inputs["Color"])
        links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
        bsdf.inputs["Metallic"].default_value = lib["metal"]
        bsdf.inputs["Roughness"].default_value = 1.0 - lib["smooth"]
        if lib["glow"]:
            glow = nodes.new("ShaderNodeTexImage")
            glow.image = self.library_image(materials.file_name(family, "_Glow"))
            tint = nodes.new("ShaderNodeMix")
            tint.data_type = 'RGBA'
            tint.blend_type = 'MULTIPLY'
            tint.inputs["Factor"].default_value = 1.0
            tint.inputs["B"].default_value = tuple(lib["glow"]) + (1.0,)
            links.new(glow.outputs["Color"], tint.inputs["A"])
            links.new(tint.outputs["Result"], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = 1.0
        return mat

    def ground_material(self):
        h, w = self.preview.shape[:2]
        img = bpy.data.images.new(self.name + "_preview", w, h, alpha=False)
        img.pixels.foreach_set(np.concatenate([self.preview, np.ones((h, w, 1))], axis=-1).astype(np.float32).ravel())
        img.pack()
        self.ground.data.materials.append(self.material("ground", "KSP/Diffuse", (1, 1, 1, 1), img))

    # --- export

    def terrain_module(self):
        return """
	// the ground: KK's terrain shader with the blend mask (black terrain, red tarmac, green paint, blue concrete)
	MODULE
	{
		name = KKTerrain
		namespace = KerbalKonstructs
		GrassMeshName = ground
		ConvertedFromGrasColor = True
		DefaultBlendMaskTexture = %(mask)s
		DefaultTarmacTexture = BUILTIN:/ksc_exterior_terrain_asphalt
		DefaultTarmacTiling = %(tarmac).2f, %(tarmac).2f
		DefaultTarmacTileRandom = True
		DefaultTarmacColor = 1,1,1,1
		DefaultThirdTexture = %(tex)s/Foothold_White
		DefaultThirdTextureColor = %(paint)s,1
		DefaultThirdTextureTiling = 1
		DefaultFourthTexture = %(tex)s/Foothold_Concrete
		DefaultFourthTextureColor = 1,1,1,1
		DefaultFourthTextureTiling = %(concrete).3f%(extra)s
	}
""" % {"mask": self.mask_url, "tarmac": 2 * self.half / ASPHALT_TILE, "tex": TEXTURES_URL,
       "paint": ",".join("%g" % c for c in PAINT_COLOR), "concrete": 1.0 / CONCRETE_TILE, "extra": self.module_extra}

    def merge_parts(self):
        """One mesh per material instead of one per part: a building of two hundred parts is a dozen draw calls. (A
        mesh stays under 60000 corners, Unity's 16 bit index.)"""
        for (key, group_name), parts in getattr(self, "_parts", {}).items():
            owner = bpy.data.objects[group_name] if group_name else None
            groups, size = [[]], 0
            for obj in parts:
                corners = len(obj.data.loops)
                if size + corners > 60000 and groups[-1]:
                    groups.append([])
                    size = 0
                groups[-1].append(obj)
                size += corners
            for g, group in enumerate(groups):
                bm = bmesh.new()
                for obj in group:
                    bm.from_mesh(obj.data)
                mesh = _mesh_object("%s_%d" % (group[0].data.materials[0].name, g), bm, self.root)
                if owner:
                    mesh.parent = owner          # its parts are in the group's coordinates already
                mesh.data.materials.append(group[0].data.materials[0])
                for obj in group:
                    bpy.data.objects.remove(obj, do_unlink=True)
        self._parts = {}

    def finish(self, title, description, launch_site=False, variants=None, hidden=False):
        """variants: (name, other .mu in the same folder or None for this one) as KK model variants (VARIANT nodes),
        whose ground Foothold's GroundShape module draws with the mask of the LAYOUT of the same name (Buildings.cfg);
        hidden: keep the static out of KK's model lists (old models that placed statics still use)"""
        from io_object_mu.export_mu import export_object
        has_ground = hasattr(self, "ground")
        if has_ground:
            self.ground_material()
        if self.pbr:
            self.merge_parts()
        triangles = sum(len(o.data.polygons) for o in bpy.data.objects if o.type == 'MESH' and not o.hide_render)
        print("%s: %d meshes, %d triangles" % (self.name, sum(o.type == 'MESH' and not o.hide_render for o in bpy.data.objects), triangles))
        bpy.context.view_layer.update()
        mu = export_object(self.root, os.path.join(self.out, self.name + ".mu"))
        for message in mu.messages:
            print("mu:", message)

        across = round(2 * (max(v.length for v in self.loop) + SKIRT_OUT))
        if launch_site:
            size = round(self.side * CELL_EDGE * math.sqrt(3))   # the inner circle of the six-sided base
            site = """	DefaultLaunchPadTransform = launchPos
	DefaultLaunchSiteLength = %d
	DefaultLaunchSiteWidth = %d
	DefaultLaunchSiteHeight = 0
	DefaultLaunchSiteMaxMass = 0
	DefaultLaunchSiteMaxParts = 0
""" % (size, size)
        else:
            site = ""
        with open(os.path.join(self.out, self.name + ".cfg"), "w", newline="\n") as cfg:
            cfg.write("""// Generated by tools/models (%(script)s)
STATIC
{
	name = %(name)s
	mesh = %(name)s.mu
	module = Part
	static = true
	author = Foothold
	manufacturer = Foothold
	title = %(title)s
	category = Foothold
	description = %(description)s%(size)s
%(site)s	keepConvex = False
	isSquad = False
	isHidden = %(hidden)s
	DefaultFacilityType = None
%(module)s%(variants)s%(extra)s}
""" % {"script": os.path.basename(sys.argv[0]), "name": self.name, "title": title, "description": description,
                "cells": self.cell_count(), "across": across, "site": site, "module": (self.terrain_module() if has_ground else "") + (GROUND_SHAPE if variants else ""),
                "extra": self.cfg_extra, "hidden": "True" if hidden else "False",
                "variants": "".join("""
	VARIANT
	{
		name = %s%s
	}
""" % (name, "" if mesh is None else "\n\t\tnewMeshName = " + mesh) for name, mesh in (variants or [])),
                "size": " (%s cells of the Foothold grid, about %d m across with the skirt.)" % (self.cell_count(), across) if has_ground else ""})
        os.makedirs(os.path.join(HERE, "blend"), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "blend", self.name + ".blend"), check_existing=False)
        print("written:", self.out)

    # --- previews

    def render(self, shots):
        """shots: (name, camera location, target) in meters, and optionally a function to call before it"""
        os.makedirs(RENDERS, exist_ok=True)
        scene = self.scene
        world = bpy.data.worlds.new("sky")
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.32, 0.42, 0.56, 1)
        world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.55
        scene.world = world
        scene.view_settings.view_transform = 'Standard'      # as KSP shows it, no film look
        bpy.ops.mesh.primitive_plane_add(size=3000, location=(0, 0, self.preview_ground))
        ground = bpy.context.active_object
        gmat = bpy.data.materials.new("planet")
        gmat.use_nodes = True
        gmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.24, 0.15, 0.10, 1)
        gmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 1.0
        ground.data.materials.append(gmat)
        sun_data = bpy.data.lights.new("sun", 'SUN')
        sun_data.energy = 2.6
        sun_data.color = (1.0, 0.95, 0.88)
        sun_data.angle = math.radians(1)
        sun = _link(bpy.data.objects.new("sun", sun_data))
        sun.rotation_euler = (math.radians(48), 0, math.radians(25))
        cam_data = bpy.data.cameras.new("cam")
        cam_data.lens = 35
        cam_data.clip_end = 3000
        cam = _link(bpy.data.objects.new("cam", cam_data))
        scene.camera = cam
        scene.render.engine = 'CYCLES'
        scene.cycles.samples = 12
        scene.cycles.use_denoising = True
        scene.cycles.device = 'CPU'
        scene.render.resolution_x = 1280
        scene.render.resolution_y = 800
        for name, location, target, *before in shots:
            for change in before:
                change()
            # the sun over the camera's left shoulder, whichever side the shot is from
            view = Vector(target) - Vector(location)
            sun.rotation_euler = (math.radians(50), 0, math.atan2(view.y, view.x) - math.radians(90) - math.radians(48))
            cam.location = location
            cam.rotation_euler = (Vector(target) - Vector(location)).to_track_quat('-Z', 'Y').to_euler()
            scene.render.filepath = os.path.join(RENDERS, name + ".png")
            bpy.ops.render.render(write_still=True)
            print("render:", scene.render.filepath)


def preview_colors(red, green, blue):
    """the mask layers with stand-in colours"""
    rng = np.random.default_rng(3)
    grain = (rng.random(red.shape) * 0.04)[..., None]
    col = np.array(PREVIEW_GROUND) * np.ones(red.shape + (3,))
    col = col + (np.array(PREVIEW_ASPHALT) + grain - col) * red[..., None]
    col = col + (np.array(PAINT_COLOR) - col) * green[..., None]
    col = col + (np.array(PREVIEW_CONCRETE) + grain - col) * blue[..., None]
    return col


def save_preview_sheet(name, tiles, columns):
    """tiles: list of H x W x 3 preview images of the same size, written side by side into renders/"""
    h, w = tiles[0].shape[:2]
    rows = (len(tiles) + columns - 1) // columns
    sheet = np.full((rows * (h + 8), columns * (w + 8), 3), 0.05)
    for i, tile in enumerate(tiles):
        r, c = divmod(i, columns)
        y = (rows - 1 - r) * (h + 8)          # row 0 of an image is its bottom
        sheet[y + 4:y + 4 + h, c * (w + 8) + 4:c * (w + 8) + 4 + w] = tile
    _save_image(name, RENDERS, sheet)


# ---------------------------------------------------------------- simple shapes for buildings (placeholders)
# All take a bmesh and build into it; positions in meters (Blender x right, y forward, z up).

def box(bm, center, size, rot_z=0.0, tilt=None):
    """size (x, y, z); rot_z: turn around z (degrees); tilt: (axis, degrees) applied before the turn"""
    m = Matrix.Translation(Vector(center)) @ Matrix.Rotation(math.radians(rot_z), 4, 'Z')
    if tilt:
        m = m @ Matrix.Rotation(math.radians(tilt[1]), 4, tilt[0])
    m = m @ Matrix.Diagonal(Vector(size).to_4d())
    bmesh.ops.create_cube(bm, size=1.0, matrix=m)


def prism(bm, points, z0, height):
    """an upright prism over a counter-clockwise outline [(x, y), ...]"""
    bottom = [bm.verts.new((x, y, z0)) for x, y in points]
    top = [bm.verts.new((x, y, z0 + height)) for x, y in points]
    bm.faces.new(list(reversed(bottom)))
    bm.faces.new(top)
    n = len(points)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((bottom[i], bottom[j], top[j], top[i]))


def hex_prism(bm, center, radius, z0, height, rot=0.0):
    cx, cy = center
    prism(bm, [(cx + radius * math.cos(math.radians(60 * i + rot)), cy + radius * math.sin(math.radians(60 * i + rot)))
               for i in range(6)], z0, height)


def cylinder(bm, center, radius, height, segments=24, axis='Z', rot_z=0.0, caps=True, radius2=None):
    """center is the middle of the cylinder; axis: 'Z' upright, 'X' or 'Y' lying, then turned by rot_z"""
    m = Matrix.Translation(Vector(center)) @ Matrix.Rotation(math.radians(rot_z), 4, 'Z')
    if axis == 'X':
        m = m @ Matrix.Rotation(math.radians(90), 4, 'Y')
    elif axis == 'Y':
        m = m @ Matrix.Rotation(math.radians(90), 4, 'X')
    bmesh.ops.create_cone(bm, cap_ends=caps, segments=segments, radius1=radius,
                          radius2=radius if radius2 is None else radius2, depth=height, matrix=m)


def dome(bm, center, radius, segments=24):
    """the upper half of a sphere standing on center (open at the bottom)"""
    new = bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=segments // 2, radius=radius,
                                    matrix=Matrix.Translation(Vector(center)))
    below = [v for v in new["verts"] if v.co.z < center[2] - 1e-4]
    bmesh.ops.delete(bm, geom=below, context='VERTS')


def vault(bm, center, radius, length, axis='X', segments=16):
    """a half cylinder lying on the ground (a hangar or greenhouse hall), closed at both ends"""
    cx, cy, cz = center
    ends = []
    for s in (-0.5, 0.5):
        ring = []
        for k in range(segments + 1):
            a = math.pi * k / segments
            u, w = radius * math.cos(a), radius * math.sin(a)
            p = (cx + s * length, cy + u, cz + w) if axis == 'X' else (cx + u, cy + s * length, cz + w)
            ring.append(bm.verts.new(p))
        ends.append(ring)
    a, b = ends
    for k in range(segments):
        bm.faces.new((a[k], a[k + 1], b[k + 1], b[k]))
    bm.faces.new(a)
    bm.faces.new(list(reversed(b)))
    bm.faces.new((a[0], b[0], b[-1], a[-1]))       # floor


def _box_uvs(bm, uv, tile):
    """UVs in meters / tile, projected along each face's main axis (the library's textures keep their scale)"""
    for f in bm.faces:
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for l in f.loops:
            p = l.vert.co
            if az >= ax and az >= ay:
                u, v = p.x, p.y
            elif ax >= ay:
                u, v = p.y * (1 if n.x > 0 else -1), p.z
            else:
                u, v = -p.x * (1 if n.y > 0 else -1), p.z
            l[uv].uv = (u / tile, v / tile)


def _surface_uvs(bm, uv, tile):
    """UVs in meters / tile that lie flat on every surface, however it is turned or sloped: no stretch, no slant.

    Every flat patch gets a frame of its own: upright (v up the slope) when its edges run that way, else along its
    longest edges (a leaning leg, a brace). Patches that go on around a shallow edge (curved fronts, chamfers, the
    canted walls of a hall) continue the texture across it. What stands square to the axes keeps its place on the map
    (x / y / z in meters), so walls of different parts still line up."""
    bm.faces.ensure_lookup_table()
    bm.faces.index_update()
    fold = math.cos(math.radians(40))
    patch_of = [-1] * len(bm.faces)
    patches = []
    for f in bm.faces:
        if patch_of[f.index] >= 0:
            continue
        k, stack, faces = len(patches), [f], []
        patch_of[f.index] = k
        while stack:
            g = stack.pop()
            faces.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if patch_of[h.index] < 0 and h.normal.dot(f.normal) > 0.99995:
                        patch_of[h.index] = k
                        stack.append(h)
        patches.append(faces)

    up_axis = Vector((0, 0, 1))
    frames, links, areas = [], [[] for _ in patches], []
    for k, faces in enumerate(patches):
        n = max(faces, key=lambda f: f.calc_area()).normal.copy()
        areas.append(sum(f.calc_area() for f in faces))
        rim = []
        for f in faces:
            for e in f.edges:
                others = [patch_of[h.index] for h in e.link_faces if patch_of[h.index] != k]
                if others or len(e.link_faces) == 1:
                    rim.append(e.verts[1].co - e.verts[0].co)
                for o in others:
                    links[k].append((o, e))
        flat = abs(n.z) > 0.985
        right = Vector((1, 0, 0)) if flat else up_axis.cross(n).normalized()
        if flat:
            right = (right - n * right.dot(n)).normalized()
        up = n.cross(right)
        # the direction the patch's edges run in, modulo 90 degrees
        votes = {}
        total = 0.0
        for d in rim:
            length = d.length
            if length > 1e-4:
                a = math.degrees(math.atan2(d.dot(up), d.dot(right))) % 90
                votes.setdefault(round(a / 3) % 30, []).append((length, a))
                total += length
        square = sum(l for key in (29, 0, 1) for l, _ in votes.get(key, []))
        upright = True
        if votes and square < 0.4 * total:
            best = max(votes, key=lambda key: sum(l for l, _ in votes[key]))
            weight = sum(l for l, _ in votes[best])
            if weight > 0.45 * total:
                a = math.radians(sum(l * x for l, x in votes[best]) / weight)
                right, up = right * math.cos(a) + up * math.sin(a), up * math.cos(a) - right * math.sin(a)
                # v along the long way, as on an upright post
                along = [sum(abs(d.dot(axis)) for d in rim) for axis in (right, up)]
                if along[0] > along[1] and abs(right.z) > 0.2:
                    right, up = -up, right
                if up.z < -1e-4:
                    right, up = -right, -up
                upright = False
        frames.append([n, right, up, flat, upright])

    offsets = [None] * len(patches)
    for seed in sorted(range(len(patches)), key=lambda k: -areas[k]):
        if offsets[seed] is not None:
            continue
        n, right, up, flat, upright = frames[seed]
        points = [v.co for f in patches[seed] for v in f.verts]
        u0, v0 = -min(p.dot(right) for p in points), -min(p.dot(up) for p in points)
        if upright and max(abs(right.x), abs(right.y)) > 0.9999:
            u0 = 0.0                            # in line with the axes: where the wall is
        if upright:
            v0 = 0.0 if flat else v0 + min(p.z for p in points)
        offsets[seed] = (u0, v0)
        queue = [seed]
        while queue:
            k = queue.pop(0)
            n, right, up, flat, upright = frames[k]
            for o, e in sorted(links[k], key=lambda x: -x[1].calc_length()):
                if offsets[o] is not None or frames[o][0].dot(n) < fold:
                    continue
                no, ro, uo, flat_o, upright_o = frames[o]
                if flat != flat_o:
                    continue
                if not (upright and upright_o):
                    # the turn of the frame that goes on most like this one
                    ro, uo = max(((ro, uo), (uo, -ro), (-ro, -uo), (-uo, ro)), key=lambda x: x[0].dot(right) + x[1].dot(up))
                    frames[o][1], frames[o][2] = ro, uo
                m = (e.verts[0].co + e.verts[1].co) / 2
                offsets[o] = (m.dot(right) + offsets[k][0] - m.dot(ro), m.dot(up) + offsets[k][1] - m.dot(uo))
                queue.append(o)
    for k, faces in enumerate(patches):
        n, right, up, _, _ = frames[k]
        u0, v0 = offsets[k]
        for f in faces:
            for l in f.loops:
                p = l.vert.co
                l[uv].uv = ((p.dot(right) + u0) / tile, (p.dot(up) + v0) / tile)


def _round_uvs(bm, uv, tile, center):
    """UVs for round parts: around center (x, y) in whole repeats of the tile, up along the surface in meters (the
    slope of a cone, the curve of a dome); flat rings too, discs from above, the ends of an arc from the side.
    center: also a matrix, for a part turned around its z axis (a dish, a lying tank)"""
    if isinstance(center, Matrix):
        bm.transform(center.inverted())
        bm.normal_update()
        _round_uvs(bm, uv, tile, (0.0, 0.0))
        bm.transform(center)
        bm.normal_update()
        return
    cx, cy = center
    radius = max((math.hypot(v.co.x - cx, v.co.y - cy) for v in bm.verts), default=1.0)
    turns = max(1, round(2 * math.pi * radius / tile))
    # the way along the profile from the lowest ring up
    ring = lambda v: (round(math.hypot(v.co.x - cx, v.co.y - cy), 2), round(v.co.z, 2))
    nodes = {}
    for e in bm.edges:
        a, b = ring(e.verts[0]), ring(e.verts[1])
        nodes.setdefault(a, set())
        nodes.setdefault(b, set())
        if a != b:
            nodes[a].add(b)
            nodes[b].add(a)
    way = {}
    if nodes:
        low = min(n[1] for n in nodes)
        start = max(n for n in nodes if n[1] <= low + 0.02)
        heap = [(start[1], start)]
        while heap:
            d, n = heapq.heappop(heap)
            if n in way:
                continue
            way[n] = d
            for o in nodes[n]:
                if o not in way:
                    heapq.heappush(heap, (d + math.hypot(o[0] - n[0], o[1] - n[1]), o))
    for f in bm.faces:
        inner = min(math.hypot(v.co.x - cx, v.co.y - cy) for v in f.verts)
        outer = max(math.hypot(v.co.x - cx, v.co.y - cy) for v in f.verts)
        if abs(f.normal.z) > 0.8 and inner < 0.55 * outer or outer < 0.35 * radius:
            for l in f.loops:
                l[uv].uv = (l.vert.co.x / tile, l.vert.co.y / tile)
            continue
        m = f.calc_center_median()
        middle = math.atan2(m.y - cy, m.x - cx)
        if abs(f.normal.x * math.sin(middle) - f.normal.y * math.cos(middle)) > 0.9:
            for l in f.loops:
                p = l.vert.co
                l[uv].uv = ((math.hypot(p.x - cx, p.y - cy) - inner) / tile, p.z / tile)
            continue
        for l in f.loops:
            p = l.vert.co
            if math.hypot(p.x - cx, p.y - cy) < 1e-4:
                a = middle
            else:
                a = math.atan2(p.y - cy, p.x - cx)
                a = middle + (a - middle + math.pi) % (2 * math.pi) - math.pi      # the seam at 180 degrees
            l[uv].uv = (a / (2 * math.pi) * turns, way.get(ring(l.vert), p.z) / tile)


def _finish_part_mesh(bm, smooth, tile=None, around=None, own_uv=False, natural=False):
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.001)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if smooth:
        for f in bm.faces:
            f.smooth = True
        sharp = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(35)]
        bmesh.ops.split_edges(bm, edges=sharp)
    uv = bm.loops.layers.uv.verify()
    if tile and own_uv:
        for f in bm.faces:
            for l in f.loops:
                l[uv].uv = l[uv].uv / tile
    elif tile:
        bm.normal_update()
        if around is not None:
            _round_uvs(bm, uv, tile, around)
        elif natural:
            _box_uvs(bm, uv, tile)              # grass and soil have no direction
        else:
            _surface_uvs(bm, uv, tile)
    else:
        for f in bm.faces:
            for l in f.loops:
                l[uv].uv = (0.5, 0.5)
    bmesh.ops.triangulate(bm, faces=bm.faces)


def _add_part(self, name, color, build, shader="KSP/Diffuse", collider=True, smooth=False, metal=0.0, gloss=None, mat=None, around=None, group=None, own_uv=False):
    """A building part: build(bm) fills a bmesh. group: a group (add_group) it belongs to. around: (x, y) of the axis of a round upright part (or a matrix, see _round_uvs), its texture runs
    around it. own_uv: build has set the UVs itself, in meters (turned, sloped or bent shapes: scifi.octagon,
    scifi.sweep_uvs), instead of _surface_uvs. mat: a material of the library (materials.py: "Concrete", "Panels",
    ...; colour tints it, UVs in meters on the surface); else metal / gloss: a flat PBR material (0..1; gloss None: the shader's
    default smoothness). collider: True a convex mesh collider of the part's hull, "mesh" a
    mesh collider of the part itself (for shapes a hull would fill in, like a bent tunnel), False none."""
    bm = bmesh.new()
    build(bm)
    hull_source = bm.copy() if collider is True else None
    lib = materials.MATERIALS.get(mat) if mat and self.pbr else None
    _finish_part_mesh(bm, smooth, lib["tile"] if lib else None, around, own_uv, mat in ("Lawn", "Soil"))
    if collider == "mesh":
        mesh_col = bm.copy()
    obj = _mesh_object(name, bm, self.root)
    if not hasattr(self, "_materials"):
        self._materials = {}
    key = (shader, tuple(color), metal, gloss, mat if lib else None)
    if key not in self._materials:
        self._materials[key] = self.material("%s_%d" % ((mat or shader.split("/")[-1]).lower(), len(self._materials)), shader,
                                             tuple(color) + (1,) * (4 - len(color)), metal=metal, smooth=gloss,
                                             family=mat if lib else None)
    obj.data.materials.append(self._materials[key])
    if not hasattr(self, "_parts"):
        self._parts = {}
    self._parts.setdefault((key, group.name if group else None), []).append(obj)
    self._into_group(obj, group)
    if collider == "mesh":
        col = _mesh_object("col_" + name, mesh_col, self.root)
        col.muproperties.collider = 'MU_COL_MESH'
        col.muproperties.isConvex = False
        col.hide_render = True
        self._into_group(col, group)
    elif collider:
        bmesh.ops.convex_hull(hull_source, input=hull_source.verts, use_existing_faces=False)
        loose = [v for v in hull_source.verts if not v.link_faces]
        bmesh.ops.delete(hull_source, geom=loose, context='VERTS')
        bmesh.ops.triangulate(hull_source, faces=hull_source.faces)
        col = _mesh_object("col_" + name, hull_source, self.root)
        col.muproperties.collider = 'MU_COL_MESH'
        col.muproperties.isConvex = True
        col.hide_render = True
        self._into_group(col, group)
    return obj


Static.add_part = _add_part
