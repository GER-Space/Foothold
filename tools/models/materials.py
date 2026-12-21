"""
Foothold's material library: tileable PBR texture sets shared by all statics, drawn with KK/PBR/Metallic.

Every set has
    Foothold_Mat_<Name>.png          colour (tinted per part with _Color; most sets are near white to take the tint)
    Foothold_Mat_<Name>_MG.png       R metal, A smoothness (_MetallicGlossMap; the shader's _Metallic / _Smoothness are 1)
    Foothold_Mat_<Name>_NRM.png      tangent space normal map (_BumpMap; KSP loads *_NRM as a normal map)
    Foothold_Mat_<Name>_Glow.png     light of its own (_EmissionMap), only sets with glow
and repeats every `tile` meters. Parts get box-projected UVs in meters (foothold_static: uv by face normal), so the
textures keep their scale on every building. The PNGs are made by make_materials.py (OpenCV) into GameData/Foothold/
Statics, next to the models: KSP finds a model's textures in its own folder.

The previews (Blender) use the colour and normal maps and the set's typical metal and smoothness.
"""

# name: tile (m), preview metal, preview smoothness, glow colour (or None)
MATERIALS = {
    "Concrete": dict(tile=4.0, metal=0.0, smooth=0.25, glow=None),
    "Panels": dict(tile=4.0, metal=0.1, smooth=0.55, glow=None),
    "Corrugated": dict(tile=2.0, metal=0.5, smooth=0.45, glow=None),
    "Metal": dict(tile=2.0, metal=0.9, smooth=0.6, glow=None),
    "Grating": dict(tile=1.0, metal=0.8, smooth=0.4, glow=None),
    "Windows": dict(tile=4.0, metal=0.2, smooth=0.8, glow=(1.0, 0.82, 0.55)),
    "Hazard": dict(tile=2.0, metal=0.0, smooth=0.4, glow=None),
    "Lawn": dict(tile=4.0, metal=0.0, smooth=0.15, glow=None),
    "Soil": dict(tile=4.0, metal=0.0, smooth=0.1, glow=None),
}

SIZE = 512


def file_name(name, suffix=""):
    return "Foothold_Mat_%s%s" % (name, suffix)
