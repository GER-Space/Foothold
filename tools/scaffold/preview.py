"""
Pictures of the construction sites' scaffold without starting KSP: compiles src/Core/ScaffoldModel.cs with Preview.cs,
writes the scaffold's meshes and textures and renders them with Blender as a Python module (bpy), around the static's
own model if asked (tools/models/blend).

    python tools/scaffold/preview.py --managed <KSP_x64_Data/Managed> --csc <csc.dll of a .NET SDK> --out <folder>
        [--side 4] [--floor 0.6] [--top 19.2] [--progress 0.5] [--model Foothold_Core_M] [--show-building]
        [--shot name:x,y,z:x,y,z ...]      camera and target in meters (z up)
"""
import argparse
import glob
import json
import math
import os
import subprocess

import bpy
import numpy as np
from mathutils import Vector

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
parser = argparse.ArgumentParser()
parser.add_argument("--managed", required=True)
parser.add_argument("--csc", required=True)
parser.add_argument("--out", required=True)
parser.add_argument("--side", default="4")
parser.add_argument("--floor", default="0.6")
parser.add_argument("--top", default="19.2")
parser.add_argument("--progress", default="0.5")
parser.add_argument("--model")
parser.add_argument("--show-building", action="store_true", help="the building too, not only its platform")
parser.add_argument("--shot", action="append", default=[])
args = parser.parse_args()
os.makedirs(args.out, exist_ok=True)

program = os.path.join(args.out, "Preview.dll")
subprocess.run(["dotnet", args.csc, "-nologo", "-nostdlib", "-noconfig", "-langversion:latest", "-nowarn:CS1701,CS1702", "-target:exe", "-out:" + program]
               + ["-r:" + dll for dll in glob.glob(os.path.join(args.managed, "*.dll"))]
               + [os.path.join(REPO, "src", "Core", "ScaffoldModel.cs"), os.path.join(REPO, "tools", "scaffold", "Preview.cs")], check=True)
with open(os.path.join(args.out, "Preview.runtimeconfig.json"), "w") as f:
    json.dump({"runtimeOptions": {"tfm": "net8.0", "framework": {"name": "Microsoft.NETCore.App", "version": "8.0.0"}}}, f)
for dll in ("UnityEngine.CoreModule.dll", "UnityEngine.dll"):
    if not os.path.exists(os.path.join(args.out, dll)):
        os.symlink(os.path.abspath(os.path.join(args.managed, dll)), os.path.join(args.out, dll))
subprocess.run(["dotnet", program, args.out, args.side, args.floor, args.top, args.progress], check=True)

if args.model:
    bpy.ops.wm.open_mainfile(filepath=os.path.join(REPO, "tools", "models", "blend", args.model + ".blend"))
    for o in bpy.data.objects:
        if o.type == 'MESH' and o.name != "ground" and not args.show_building:
            o.hide_render = True
else:
    bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def picture(name, size, alpha):
    data = np.fromfile(os.path.join(args.out, name + ".rgba"), dtype=np.uint8).astype(np.float32) / 255
    image = bpy.data.images.new(name, size, size, alpha=alpha)
    image.pixels.foreach_set(data)
    return image


def material(name, color, metal, smooth, image=None, alpha=False, glow=False):
    """like ConstructionVisuals' materials: only the front faces are drawn"""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nodes, links = m.node_tree.nodes, m.node_tree.links
    bsdf, out = nodes["Principled BSDF"], nodes["Material Output"]
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Metallic"].default_value = metal
    bsdf.inputs["Roughness"].default_value = 1 - smooth
    if glow:
        bsdf.inputs["Emission Color"].default_value = (*color, 1)
        bsdf.inputs["Emission Strength"].default_value = 1
    geometry, clear, mix = nodes.new("ShaderNodeNewGeometry"), nodes.new("ShaderNodeBsdfTransparent"), nodes.new("ShaderNodeMixShader")
    links.new(geometry.outputs["Backfacing"], mix.inputs[0])
    links.new(bsdf.outputs[0], mix.inputs[1])
    links.new(clear.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], out.inputs["Surface"])
    if image:
        texture, tint = nodes.new("ShaderNodeTexImage"), nodes.new("ShaderNodeMix")
        texture.image = image
        tint.data_type, tint.blend_type = 'RGBA', 'MULTIPLY'
        tint.inputs["Factor"].default_value = 1
        tint.inputs["B"].default_value = (*color, 1)
        links.new(texture.outputs["Color"], tint.inputs["A"])
        links.new(tint.outputs["Result"], bsdf.inputs["Base Color"])
        if alpha:
            links.new(texture.outputs["Alpha"], bsdf.inputs["Alpha"])
    return m


tarp, net = picture("tarp", 256, False), picture("net", 64, True)
grating = bpy.data.images.load(os.path.join(REPO, "GameData", "Foothold", "Statics", "Foothold_Mat_Grating.png"))
ORANGE = (0.90, 0.33, 0.05)
LOOKS = {
    "steel": material("s_steel", (0.62, 0.64, 0.66), 0.5, 0.5),
    "deck": material("s_deck", (0.8, 0.8, 0.8), 0.3, 0.4, grating),
    "boards": material("s_boards", ORANGE, 0, 0.35),
    "roof": material("s_roof", (0.86, 0.87, 0.88), 0, 0.3, tarp),
    "lining": material("s_lining", (0.5, 0.5, 0.49), 0, 0.15, tarp),
    "skirt": material("s_skirt", ORANGE, 0, 0.3, tarp),
    "skirtInside": material("s_skirt_inside", tuple(c * 0.6 for c in ORANGE), 0, 0.15, tarp),
    "lamps": material("s_lamps", (1.0, 0.55, 0.1), 0, 0.5, glow=True),
    "net": material("s_net", ORANGE, 0, 0.1, net, alpha=True),
}
for name, look in LOOKS.items():
    path = os.path.join(args.out, name + ".obj")
    if "f " not in open(path).read():
        continue
    bpy.ops.wm.obj_import(filepath=path, forward_axis='Y', up_axis='Z')
    for o in bpy.context.selected_objects:
        o.data.materials.clear()
        o.data.materials.append(look)
        o.visible_shadow = name not in ("roof", "lining", "skirt", "skirtInside", "net")      # cloth lets the light through

world = bpy.data.worlds.new("sky")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.32, 0.42, 0.56, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.55
scene.world = world
scene.view_settings.view_transform = 'Standard'
bpy.ops.mesh.primitive_plane_add(size=3000, location=(0, 0, 0.0 if float(args.floor) < 0.1 else -0.5))
soil = bpy.data.materials.new("planet")
soil.use_nodes = True
soil.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.24, 0.15, 0.10, 1)
soil.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 1
bpy.context.active_object.data.materials.append(soil)
sun = bpy.data.objects.new("s_sun", bpy.data.lights.new("s_sun", 'SUN'))
sun.data.energy = 2.6
scene.collection.objects.link(sun)
cam = bpy.data.objects.new("s_cam", bpy.data.cameras.new("s_cam"))
cam.data.lens = 35
cam.data.clip_end = 3000
scene.collection.objects.link(cam)
scene.camera = cam
scene.render.engine = 'CYCLES'
scene.cycles.samples = 16
scene.cycles.use_denoising = True
scene.cycles.device = 'CPU'
scene.cycles.transparent_max_bounces = 24
scene.render.resolution_x, scene.render.resolution_y = 1120, 700
scene.render.film_transparent = False
for shot in args.shot or ["site:60,-75,40:0,0,10"]:
    name, eye, target = shot.split(":")
    eye, target = (Vector([float(c) for c in v.split(",")]) for v in (eye, target))
    view = target - eye
    sun.rotation_euler = (math.radians(50), 0, math.atan2(view.y, view.x) - math.radians(90) - math.radians(48))
    cam.location = eye
    cam.rotation_euler = view.to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(args.out, name + ".png")
    bpy.ops.render.render(write_still=True)
