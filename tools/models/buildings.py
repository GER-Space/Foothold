"""
Foothold's buildings, one static per building in Buildings.cfg, on Foothold platforms:

    Foothold_Core_M, Foothold_Habitat_M, Foothold_Greenhouse_M         living.py: glass domes, joined by tunnels
    Foothold_Mine_M, Foothold_Refinery_M, Foothold_FuelRefinery_M, Foothold_Workshop_L,
    Foothold_Warehouse_M, Foothold_Hangar_M, Foothold_FuelDepot_M      industry.py: white hulls, joined by roads;
                                                                       mine, refineries and workshop have one airlock for a tunnel

The front of a building (gates, docks, yards) faces +y (+z in KK). The shapes come from scifi.py and domekit.py, the
textures from materials.py. The ground is the same as the platforms' (asphalt top, concrete edge, terrain skirt, snap
points); the solid parts have convex mesh colliders, open ones (the hangar's shell) mesh colliders.

    python tools/models/buildings.py --mu-addon <folder that contains io_object_mu> [--render] [--only Core,Mine]
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import foothold_static as fs  # noqa: E402

only = None
if "--only" in sys.argv:
    only = sys.argv[sys.argv.index("--only") + 1].split(",")
    i = sys.argv.index("--only")
    del sys.argv[i:i + 2]
args = fs.parse_args()
fs.shared_textures()

import industry  # noqa: E402
import living  # noqa: E402

CONCRETE_BAND = 1.0


def start(name, size):
    s = fs.Static(name, side=fs.SIZES[size], folder="Buildings")
    s.build_ground()
    s.build_collider()
    s.add_snap_points()
    X, Y = s.mask_grid()
    edge = s.edge_distance(X, Y)
    red = fs.cover(edge, s.px)
    blue = red * fs.cover(CONCRETE_BAND - edge, s.px)
    # the platform of the same size has this mask already (platforms.py): share it, KK loads each texture once
    s.mask_url = "Foothold/Statics/Foothold_Platform_%s_Mask" % size
    s.preview = fs.preview_colors(red, red * 0, blue)
    return s


BUILDINGS = [
    ("Core", living.core, "Colony Core", "The heart of a colony: a glass dome over the command tower, curved office wings and gardens, with an airlock at every spot a tunnel can dock."),
    ("Habitat", living.habitat, "Habitat", "Homes for colonists: a glass dome over terraced houses around a park with a pond, with an airlock at every spot a tunnel can dock."),
    ("Greenhouse", living.greenhouse, "Greenhouse", "Food for the colony: a glass dome over rings of planting beds under grow lights and a vertical farm, with an airlock at every spot a tunnel can dock."),
    ("Mine", industry.mine, "Mine", "Ore from below: a giant drill screw under three arched legs that are bolted into the rock, a closed way for the ore into canisters, a crane that loads them onto rovers, radiators, a control cab and a crew module with an airlock."),
    ("Refinery", industry.refinery, "Metal Refinery", "Ore into metal: a wheel turns the mine's canisters over and empties them, a spinning furnace under a crown of radiators melts the ore, metal bars cool down on a casting line; a control room on the crew module with an airlock."),
    ("FuelRefinery", industry.fuelrefinery, "Fuel Refinery", "Ore into fuel, oxidizer and monopropellant: two arms empty the mine's canisters into a roaster, cells around a cold tower split its gases, heads fill canisters for the fuel depot; a control room on the crew module with an airlock."),
    ("Workshop", industry.workshop, "Construction Workshop", "Vessel parts and material kits: an assembly hall, a glazed design office, and a gantry crane and robots at work on a rocket stage in the yard."),
    ("Warehouse", industry.warehouse, "Warehouse", "Storage: a hall under solar roofs with three docks, cargo pods in the yard."),
    ("Hangar", industry.hangar, "Hangar", "A shell to drive into with a lit apron and a control tower; a KK hangar that stores vessels."),
    ("FuelDepot", industry.fueldepot, "Fuel Depot", "Fuel and oxidizer in canisters: a tower with a lift stores them on three floors, a crane takes them off the rovers, a docking arm empties them into two cryo tanks and two capsules for monopropellant."),
]

for key, make, title, description in BUILDINGS:
    if only and key not in only:
        continue
    s = make(start)
    s.finish(title="Foothold " + title, description=description + " On a six-sided platform with a sloped skirt.")
    if args.render:
        d = s.half
        n = "building_%s" % key.lower()
        high = max((o.matrix_world @ v.co).z for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices)
        f = max(1.0, high / 27.0)                                                # further away from the tall ones
        up = (0, 0, 5 * f ** 2)
        shots = [(n, (d * 0.95 * f, d * 1.2 * f, d * 0.72 * f), up),             # the front (+y): gates, docks and yards face it
                  (n + "_back", (d * 1.0 * f, -d * 1.2 * f, d * 0.72 * f), up),
                  (n + "_close", (-d * 0.52, d * 1.02, d * 0.16), (0, 0, 7))]
        pods = [o for o in bpy.data.objects if o.name.startswith("airlocks_")]
        if pods:
            def seal():
                """as Foothold shows it with a tunnel at one airlock only"""
                for o in pods + [c for c in pods[0].children if c.name.startswith("airlock_")][1:]:
                    if o is not pods[0]:
                        for part in [o] + list(o.children_recursive):
                            part.hide_render = True
            shots.append((n + "_sealed", (d * 0.95, d * 1.2, d * 0.72), (0, 0, 5), seal))
        s.render(shots)
