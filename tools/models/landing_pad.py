"""
Foothold test model: a rocket landing pad for moons, as a Kerbal Konstructs static.

A large hex platform (radius 2 = 19 cells of the Foothold grid, 10 m cell edge, about 87 m across) with a sloped
skirt that runs into the ground, a buried foundation for uneven terrain, landing markings, edge markers, snap
points at the middle of each outer cell edge, a mesh collider and the spawn transform for a launch site.

Run headless with Blender as a Python module (bpy) and taniwha's io_object_mu:
    python tools/models/landing_pad.py --mu-addon <folder that contains io_object_mu> [--render]
Writes GameData/Foothold/Statics/LandingPad/ (.mu, textures, KK config), the .blend next to this script and,
with --render, preview images into tools/models/renders/.
"""
import argparse
import math
import os
import random
import sys

import bpy
import bmesh
from mathutils import Vector

parser = argparse.ArgumentParser()
parser.add_argument("--mu-addon", required=True, help="folder that contains io_object_mu")
parser.add_argument("--render", action="store_true", help="render preview images")
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:])

sys.path.insert(0, args.mu_addon)
import io_object_mu  # noqa: E402
io_object_mu.register()
from io_object_mu.export_mu import export_object  # noqa: E402

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(REPO, "GameData", "Foothold", "Statics", "LandingPad")
os.makedirs(OUT, exist_ok=True)

MODEL = "Foothold_LandingPad_L"
CELL_EDGE = 10.0          # Foothold grid: edge length of a hex cell (m)
RADIUS = 2                # footprint: cells within 2 steps = 19 cells
TOP = 0.6                 # top of the pad above the static's origin (m)
SKIRT_OUT = 6.0           # the skirt runs this far outwards ...
SKIRT_DOWN = 3.6          # ... and this far down (about 31 degrees)
FOUNDATION = 8.0          # then straight down into the ground, for uneven terrain
TEX_TILE = 20.0           # the concrete texture repeats every 20 m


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


def key(v):
    return (round(v.x, 3), round(v.y, 3))


cells = list(disk(RADIUS))

# boundary edges of the footprint: edges that belong to one cell only, kept in counter-clockwise order per cell
edge_count = {}
edges = []
for q, r in cells:
    corners = hex_corners(cell_center(q, r))
    for i in range(6):
        a, b = corners[i], corners[(i + 1) % 6]
        k = tuple(sorted((key(a), key(b))))
        edge_count[k] = edge_count.get(k, 0) + 1
        edges.append((a, b, k))
boundary = [(a, b) for a, b, k in edges if edge_count[k] == 1]

# chain them into one loop
by_start = {key(a): (a, b) for a, b in boundary}
loop = [boundary[0][0]]
current = boundary[0]
while True:
    nxt = by_start[key(current[1])]
    if key(nxt[0]) == key(loop[0]):
        break
    loop.append(nxt[0])
    current = nxt
print("footprint: %d cells, %d outer edges" % (len(cells), len(loop)))


def outward(a, b):
    d = (b - a).normalized()
    return Vector((d.y, -d.x, 0.0))   # the loop runs counter-clockwise: the right-hand side is outside


# mitred offset of each loop vertex
offsets = []
n = len(loop)
for i in range(n):
    prev_n = outward(loop[i - 1], loop[i])
    next_n = outward(loop[i], loop[(i + 1) % n])
    m = (prev_n + next_n).normalized()
    offsets.append(m / max(0.3, m.dot(next_n)))


# ---------------------------------------------------------------- scene

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def link(obj, parent=None):
    scene.collection.objects.link(obj)
    if parent:
        obj.parent = parent
    return obj


def new_mesh_object(name, bm, parent):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return link(bpy.data.objects.new(name, mesh), parent)


def planar_uv(bm, tile):
    """Top: seen from above. Skirt and foundation: along the outer edge and down the slope, so the panels follow it."""
    uv = bm.loops.layers.uv.verify()
    for face in bm.faces:
        if face.normal.z > 0.95:
            for loop_ in face.loops:
                co = loop_.vert.co
                loop_[uv].uv = (co.x / tile, co.y / tile)
        else:
            along = Vector((-face.normal.y, face.normal.x, 0.0))
            if along.length < 1e-6:
                along = Vector((1.0, 0.0, 0.0))
            along.normalize()
            for loop_ in face.loops:
                co = loop_.vert.co
                horizontal = Vector((co.x, co.y, 0.0))
                loop_[uv].uv = (horizontal.dot(along) / tile, (co.z + horizontal.length * 0.5) / tile)


root = link(bpy.data.objects.new(MODEL, None))

# --- the pad: top, skirt, foundation
bm = bmesh.new()
for q, r in cells:
    corners = [bm.verts.new(c + Vector((0, 0, TOP))) for c in hex_corners(cell_center(q, r))]
    bm.faces.new(corners)
top_loop = [bm.verts.new(v + Vector((0, 0, TOP))) for v in loop]
foot_loop = [bm.verts.new(v + offsets[i] * SKIRT_OUT + Vector((0, 0, TOP - SKIRT_DOWN))) for i, v in enumerate(loop)]
base_loop = [bm.verts.new(v + offsets[i] * SKIRT_OUT + Vector((0, 0, TOP - SKIRT_DOWN - FOUNDATION))) for i, v in enumerate(loop)]
for i in range(n):
    j = (i + 1) % n
    bm.faces.new((top_loop[i], foot_loop[i], foot_loop[j], top_loop[j]))
    bm.faces.new((foot_loop[i], base_loop[i], base_loop[j], foot_loop[j]))
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.01)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
planar_uv(bm, TEX_TILE)
# KSP wants triangles (the exporter skips tangents for N-gons)
bmesh.ops.triangulate(bm, faces=bm.faces)
pad = new_mesh_object("pad", bm, root)
for poly in pad.data.polygons:
    poly.use_smooth = False

# --- collider: the same shape, without the foundation (it's under the ground)
bm = bmesh.new()
for q, r in cells:
    bm.faces.new([bm.verts.new(c + Vector((0, 0, TOP))) for c in hex_corners(cell_center(q, r))])
ctop = [bm.verts.new(v + Vector((0, 0, TOP))) for v in loop]
cfoot = [bm.verts.new(v + offsets[i] * SKIRT_OUT + Vector((0, 0, TOP - SKIRT_DOWN))) for i, v in enumerate(loop)]
for i in range(n):
    j = (i + 1) % n
    bm.faces.new((ctop[i], cfoot[i], cfoot[j], ctop[j]))
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.01)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bmesh.ops.triangulate(bm, faces=bm.faces)
collider = new_mesh_object("collider", bm, root)
collider.muproperties.collider = 'MU_COL_MESH'
collider.muproperties.isConvex = False
collider.hide_render = True

# --- markings: a target ring, a cross and a hexagonal border, a few cm above the top
MARK_Z = TOP + 0.03
bm = bmesh.new()


def ring(r_in, r_out, segments=64):
    inner = [bm.verts.new((r_in * math.cos(2 * math.pi * i / segments), r_in * math.sin(2 * math.pi * i / segments), MARK_Z)) for i in range(segments)]
    outer = [bm.verts.new((r_out * math.cos(2 * math.pi * i / segments), r_out * math.sin(2 * math.pi * i / segments), MARK_Z)) for i in range(segments)]
    for i in range(segments):
        j = (i + 1) % segments
        bm.faces.new((inner[i], outer[i], outer[j], inner[j]))


def bar(x0, y0, x1, y1, width):
    d = Vector((x1 - x0, y1 - y0, 0)).normalized()
    s = Vector((-d.y, d.x, 0)) * (width / 2)
    a, b = Vector((x0, y0, MARK_Z)), Vector((x1, y1, MARK_Z))
    bm.faces.new([bm.verts.new(p) for p in (a - s, b - s, b + s, a + s)])


ring(13.0, 14.5)
ring(4.0, 4.8)
bar(-11.5, 0, -5.5, 0, 1.2)
bar(5.5, 0, 11.5, 0, 1.2)
bar(0, -11.5, 0, -5.5, 1.2)
bar(0, 5.5, 0, 11.5, 1.2)
# border: 1.5 m inside the outer edges
for i in range(n):
    j = (i + 1) % n
    a = loop[i] - offsets[i] * 1.5
    b = loop[j] - offsets[j] * 1.5
    c = loop[j] - offsets[j] * 2.5
    d = loop[i] - offsets[i] * 2.5
    bm.faces.new([bm.verts.new(p + Vector((0, 0, MARK_Z))) for p in (d, c, b, a)])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
for f in bm.faces:
    if f.normal.z < 0:
        f.normal_flip()
uv = bm.loops.layers.uv.verify()
for f in bm.faces:
    for l in f.loops:
        l[uv].uv = (0.5, 0.5)
bmesh.ops.triangulate(bm, faces=bm.faces)
markings = new_mesh_object("markings", bm, root)

# --- edge markers: small blocks at the outer corners
bm = bmesh.new()
for i, v in enumerate(loop):
    p = v - offsets[i] * 0.8 + Vector((0, 0, TOP))
    bmesh.ops.create_cube(bm, size=0.6, matrix=__import__("mathutils").Matrix.Translation(p + Vector((0, 0, 0.3))))
uv = bm.loops.layers.uv.verify()
for f in bm.faces:
    for l in f.loops:
        l[uv].uv = (0.5, 0.5)
bmesh.ops.triangulate(bm, faces=bm.faces)
markers = new_mesh_object("edge_markers", bm, root)

# --- transforms: spawn point (KK DefaultLaunchPadTransform) and snap points for Foothold's connections
spawn = link(bpy.data.objects.new("launchPos", None), root)
spawn.location = (0, 0, TOP + 0.5)
for i in range(n):
    j = (i + 1) % n
    mid = (loop[i] + loop[j]) / 2
    snap = link(bpy.data.objects.new("snap_%02d" % i, None), root)
    snap.location = mid + Vector((0, 0, TOP))
    o = outward(loop[i], loop[j])
    snap.rotation_euler = (0, 0, math.atan2(o.y, o.x))


# ---------------------------------------------------------------- textures and materials

def make_image(name, size, pixel):
    img = bpy.data.images.new(name, size, size, alpha=False)
    px = [0.0] * (size * size * 4)
    for y in range(size):
        for x in range(size):
            r, g, b = pixel(x, y)
            i = (y * size + x) * 4
            px[i:i + 4] = (r, g, b, 1.0)
    img.pixels = px
    img.filepath_raw = os.path.join(OUT, name + ".png")
    img.file_format = 'PNG'
    img.save()
    return img


random.seed(7)
SIZE = 256
noise = [[random.random() for _ in range(SIZE)] for _ in range(SIZE)]


def concrete(x, y):
    # grey regolith concrete: grain, and panel joints every 5 m (4 panels per 20 m tile)
    v = 0.42 + 0.08 * noise[y][x] + 0.04 * noise[(y * 7) % SIZE][(x * 3) % SIZE]
    if x % (SIZE // 4) < 2 or y % (SIZE // 4) < 2:
        v *= 0.7
    return (v, v * 0.98, v * 0.95)


concrete_img = make_image("Foothold_Concrete", SIZE, concrete)
white_img = make_image("Foothold_White", 8, lambda x, y: (1.0, 1.0, 1.0))


def make_material(name, shader, image, color):
    mat = bpy.data.materials.new(name)
    # what KSP gets (io_object_mu's material properties)
    props = mat.mumatprop
    props.shaderName = shader
    tex = props.texture.properties.add()
    tex.name = "_MainTex"
    tex.tex = image.name
    col = props.color.properties.add()
    col.name = "_Color"
    col.value = color
    # what the preview renders show
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    teximg = nodes.new("ShaderNodeTexImage")
    teximg.image = image
    mix = nodes.new("ShaderNodeMix")
    mix.data_type = 'RGBA'
    mix.blend_type = 'MULTIPLY'
    mix.inputs["Factor"].default_value = 1.0
    mix.inputs["B"].default_value = color
    mat.node_tree.links.new(teximg.outputs["Color"], mix.inputs["A"])
    mat.node_tree.links.new(mix.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.9
    if shader == "KSP/Unlit":
        bsdf.inputs["Emission Color"].default_value = color
        bsdf.inputs["Emission Strength"].default_value = 3.0
    return mat


pad.data.materials.append(make_material("pad_concrete", "KSP/Diffuse", concrete_img, (1, 1, 1, 1)))
markings.data.materials.append(make_material("pad_markings", "KSP/Diffuse", white_img, (0.95, 0.75, 0.1, 1)))
markers.data.materials.append(make_material("pad_lights", "KSP/Unlit", white_img, (1.0, 0.45, 0.1, 1)))


# ---------------------------------------------------------------- export

mu = export_object(root, os.path.join(OUT, MODEL + ".mu"))
for message in mu.messages:
    print("mu:", message)

span = max(v.length for v in loop) + SKIRT_OUT
with open(os.path.join(OUT, MODEL + ".cfg"), "w", newline="\n") as cfg:
    cfg.write("""// Generated by tools/models/landing_pad.py
STATIC
{
	name = %(model)s
	mesh = %(model)s.mu
	module = Part
	static = true
	author = Foothold
	manufacturer = Foothold
	title = Foothold Landing Pad (large)
	category = Foothold
	description = A large hex platform for landing rockets on moons: 19 cells of the Foothold grid, about %(across)d m across, with a sloped skirt and a buried foundation for uneven ground.
	DefaultLaunchPadTransform = launchPos
	DefaultLaunchSiteLength = %(pad)d
	DefaultLaunchSiteWidth = %(pad)d
	DefaultLaunchSiteHeight = 0
	DefaultLaunchSiteMaxMass = 0
	DefaultLaunchSiteMaxParts = 0
	keepConvex = False
	isSquad = False
	isHidden = False
	DefaultFacilityType = None
}
""" % {"model": MODEL, "across": round(2 * span), "pad": round(2 * CELL_EDGE * math.sqrt(3) * 2)})

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, MODEL + ".blend"))
print("written:", OUT)


# ---------------------------------------------------------------- previews

if args.render:
    renders = os.path.join(HERE, "renders")
    os.makedirs(renders, exist_ok=True)
    world = bpy.data.worlds.new("space")
    world.color = (0.01, 0.01, 0.015)
    scene.world = world

    # a grey moon surface around it
    bpy.ops.mesh.primitive_plane_add(size=600, location=(0, 0, -0.5))
    ground = bpy.context.active_object
    gmat = bpy.data.materials.new("ground")
    gmat.use_nodes = True
    gmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.25, 0.25, 0.26, 1)
    gmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 1.0
    ground.data.materials.append(gmat)

    sun_data = bpy.data.lights.new("sun", 'SUN')
    sun_data.energy = 4.0
    sun = link(bpy.data.objects.new("sun", sun_data))
    sun.rotation_euler = (math.radians(50), math.radians(10), math.radians(35))

    cam_data = bpy.data.cameras.new("cam")
    cam_data.lens = 35
    cam_data.clip_end = 2000
    cam = link(bpy.data.objects.new("cam", cam_data))
    scene.camera = cam
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 24
    scene.cycles.device = 'CPU'
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 800

    def shoot(name, location, target):
        cam.location = location
        direction = Vector(target) - Vector(location)
        cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(renders, name + ".png")
        bpy.ops.render.render(write_still=True)
        print("render:", scene.render.filepath)

    shoot("landing_pad_perspective", (95, -85, 55), (0, 0, -2))
    shoot("landing_pad_top", (0, 0, 160), (0, 0.01, 0))
    shoot("landing_pad_edge", (58, -28, 4), (40, -5, -1))
