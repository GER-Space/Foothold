"""
Makes the textures of Foothold's material library (materials.py): tileable colour, metal/smoothness, normal and glow
maps, procedurally with numpy and OpenCV, into GameData/Foothold/Statics.

    python3 tools/models/make_materials.py [--sheet]      (--sheet: also a preview sheet in tools/models/renders)

Every map wraps around at its edges (blurs and gradients with wrap-around), so the sets tile without seams.
"""
import os
import sys

import cv2
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from materials import MATERIALS, SIZE, file_name  # noqa: E402

OUT = os.path.normpath(os.path.join(HERE, "..", "..", "GameData", "Foothold", "Statics"))
RENDERS = os.path.join(HERE, "renders")
N = SIZE
rng = np.random.default_rng(42)
yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)


def use_size(name):
    """the maps of this set are this large: N, xx, yy are what every helper draws on"""
    global N, xx, yy
    N = MATERIALS[name].get("size", SIZE)
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)


# ---------------------------------------------------------------- helpers

def blur(a, sigma):
    """Gaussian blur that wraps around (tileable): in the frequency domain"""
    f = np.fft.fftfreq(a.shape[0])[:, None] ** 2 + np.fft.fftfreq(a.shape[1])[None, :] ** 2
    kernel = np.exp(-2 * (np.pi ** 2) * (sigma ** 2) * f)
    return np.real(np.fft.ifft2(np.fft.fft2(a) * kernel)).astype(np.float32)


def noise(sigma, amount=1.0):
    """tileable smooth noise, about -1..1"""
    n = blur(rng.standard_normal((N, N)).astype(np.float32), sigma)
    return n / (np.abs(n).max() + 1e-6) * amount


def fbm(*sigmas):
    out = np.zeros((N, N), np.float32)
    for i, s in enumerate(sigmas):
        out += noise(s, 0.5 ** i)
    return out / sum(0.5 ** i for i in range(len(sigmas)))


def normal_map(height, strength):
    """tangent space normal map from a height map (meters per pixel already in strength); RGB 0..1"""
    dx = (np.roll(height, -1, axis=1) - np.roll(height, 1, axis=1)) * 0.5 * strength
    dy = (np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)) * 0.5 * strength
    n = np.stack([-dx, dy, np.ones_like(dx)], axis=-1)     # image rows run down, v up: y flipped
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def lines(period_px, width_px, axis):
    """1 on lines every period_px along an axis (soft edges)"""
    coord = xx if axis == "u" else yy
    d = np.abs(((coord + period_px / 2) % period_px) - period_px / 2)
    return np.clip(1.0 - (d - width_px / 2), 0.0, 1.0)


def save(name, img, alpha=None):
    img = np.clip(img, 0, 1)
    if img.ndim == 2:
        img = np.stack([img] * 3, axis=-1)
    bgr = (img[..., ::-1] * 255 + 0.5).astype(np.uint8)
    if alpha is not None:
        a = (np.clip(alpha, 0, 1) * 255 + 0.5).astype(np.uint8)
        bgr = np.dstack([bgr, a])
    os.makedirs(OUT, exist_ok=True)
    cv2.imwrite(os.path.join(OUT, name + ".png"), bgr)


def write(name, color, metal, smooth, height, bump, glow=None):
    """color HxWx3, metal / smooth HxW, height HxW (any units), bump: normal strength"""
    save(file_name(name), color)
    save(file_name(name, "_MG"), np.stack([metal, metal * 0, metal * 0], axis=-1), alpha=smooth)
    save(file_name(name, "_NRM"), normal_map(height, bump))
    if glow is not None:
        save(file_name(name, "_Glow"), glow)
    sheet.append((name, color, normal_map(height, bump), glow))


sheet = []


def px(meters, tile):
    return meters / tile * N


# ---------------------------------------------------------------- the sets

def concrete():
    t = MATERIALS["Concrete"]["tile"]
    grain = fbm(1.5, 4, 12)
    stains = noise(40) * 0.5 + noise(90) * 0.5
    joints = np.maximum(lines(px(2.0, t), 3, "u"), lines(px(2.0, t), 3, "v"))
    v = 0.62 + 0.05 * grain + 0.06 * stains - 0.18 * joints
    color = np.stack([v, v * 0.98, v * 0.95], axis=-1)
    smooth = 0.25 + 0.05 * grain - 0.15 * joints
    height = grain * 0.3 - joints * 2.0
    write("Concrete", color, np.zeros_like(v), smooth, height, 1.5)


def split_plates(tile, smallest, largest, seed):
    """the tile cut into plates again and again (a guillotine cut pattern, on a 25 cm raster): [(x0, y0, x1, y1) px].
    The plates end at the tile's edge, so the pattern repeats with a seam like any other."""
    r = np.random.default_rng(seed)
    cell = 0.25
    out = []

    def cut(x0, y0, x1, y1):
        w, h = (x1 - x0) * cell, (y1 - y0) * cell
        if w <= largest and h <= largest and (r.random() < 0.35 or max(w, h) < 2 * smallest):
            out.append((x0, y0, x1, y1))
            return
        along_x = w > h * 1.15 or (w > h * 0.85 and r.random() < 0.5)
        n = x1 - x0 if along_x else y1 - y0
        least = int(round(smallest / cell))
        if n < 2 * least:
            out.append((x0, y0, x1, y1))
            return
        k = int(r.integers(least, n - least + 1))
        if along_x:
            cut(x0, y0, x0 + k, y1)
            cut(x0 + k, y0, x1, y1)
        else:
            cut(x0, y0, x1, y0 + k)
            cut(x0, y0 + k, x1, y1)
    n = int(round(tile / cell))
    cut(0, 0, n, n)
    f = N / n
    return [tuple(int(round(v * f)) for v in p) for p in out]


def plate_edges(plates, width):
    """1 in the seams around the plates"""
    e = np.zeros((N, N), np.float32)
    for x0, y0, x1, y1 in plates:
        e[y0:y0 + width, x0:x1] = 1
        e[y0:y1, x0:x0 + width] = 1
    return e


def hull():
    """white composite plating: plates of different sizes, a few hatches, small vents and bolts, faint wear"""
    t = MATERIALS["Hull"]["tile"]
    plates = split_plates(t, 1.0, 4.0, 11)
    r = np.random.default_rng(5)
    seams = plate_edges(plates, 3)
    shade = np.zeros((N, N), np.float32)
    height = np.zeros((N, N), np.float32)
    detail = np.zeros((N, N), np.float32)            # darker inlays
    m = px(1.0, t)
    for x0, y0, x1, y1 in plates:
        w, h = (x1 - x0) / m, (y1 - y0) / m
        tone = r.random()
        shade[y0:y1, x0:x1] = -0.03 * r.random() if tone < 0.85 else -0.10
        height[y0:y1, x0:x1] = r.random() * 0.25
        kind = r.random()
        if w > 0.95 and h > 0.95 and kind < 0.18:
            # a service hatch: a rounded inlay
            hw, hh = int(min(w, 1.4) * m * 0.32), int(min(h, 1.4) * m * 0.32)
            cx, cy = (x0 + x1) // 2, (y0 + y1) // 2
            d = np.maximum(np.abs(xx - cx) - hw + 8, 0) ** 2 + np.maximum(np.abs(yy - cy) - hh + 8, 0) ** 2
            rim = np.exp(-((np.sqrt(d) - 8) / 1.6) ** 2)
            seams = np.maximum(seams, rim * 0.9)
            detail[cy - 3:cy + 3, cx + hw - 22:cx + hw - 10] = 1
        elif w > 0.95 and h > 0.7 and kind < 0.34:
            # a small louvred vent in a corner
            vx, vy = x0 + int(0.16 * m), y0 + int(0.16 * m)
            for k in range(5):
                detail[vy + k * 9:vy + k * 9 + 5, vx:vx + int(0.5 * m)] = 1
        if min(w, h) > 0.7:
            for bx in (x0 + 9, x1 - 7):
                for by in (y0 + 9, y1 - 7):
                    detail[by - 1:by + 2, bx - 1:bx + 2] = np.maximum(detail[by - 1:by + 2, bx - 1:bx + 2], 0.45)
    grime = np.clip(blur(seams, 9) * 2.0, 0, 1)
    v = 0.95 + shade - 0.05 * grime + 0.012 * fbm(2, 9) + 0.02 * noise(60)
    v = v * (1 - 0.36 * np.clip(seams, 0, 1)) * (1 - 0.6 * detail)
    color = np.stack([v * 0.995, v, v * 1.005], axis=-1)
    smooth = 0.58 - 0.25 * seams - 0.10 * grime - 0.2 * detail + 0.04 * fbm(5, 20)
    write("Hull", color, np.full_like(v, 0.05), smooth, blur(height - seams * 1.4 - detail * 0.8, 0.7), 2.2)


def mech():
    """machinery: small plates at different heights, slots, conduits; mid grey, tinted dark by the parts"""
    t = MATERIALS["Mech"]["tile"]
    plates = split_plates(t, 0.25, 1.25, 23)
    r = np.random.default_rng(8)
    seams = plate_edges(plates, 2)
    height = np.zeros((N, N), np.float32)
    v = np.zeros((N, N), np.float32)
    m = px(1.0, t)
    for x0, y0, x1, y1 in plates:
        lift = r.random()
        height[y0:y1, x0:x1] = lift * 2.0
        v[y0:y1, x0:x1] = 0.50 + 0.22 * lift
        w, h = (x1 - x0) / m, (y1 - y0) / m
        kind = r.random()
        if kind < 0.28 and h > 0.4 and w > 0.4:              # slots
            step = 10
            for y in range(y0 + 8, y1 - 8, step):
                v[y:y + 4, x0 + 8:x1 - 8] = 0.16
                height[y:y + 4, x0 + 8:x1 - 8] -= 1.2
        elif kind < 0.48 and w > 0.45:                        # conduits
            for y in range(y0 + 7, y1 - 6, 14):
                prof = np.sin(np.linspace(0, np.pi, 9))[:, None]
                n = min(9, y1 - y - 2)
                height[y:y + n, x0 + 3:x1 - 3] += 1.4 * prof[:n]
                v[y:y + n, x0 + 3:x1 - 3] += 0.10 * prof[:n]
    v = v * (1 - 0.55 * seams) + 0.03 * fbm(1.5, 6)
    color = np.stack([v, v * 1.01, v * 1.03], axis=-1)
    write("Mech", color, np.full_like(v, 0.25), 0.45 - 0.2 * seams, blur(height - seams * 1.5, 0.6), 1.6)


def glazing():
    """a ribbon of dark glass: panes 1 m wide between thin mullions, about a third of them lit; the same all the way up,
    so a band may start and end at any height"""
    t = MATERIALS["Glazing"]["tile"]
    pw = px(1.0, t)
    index = np.floor(xx / pw).astype(int)
    d = np.minimum(xx % pw, pw - xx % pw)
    mullion = np.clip(3.2 - d, 0, 1)
    lit = np.array([1.0, 0.75, 0.0, 0.0, 0.9, 0.0, 0.55, 0.0], np.float32)[index % 8]
    soft = np.clip((d - 3) / 14, 0, 1)
    inside = 0.8 + 0.2 * noise(10)
    glass = np.array([0.055, 0.085, 0.12])
    color = glass * (1 - mullion[..., None]) + np.array([0.30, 0.32, 0.35]) * mullion[..., None]
    glow = np.repeat((lit * (0.55 + 0.45 * soft) * inside * (1 - mullion))[..., None], 3, axis=-1)
    write("Glazing", color, 0.1 + 0.2 * mullion, 0.94 - 0.4 * mullion, blur(mullion * 1.5, 0.6), 2.0, glow=glow)


def louver():
    """fins every 12.5 cm, running across (u)"""
    t = MATERIALS["Louver"]["tile"]
    f = (yy % px(0.125, t)) / px(0.125, t)
    fin = np.clip(np.minimum(f * 6, (1 - f) * 1.6), 0, 1)
    v = 0.18 + 0.55 * fin + 0.02 * fbm(2, 8)
    post = lines(px(1.0, t), 5, "u")
    v = v * (1 - post) + 0.62 * post
    write("Louver", np.stack([v, v, v * 1.02], axis=-1), np.full_like(v, 0.25), 0.25 + 0.2 * fin, np.maximum(fin, post) * 3, 1.6)


def solar():
    t = MATERIALS["Solar"]["tile"]
    frame = np.maximum(lines(px(1.0, t), 5, "u"), lines(px(2.0, t), 5, "v"))
    wire = np.maximum(lines(px(0.25, t), 1.4, "u"), lines(px(0.25, t), 1.4, "v"))
    cell = (np.sin(np.floor(xx / px(0.25, t)) * 12.9898 + np.floor(yy / px(0.25, t)) * 78.233) * 43758.5453) % 1.0
    base = np.array([0.045, 0.085, 0.20]) * (0.85 + 0.4 * cell[..., None])
    color = base * (1 - wire[..., None]) + np.array([0.20, 0.26, 0.38]) * wire[..., None]
    color = color * (1 - frame[..., None]) + np.array([0.62, 0.64, 0.66]) * frame[..., None]
    write("Solar", color, 0.2 * np.ones((N, N), np.float32), 0.88 - 0.4 * frame, blur(frame * 1.5, 0.7), 1.5)


def metal():
    brushed = cv2.resize(rng.standard_normal((N, 8)).astype(np.float32), (N, N), interpolation=cv2.INTER_LINEAR)
    brushed = blur(brushed + rng.standard_normal((N, N)).astype(np.float32) * 0.3, 0.8)
    brushed /= np.abs(brushed).max() + 1e-6
    v = 0.78 + 0.05 * brushed + 0.03 * fbm(20, 60)
    color = np.stack([v, v, v * 1.01], axis=-1)
    smooth = 0.6 + 0.08 * brushed
    write("Metal", color, np.full_like(v, 0.35), smooth, brushed * 0.2, 1.0)


def grating():
    t = MATERIALS["Grating"]["tile"]
    bars = np.maximum(lines(px(0.05, t), px(0.012, t), "u"), lines(px(0.15, t), px(0.012, t), "v"))
    v = 0.12 + 0.6 * bars
    color = np.stack([v, v, v], axis=-1)
    write("Grating", color, 0.3 * bars, 0.2 + 0.3 * bars, bars * 2.0, 3.0)


def hazard():
    t = MATERIALS["Hazard"]["tile"]
    period = px(0.5, t)
    stripe = (((xx + yy) % period) < period / 2).astype(np.float32)
    stripe = blur(stripe, 0.7)
    wear = np.clip(fbm(3, 12) * 0.5 + 0.5, 0, 1)
    yellow = np.array([0.95, 0.72, 0.08])
    black = np.array([0.08, 0.08, 0.08])
    color = stripe[..., None] * yellow + (1 - stripe[..., None]) * black
    color = color * (0.9 + 0.1 * wear[..., None])
    write("Hazard", color, np.zeros((N, N), np.float32), 0.4 + 0.1 * wear, wear * 0.2, 1.0)


def lawn():
    blades = fbm(0.6, 1.5, 4)
    patches = fbm(25, 60)
    g = 0.5 + 0.15 * blades + 0.1 * patches
    color = np.stack([0.32 * g * 1.6, 0.55 * g * 1.6, 0.22 * g * 1.6], axis=-1) * 1.05
    write("Lawn", color, np.zeros_like(g), 0.15 + 0.05 * blades, blades * 0.6, 2.0)


def soil():
    grain = fbm(0.8, 3, 10)
    rocks = np.clip(fbm(4, 9) * 2 - 0.6, 0, 1)
    v = 0.42 + 0.06 * grain + 0.1 * rocks
    color = np.stack([v * 1.15, v * 0.95, v * 0.78], axis=-1)
    write("Soil", color, np.zeros_like(v), 0.1 + 0.1 * rocks, grain * 0.5 + rocks * 1.5, 2.0)


for name, make in (("Hull", hull), ("Mech", mech), ("Glazing", glazing), ("Louver", louver), ("Solar", solar), ("Concrete", concrete),
                   ("Metal", metal), ("Grating", grating), ("Hazard", hazard), ("Lawn", lawn), ("Soil", soil)):
    use_size(name)
    make()
print("written:", OUT, ", ".join(MATERIALS))

if "--sheet" in sys.argv:
    tiles = []
    for name, color, nrm, glow in sheet:
        c = (color[..., ::-1] * 255).astype(np.uint8)
        n = (nrm[..., ::-1] * 255).astype(np.uint8)
        t = np.hstack([c, n] + ([(np.clip(glow, 0, 1)[..., ::-1] * 255).astype(np.uint8)] if glow is not None else []))
        t = cv2.resize(t, (t.shape[1] * 256 // t.shape[0], 256), interpolation=cv2.INTER_AREA)
        cv2.putText(t, name, (8, 24), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 0, 255), 2)
        tiles.append(np.pad(t, ((0, 0), (0, 768 - t.shape[1]), (0, 0))))
    os.makedirs(RENDERS, exist_ok=True)
    cv2.imwrite(os.path.join(RENDERS, "materials.png"), np.vstack(tiles))
