"""
Foothold ground slab: the levelled ground of a finished terrain work (a level area or a dirt strip).

    Foothold_GroundSlab   hidden from KK's static editor: Foothold places it

The terrain can only be levelled at its vertices, tens of meters apart, so the exact flat ground is a static, like
the KSC's: a flat top with the Foothold skirt (sloped down outwards) and foundation, drawn with KK's terrain shader
and an all-black blend mask, so it looks like the terrain around it. The model is a 10 m placeholder: Foothold
(GroundSlabs.cs) replaces its ground and collider meshes with ones of the work's exact size when it's shown.

    python tools/models/ground_slab.py --mu-addon <folder that contains io_object_mu>
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import foothold_static as fs  # noqa: E402

args = fs.parse_args()
fs.shared_textures()

s = fs.Static("Foothold_GroundSlab", radius=0, folder="Terrain")
s.set_square(5.0)
s.build_ground()
s.build_collider()
X, Y = s.mask_grid()
s.save_mask(X * 0, X * 0, X * 0)
s.finish(title="Foothold Ground Slab",
         description="Levelled ground of a Foothold terrain work. Placed by Foothold; its size is set at runtime.")

cfg = os.path.join(s.out, s.name + ".cfg")
with open(cfg) as f:
    text = f.read()
with open(cfg, "w", newline="\n") as f:
    f.write(text.replace("isHidden = False", "isHidden = True").replace(" (0 cells of the Foothold grid, about 26 m across with the skirt.)", ""))
