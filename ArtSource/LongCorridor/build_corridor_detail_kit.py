"""Corridor detail kit for Scene 4: Su-style painted beams, rolled ceiling, fretwork hanging lattice.

The blockout corridor (create_long_corridor.py) reads correctly at a distance but up close every
beam is a flat vermilion or teal box, the ceiling is one flat slab with an orange disc, and the
hanging lattice is three crossed rods. Those are exactly the surfaces a walking player looks at.

This builds replacement pieces at the blockout's exact dimensions, so Unity can swap them in place
(see Assets/Osmanthus/Editor/CorridorDetailBuilder.cs):

  Kit_Beam_A / Kit_Beam_B   long eave beam, 2.49 x 0.20 x 0.27, Su painting with a "baofu" panel
  Kit_Band                  lower painted band, 2.39 x 0.11 x 0.18, brocade pattern
  Kit_CrossBeam             transverse beam, 2.64 x 0.20 x 0.25, "fangxin" centre panel
  Kit_Tie                   transverse tie, 2.28 x 0.16 x 0.14, brocade pattern
  Kit_Ceiling               rolled (juanpeng) ceiling for one bay: arched boards, rafters, purlins
  Kit_Lattice               "bubujin" fretwork hanging lattice with carved corner brackets

Every piece is authored with its long axis on X, centred on the blockout piece it replaces, and
UV-mapped into one 1024 atlas (T_CorridorKit_Atlas.png) that this script also paints. One texture,
one material: the whole kit batches.

Run inside Blender (MCP execute or `blender --background --python`). Set PROJECT_ROOT to write the
outputs into a different checkout of the project.
"""

import math
import os
import random

import bmesh
import bpy
import numpy as np

try:
    PROJECT_ROOT  # noqa: F821 -- may be injected by the caller
except NameError:
    PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))

OUT_DIR = os.path.join(PROJECT_ROOT, "Assets", "Art", "Models", "LongCorridor")
FBX_PATH = os.path.join(OUT_DIR, "LongCorridor_DetailKit.fbx")
ATLAS_PATH = os.path.join(OUT_DIR, "Textures", "T_CorridorKit_Atlas.png")
BLEND_PATH = os.path.join(PROJECT_ROOT, "ArtSource", "LongCorridor", "LongCorridor_DetailKit.blend")

ATLAS = 1024

# ---------------------------------------------------------------------------------------------
# Palette (art bible): fog blue-grey, corridor green, painted blue, dusk ivory, dark vermilion,
# osmanthus gold, charcoal wood shadow. Su painting is blue/green led with gold line work.
# ---------------------------------------------------------------------------------------------
def hex_rgb(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)], dtype=np.float32)


C = {
    "blue": hex_rgb("#2F5567"),
    "blue_dark": hex_rgb("#1F3A48"),
    "blue_light": hex_rgb("#6F8B9A"),
    "green": hex_rgb("#1F463D"),
    "green_mid": hex_rgb("#2E5A4B"),
    "green_light": hex_rgb("#5E8571"),
    "gold": hex_rgb("#E0A943"),
    "gold_dark": hex_rgb("#A9772A"),
    "ivory": hex_rgb("#E0D3B6"),
    "ivory_sky": hex_rgb("#C9D3D2"),
    "vermilion": hex_rgb("#743329"),
    "vermilion_dark": hex_rgb("#4F2219"),
    "charcoal": hex_rgb("#1D252A"),
    "branch": hex_rgb("#3B2A20"),
    "leaf": hex_rgb("#3E5E3C"),
}

# Atlas layout, in normalised UV rects (u0, v0, u1, v1). v grows upward (Blender convention).
STRIP_H = 128 / ATLAS
R_BEAM_A = (0.0, 1 - STRIP_H, 1.0, 1.0)
R_BEAM_B = (0.0, 1 - 2 * STRIP_H, 1.0, 1 - STRIP_H)
R_BROCADE = (0.0, 1 - 3 * STRIP_H, 1.0, 1 - 2 * STRIP_H)
R_CROSS = (0.0, 1 - 4 * STRIP_H, 1.0, 1 - 3 * STRIP_H)

SWATCH_NAMES = [
    "green", "green_mid", "green_light", "blue", "blue_dark", "gold", "gold_dark", "ivory",
    "vermilion", "vermilion_dark", "charcoal", "blue_light",
]
SWATCH_COLS = 8
SWATCH_PX = 128


def swatch_rect(name):
    i = SWATCH_NAMES.index(name)
    col, row = i % SWATCH_COLS, i // SWATCH_COLS
    u0 = col * SWATCH_PX / ATLAS
    v1 = 0.5 - row * SWATCH_PX / ATLAS
    pad = 16 / ATLAS  # sample well inside the cell so mips never bleed a neighbour in
    return (u0 + pad, v1 - SWATCH_PX / ATLAS + pad, u0 + SWATCH_PX / ATLAS - pad, v1 - pad)


# ---------------------------------------------------------------------------------------------
# Painting. Image arrays are [y, x, rgb] with y = 0 at the TOP; flipped on save.
# ---------------------------------------------------------------------------------------------
def fill_rect(img, x0, y0, x1, y1, col):
    img[max(0, y0):max(0, y1), max(0, x0):max(0, x1)] = col


def grid(w, h):
    ys, xs = np.mgrid[0:h, 0:w]
    return xs.astype(np.float32), ys.astype(np.float32)


def disc(img, cx, cy, r, col):
    h, w, _ = img.shape
    x0, x1 = int(max(0, cx - r - 1)), int(min(w, cx + r + 2))
    y0, y1 = int(max(0, cy - r - 1)), int(min(h, cy + r + 2))
    if x0 >= x1 or y0 >= y1:
        return
    xs, ys = np.meshgrid(np.arange(x0, x1), np.arange(y0, y1))
    m = (xs - cx) ** 2 + (ys - cy) ** 2 <= r * r
    img[y0:y1, x0:x1][m] = col


def end_bands(img, x_start, direction):
    """Guotou: the striped bands that close each end of a painted beam."""
    stripes = [("charcoal", 3), ("gold", 4), ("green_mid", 12), ("blue", 12), ("gold", 4),
               ("blue_dark", 10), ("gold", 3), ("charcoal", 3)]
    x = x_start
    for name, width in stripes:
        if direction > 0:
            fill_rect(img, x, 0, x + width, img.shape[0], C[name])
        else:
            fill_rect(img, x - width, 0, x, img.shape[0], C[name])
        x += width * direction
    return x


def edge_lines(img):
    h = img.shape[0]
    fill_rect(img, 0, 0, img.shape[1], 3, C["charcoal"])
    fill_rect(img, 0, 3, img.shape[1], 6, C["gold"])
    fill_rect(img, 0, h - 6, img.shape[1], h - 3, C["gold"])
    fill_rect(img, 0, h - 3, img.shape[1], h, C["charcoal"])


def pearl_rows(img, x0, x1, col):
    """Lianzhu: the rows of small pearls that run along Su-painted beam edges."""
    h = img.shape[0]
    for x in range(x0 + 6, x1 - 4, 11):
        disc(img, x, 11, 3.2, col)
        disc(img, x, h - 12, 3.2, col)


def kazi(img, cx, cy, half_w, half_h, fill, line):
    """Kazi: a gold-lined lozenge scroll motif in the fields between the end bands and centre."""
    w = img.shape[1]
    xs, ys = grid(w, img.shape[0])
    d = np.abs(xs - cx) / half_w + np.abs(ys - cy) / half_h
    img[d <= 1.0] = line
    img[d <= 0.82] = fill
    img[d <= 0.30] = line


def osmanthus_branch(img, mask, rng, x0, x1, y0, y1):
    """Paint a small osmanthus branch inside `mask` (bool array): a curved twig, leaves, gold florets."""
    pts = []
    sx = rng.uniform(x0 + 0.1 * (x1 - x0), x0 + 0.3 * (x1 - x0))
    ex = rng.uniform(x0 + 0.7 * (x1 - x0), x0 + 0.9 * (x1 - x0))
    for i in range(40):
        t = i / 39
        x = sx + (ex - sx) * t
        y = y0 + (y1 - y0) * (0.65 - 0.35 * math.sin(t * math.pi) + 0.08 * math.sin(t * 7.0))
        pts.append((x, y))
    canvas = img.copy()
    for (x, y) in pts:
        disc(canvas, x, y, 3.0, C["branch"])
    # Sized for VR: the baofu is ~0.6 m across on a beam seen from 1-3 m, so line work under
    # ~3 px of a 1024 strip dissolves into a hairline.
    for _ in range(12):
        x, y = pts[rng.integers(4, 36)]
        for k in range(rng.integers(2, 4)):
            ang = rng.uniform(0, 2 * math.pi)
            lx, ly = x + math.cos(ang) * 10, y + math.sin(ang) * 6
            disc(canvas, lx, ly, 5.0, C["leaf"])
    for _ in range(34):
        x, y = pts[rng.integers(2, 38)]
        fx, fy = x + rng.normal(0, 8), y + rng.normal(0, 5)
        disc(canvas, fx, fy, 3.6, C["gold"])
        disc(canvas, fx, fy, 1.5, C["ivory"])
    img[mask] = canvas[mask]


def paint_beam(variant, seed):
    """Long beam face: end bands, kazi fields, and a hanging semicircular baofu in the centre."""
    w, h = ATLAS, 128
    base = C["blue"] if variant == "A" else C["green_mid"]
    alt = C["green_mid"] if variant == "A" else C["blue"]
    img = np.empty((h, w, 3), dtype=np.float32)
    img[:] = base
    edge_lines(img)
    left = end_bands(img, 0, +1)
    right = end_bands(img, w, -1)
    pearl_rows(img, left, right, C["ivory"])

    # Kazi in each field between the guotou and the baofu.
    kazi(img, left + 70, h / 2, 46, 34, alt, C["gold"])
    kazi(img, right - 70, h / 2, 46, 34, alt, C["gold"])

    # Baofu: a semi-ellipse hanging from the top edge, ringed with graded "smoke cloud" bands.
    xs, ys = grid(w, h)
    cx, a, b = w / 2, 250.0, h * 1.02
    r = np.sqrt(((xs - cx) / a) ** 2 + (ys / b) ** 2)
    rings = [(1.00, C["gold"]), (0.975, C["blue_dark"]), (0.94, C["blue"]), (0.90, C["blue_light"]),
             (0.865, C["ivory"]), (0.85, C["gold"]), (0.83, None)]
    for limit, col in rings:
        if col is not None:
            img[r <= limit] = col
    inner = r <= 0.83
    # Sky wash inside the baofu: ivory at the top fading to a pale blue-grey at the arc.
    t = np.clip(ys / (b * 0.83), 0, 1)[..., None]
    wash = C["ivory"] * (1 - t) + C["ivory_sky"] * t
    img[inner] = wash[inner]
    osmanthus_branch(img, inner, np.random.default_rng(seed), cx - a * 0.75, cx + a * 0.75, 8, b * 0.78)
    return img


def paint_brocade():
    """Lower bands and ties: green ground, gold-lined blue lozenge lattice, ivory dots at crossings."""
    w, h = ATLAS, 128
    img = np.empty((h, w, 3), dtype=np.float32)
    img[:] = C["green"]
    xs, ys = grid(w, h)
    period = 64.0
    u = (xs % period) / period - 0.5
    v = ys / h - 0.5
    d = np.abs(u) * 2 + np.abs(v) * 2
    img[d <= 0.95] = C["gold"]
    img[d <= 0.80] = C["blue"]
    img[d <= 0.35] = C["blue_light"]
    for x in np.arange(0, w + period, period):
        disc(img, x, h / 2, 5, C["ivory"])
    edge_lines(img)
    return img


def paint_cross(seed):
    """Transverse beams, seen from below: end bands and an elongated hexagonal fangxin panel."""
    w, h = ATLAS, 128
    img = np.empty((h, w, 3), dtype=np.float32)
    img[:] = C["green_mid"]
    edge_lines(img)
    left = end_bands(img, 0, +1)
    right = end_bands(img, w, -1)
    pearl_rows(img, left, right, C["ivory"])
    xs, ys = grid(w, h)
    cx, cy = w / 2, h / 2
    half_len, half_h, tip = 300.0, 40.0, 60.0
    # Hexagon: flat top/bottom, pointed ends.
    dx = np.abs(xs - cx)
    edge = np.where(dx > half_len - tip, half_h * (half_len - dx) / tip, half_h)
    shape = (np.abs(ys - cy) <= edge) & (dx <= half_len)
    grow = (np.abs(ys - cy) <= edge + 6) & (dx <= half_len + 8)
    img[grow] = C["gold"]
    img[shape] = C["blue_dark"]
    inner = (np.abs(ys - cy) <= edge - 6) & (dx <= half_len - 10)
    img[inner] = C["blue"]
    osmanthus_branch(img, inner, np.random.default_rng(seed), cx - 240, cx + 240, cy - 34, cy + 30)
    return img


def build_atlas():
    atlas = np.zeros((ATLAS, ATLAS, 3), dtype=np.float32)
    atlas[0:128] = paint_beam("A", 7)
    atlas[128:256] = paint_beam("B", 19)
    atlas[256:384] = paint_brocade()
    atlas[384:512] = paint_cross(31)
    for i, name in enumerate(SWATCH_NAMES):
        col, row = i % SWATCH_COLS, i // SWATCH_COLS
        y0 = 512 + row * SWATCH_PX
        atlas[y0:y0 + SWATCH_PX, col * SWATCH_PX:(col + 1) * SWATCH_PX] = C[name]
    # Unused lower cells: neutral charcoal so any stray UV reads as shadow, not a hot colour.
    atlas[512:][np.all(atlas[512:] == 0, axis=2)] = C["charcoal"]

    # Blender images store rows bottom-up.
    flipped = np.flipud(atlas)
    rgba = np.concatenate([flipped, np.ones((ATLAS, ATLAS, 1), dtype=np.float32)], axis=2)
    img = bpy.data.images.get("T_CorridorKit_Atlas")
    if img is None:
        img = bpy.data.images.new("T_CorridorKit_Atlas", ATLAS, ATLAS, alpha=False)
    img.colorspace_settings.name = "sRGB"
    img.pixels.foreach_set(rgba.ravel())
    os.makedirs(os.path.dirname(ATLAS_PATH), exist_ok=True)
    img.filepath_raw = ATLAS_PATH
    img.file_format = "PNG"
    img.save()
    return img


# ---------------------------------------------------------------------------------------------
# Geometry helpers. All pieces: long axis on X, Z up, origin at the blockout piece's centre.
# ---------------------------------------------------------------------------------------------
def map_uv(u, v, rect):
    u0, v0, u1, v1 = rect
    return (u0 + (u1 - u0) * u, v0 + (v1 - v0) * v)


def add_box(bm, uv, center, size, side_rect, under_rect, end_rect, top_rect=None):
    """Axis-aligned box. Long faces (+/-Y) get side_rect stretched end to end; -Z gets under_rect."""
    cx, cy, cz = center
    sx, sy, sz = size[0] / 2, size[1] / 2, size[2] / 2
    top_rect = top_rect or under_rect

    def quad(ps, uvs):
        vs = [bm.verts.new(p) for p in ps]
        f = bm.faces.new(vs)
        for loop, t in zip(f.loops, uvs):
            loop[uv].uv = t
        return f

    x0, x1, y0, y1, z0, z1 = cx - sx, cx + sx, cy - sy, cy + sy, cz - sz, cz + sz
    # +Y face (seen from +Y): left->right is -X->+X... keep painting reading the same on both sides.
    quad([(x1, y1, z0), (x0, y1, z0), (x0, y1, z1), (x1, y1, z1)],
         [map_uv(0, 0, side_rect), map_uv(1, 0, side_rect), map_uv(1, 1, side_rect), map_uv(0, 1, side_rect)])
    quad([(x0, y0, z0), (x1, y0, z0), (x1, y0, z1), (x0, y0, z1)],
         [map_uv(0, 0, side_rect), map_uv(1, 0, side_rect), map_uv(1, 1, side_rect), map_uv(0, 1, side_rect)])
    quad([(x0, y1, z0), (x1, y1, z0), (x1, y0, z0), (x0, y0, z0)],
         [map_uv(0, 1, under_rect), map_uv(1, 1, under_rect), map_uv(1, 0, under_rect), map_uv(0, 0, under_rect)])
    quad([(x0, y0, z1), (x1, y0, z1), (x1, y1, z1), (x0, y1, z1)],
         [map_uv(0, 0, top_rect), map_uv(1, 0, top_rect), map_uv(1, 1, top_rect), map_uv(0, 1, top_rect)])
    quad([(x0, y1, z0), (x0, y0, z0), (x0, y0, z1), (x0, y1, z1)],
         [map_uv(0, 0, end_rect), map_uv(1, 0, end_rect), map_uv(1, 1, end_rect), map_uv(0, 1, end_rect)])
    quad([(x1, y0, z0), (x1, y1, z0), (x1, y1, z1), (x1, y0, z1)],
         [map_uv(0, 0, end_rect), map_uv(1, 0, end_rect), map_uv(1, 1, end_rect), map_uv(0, 1, end_rect)])


def add_prism(bm, uv, outline_xz, y0, y1, rect):
    """Extrude a closed XZ outline between y0 and y1; every face samples one swatch."""
    n = len(outline_xz)
    front = [bm.verts.new((x, y0, z)) for x, z in outline_xz]
    back = [bm.verts.new((x, y1, z)) for x, z in outline_xz]
    mid = map_uv(0.5, 0.5, rect)
    faces = [bm.faces.new(front), bm.faces.new(list(reversed(back)))]
    for i in range(n):
        j = (i + 1) % n
        faces.append(bm.faces.new([front[j], front[i], back[i], back[j]]))
    for f in faces:
        for loop in f.loops:
            loop[uv].uv = mid


def new_object(name, build, material):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    down = bm.faces.layers.int.new("face_down")
    build(bm, uv)
    # Closed boxes, prisms and rafter tubes orient outward on their own; the ceiling's board sheet
    # is open, so it is tagged and forced to face the player below.
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        if f[down] and f.normal.z > 0:
            f.normal_flip()
    # Ear-clip the concave bracket outlines here rather than trusting the importer to.
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(material)
    bpy.context.scene.collection.objects.link(obj)
    return obj


# ---------------------------------------------------------------------------------------------
# Pieces
# ---------------------------------------------------------------------------------------------
def build_beam(rect):
    def build(bm, uv):
        add_box(bm, uv, (0, 0, 0), (2.49, 0.20, 0.27), rect, R_BROCADE, swatch_rect("blue_dark"),
                top_rect=swatch_rect("charcoal"))
    return build


def build_band(bm, uv):
    add_box(bm, uv, (0, 0, 0), (2.39, 0.11, 0.18), R_BROCADE, swatch_rect("green"), swatch_rect("green"))


def build_cross(bm, uv):
    # Painted on all long faces: from below the player sees the underside most.
    add_box(bm, uv, (0, 0, 0), (2.64, 0.20, 0.25), R_CROSS, R_CROSS, swatch_rect("blue_dark"),
            top_rect=swatch_rect("charcoal"))


def build_tie(bm, uv):
    add_box(bm, uv, (0, 0, 0), (2.28, 0.16, 0.14), R_BROCADE, R_BROCADE, swatch_rect("green"))


# Rolled ceiling for one bay. Blockout panel: 2.33 (X, along the corridor) x 1.92 (Y), at z 2.79.
CEIL_LEN = 2.33
CEIL_HALF_W = 1.06          # spans to the inner faces of the eave beams
CEIL_RISE = 0.30            # crown height above the panel line
RAFTER_PITCH = 0.235


def arch_z(y):
    return CEIL_RISE * (1 - (y / CEIL_HALF_W) ** 2)


def build_ceiling(bm, uv):
    segs = 14
    ys = [-CEIL_HALF_W + 2 * CEIL_HALF_W * i / segs for i in range(segs + 1)]
    board = swatch_rect("vermilion_dark")
    mid = map_uv(0.5, 0.5, board)
    # Boards: a single arched sheet, facing down.
    x0, x1 = -CEIL_LEN / 2, CEIL_LEN / 2
    row0 = [bm.verts.new((x0, y, arch_z(y) + 0.06)) for y in ys]
    row1 = [bm.verts.new((x1, y, arch_z(y) + 0.06)) for y in ys]
    down = bm.faces.layers.int.get("face_down")
    for i in range(segs):
        f = bm.faces.new([row0[i], row1[i], row1[i + 1], row0[i + 1]])
        f[down] = 1
        for loop in f.loops:
            loop[uv].uv = mid

    # Rafters: square section following the arch, every RAFTER_PITCH along the bay.
    rafter = map_uv(0.5, 0.5, swatch_rect("green_light"))
    n = int(CEIL_LEN / RAFTER_PITCH)
    start = -(n - 1) * RAFTER_PITCH / 2
    hw, depth = 0.028, 0.055
    for k in range(n):
        x = start + k * RAFTER_PITCH
        rings = []
        for y in ys:
            z = arch_z(y) + 0.06
            rings.append([bm.verts.new((x - hw, y, z)), bm.verts.new((x + hw, y, z)),
                          bm.verts.new((x + hw, y, z - depth)), bm.verts.new((x - hw, y, z - depth))])
        for i in range(segs):
            a, b = rings[i], rings[i + 1]
            for s in range(4):
                t = (s + 1) % 4
                f = bm.faces.new([a[s], a[t], b[t], b[s]])
                for loop in f.loops:
                    loop[uv].uv = rafter

    # Purlins under the rafters: a painted ridge purlin and two side purlins, seen from below.
    add_box(bm, uv, (0, 0, CEIL_RISE - 0.06), (CEIL_LEN + 0.16, 0.13, 0.12), R_BEAM_B, R_BEAM_B,
            swatch_rect("blue_dark"))
    for y in (-0.62, 0.62):
        add_box(bm, uv, (0, y, arch_z(y) - 0.05), (CEIL_LEN + 0.16, 0.11, 0.10), R_BROCADE, R_BROCADE,
                swatch_rect("green"))


# Hanging lattice for one bay side. Blockout LatticeTop sits at z 2.30, spanning 2.23 between pillars.
LAT_HALF = 1.10
LAT_TOP, LAT_BOT = 0.025, -0.27
BAR_T, BAR_D = 0.024, 0.04


def build_lattice(bm, uv):
    green = swatch_rect("green_mid")
    gold = swatch_rect("gold_dark")

    def hbar(x0, x1, z):
        add_box(bm, uv, ((x0 + x1) / 2, 0, z), (x1 - x0, BAR_D, BAR_T), green, green, green)

    def vbar(x, z0, z1):
        add_box(bm, uv, (x, 0, (z0 + z1) / 2), (BAR_T, BAR_D, z1 - z0), green, green, green)

    # Frame.
    hbar(-LAT_HALF, LAT_HALF, LAT_TOP)
    hbar(-LAT_HALF, LAT_HALF, LAT_BOT)
    vbar(-LAT_HALF + BAR_T / 2, LAT_BOT, LAT_TOP)
    vbar(LAT_HALF - BAR_T / 2, LAT_BOT, LAT_TOP)

    # Bubujin ("step by step brocade"): staggered short verticals between three horizontal rails,
    # so the pattern climbs and steps along the bay instead of repeating as a plain grid.
    z_mid_hi, z_mid_lo = -0.07, -0.175
    cells = 10
    cw = 2 * LAT_HALF / cells
    for c in range(cells):
        xa = -LAT_HALF + c * cw
        xb = xa + cw
        if c % 2 == 0:
            hbar(xa + 0.02, xb - 0.02, z_mid_hi)
            vbar(xa + cw * 0.5, z_mid_hi, LAT_TOP)
            vbar(xa + cw * 0.25, LAT_BOT, z_mid_hi)
            vbar(xa + cw * 0.75, LAT_BOT, z_mid_lo)
            hbar(xa + cw * 0.75, xb, z_mid_lo)
        else:
            hbar(xa + 0.02, xb - 0.02, z_mid_lo)
            vbar(xa + cw * 0.5, LAT_BOT, z_mid_lo)
            vbar(xa + cw * 0.25, z_mid_lo, LAT_TOP)
            vbar(xa + cw * 0.75, z_mid_hi, LAT_TOP)
            hbar(xa, xa + cw * 0.25, z_mid_hi)

    # Huayazi: carved corner brackets under each end of the lattice, gilded.
    def bracket(sign):
        pts = []
        L, H = 0.34, 0.24
        pts.append((0.0, 0.0))
        pts.append((L, 0.0))
        # Cloud-lobed underside from the outer tip back down to the pillar.
        lobes = 3
        steps = 18
        for i in range(steps + 1):
            t = i / steps
            x = L * (1 - t)
            base = H * t ** 0.85
            wave = 0.025 * math.sin(t * math.pi * lobes) * (1 - t)
            pts.append((x, -(base + wave)))
        pts.append((0.0, -H))
        outline = [(sign * (LAT_HALF - x), LAT_BOT - BAR_T / 2 + z) for x, z in pts]
        if sign < 0:
            outline = list(reversed(outline))
        add_prism(bm, uv, outline, -0.016, 0.016, gold)

    bracket(+1)
    bracket(-1)


# ---------------------------------------------------------------------------------------------
def main():
    # Start clean without read_homefile, which drops the window context a live (MCP) session needs.
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o, do_unlink=True)
    for coll in (bpy.data.meshes, bpy.data.materials, bpy.data.cameras, bpy.data.lights):
        for block in list(coll):
            if block.users == 0:
                coll.remove(block)
    atlas = build_atlas()

    mat = bpy.data.materials.new("M_CorridorKit")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    tex = nodes.new("ShaderNodeTexImage")
    tex.image = atlas
    mat.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85

    objs = [
        new_object("Kit_Beam_A", build_beam(R_BEAM_A), mat),
        new_object("Kit_Beam_B", build_beam(R_BEAM_B), mat),
        new_object("Kit_Band", build_band, mat),
        new_object("Kit_CrossBeam", build_cross, mat),
        new_object("Kit_Tie", build_tie, mat),
        new_object("Kit_Ceiling", build_ceiling, mat),
        new_object("Kit_Lattice", build_lattice, mat),
    ]

    # Lay them out for review in the .blend only; the FBX export resets each to the origin.
    for i, o in enumerate(objs):
        o.location = (0, i * 0.9, 0)
    objs[5].location = (0, 9.0, 0)
    objs[6].location = (0, 11.5, 0)

    os.makedirs(os.path.dirname(BLEND_PATH), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_PATH)

    saved = {o.name: tuple(o.location) for o in objs}
    for o in objs:
        o.location = (0, 0, 0)
    os.makedirs(OUT_DIR, exist_ok=True)
    with bpy.context.temp_override(selected_objects=objs, active_object=objs[0], object=objs[0]):
        bpy.ops.export_scene.fbx(
            filepath=FBX_PATH,
            use_selection=True,
            object_types={"MESH"},
            apply_unit_scale=True,
            apply_scale_options="FBX_SCALE_UNITS",
            axis_forward="-Z",
            axis_up="Y",
            # Bake the Z-up -> Y-up conversion into the vertices: Unity places these meshes
            # directly (not via the FBX's node hierarchy), so they must already be upright.
            bake_space_transform=True,
            use_mesh_modifiers=True,
            mesh_smooth_type="FACE",
            add_leaf_bones=False,
            bake_anim=False,
            path_mode="STRIP",
        )
    for o in objs:
        o.location = saved[o.name]

    tris = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs)
    print(f"FBX={FBX_PATH}\nATLAS={ATLAS_PATH}\nBLEND={BLEND_PATH}\nTRIS={tris}")
    return {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objs}


RESULT = main()
