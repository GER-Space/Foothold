"""
Foothold's material library: tileable PBR texture sets shared by all statics, drawn with KK/PBR/Metallic.

Every set has
    Foothold_Mat_<Name>.png          colour (tinted per part with _Color; most sets are near white to take the tint)
    Foothold_Mat_<Name>_MG.png       R metal, A smoothness (_MetallicGlossMap; the shader's _Metallic / _Smoothness are 1)
    Foothold_Mat_<Name>_NRM.png      tangent space normal map (_BumpMap; KSP loads *_NRM as a normal map)
    Foothold_Mat_<Name>_Glow.png     light of its own (_EmissionMap), only sets with glow
and repeats every `tile` meters. Parts get UVs in meters that lie on their surface (foothold_static._surface_uvs), so the
textures keep their scale on every building. The PNGs are made by make_materials.py (OpenCV) into GameData/Foothold/
Statics, next to the models: KSP finds a model's textures in its own folder.

The previews (Blender) use the colour and normal maps and the set's typical metal and smoothness.
"""

# name: tile (m), preview metal, preview smoothness, glow colour (or None), size of the maps (px, default SIZE)
# Little metal on purpose: a metallic surface only shows what it reflects, and KSP has next to nothing to reflect but a
# dark blue sky, so 0.9 metal came out as dark slate in the game.
MATERIALS = {
    "Hull": dict(tile=8.0, metal=0.05, smooth=0.55, glow=None, size=1024),        # white composite plating
    "Mech": dict(tile=4.0, metal=0.25, smooth=0.45, glow=None),                   # dark machinery: small plates, slots
    "Glazing": dict(tile=8.0, metal=0.1, smooth=0.92, glow=(1.0, 0.86, 0.62)),    # ribbon of dark glass, some panes lit
    "Louver": dict(tile=2.0, metal=0.25, smooth=0.4, glow=None),                  # radiator fins, vents
    "Solar": dict(tile=4.0, metal=0.2, smooth=0.85, glow=None),                   # solar cells
    "Concrete": dict(tile=4.0, metal=0.0, smooth=0.25, glow=None),
    "Metal": dict(tile=2.0, metal=0.35, smooth=0.55, glow=None),
    "Grating": dict(tile=1.0, metal=0.3, smooth=0.4, glow=None),
    "Hazard": dict(tile=2.0, metal=0.0, smooth=0.4, glow=None),
    "Lawn": dict(tile=4.0, metal=0.0, smooth=0.15, glow=None),
    "Soil": dict(tile=4.0, metal=0.0, smooth=0.1, glow=None),
}

SIZE = 512


def file_name(name, suffix=""):
    return "Foothold_Mat_%s%s" % (name, suffix)
