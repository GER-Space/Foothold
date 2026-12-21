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


def panels():
    t = MATERIALS["Panels"]["tile"]
    pw, ph = px(2.0, t), px(2.0, t)                 # 2 m panels, every other row offset by half a panel
    row = np.floor(yy / ph)
    xs = xx + (row % 2) * pw / 2
    seam_u = np.abs(((xs + pw / 2) % pw) - pw / 2) < 1.5
    seam_v = np.abs(((yy + ph / 2) % ph) - ph / 2) < 1.5
    seams = (seam_u | seam_v).astype(np.float32)
    # rivets every 25 cm along the horizontal seams, a bit away from them
    rp = px(0.25, t)
    rivet_x = np.abs(((xs + rp / 2) % rp) - rp / 2)
    rivet_y = np.abs(((yy + ph / 2) % ph) - ph / 2) - 6
    rivets = np.clip(1.0 - np.sqrt(rivet_x ** 2 + rivet_y ** 2) / 2.2, 0, 1)
    grime = np.clip(blur(seams, 6) * 2.5, 0, 1) * 0.08
    panel_shade = (np.sin(row * 12.9898 + np.floor(xs / pw) * 78.233) * 43758.5453) % 1.0 * 0.04
    v = 0.93 - grime * 0.5 - panel_shade + 0.015 * fbm(2, 8) - 0.07 * seams
    color = np.stack([v, v, v * 0.99], axis=-1)
    height = -seams * 0.8 + rivets * 0.6 + fbm(3, 10) * 0.05
    smooth = 0.55 - 0.2 * seams - grime
    write("Panels", color, np.full_like(v, 0.1), smooth, height, 2.0)


def corrugated():
    t = MATERIALS["Corrugated"]["tile"]
    ridge = px(0.15, t)                              # ridges every 15 cm, running up (v)
    wave = np.sin(xx / ridge * 2 * np.pi)
    # weather streaks running down the sheets: noise stretched along v
    streaks = cv2.resize(rng.standard_normal((4, N)).astype(np.float32), (N, N), interpolation=cv2.INTER_CUBIC)
    streaks = blur(streaks, 2)
    v = 0.86 + 0.05 * wave + 0.05 * streaks / (np.abs(streaks).max() + 1e-6) + 0.02 * fbm(2, 6)
    color = np.stack([v, v, v], axis=-1)
    smooth = 0.45 + 0.05 * wave
    write("Corrugated", color, np.full_like(v, 0.5), smooth, wave * 1.2, 1.5)


def metal():
    brushed = cv2.resize(rng.standard_normal((N, 8)).astype(np.float32), (N, N), interpolation=cv2.INTER_LINEAR)
    brushed = blur(brushed + rng.standard_normal((N, N)).astype(np.float32) * 0.3, 0.8)
    brushed /= np.abs(brushed).max() + 1e-6
    v = 0.78 + 0.05 * brushed + 0.03 * fbm(20, 60)
    color = np.stack([v, v, v * 1.01], axis=-1)
    smooth = 0.6 + 0.08 * brushed
    write("Metal", color, np.full_like(v, 0.9), smooth, brushed * 0.2, 1.0)


def grating():
    t = MATERIALS["Grating"]["tile"]
    bars = np.maximum(lines(px(0.05, t), px(0.012, t), "u"), lines(px(0.15, t), px(0.012, t), "v"))
    v = 0.12 + 0.6 * bars
    color = np.stack([v, v, v], axis=-1)
    write("Grating", color, 0.8 * bars, 0.2 + 0.3 * bars, bars * 2.0, 3.0)


def windows():
    t = MATERIALS["Windows"]["tile"]
    # two floors per tile (2 m each), panes 1.2 m wide and 1.1 m high with 0.8 m between them, mullions inside
    fh, pw, gap = px(2.0, t), px(1.2, t), px(0.8, t)
    pane_h, sill = px(1.1, t), px(0.6, t)
    col = xx % (pw + gap)
    floor_y = yy % fh
    pane = ((col < pw) & (floor_y > sill) & (floor_y < sill + pane_h)).astype(np.float32)
    mullion = ((np.abs(col - pw / 2) < 2) & (pane > 0)).astype(np.float32)
    pane = pane * (1 - mullion)
    index = np.floor(xx / (pw + gap)) + np.floor(yy / fh) * 17
    lit = ((np.sin(index * 12.9898) * 43758.5453) % 1.0 > 0.35).astype(np.float32)
    frame = np.clip(blur(pane, 1.0) * 3, 0, 1) - pane
    v = 0.85 - 0.75 * pane - 0.3 * np.clip(frame, 0, 1)
    color = np.stack([v, v, v * 1.05], axis=-1)
    color[..., 2] += pane * 0.08
    glow = np.repeat((pane * lit)[..., None], 3, axis=-1)
    smooth = 0.5 + 0.45 * pane
    height = -pane * 1.5 + np.clip(frame, 0, 1) * 0.5
    write("Windows", color, 0.2 * (1 - pane), smooth, height, 2.0, glow=glow)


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
    color = np.stack([0.32 * g * 1.6, 0.55 * g * 1.6, 0.22 * g * 1.6], axis=-1) * 0.75
    write("Lawn", color, np.zeros_like(g), 0.15 + 0.05 * blades, blades * 0.6, 2.0)


def soil():
    grain = fbm(0.8, 3, 10)
    rocks = np.clip(fbm(4, 9) * 2 - 0.6, 0, 1)
    v = 0.42 + 0.06 * grain + 0.1 * rocks
    color = np.stack([v * 1.15, v * 0.95, v * 0.78], axis=-1)
    write("Soil", color, np.zeros_like(v), 0.1 + 0.1 * rocks, grain * 0.5 + rocks * 1.5, 2.0)


for make in (concrete, panels, corrugated, metal, grating, windows, hazard, lawn, soil):
    make()
print("written:", OUT, ", ".join(MATERIALS))

if "--sheet" in sys.argv:
    tiles = []
    for name, color, nrm, glow in sheet:
        c = (color[..., ::-1] * 255).astype(np.uint8)
        n = (nrm[..., ::-1] * 255).astype(np.uint8)
        t = np.hstack([c, n] + ([(np.clip(glow, 0, 1)[..., ::-1] * 255).astype(np.uint8)] if glow is not None else []))
        t = cv2.resize(t, (t.shape[1] // 2, t.shape[0] // 2))
        cv2.putText(t, name, (8, 24), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (0, 0, 255), 2)
        tiles.append(np.pad(t, ((0, 0), (0, 3 * N // 2 - t.shape[1]), (0, 0))))
    os.makedirs(RENDERS, exist_ok=True)
    cv2.imwrite(os.path.join(RENDERS, "materials.png"), np.vstack(tiles))
